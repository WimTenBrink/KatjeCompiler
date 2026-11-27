// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public sealed class BrowserSessionService : IAsyncDisposable
{
    private const long UnassignedFolderFavoritePageId = -1;
    private const string UnassignedFolderFavoritePageName = "__KATJE_INTERNAL_UNASSIGNED_FOLDER_FAVORITES__";
    private static readonly string[] TrackerMarkers = ["doubleclick.net", "googletagmanager.com", "google-analytics.com", "facebook.net", "connect.facebook.net", "hotjar.com", "segment.io", "mixpanel.com", "adservice.google."];
    private readonly string _rootDirectory;
    private readonly string _databasePath;
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private readonly SemaphoreSlim _folderFavoritePathLock = new(1, 1);
    private bool _initialized;
    private bool _disposed;

    public BrowserSessionService(string? storageDirectory = null)
    {
        var root = storageDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Katje", "Browser");
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException("The browser storage location could not be resolved.");
        _rootDirectory = Path.GetFullPath(root);
        _databasePath = Path.Combine(_rootDirectory, "browser.db");
    }

    public string StorageDirectory => _rootDirectory;
    public string DatabasePath => _databasePath;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_initialized)
            return;
        await _initializationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
                return;
            Directory.CreateDirectory(_rootDirectory);
            Directory.CreateDirectory(Path.Combine(_rootDirectory, "Profiles"));
            await using var db = CreateContext();
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            _initialized = true;
            Log.Information("Browser database initialized at {DatabasePath}", _databasePath);
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public async Task<IReadOnlyList<BrowserSessionSummary>> GetSessionsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.Sessions.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new BrowserSessionSummary(item.Id, item.Name, item.HomeUrl, item.CreatedUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<BrowserSessionSummary> CreateSessionAsync(string name, string homeUrl, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var safeName = ValidateName(name, "Session name", 128);
        var safeHome = NormalizeWebUrl(homeUrl);
        var id = Guid.NewGuid().ToString("N");
        var session = new BrowserSession { Id = id, Name = safeName, HomeUrl = safeHome, ProfileFolderName = id, CreatedUtc = DateTime.UtcNow };
        await using var db = CreateContext();
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(GetProfileDirectory(session));
        Log.Information("Created browser session {SessionId} named {SessionName}", id, safeName);
        return new BrowserSessionSummary(id, safeName, safeHome, session.CreatedUtc);
    }

    public async Task UpdateSessionAsync(string id, string name, string homeUrl, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var session = await FindSessionAsync(id, cancellationToken).ConfigureAwait(false);
        session.Name = ValidateName(name, "Session name", 128);
        session.HomeUrl = NormalizeWebUrl(homeUrl);
        await using var db = CreateContext();
        db.Sessions.Update(session);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Log.Information("Updated browser session {SessionId}", id);
    }

    public async Task DeleteSessionAndProfileAsync(string id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        BrowserSession session = await FindSessionAsync(id, cancellationToken).ConfigureAwait(false);
        string profileDirectory = GetProfileDirectory(session);
        if (Directory.Exists(profileDirectory)) Directory.Delete(profileDirectory, recursive: true);
        await DeleteSessionAsync(id, cancellationToken).ConfigureAwait(false);
        Log.Information("Deleted browser session {SessionId} and its isolated profile directory", id);
    }

    public async Task DeleteSessionAsync(string id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        var session = await db.Sessions.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("The browser session no longer exists.");
        db.Favorites.RemoveRange(db.Favorites.Where(item => item.SessionId == id));
        db.History.RemoveRange(db.History.Where(item => item.SessionId == id));
        db.Cookies.RemoveRange(db.Cookies.Where(item => item.SessionId == id));
        db.TokenPresence.RemoveRange(db.TokenPresence.Where(item => item.SessionId == id));
        db.Domains.RemoveRange(db.Domains.Where(item => item.SessionId == id));
        db.DomainBlocks.RemoveRange(db.DomainBlocks.Where(item => item.SessionId == id && !item.IsGlobal));
        db.Sessions.Remove(session);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Log.Information("Deleted browser session metadata {SessionId}; its profile directory is retained for safe cleanup after WebView closure", id);
    }

    public async Task<string> GetProfileDirectoryAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var session = await FindSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var path = GetProfileDirectory(session);
        Directory.CreateDirectory(path);
        return path;
    }

    public async Task<IReadOnlyList<BrowserFavoriteSummary>> GetFavoritesAsync(string? sessionId = null, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        var query = db.Favorites.AsNoTracking().Join(db.Sessions.AsNoTracking(), favorite => favorite.SessionId, session => session.Id,
            (favorite, session) => new { favorite, session });
        if (!string.IsNullOrWhiteSpace(sessionId))
            query = query.Where(item => item.favorite.SessionId == sessionId);
        return await query.OrderBy(item => item.session.Name).ThenBy(item => item.favorite.Name)
            .Select(item => new BrowserFavoriteSummary(item.favorite.Id, item.favorite.SessionId, item.session.Name, item.favorite.Name, item.favorite.Url, item.favorite.CreatedUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<BrowserFavoriteSummary> AddFavoriteAsync(string sessionId, string name, string url, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var session = await FindSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var favorite = new BrowserFavorite { SessionId = session.Id, Name = ValidateName(name, "Favorite name", 256), Url = NormalizeWebUrl(url), CreatedUtc = DateTime.UtcNow };
        await using var db = CreateContext();
        db.Favorites.Add(favorite);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BrowserFavoriteSummary(favorite.Id, session.Id, session.Name, favorite.Name, favorite.Url, favorite.CreatedUtc);
    }

    public async Task UpdateFavoriteAsync(long id, string name, string url, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        var favorite = await db.Favorites.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("The favorite no longer exists.");
        favorite.Name = ValidateName(name, "Favorite name", 256);
        favorite.Url = NormalizeWebUrl(url);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteFavoriteAsync(long id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        var favorite = await db.Favorites.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);
        if (favorite is not null)
        {
            db.Favorites.Remove(favorite);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<BrowserFolderFavoritePageSummary>> GetFolderFavoritePagesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.FolderFavoritePages.AsNoTracking().Where(item => item.Id != UnassignedFolderFavoritePageId).OrderBy(item => item.Name)
            .Select(item => new BrowserFolderFavoritePageSummary(item.Id, item.Name, item.CreatedUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BrowserFolderFavoriteSummary>> GetFolderFavoritesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.FolderFavorites.AsNoTracking().OrderBy(item => item.Page!.Name).ThenBy(item => item.Name)
            .Select(item => new BrowserFolderFavoriteSummary(item.Id,
                item.PageId == UnassignedFolderFavoritePageId ? null : item.PageId,
                item.PageId == UnassignedFolderFavoritePageId ? "Unassigned (no page)" : item.Page!.Name, item.Name, item.Path, item.CreatedUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<BrowserFolderFavoritePageSummary> CreateFolderFavoritePageAsync(string name, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        string safeName = ValidateFolderFavoritePageName(name);
        await using var db = CreateContext();
        if (await db.FolderFavoritePages.AnyAsync(item => item.Name.ToLower() == safeName.ToLower(), cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException($"A favorites page named '{safeName}' already exists.");
        var page = new BrowserFolderFavoritePage { Name = safeName, CreatedUtc = DateTime.UtcNow };
        db.FolderFavoritePages.Add(page);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new BrowserFolderFavoritePageSummary(page.Id, page.Name, page.CreatedUtc);
    }

    public async Task RenameFolderFavoritePageAsync(long id, string name, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        string safeName = ValidateFolderFavoritePageName(name);
        await using var db = CreateContext();
        if (id == UnassignedFolderFavoritePageId) throw new InvalidOperationException("The unassigned favorites group cannot be renamed.");
        var page = await db.FolderFavoritePages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("The favorites page no longer exists.");
        if (await db.FolderFavoritePages.AnyAsync(item => item.Id != id && item.Name.ToLower() == safeName.ToLower(), cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException($"A favorites page named '{safeName}' already exists.");
        page.Name = safeName;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteFolderFavoritePageAsync(long id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        if (id == UnassignedFolderFavoritePageId) throw new InvalidOperationException("The unassigned favorites group cannot be deleted.");
        await using var db = CreateContext();
        var page = await db.FolderFavoritePages.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);
        if (page is null) return;
        db.FolderFavoritePages.Remove(page);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<BrowserFolderFavoriteSummary> AddFolderFavoriteAsync(long? pageId, string name, string path, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await _folderFavoritePathLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string safeName = ValidateName(name, "Favorite name", 256);
            string safePath = ValidateFolderFavoritePath(path);
            await using var db = CreateContext();
            long targetPageId = pageId ?? UnassignedFolderFavoritePageId;
            BrowserFolderFavoritePage page = await db.FolderFavoritePages.SingleOrDefaultAsync(item => item.Id == targetPageId, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException("The selected favorites page no longer exists.");
            await EnsureUniqueFavoritePathAsync(db, safePath, null, cancellationToken).ConfigureAwait(false);
            var favorite = new BrowserFolderFavorite { PageId = page.Id, Page = page, Name = safeName, Path = safePath, CreatedUtc = DateTime.UtcNow };
            db.FolderFavorites.Add(favorite);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new BrowserFolderFavoriteSummary(favorite.Id, page.Id == UnassignedFolderFavoritePageId ? null : page.Id,
                page.Id == UnassignedFolderFavoritePageId ? "Unassigned (no page)" : page.Name, favorite.Name, favorite.Path, favorite.CreatedUtc);
        }
        finally
        {
            _folderFavoritePathLock.Release();
        }
    }

    public async Task UpdateFolderFavoriteAsync(long id, long? pageId, string name, string path, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await _folderFavoritePathLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string safeName = ValidateName(name, "Favorite name", 256);
            string safePath = ValidateFolderFavoritePath(path);
            await using var db = CreateContext();
            var favorite = await db.FolderFavorites.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new KeyNotFoundException("The folder favorite no longer exists.");
            long targetPageId = pageId ?? UnassignedFolderFavoritePageId;
            if (!await db.FolderFavoritePages.AnyAsync(item => item.Id == targetPageId, cancellationToken).ConfigureAwait(false))
                throw new KeyNotFoundException("The selected favorites page no longer exists.");
            await EnsureUniqueFavoritePathAsync(db, safePath, id, cancellationToken).ConfigureAwait(false);
            favorite.PageId = targetPageId;
            favorite.Name = safeName;
            favorite.Path = safePath;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _folderFavoritePathLock.Release();
        }
    }

    public async Task ApplyFolderFavoriteOrganizationAsync(IReadOnlyList<BrowserFolderFavoritePagePlan> plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        List<BrowserFolderFavorite> unassigned = await db.FolderFavorites.Where(item => item.PageId == UnassignedFolderFavoritePageId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        HashSet<long> expectedIds = unassigned.Select(item => item.Id).ToHashSet();
        HashSet<long> assignedIds = [];
        HashSet<string> pageNames = new(StringComparer.OrdinalIgnoreCase);
        List<(BrowserFolderFavoritePagePlan Plan, string Name)> validatedPlan = [];
        foreach (BrowserFolderFavoritePagePlan group in plan)
        {
            if (group is null || group.FavoriteIds is null)
                throw new ArgumentException("The organization plan contains an invalid page.", nameof(plan));
            string name = ValidateFolderFavoritePageName(group.Name);
            if (!pageNames.Add(name)) throw new ArgumentException($"The organization plan contains duplicate page name '{name}'.", nameof(plan));
            if (group.FavoriteIds.Count == 0) throw new ArgumentException("The organization plan contains an empty page.", nameof(plan));
            foreach (long favoriteId in group.FavoriteIds)
                if (!expectedIds.Contains(favoriteId) || !assignedIds.Add(favoriteId))
                    throw new ArgumentException("The organization plan contains an unknown or duplicate favorite.", nameof(plan));
            validatedPlan.Add((group, name));
        }
        if (!expectedIds.SetEquals(assignedIds))
            throw new ArgumentException("The organization plan must assign every unpaged favorite exactly once.", nameof(plan));

        List<BrowserFolderFavoritePage> pages = await db.FolderFavoritePages.ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach ((BrowserFolderFavoritePagePlan group, string name) in validatedPlan)
        {
            BrowserFolderFavoritePage page = pages.FirstOrDefault(item => item.Id != UnassignedFolderFavoritePageId && item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? new BrowserFolderFavoritePage { Name = name, CreatedUtc = DateTime.UtcNow };
            if (page.Id == 0)
            {
                db.FolderFavoritePages.Add(page);
                pages.Add(page);
            }
            foreach (long favoriteId in group.FavoriteIds)
                unassigned.Single(item => item.Id == favoriteId).Page = page;
        }
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteFolderFavoriteAsync(long id, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        var favorite = await db.FolderFavorites.SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);
        if (favorite is null) return;
        db.FolderFavorites.Remove(favorite);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordHistoryAsync(string sessionId, string url, string title, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var session = await FindSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var normalized = NormalizeWebUrl(url);
        var builder = new UriBuilder(normalized) { Query = string.Empty, Fragment = string.Empty };
        await using var db = CreateContext();
        db.History.Add(new BrowserHistoryEntry
        {
            SessionId = session.Id,
            Url = builder.Uri.AbsoluteUri,
            Title = title.Length <= 1024 ? title : title[..1024],
            VisitedUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BrowserHistorySummary>> GetHistoryAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.History.AsNoTracking().Where(item => item.SessionId == sessionId).OrderByDescending(item => item.VisitedUtc)
            .Select(item => new BrowserHistorySummary(item.Url, item.Title, item.VisitedUtc)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearHistoryAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        await db.History.Where(item => item.SessionId == sessionId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordCookiesAsync(string sessionId, IReadOnlyCollection<BrowserCookieMetadataInput> cookies, CancellationToken cancellationToken = default)
    {
        if (cookies.Count == 0)
            return;
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        foreach (var item in cookies)
        {
            var domain = NormalizeHost(item.Domain);
            var cookie = await db.Cookies.SingleOrDefaultAsync(row => row.SessionId == sessionId && row.Domain == domain && row.Name == item.Name && row.Path == item.Path, cancellationToken).ConfigureAwait(false);
            if (cookie is null)
            {
                db.Cookies.Add(new BrowserCookieMetadata { SessionId = sessionId, Domain = domain, Name = item.Name, Path = item.Path, ExpiresUtc = item.ExpiresUtc, IsSecure = item.IsSecure, IsHttpOnly = item.IsHttpOnly, SameSite = item.SameSite, ObservedUtc = DateTime.UtcNow });
            }
            else
            {
                cookie.ExpiresUtc = item.ExpiresUtc;
                cookie.IsSecure = item.IsSecure;
                cookie.IsHttpOnly = item.IsHttpOnly;
                cookie.SameSite = item.SameSite;
                cookie.ObservedUtc = DateTime.UtcNow;
            }
        }
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BrowserCookieSummary>> GetCookiesAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.Cookies.AsNoTracking().Where(item => item.SessionId == sessionId).OrderBy(item => item.Domain).ThenBy(item => item.Name)
            .Select(item => new BrowserCookieSummary(item.Domain, item.Name, item.Path, item.ExpiresUtc, item.IsSecure, item.IsHttpOnly, item.SameSite, item.ObservedUtc))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordTokenPresenceAsync(string sessionId, string domain, string headerName, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var safeDomain = NormalizeHost(domain);
        var safeName = ValidateName(headerName, "Header name", 128);
        await using var db = CreateContext();
        var existing = await db.TokenPresence.SingleOrDefaultAsync(item => item.SessionId == sessionId && item.Domain == safeDomain && item.HeaderName == safeName, cancellationToken).ConfigureAwait(false);
        if (existing is null)
            db.TokenPresence.Add(new BrowserTokenPresence { SessionId = sessionId, Domain = safeDomain, HeaderName = safeName, ObservedUtc = DateTime.UtcNow });
        else
            existing.ObservedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BrowserTokenSummary>> GetTokenPresenceAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.TokenPresence.AsNoTracking().Where(item => item.SessionId == sessionId).OrderBy(item => item.Domain).ThenBy(item => item.HeaderName)
            .Select(item => new BrowserTokenSummary(item.Domain, item.HeaderName, item.ObservedUtc)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RecordDomainRequestAsync(string sessionId, string requestUri, string? topLevelUri, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(requestUri, UriKind.Absolute, out var request) || request.Scheme is not ("http" or "https"))
            return;
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var host = NormalizeHost(request.IdnHost);
        var topHost = Uri.TryCreate(topLevelUri, UriKind.Absolute, out var top) ? NormalizeHost(top.IdnHost) : string.Empty;
        var isNamedTracker = TrackerMarkers.Any(marker => host.Contains(marker, StringComparison.OrdinalIgnoreCase));
        var isThirdParty = topHost.Length > 0 && !IsSameSite(host, topHost);
        var reason = isNamedTracker ? "Known analytics or advertising hostname pattern." : isThirdParty ? "Third-party host relative to the top-level site; heuristic only." : string.Empty;
        await using var db = CreateContext();
        var domain = await db.Domains.SingleOrDefaultAsync(item => item.SessionId == sessionId && item.Host == host, cancellationToken).ConfigureAwait(false);
        if (domain is null)
            db.Domains.Add(new BrowserDomain { SessionId = sessionId, Host = host, FirstSeenUtc = DateTime.UtcNow, LastSeenUtc = DateTime.UtcNow, RequestCount = 1, IsHeuristicTracker = isNamedTracker || isThirdParty, TrackerReason = reason });
        else
        {
            domain.LastSeenUtc = DateTime.UtcNow;
            domain.RequestCount = checked(domain.RequestCount + 1);
            domain.IsHeuristicTracker |= isNamedTracker || isThirdParty;
            if (domain.TrackerReason.Length == 0)
                domain.TrackerReason = reason;
        }
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BrowserDomainSummary>> GetDomainsAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        var domains = await db.Domains.AsNoTracking().Where(item => item.SessionId == sessionId).OrderBy(item => item.Host).ToListAsync(cancellationToken).ConfigureAwait(false);
        var blocks = await db.DomainBlocks.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return domains.Select(item =>
        {
            var matched = blocks.Where(block => (block.IsGlobal || block.SessionId == sessionId) && IsHostOrSubdomain(item.Host, block.Domain)).ToArray();
            return new BrowserDomainSummary(item.Host, item.FirstSeenUtc, item.LastSeenUtc, item.RequestCount, item.IsHeuristicTracker, item.TrackerReason, matched.Length > 0, matched.Any(block => block.IsGlobal));
        }).ToArray();
    }

    public async Task<bool> IsDomainBlockedAsync(string sessionId, string domain, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var host = NormalizeHost(domain);
        await using var db = CreateContext();
        var blocks = await db.DomainBlocks.AsNoTracking().Where(item => item.IsGlobal || item.SessionId == sessionId).Select(item => item.Domain).ToListAsync(cancellationToken).ConfigureAwait(false);
        return blocks.Any(block => IsHostOrSubdomain(host, block));
    }

    public async Task BlockDomainAsync(string domain, bool global, string? sessionId = null, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var host = NormalizeHost(domain);
        var scopeSessionId = global ? null : sessionId ?? throw new ArgumentException("A session ID is required for a session-specific block.", nameof(sessionId));
        await using var db = CreateContext();
        var exists = await db.DomainBlocks.AnyAsync(item => item.Domain == host && item.IsGlobal == global && item.SessionId == scopeSessionId, cancellationToken).ConfigureAwait(false);
        if (!exists)
        {
            db.DomainBlocks.Add(new BrowserDomainBlock { Domain = host, IsGlobal = global, SessionId = scopeSessionId, CreatedUtc = DateTime.UtcNow });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task RemoveDomainBlockAsync(string domain, bool global, string? sessionId = null, CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        var host = NormalizeHost(domain);
        await using var db = CreateContext();
        var blocks = db.DomainBlocks.Where(item => item.Domain == host && item.IsGlobal == global && item.SessionId == (global ? null : sessionId));
        await blocks.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<BrowserPrivacyReportInput> GetPrivacyReportInputAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var session = await FindSessionAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var history = await GetHistoryAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var cookies = await GetCookiesAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var tokens = await GetTokenPresenceAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var domains = await GetDomainsAsync(sessionId, cancellationToken).ConfigureAwait(false);
        return new BrowserPrivacyReportInput(session.Name, history.Count, history.Take(200).ToArray(), cookies, tokens, domains);
    }

    public async Task<BrowserPrivacySnapshot> GetPrivacySnapshotAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var input = await GetPrivacyReportInputAsync(sessionId, cancellationToken).ConfigureAwait(false);
        return new BrowserPrivacySnapshot(input.HistoryCount, input.Cookies.Count, input.TokenPresence.Count, input.Domains.Count, input.Domains.Count(item => item.IsHeuristicTracker), input.Domains.Count(item => item.IsBlocked));
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        await _initializationLock.WaitAsync().ConfigureAwait(false);
        _initializationLock.Release();
        _initializationLock.Dispose();
        await _folderFavoritePathLock.WaitAsync().ConfigureAwait(false);
        _folderFavoritePathLock.Release();
        _folderFavoritePathLock.Dispose();
    }

    public static string NormalizeWebUrl(string value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("Enter a valid HTTP or HTTPS address without embedded credentials.", nameof(value));
        return uri.AbsoluteUri;
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await InitializeAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<BrowserSession> FindSessionAsync(string id, CancellationToken cancellationToken)
    {
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        await using var db = CreateContext();
        return await db.Sessions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("The browser session could not be found.");
    }

    private BrowserDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<BrowserDbContext>().UseSqlite($"Data Source={_databasePath};Pooling=True;Foreign Keys=True").Options;
        return new BrowserDbContext(options);
    }

    private string GetProfileDirectory(BrowserSession session)
    {
        if (!Guid.TryParseExact(session.Id, "N", out _) || session.ProfileFolderName != session.Id)
            throw new InvalidDataException("The browser session profile identifier is invalid.");
        var profiles = Path.Combine(_rootDirectory, "Profiles");
        return Path.Combine(profiles, session.ProfileFolderName);
    }

    private static string ValidateName(string value, string label, int maxLength)
    {
        var safe = value?.Trim() ?? string.Empty;
        if (safe.Length is 0 || safe.Length > maxLength || safe.Any(char.IsControl))
            throw new ArgumentException($"{label} must contain 1 to {maxLength} printable characters.", nameof(value));
        return safe;
    }

    private static string ValidateFolderFavoritePageName(string name)
    {
        string safeName = ValidateName(name, "Favorite page name", 128);
        if (safeName.Equals(UnassignedFolderFavoritePageName, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("This page name is reserved for unassigned favorites.", nameof(name));
        return safeName;
    }

    private static string ValidateFolderFavoritePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        if (fullPath.Length > 2048) throw new ArgumentException("Folder path cannot exceed 2048 characters.", nameof(path));
        if (!Directory.Exists(fullPath)) throw new DirectoryNotFoundException($"The favorite folder does not exist or is unavailable: {fullPath}");
        return fullPath;
    }

    private static async Task EnsureUniqueFavoritePathAsync(BrowserDbContext db, string path, long? excludedFavoriteId, CancellationToken cancellationToken)
    {
        IQueryable<BrowserFolderFavorite> favorites = db.FolderFavorites.AsNoTracking();
        if (excludedFavoriteId is long id) favorites = favorites.Where(item => item.Id != id);
        List<string> existingPaths = await favorites.Select(item => item.Path).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (existingPaths.Any(existingPath => string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(existingPath)), path, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A folder favorite already uses this path.");
    }

    private static string NormalizeHost(string domain)
    {
        var value = domain.Trim().TrimStart('.').TrimEnd('.').ToLowerInvariant();
        if (value.Length == 0 || value.Length > 253 || value.Contains('/') || value.Contains('\\') || value.Any(char.IsWhiteSpace))
            throw new ArgumentException("A valid domain name is required.", nameof(domain));
        return new IdnMapping().GetAscii(value);
    }

    private static bool IsHostOrSubdomain(string host, string blockedDomain) =>
        host.Equals(blockedDomain, StringComparison.OrdinalIgnoreCase) || host.EndsWith('.' + blockedDomain, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameSite(string left, string right)
    {
        static string Site(string host)
        {
            var parts = host.Split('.');
            return parts.Length <= 2 ? host : string.Join('.', parts[^2..]);
        }
        return string.Equals(Site(left), Site(right), StringComparison.OrdinalIgnoreCase);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
