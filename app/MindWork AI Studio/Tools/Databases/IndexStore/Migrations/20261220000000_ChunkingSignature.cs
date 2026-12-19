#nullable disable

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AIStudio.Tools.Databases.IndexStore.Migrations;

/// <summary>
/// Adds to every data source how its stored chunks were cut, cf. DataSourceEmbeddingService.BuildChunkingSignature.
/// </summary>
/// <remarks>
/// Every data source indexed before keeps NULL, which means unknown, until its next run writes it.
/// </remarks>
[DbContext(typeof(IndexStoreDbContext))]
[Migration("20261220000000_ChunkingSignature")]
public partial class ChunkingSignature : Migration
{
    /// <remarks>
    /// Both directions go through raw SQL, like MediaTranscriptKey: the SQLite provider answers
    /// DropColumn by rebuilding the table, and dropping the old data_sources table would let the
    /// cascades of the foreign keys take every file, chunk and failure with it. Adding a nullable
    /// column is native in SQLite and leaves the rows alone.
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE data_sources ADD COLUMN chunking_signature TEXT NULL;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE data_sources DROP COLUMN chunking_signature;");
    }
}