// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser.Migrations;

[DbContext(typeof(BrowserDbContext))]
[Migration("20261123201500_AddFolderFavorites")]
public sealed class AddFolderFavorites : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("FolderFavoritePages", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
            CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_FolderFavoritePages", item => item.Id));

        migrationBuilder.CreateTable("FolderFavorites", table => new
        {
            Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            PageId = table.Column<long>(type: "INTEGER", nullable: false),
            Name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
            Path = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: false),
            CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_FolderFavorites", item => item.Id);
            table.ForeignKey("FK_FolderFavorites_FolderFavoritePages_PageId", item => item.PageId,
                "FolderFavoritePages", "Id", onDelete: ReferentialAction.Cascade);
        });

        migrationBuilder.CreateIndex("IX_FolderFavoritePages_Name", "FolderFavoritePages", "Name", unique: true);
        migrationBuilder.CreateIndex("IX_FolderFavorites_PageId_Name", "FolderFavorites", new[] { "PageId", "Name" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("FolderFavorites");
        migrationBuilder.DropTable("FolderFavoritePages");
    }
}
