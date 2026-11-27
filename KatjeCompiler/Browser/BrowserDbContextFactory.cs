// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public sealed class BrowserDbContextFactory : IDesignTimeDbContextFactory<BrowserDbContext>
{
    public BrowserDbContext CreateDbContext(string[] args)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Katje", "Browser");
        Directory.CreateDirectory(root);
        var databasePath = Path.Combine(root, "browser.db");
        var options = new DbContextOptionsBuilder<BrowserDbContext>().UseSqlite($"Data Source={databasePath};Pooling=True;Foreign Keys=True").Options;
        return new BrowserDbContext(options);
    }
}
