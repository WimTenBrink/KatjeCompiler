// Copyright © 2026 Knowledge And Technology Joyfully Engaged (Katje).
namespace KatjeCompiler.Browser.Migrations;

[DbContext(typeof(BrowserDbContext))]
[Migration("20261123230416_SeedUnassignedFolderFavorites")]
public sealed class SeedUnassignedFolderFavorites : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.InsertData(
            table: "FolderFavoritePages",
            columns: ["Id", "Name", "CreatedUtc"],
            columnTypes: ["INTEGER", "TEXT", "TEXT"],
            values: new object[]
            {
                -1L,
                "__KATJE_INTERNAL_UNASSIGNED_FOLDER_FAVORITES__",
                new DateTime(2026, 11, 23, 22, 4, 16, DateTimeKind.Utc)
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The unassigned favorites group may contain user data and cannot be removed by a down migration.");
}
