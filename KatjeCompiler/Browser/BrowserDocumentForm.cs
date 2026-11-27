// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public sealed class BrowserDocumentForm : Form
{
    private static readonly string[] TokenHeaderNames = ["Authorization", "Proxy-Authorization", "X-Api-Key", "X-Auth-Token", "X-Access-Token"];
    private readonly BrowserSessionService _service;
    private readonly string _sessionId;
    private readonly Action<Exception, string>? _exceptionReporter;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _cancellationToken;
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill };
    private readonly ToolStripTextBox _address = new() { AutoSize = false, Width = 480 };
    private readonly ToolStrip _toolbar = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
    private readonly FlowLayoutPanel _favorites = new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, AutoScroll = true, Height = 32 };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, AutoSize = true, Text = "Initializing browser…" };
    private string? _topLevelUri;
    private string? _httpsAttemptUrl;
    private string? _httpFallbackUrl;
    private ulong? _fallbackNavigationId;
    private bool _initialized;
    private readonly Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? _analysisCallback;

    public BrowserDocumentForm(BrowserSessionService service, string sessionId, string? initialUrl = null,
        Action<Exception, string>? exceptionReporter = null,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null,
        Action<ToolStrip, BrowserDocumentForm>? toolbarCustomizer = null)
    {
        _service = service;
        _sessionId = sessionId;
        _exceptionReporter = exceptionReporter;
        _analysisCallback = analysisCallback;
        SessionId = sessionId;
        _cancellationToken = _lifetime.Token;
        Text = "Browser";
        Width = 1200;
        Height = 800;
        MinimizeBox = true;
        BuildToolbar();
        toolbarCustomizer?.Invoke(_toolbar, this);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(_toolbar, 0, 0);
        layout.Controls.Add(_favorites, 0, 1);
        layout.Controls.Add(_webView, 0, 2);
        layout.Controls.Add(_status, 0, 3);
        var browsePage = new TabPage("Browse");
        browsePage.Controls.Add(layout);
        var sessionPage = new TabPage("Session");
        var sessionLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(16) };
        sessionLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sessionLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sessionLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sessionLayout.Controls.Add(new Label { AutoSize = true, Text = "This browser document uses the selected session's isolated WebView2 profile, home page, favorites, history, and request policy." }, 0, 0);
        var sessionActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        sessionActions.Controls.Add(BrowserFormHelpers.CreateButton("Session privacy details", (_, _) => BrowserFormHelpers.ShowChild(this, new BrowserSessionDocumentForm(_service, _sessionId, _analysisCallback, _exceptionReporter))));
        sessionActions.Controls.Add(BrowserFormHelpers.CreateButton("Manage favorites", (_, _) => BrowserFormHelpers.ShowChild(this, new BrowserFavoritesDocumentForm(_service, _exceptionReporter, _analysisCallback))));
        sessionLayout.Controls.Add(sessionActions, 0, 1);
        sessionLayout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "Review sortable domain and tracker inventories, toggle blocks in place, and generate an AI privacy report from session details. Domain blocking is performed by WebView2 request interception for this embedded browser only, not by a network proxy." }, 0, 2);
        sessionPage.Controls.Add(sessionLayout);
        var aboutPage = new TabPage("About");
        aboutPage.Controls.Add(new Label { Dock = DockStyle.Fill, Padding = new Padding(16), Text = "Use the address field and navigation controls to browse HTTP/HTTPS sites. Set home updates this session's saved start page. Add favorite stores the current page in its originating session. Browser history omits query strings and fragments; cookies and authentication headers are recorded as metadata only. Request interception applies to top-level and resource requests made by this WebView2 instance." });
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([browsePage, sessionPage, aboutPage]);
        Controls.Add(tabs);
        Shown += async (_, _) => await InitializeBrowserAsync(initialUrl);
        FormClosing += (_, _) => _lifetime.Cancel();
        FormClosed += (_, _) =>
        {
            if (_webView.CoreWebView2 is { } core)
            {
                core.WebResourceRequested -= OnWebResourceRequested;
                core.NavigationCompleted -= OnNavigationCompleted;
                core.NavigationStarting -= OnNavigationStarting;
            }
            _webView.Dispose();
            _lifetime.Dispose();
        };
    }

    private void BuildToolbar()
    {
        _toolbar.Items.Add(new ToolStripButton("Back", null, (_, _) => { if (_webView.CoreWebView2?.CanGoBack == true) _webView.CoreWebView2.GoBack(); }));
        _toolbar.Items.Add(new ToolStripButton("Forward", null, (_, _) => { if (_webView.CoreWebView2?.CanGoForward == true) _webView.CoreWebView2.GoForward(); }));
        _toolbar.Items.Add(new ToolStripButton("Reload", null, (_, _) => _webView.CoreWebView2?.Reload()));
        _toolbar.Items.Add(new ToolStripButton("Home", null, (_, _) => NavigateHome()));
        _toolbar.Items.Add(_address);
        _toolbar.Items.Add(new ToolStripButton("Go", null, (_, _) => NavigateAddress()));
        _toolbar.Items.Add(new ToolStripButton("Set home", null, async (_, _) => await SetHomeAsync()));
        _toolbar.Items.Add(new ToolStripButton("Add favorite", null, async (_, _) => await AddFavoriteAsync()));
        _toolbar.Items.Add(new ToolStripButton("Session details", null, (_, _) => BrowserFormHelpers.ShowChild(this, new BrowserSessionDocumentForm(_service, _sessionId, _analysisCallback, _exceptionReporter))));
        _address.KeyDown += (_, args) =>
        {
            if (args.KeyCode != Keys.Enter)
                return;
            NavigateAddress();
            args.Handled = true;
            args.SuppressKeyPress = true;
        };
    }

    private async Task InitializeBrowserAsync(string? initialUrl)
    {
        try
        {
            var sessions = await _service.GetSessionsAsync(_cancellationToken);
            var session = sessions.SingleOrDefault(item => item.Id == _sessionId) ?? throw new KeyNotFoundException("The selected browser session does not exist.");
            var profileDirectory = await _service.GetProfileDirectoryAsync(_sessionId, _cancellationToken);
            _cancellationToken.ThrowIfCancellationRequested();
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profileDirectory);
            _cancellationToken.ThrowIfCancellationRequested();
            await _webView.EnsureCoreWebView2Async(environment);
            if (_webView.CoreWebView2 is not { } core)
                throw new InvalidOperationException("WebView2 could not be initialized.");
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnWebResourceRequested;
            core.NavigationCompleted += OnNavigationCompleted;
            core.NavigationStarting += OnNavigationStarting;
            _initialized = true;
            _status.Text = "WebView2 request interception is active. Blocking is limited to this embedded browser; it is not a network proxy.";
            _address.Text = initialUrl is null ? session.HomeUrl : BrowserSessionService.NormalizeWebUrl(initialUrl);
            await RefreshFavoritesAsync();
            core.Navigate(_address.Text);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (COMException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Initializing browser session");
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
    {
        _topLevelUri = args.Uri;
        _address.Text = args.Uri;
        Text = $"Browser — {args.Uri}";
        _fallbackNavigationId = _httpFallbackUrl is not null &&
            string.Equals(args.Uri, _httpsAttemptUrl, StringComparison.OrdinalIgnoreCase)
                ? args.NavigationId
                : null;
        if (_fallbackNavigationId is null)
        {
            _httpsAttemptUrl = null;
            _httpFallbackUrl = null;
        }
    }

    private async void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        var deferral = args.GetDeferral();
        try
        {
            if (!Uri.TryCreate(args.Request.Uri, UriKind.Absolute, out var requestUri) || requestUri.Scheme is not ("http" or "https"))
                return;
            var domain = requestUri.IdnHost;
            var blocked = await _service.IsDomainBlockedAsync(_sessionId, domain, _cancellationToken);
            var presentTokenHeaders = TokenHeaderNames.Where(args.Request.Headers.Contains).ToArray();
            _ = ObserveRequestAsync(requestUri, _topLevelUri, presentTokenHeaders, _cancellationToken);
            if (blocked)
            {
                args.Response = _webView.CoreWebView2.Environment.CreateWebResourceResponse(Stream.Null, 403, "Blocked by browser domain policy", "Content-Type: text/plain; charset=utf-8\r\n");
                _status.Text = $"Blocked request to {domain} (WebView2-only interception).";
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Applying browser request policy");
        }
        finally
        {
            if (!_lifetime.IsCancellationRequested)
                deferral.Complete();
        }
    }

    private async Task ObserveRequestAsync(Uri requestUri, string? topLevelUri, IReadOnlyList<string> presentTokenHeaders, CancellationToken cancellationToken)
    {
        try
        {
            await _service.RecordDomainRequestAsync(_sessionId, requestUri.AbsoluteUri, topLevelUri, cancellationToken).ConfigureAwait(false);
            foreach (var header in presentTokenHeaders)
                await _service.RecordTokenPresenceAsync(_sessionId, requestUri.IdnHost, header, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Recording browser request metadata");
        }
    }

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (!args.IsSuccess || _webView.CoreWebView2 is not { } core)
        {
            if (_fallbackNavigationId == args.NavigationId && _httpFallbackUrl is { } fallbackUrl)
            {
                _fallbackNavigationId = null;
                _httpsAttemptUrl = null;
                _httpFallbackUrl = null;
                _status.Text = "HTTPS could not be reached; trying HTTP…";
                Navigate(fallbackUrl);
            }
            else if (!args.IsSuccess)
            {
                _status.Text = $"Navigation did not complete: {args.WebErrorStatus}.";
            }
            return;
        }
        if (_fallbackNavigationId == args.NavigationId)
        {
            _fallbackNavigationId = null;
            _httpsAttemptUrl = null;
            _httpFallbackUrl = null;
        }
        _status.Text = "Page loaded. Request filtering covers this WebView2 instance only; it is not a network proxy.";
        try
        {
            await _service.RecordHistoryAsync(_sessionId, core.Source, core.DocumentTitle ?? string.Empty, _cancellationToken);
            var cookies = await core.CookieManager.GetCookiesAsync(core.Source);
            var metadata = cookies.Select(cookie => new BrowserCookieMetadataInput(cookie.Domain, cookie.Name, cookie.Path,
                cookie.IsSession ? null : cookie.Expires.ToUniversalTime(), cookie.IsSecure, cookie.IsHttpOnly, cookie.SameSite.ToString())).ToArray();
            await _service.RecordCookiesAsync(_sessionId, metadata, _cancellationToken);
            await RefreshFavoritesAsync();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Recording browser session metadata");
        }
    }

    private async Task RefreshFavoritesAsync()
    {
        try
        {
            var favorites = await _service.GetFavoritesAsync(_sessionId, _cancellationToken);
            _favorites.Controls.Clear();
            foreach (var favorite in favorites)
            {
                var button = new LinkLabel { Text = favorite.Name, AutoSize = true, Margin = new Padding(6, 8, 6, 4), LinkBehavior = LinkBehavior.HoverUnderline };
                button.Click += (_, _) => Navigate(favorite.Url);
                _favorites.Controls.Add(button);
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Loading browser favorites");
        }
    }

    private void NavigateAddress()
    {
        try
        {
            string input = _address.Text.Trim();
            bool hasHttpScheme = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                input.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (!hasHttpScheme && input.Contains("://", StringComparison.Ordinal))
                throw new ArgumentException("Enter a valid HTTP or HTTPS address.", nameof(input));

            string secureUrl = BrowserSessionService.NormalizeWebUrl(hasHttpScheme ? input : $"https://{input}");
            _httpsAttemptUrl = hasHttpScheme ? null : secureUrl;
            _httpFallbackUrl = hasHttpScheme ? null : BrowserSessionService.NormalizeWebUrl($"http://{input}");
            _fallbackNavigationId = null;
            Navigate(secureUrl);
        }
        catch (Exception ex)
        {
            _httpsAttemptUrl = null;
            _httpFallbackUrl = null;
            _fallbackNavigationId = null;
            Report(ex, "Opening browser address");
        }
    }

    public string SessionId { get; }

    public async Task<bool> InsertTextIntoFocusedFieldAsync(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_webView.CoreWebView2 is not { } core)
        {
            _status.Text = "The browser page is not ready for text insertion.";
            return false;
        }

        string script = $$"""(() => { const element = document.activeElement; if (!element) return false; const value = {{JsonSerializer.Serialize(value)}}; if (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement) { if (element.disabled || element.readOnly) return false; const start = element.selectionStart ?? element.value.length; const end = element.selectionEnd ?? start; element.setRangeText(value, start, end, "end"); } else if (element.isContentEditable) { if (!document.execCommand("insertText", false, value)) return false; } else return false; element.dispatchEvent(new Event("input", { bubbles: true })); element.dispatchEvent(new Event("change", { bubbles: true })); return true; })()""";
        string result = await core.ExecuteScriptAsync(script);
        bool inserted = string.Equals(result, "true", StringComparison.Ordinal);
        _status.Text = inserted ? "Text inserted in the focused browser field." : "Select an editable text field in the page before inserting.";
        return inserted;
    }

    public void NavigateTo(string url) => Navigate(BrowserSessionService.NormalizeWebUrl(url));

    private void Navigate(string url)
    {
        if (!_initialized || _webView.CoreWebView2 is null)
            return;
        try
        {
            _webView.CoreWebView2.Navigate(BrowserSessionService.NormalizeWebUrl(url));
        }
        catch (Exception ex)
        {
            Report(ex, "Opening browser address");
        }
    }

    private async void NavigateHome()
    {
        try
        {
            var session = (await _service.GetSessionsAsync(_cancellationToken)).Single(item => item.Id == _sessionId);
            Navigate(session.HomeUrl);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Opening browser home page");
        }
    }

    private async Task SetHomeAsync()
    {
        try
        {
            var url = BrowserSessionService.NormalizeWebUrl(_address.Text);
            var session = (await _service.GetSessionsAsync(_cancellationToken)).Single(item => item.Id == _sessionId);
            await _service.UpdateSessionAsync(_sessionId, session.Name, url, _cancellationToken);
            _status.Text = "Home page saved for this session.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Saving browser home page");
        }
    }

    private async Task AddFavoriteAsync()
    {
        try
        {
            var url = BrowserSessionService.NormalizeWebUrl(_address.Text);
            var title = _webView.CoreWebView2?.DocumentTitle;
            if (string.IsNullOrWhiteSpace(title))
                title = new Uri(url).Host;
            await _service.AddFavoriteAsync(_sessionId, title, url, _cancellationToken);
            await RefreshFavoritesAsync();
            _status.Text = "Favorite added to this session.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Report(ex, "Adding browser favorite");
        }
    }

    private void Report(Exception exception, string action)
    {
        Log.Error(exception, "{Action} failed", action);
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => Report(exception, action));
            return;
        }
        _status.Text = $"{action} failed: {exception.Message}";
        _exceptionReporter?.Invoke(exception, action);
    }
}
