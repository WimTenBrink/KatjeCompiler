// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser;

public sealed class BrowserDbContext(DbContextOptions<BrowserDbContext> options) : DbContext(options)
{
    public DbSet<BrowserSession> Sessions => Set<BrowserSession>();
    public DbSet<BrowserFavorite> Favorites => Set<BrowserFavorite>();
    public DbSet<BrowserFolderFavoritePage> FolderFavoritePages => Set<BrowserFolderFavoritePage>();
    public DbSet<BrowserFolderFavorite> FolderFavorites => Set<BrowserFolderFavorite>();
    public DbSet<BrowserHistoryEntry> History => Set<BrowserHistoryEntry>();
    public DbSet<BrowserCookieMetadata> Cookies => Set<BrowserCookieMetadata>();
    public DbSet<BrowserTokenPresence> TokenPresence => Set<BrowserTokenPresence>();
    public DbSet<BrowserDomain> Domains => Set<BrowserDomain>();
    public DbSet<BrowserDomainBlock> DomainBlocks => Set<BrowserDomainBlock>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BrowserSession>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(128).IsRequired();
            entity.Property(item => item.HomeUrl).HasMaxLength(2048).IsRequired();
            entity.Property(item => item.ProfileFolderName).HasMaxLength(64).IsRequired();
        });
        modelBuilder.Entity<BrowserFavorite>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(256).IsRequired();
            entity.Property(item => item.Url).HasMaxLength(2048).IsRequired();
            entity.HasOne(item => item.Session).WithMany(item => item.Favorites).HasForeignKey(item => item.SessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.SessionId, item.Name });
        });
        modelBuilder.Entity<BrowserFolderFavoritePage>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(128).IsRequired();
            entity.HasIndex(item => item.Name).IsUnique();
        });
        modelBuilder.Entity<BrowserFolderFavorite>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(256).IsRequired();
            entity.Property(item => item.Path).HasMaxLength(2048).IsRequired();
            entity.HasOne(item => item.Page).WithMany(item => item.Favorites).HasForeignKey(item => item.PageId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(item => new { item.PageId, item.Name });
        });
        modelBuilder.Entity<BrowserHistoryEntry>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Url).HasMaxLength(2048).IsRequired();
            entity.Property(item => item.Title).HasMaxLength(1024).IsRequired();
            entity.HasIndex(item => new { item.SessionId, item.VisitedUtc });
        });
        modelBuilder.Entity<BrowserCookieMetadata>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Domain).HasMaxLength(253).IsRequired();
            entity.Property(item => item.Name).HasMaxLength(256).IsRequired();
            entity.Property(item => item.Path).HasMaxLength(2048).IsRequired();
            entity.Property(item => item.SameSite).HasMaxLength(32).IsRequired();
            entity.HasIndex(item => new { item.SessionId, item.Domain, item.Name, item.Path }).IsUnique();
        });
        modelBuilder.Entity<BrowserTokenPresence>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Domain).HasMaxLength(253).IsRequired();
            entity.Property(item => item.HeaderName).HasMaxLength(128).IsRequired();
            entity.HasIndex(item => new { item.SessionId, item.Domain, item.HeaderName }).IsUnique();
        });
        modelBuilder.Entity<BrowserDomain>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Host).HasMaxLength(253).IsRequired();
            entity.Property(item => item.TrackerReason).HasMaxLength(512).IsRequired();
            entity.HasIndex(item => new { item.SessionId, item.Host }).IsUnique();
        });
        modelBuilder.Entity<BrowserDomainBlock>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Domain).HasMaxLength(253).IsRequired();
            entity.HasIndex(item => new { item.Domain, item.SessionId, item.IsGlobal }).IsUnique();
        });
    }
}

public sealed record BrowserCookieMetadataInput(string Domain, string Name, string Path, DateTime? ExpiresUtc, bool IsSecure, bool IsHttpOnly, string SameSite);
