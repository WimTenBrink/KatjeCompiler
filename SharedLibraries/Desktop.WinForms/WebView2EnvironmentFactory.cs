namespace Desktop.WinForms;

public static class WebView2EnvironmentFactory
{
    public static async Task<CoreWebView2Environment> CreateForCurrentApplicationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string applicationName = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name
            ?? throw new InvalidOperationException("The current application name could not be determined for WebView2 storage.");
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
            throw new InvalidOperationException("The local application-data folder could not be resolved for WebView2 storage.");
        string userDataDirectory = Path.Combine(localAppData, "Katje", applicationName, "WebView2");
        Directory.CreateDirectory(userDataDirectory);
        CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataDirectory)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return environment;
    }
}
