// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public static class BrowserWorkspaceNavigation
{
    public static ToolStripMenuItem CreateMenuItem(Form owner, BrowserSessionService service,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null)
    {
        var browser = new ToolStripMenuItem("Browser");
        browser.DropDownItems.Add("Open default browser", null, async (_, _) =>
            await BrowserWorkspace.RunAsync(owner, "Open default browser", () =>
                BrowserWorkspace.OpenDefaultBrowserAsync(owner, service, analysisCallback: analysisCallback)));
        browser.DropDownItems.Add("Manage sessions...", null, (_, _) => BrowserWorkspace.OpenSessions(owner, service,
            analysisCallback: analysisCallback));
        browser.DropDownItems.Add("Manage favorites...", null, (_, _) => BrowserWorkspace.OpenFavorites(owner, service,
            analysisCallback: analysisCallback));
        return browser;
    }

    public static ToolStripDropDownButton CreateToolbarButton(Form owner, BrowserSessionService service,
        Func<BrowserPrivacyReportInput, CancellationToken, Task<string>>? analysisCallback = null)
    {
        var browser = new ToolStripDropDownButton("Browser");
        browser.Click += async (_, _) =>
            await BrowserWorkspace.RunAsync(owner, "Open default browser", () =>
                BrowserWorkspace.OpenDefaultBrowserAsync(owner, service, analysisCallback: analysisCallback));
        browser.DropDownItems.Add("Open default browser", null, async (_, _) =>
            await BrowserWorkspace.RunAsync(owner, "Open default browser", () =>
                BrowserWorkspace.OpenDefaultBrowserAsync(owner, service, analysisCallback: analysisCallback)));
        browser.DropDownItems.Add("Manage sessions...", null, (_, _) => BrowserWorkspace.OpenSessions(owner, service,
            analysisCallback: analysisCallback));
        browser.DropDownItems.Add("Manage favorites...", null, (_, _) => BrowserWorkspace.OpenFavorites(owner, service,
            analysisCallback: analysisCallback));
        return browser;
    }
}
