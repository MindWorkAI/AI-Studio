#nullable disable

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AIStudio.Tools.Databases.IndexStore.Migrations;

/// <summary>
/// Adds what a model thought about the warning signs of a mail.
/// </summary>
/// <remarks>
/// A new table, so no existing row is touched. Its rows go with the row of their mail.
/// </remarks>
[DbContext(typeof(IndexStoreDbContext))]
[Migration("20270101000000_MailTrustRatings")]
public partial class MailTrustRatings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "mail_trust_ratings",
            columns: table => new
            {
                parent_file_id = table.Column<string>(type: "TEXT", nullable: false),
                mail_hash = table.Column<string>(type: "TEXT", nullable: false),
                rating_version = table.Column<int>(type: "INTEGER", nullable: false),
                level = table.Column<string>(type: "TEXT", nullable: false),
                reasons = table.Column<string>(type: "TEXT", nullable: false),
                provider_name = table.Column<string>(type: "TEXT", nullable: false),
                model_name = table.Column<string>(type: "TEXT", nullable: false),
                rated_at_utc = table.Column<string>(type: "TEXT", nullable: false),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_mail_trust_ratings", rating => rating.parent_file_id);
                table.ForeignKey(
                    name: "FK_mail_trust_ratings_mail_messages_parent_file_id",
                    column: rating => rating.parent_file_id,
                    principalTable: "mail_messages",
                    principalColumn: "parent_file_id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "mail_trust_ratings");
    }
}