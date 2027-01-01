#nullable disable

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AIStudio.Tools.Databases.ProvenanceStore.Migrations;

/// <summary>
/// Notes at a change of mails whether the user wanted them deleted, which the server only sees as a move.
/// </summary>
[DbContext(typeof(ProvenanceStoreDbContext))]
[Migration("20270101000000_MailboxDeletions")]
public partial class MailboxDeletions : Migration
{
    /// <remarks>
    /// Both directions go through raw SQL: the SQLite provider answers DropColumn by rebuilding the
    /// table, and dropping the old mailbox_changes table would let the cascades of the foreign keys
    /// take every step and mail with it. Adding a column with a default is native in SQLite and leaves
    /// the rows alone.
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE mailbox_changes ADD COLUMN is_deletion INTEGER NOT NULL DEFAULT 0;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE mailbox_changes DROP COLUMN is_deletion;");
    }
}