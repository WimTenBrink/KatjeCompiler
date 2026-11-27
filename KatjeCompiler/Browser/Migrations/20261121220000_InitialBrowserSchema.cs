// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser.Migrations;

[DbContext(typeof(BrowserDbContext))]
[Migration("20261121220000_InitialBrowserSchema")]
public sealed class InitialBrowserSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Sessions", table => new
        {
            Id = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
            Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
            HomeUrl = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
            ProfileFolderName = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
            CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_Sessions", item => item.Id));

        migrationBuilder.CreateTable("DomainBlocks", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            Domain = table.Column<string>(type: "TEXT", maxLength: 253, nullable: false),
            SessionId = table.Column<string>(type: "TEXT", nullable: true),
            IsGlobal = table.Column<bool>(type: "INTEGER", nullable: false),
            CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_DomainBlocks", item => item.Id));

        migrationBuilder.CreateTable("Cookies", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            SessionId = table.Column<string>(type: "TEXT", nullable: false),
            Domain = table.Column<string>(type: "TEXT", maxLength: 253, nullable: false),
            Name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
            Path = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
            ExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
            IsSecure = table.Column<bool>(type: "INTEGER", nullable: false),
            IsHttpOnly = table.Column<bool>(type: "INTEGER", nullable: false),
            SameSite = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
            ObservedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_Cookies", item => item.Id));

        migrationBuilder.CreateTable("Favorites", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            SessionId = table.Column<string>(type: "TEXT", nullable: false),
            Name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
            Url = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
            CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_Favorites", item => item.Id);
            table.ForeignKey("FK_Favorites_Sessions_SessionId", item => item.SessionId, "Sessions", "Id", onDelete: ReferentialAction.Cascade);
        });

        migrationBuilder.CreateTable("History", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            SessionId = table.Column<string>(type: "TEXT", nullable: false),
            Url = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
            Title = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
            VisitedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_History", item => item.Id));

        migrationBuilder.CreateTable("Domains", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            SessionId = table.Column<string>(type: "TEXT", nullable: false),
            Host = table.Column<string>(type: "TEXT", maxLength: 253, nullable: false),
            FirstSeenUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
            LastSeenUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
            RequestCount = table.Column<int>(type: "INTEGER", nullable: false),
            IsHeuristicTracker = table.Column<bool>(type: "INTEGER", nullable: false),
            TrackerReason = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false)
        }, constraints: table => table.PrimaryKey("PK_Domains", item => item.Id));

        migrationBuilder.CreateTable("TokenPresence", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            SessionId = table.Column<string>(type: "TEXT", nullable: false),
            Domain = table.Column<string>(type: "TEXT", maxLength: 253, nullable: false),
            HeaderName = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
            ObservedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_TokenPresence", item => item.Id));

        migrationBuilder.CreateIndex("IX_DomainBlocks_Domain_SessionId_IsGlobal", "DomainBlocks", new[] { "Domain", "SessionId", "IsGlobal" }, unique: true);
        migrationBuilder.CreateIndex("IX_Cookies_SessionId_Domain_Name_Path", "Cookies", new[] { "SessionId", "Domain", "Name", "Path" }, unique: true);
        migrationBuilder.CreateIndex("IX_Favorites_SessionId_Name", "Favorites", new[] { "SessionId", "Name" });
        migrationBuilder.CreateIndex("IX_Favorites_SessionId", "Favorites", "SessionId");
        migrationBuilder.CreateIndex("IX_History_SessionId_VisitedUtc", "History", new[] { "SessionId", "VisitedUtc" });
        migrationBuilder.CreateIndex("IX_Domains_SessionId_Host", "Domains", new[] { "SessionId", "Host" }, unique: true);
        migrationBuilder.CreateIndex("IX_TokenPresence_SessionId_Domain_HeaderName", "TokenPresence", new[] { "SessionId", "Domain", "HeaderName" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("Cookies");
        migrationBuilder.DropTable("DomainBlocks");
        migrationBuilder.DropTable("Favorites");
        migrationBuilder.DropTable("History");
        migrationBuilder.DropTable("Domains");
        migrationBuilder.DropTable("TokenPresence");
        migrationBuilder.DropTable("Sessions");
    }
}
