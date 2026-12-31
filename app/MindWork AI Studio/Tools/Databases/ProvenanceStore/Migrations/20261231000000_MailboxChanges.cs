#nullable disable

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AIStudio.Tools.Databases.ProvenanceStore.Migrations;

/// <summary>
/// Adds the journal of what AI Studio changed in mailboxes, so that the user can undo it.
/// </summary>
/// <remarks>
/// A change consists of steps, and each step of the mails it sent to the server. Both go with their change.
/// </remarks>
[DbContext(typeof(ProvenanceStoreDbContext))]
[Migration("20261231000000_MailboxChanges")]
public partial class MailboxChanges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "mailbox_changes",
            columns: table => new
            {
                id = table.Column<string>(type: "TEXT", nullable: false),
                owner_id = table.Column<string>(type: "TEXT", nullable: false),
                mailbox_id = table.Column<string>(type: "TEXT", nullable: false),
                set_seen = table.Column<bool>(type: "INTEGER", nullable: true),
                set_flagged = table.Column<bool>(type: "INTEGER", nullable: true),
                target_folder_path = table.Column<string>(type: "TEXT", nullable: true),
                created_at_utc = table.Column<string>(type: "TEXT", nullable: false),
                undoes_change_id = table.Column<string>(type: "TEXT", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_mailbox_changes", change => change.id);
            });

        migrationBuilder.CreateTable(
            name: "mail_change_batches",
            columns: table => new
            {
                id = table.Column<string>(type: "TEXT", nullable: false),
                change_id = table.Column<string>(type: "TEXT", nullable: false),
                position = table.Column<int>(type: "INTEGER", nullable: false),
                folder_path = table.Column<string>(type: "TEXT", nullable: false),
                uid_validity = table.Column<long>(type: "INTEGER", nullable: false),
                set_seen = table.Column<bool>(type: "INTEGER", nullable: true),
                set_flagged = table.Column<bool>(type: "INTEGER", nullable: true),
                target_folder_path = table.Column<string>(type: "TEXT", nullable: true),
                target_uid_validity = table.Column<long>(type: "INTEGER", nullable: true),
                target_uid_next = table.Column<long>(type: "INTEGER", nullable: true),
                undoes_batch_id = table.Column<string>(type: "TEXT", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_mail_change_batches", batch => batch.id);
                table.ForeignKey(
                    name: "FK_mail_change_batches_mailbox_changes_change_id",
                    column: batch => batch.change_id,
                    principalTable: "mailbox_changes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "mail_change_entries",
            columns: table => new
            {
                batch_id = table.Column<string>(type: "TEXT", nullable: false),
                uid = table.Column<long>(type: "INTEGER", nullable: false),
                mail_id = table.Column<string>(type: "TEXT", nullable: false),
                was_seen = table.Column<bool>(type: "INTEGER", nullable: false),
                was_flagged = table.Column<bool>(type: "INTEGER", nullable: false),
                state = table.Column<string>(type: "TEXT", nullable: false),
                new_uid = table.Column<long>(type: "INTEGER", nullable: true),
                undoes_uid = table.Column<long>(type: "INTEGER", nullable: true),
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_mail_change_entries", mail => new { mail.batch_id, mail.uid });
                table.ForeignKey(
                    name: "FK_mail_change_entries_mail_change_batches_batch_id",
                    column: mail => mail.batch_id,
                    principalTable: "mail_change_batches",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "idx_mailbox_changes_owner",
            table: "mailbox_changes",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "idx_mail_change_batches_change_position",
            table: "mail_change_batches",
            columns: ["change_id", "position"],
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "mail_change_entries");
        migrationBuilder.DropTable(name: "mail_change_batches");
        migrationBuilder.DropTable(name: "mailbox_changes");
    }
}