// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public sealed class BrowserSession
{
    public const string DefaultHomeUrl = "https://info.katje.biz/";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New session";
    public string HomeUrl { get; set; } = DefaultHomeUrl;
    public string ProfileFolderName { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public ICollection<BrowserFavorite> Favorites { get; set; } = [];
}

public sealed class BrowserFavorite
{
    public long Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public BrowserSession? Session { get; set; }
}

public sealed class BrowserFolderFavoritePage
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public ICollection<BrowserFolderFavorite> Favorites { get; set; } = [];
}

public sealed class BrowserFolderFavorite
{
    public long Id { get; set; }
    public long PageId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public BrowserFolderFavoritePage? Page { get; set; }
}

public sealed class BrowserHistoryEntry
{
    public long Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime VisitedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class BrowserCookieMetadata
{
    public long Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = "/";
    public DateTime? ExpiresUtc { get; set; }
    public bool IsSecure { get; set; }
    public bool IsHttpOnly { get; set; }
    public string SameSite { get; set; } = "Unspecified";
    public DateTime ObservedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class BrowserTokenPresence
{
    public long Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string HeaderName { get; set; } = string.Empty;
    public DateTime ObservedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class BrowserDomain
{
    public long Id { get; set; }
    public string SessionId { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public DateTime FirstSeenUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
    public int RequestCount { get; set; }
    public bool IsHeuristicTracker { get; set; }
    public string TrackerReason { get; set; } = string.Empty;
}

public sealed class BrowserDomainBlock
{
    public long Id { get; set; }
    public string Domain { get; set; } = string.Empty;
    public string? SessionId { get; set; }
    public bool IsGlobal { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed record BrowserSessionSummary(string Id, string Name, string HomeUrl, DateTime CreatedUtc);
public sealed record BrowserFavoriteSummary(long Id, string SessionId, string SessionName, string Name, string Url, DateTime CreatedUtc);
public sealed record BrowserFolderFavoritePageSummary(long Id, string Name, DateTime CreatedUtc);
public sealed record BrowserFolderFavoriteSummary(long Id, long? PageId, string PageName, string Name, string Path, DateTime CreatedUtc);
public sealed record BrowserFolderFavoritePagePlan(string Name, IReadOnlyList<long> FavoriteIds);
public sealed record BrowserCookieSummary(string Domain, string Name, string Path, DateTime? ExpiresUtc, bool IsSecure, bool IsHttpOnly, string SameSite, DateTime ObservedUtc);
public sealed record BrowserTokenSummary(string Domain, string HeaderName, DateTime ObservedUtc);
public sealed record BrowserHistorySummary(string Url, string Title, DateTime VisitedUtc);
public sealed record BrowserDomainSummary(string Host, DateTime FirstSeenUtc, DateTime LastSeenUtc, int RequestCount, bool IsHeuristicTracker, string TrackerReason, bool IsBlocked, bool IsGlobalBlock);
public sealed record BrowserPrivacyReportInput(string SessionName, int HistoryCount, IReadOnlyList<BrowserHistorySummary> RecentHistory,
    IReadOnlyList<BrowserCookieSummary> Cookies, IReadOnlyList<BrowserTokenSummary> TokenPresence, IReadOnlyList<BrowserDomainSummary> Domains);
public sealed record BrowserPrivacySnapshot(int HistoryCount, int CookieCount, int TokenPresenceCount, int DomainCount, int HeuristicTrackerCount, int BlockedDomainCount);
