#nullable disable

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AIStudio.Tools.Databases.IndexStore.Migrations;

/// <summary>
/// Adds the Git repositories of folder data sources, each with the branch the index holds of it.
/// </summary>
/// <remarks>
/// A new table, so no existing row is touched. Its rows go with the row of their data source.
/// </remarks>
[DbContext(typeof(IndexStoreDbContext))]
[Migration("20261219000000_GitRepositories")]
public partial class GitRepositories : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "git_repositories",
            columns: table => new
            {
                data_source_id = table.Column<string>(type: "TEXT", nullable: false),
                repository_path = table.Column<string>(type: "TEXT", nullable: false),
                indexed_branch = table.Column<string>(type: "TEXT", nullable: false),
                switch_approved_utc = table.Column<string>(type: "TEXT", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_git_repositories", repository => new { repository.data_source_id, repository.repository_path });
                table.ForeignKey(
                    name: "FK_git_repositories_data_sources_data_source_id",
                    column: repository => repository.data_source_id,
                    principalTable: "data_sources",
                    principalColumn: "data_source_id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "git_repositories");
    }
}