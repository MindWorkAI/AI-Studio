using AIStudio.Tools.Databases.IndexStore;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AIStudio.Tools.Databases.ProvenanceStore;

internal sealed class ProvenanceStoreDbContext(DbContextOptions<ProvenanceStoreDbContext> options) : DbContext(options)
{
    private static readonly SecureDeleteInterceptor SECURE_DELETE = new();

    public static DbContextOptions<ProvenanceStoreDbContext> CreateOptions(string databasePath) => new DbContextOptionsBuilder<ProvenanceStoreDbContext>()
        .UseSqlite(BuildConnectionString(databasePath))
        .AddInterceptors(SECURE_DELETE)
        .Options;

    public DbSet<ProvenanceEntity> Entries => this.Set<ProvenanceEntity>();

    public DbSet<MailboxChangeEntity> MailboxChanges => this.Set<MailboxChangeEntity>();

    public DbSet<MailChangeBatchEntity> MailChangeBatches => this.Set<MailChangeBatchEntity>();

    public DbSet<MailChangeEntryEntity> MailChangeEntries => this.Set<MailChangeEntryEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProvenanceEntity>(entity =>
        {
            entity.ToTable("provenance");
            entity.HasKey(entry => new { entry.ChatId, entry.Id });

            entity.Property(entry => entry.ChatId).HasColumnName("chat_id");
            entity.Property(entry => entry.Id).HasColumnName("id");
            entity.Property(entry => entry.Kind).HasColumnName("kind").IsRequired();
            entity.Property(entry => entry.Content).HasColumnName("content").IsRequired();
            entity.Property(entry => entry.SurroundingContent).HasColumnName("surrounding_content");
            entity.Property(entry => entry.CreatedAtUtc).HasColumnName("created_at_utc").HasConversion(new IndexStoreDateTimeOffsetConverter()).IsRequired();

            // A chat reads its entries by their ids alone, see ProvenanceStoreClient.GetEntriesAsync:
            entity.HasIndex(entry => entry.Id).HasDatabaseName("idx_provenance_id");
        });

        modelBuilder.Entity<MailboxChangeEntity>(entity =>
        {
            entity.ToTable("mailbox_changes");
            entity.HasKey(change => change.Id);

            entity.Property(change => change.Id).HasColumnName("id");
            entity.Property(change => change.OwnerId).HasColumnName("owner_id").IsRequired();
            entity.Property(change => change.MailboxId).HasColumnName("mailbox_id").IsRequired();
            entity.Property(change => change.SetSeen).HasColumnName("set_seen");
            entity.Property(change => change.SetFlagged).HasColumnName("set_flagged");
            entity.Property(change => change.TargetFolderPath).HasColumnName("target_folder_path");
            entity.Property(change => change.IsDeletion).HasColumnName("is_deletion");
            entity.Property(change => change.CreatedAtUtc).HasColumnName("created_at_utc").HasConversion(new IndexStoreDateTimeOffsetConverter()).IsRequired();
            entity.Property(change => change.UndoesChangeId).HasColumnName("undoes_change_id");

            entity.HasIndex(change => change.OwnerId).HasDatabaseName("idx_mailbox_changes_owner");

            entity
                .HasMany(change => change.Batches)
                .WithOne()
                .HasForeignKey(batch => batch.ChangeId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MailChangeBatchEntity>(entity =>
        {
            entity.ToTable("mail_change_batches");
            entity.HasKey(batch => batch.Id);

            entity.Property(batch => batch.Id).HasColumnName("id");
            entity.Property(batch => batch.ChangeId).HasColumnName("change_id").IsRequired();
            entity.Property(batch => batch.Position).HasColumnName("position");
            entity.Property(batch => batch.FolderPath).HasColumnName("folder_path").IsRequired();
            entity.Property(batch => batch.UidValidity).HasColumnName("uid_validity");
            entity.Property(batch => batch.SetSeen).HasColumnName("set_seen");
            entity.Property(batch => batch.SetFlagged).HasColumnName("set_flagged");
            entity.Property(batch => batch.TargetFolderPath).HasColumnName("target_folder_path");
            entity.Property(batch => batch.TargetUidValidity).HasColumnName("target_uid_validity");
            entity.Property(batch => batch.TargetUidNext).HasColumnName("target_uid_next");
            entity.Property(batch => batch.UndoesBatchId).HasColumnName("undoes_batch_id");

            entity.HasIndex(batch => new { batch.ChangeId, batch.Position }).HasDatabaseName("idx_mail_change_batches_change_position").IsUnique();

            entity
                .HasMany(batch => batch.Mails)
                .WithOne()
                .HasForeignKey(mail => mail.BatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MailChangeEntryEntity>(entity =>
        {
            entity.ToTable("mail_change_entries");
            entity.HasKey(mail => new { mail.BatchId, mail.Uid });

            entity.Property(mail => mail.BatchId).HasColumnName("batch_id");
            entity.Property(mail => mail.Uid).HasColumnName("uid").ValueGeneratedNever();
            entity.Property(mail => mail.MailId).HasColumnName("mail_id").IsRequired();
            entity.Property(mail => mail.WasSeen).HasColumnName("was_seen");
            entity.Property(mail => mail.WasFlagged).HasColumnName("was_flagged");
            entity.Property(mail => mail.State).HasColumnName("state").IsRequired();
            entity.Property(mail => mail.NewUid).HasColumnName("new_uid");
            entity.Property(mail => mail.UndoesUid).HasColumnName("undoes_uid");
        });
    }

    private static string BuildConnectionString(string databasePath) => new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared,
        DefaultTimeout = 30,
    }.ToString();
}