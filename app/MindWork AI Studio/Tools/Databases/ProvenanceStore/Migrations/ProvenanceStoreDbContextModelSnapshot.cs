#nullable disable

using AIStudio.Tools.Databases.IndexStore;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AIStudio.Tools.Databases.ProvenanceStore.Migrations;

// EF Core writes this file and declares the type as partial. Dropping the keyword would only
// last until the next migration is added, so the inspection is silenced instead.
// ReSharper disable once PartialTypeWithSinglePart
[DbContext(typeof(ProvenanceStoreDbContext))]
partial class ProvenanceStoreDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder.HasAnnotation("ProductVersion", "9.0.18");
        var utcDateTimeOffsetConverter = new IndexStoreDateTimeOffsetConverter();

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailChangeBatchEntity", entity =>
        {
            entity.Property<string>("Id")
                .HasColumnType("TEXT")
                .HasColumnName("id");

            entity.Property<string>("ChangeId")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("change_id");

            entity.Property<string>("FolderPath")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("folder_path");

            entity.Property<int>("Position")
                .HasColumnType("INTEGER")
                .HasColumnName("position");

            entity.Property<bool?>("SetFlagged")
                .HasColumnType("INTEGER")
                .HasColumnName("set_flagged");

            entity.Property<bool?>("SetSeen")
                .HasColumnType("INTEGER")
                .HasColumnName("set_seen");

            entity.Property<string>("TargetFolderPath")
                .HasColumnType("TEXT")
                .HasColumnName("target_folder_path");

            entity.Property<long?>("TargetUidNext")
                .HasColumnType("INTEGER")
                .HasColumnName("target_uid_next");

            entity.Property<long?>("TargetUidValidity")
                .HasColumnType("INTEGER")
                .HasColumnName("target_uid_validity");

            entity.Property<long>("UidValidity")
                .HasColumnType("INTEGER")
                .HasColumnName("uid_validity");

            entity.Property<string>("UndoesBatchId")
                .HasColumnType("TEXT")
                .HasColumnName("undoes_batch_id");

            entity.HasKey("Id");

            entity.HasIndex("ChangeId", "Position")
                .IsUnique()
                .HasDatabaseName("idx_mail_change_batches_change_position");

            entity.ToTable("mail_change_batches");
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailChangeEntryEntity", entity =>
        {
            entity.Property<string>("BatchId")
                .HasColumnType("TEXT")
                .HasColumnName("batch_id");

            entity.Property<long>("Uid")
                .HasColumnType("INTEGER")
                .HasColumnName("uid");

            entity.Property<string>("MailId")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("mail_id");

            entity.Property<long?>("NewUid")
                .HasColumnType("INTEGER")
                .HasColumnName("new_uid");

            entity.Property<string>("State")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("state");

            entity.Property<long?>("UndoesUid")
                .HasColumnType("INTEGER")
                .HasColumnName("undoes_uid");

            entity.Property<bool>("WasFlagged")
                .HasColumnType("INTEGER")
                .HasColumnName("was_flagged");

            entity.Property<bool>("WasSeen")
                .HasColumnType("INTEGER")
                .HasColumnName("was_seen");

            entity.HasKey("BatchId", "Uid");

            entity.ToTable("mail_change_entries");
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailboxChangeEntity", entity =>
        {
            entity.Property<string>("Id")
                .HasColumnType("TEXT")
                .HasColumnName("id");

            entity.Property<DateTimeOffset>("CreatedAtUtc")
                .HasConversion(utcDateTimeOffsetConverter)
                .HasColumnType("TEXT")
                .HasColumnName("created_at_utc");

            entity.Property<bool>("IsDeletion")
                .HasColumnType("INTEGER")
                .HasColumnName("is_deletion");

            entity.Property<string>("MailboxId")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("mailbox_id");

            entity.Property<string>("OwnerId")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("owner_id");

            entity.Property<bool?>("SetFlagged")
                .HasColumnType("INTEGER")
                .HasColumnName("set_flagged");

            entity.Property<bool?>("SetSeen")
                .HasColumnType("INTEGER")
                .HasColumnName("set_seen");

            entity.Property<string>("TargetFolderPath")
                .HasColumnType("TEXT")
                .HasColumnName("target_folder_path");

            entity.Property<string>("UndoesChangeId")
                .HasColumnType("TEXT")
                .HasColumnName("undoes_change_id");

            entity.HasKey("Id");

            entity.HasIndex("OwnerId")
                .HasDatabaseName("idx_mailbox_changes_owner");

            entity.ToTable("mailbox_changes");
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.ProvenanceEntity", entity =>
        {
            entity.Property<string>("ChatId")
                .HasColumnType("TEXT")
                .HasColumnName("chat_id");

            entity.Property<string>("Id")
                .HasColumnType("TEXT")
                .HasColumnName("id");

            entity.Property<string>("Content")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("content");

            entity.Property<DateTimeOffset>("CreatedAtUtc")
                .HasConversion(utcDateTimeOffsetConverter)
                .HasColumnType("TEXT")
                .HasColumnName("created_at_utc");

            entity.Property<string>("Kind")
                .IsRequired()
                .HasColumnType("TEXT")
                .HasColumnName("kind");

            entity.Property<string>("SurroundingContent")
                .HasColumnType("TEXT")
                .HasColumnName("surrounding_content");

            entity.HasKey("ChatId", "Id");

            entity.HasIndex("Id")
                .HasDatabaseName("idx_provenance_id");

            entity.ToTable("provenance");
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailChangeBatchEntity", entity =>
        {
            entity.HasOne("AIStudio.Tools.Databases.ProvenanceStore.MailboxChangeEntity", null)
                .WithMany("Batches")
                .HasForeignKey("ChangeId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailChangeEntryEntity", entity =>
        {
            entity.HasOne("AIStudio.Tools.Databases.ProvenanceStore.MailChangeBatchEntity", null)
                .WithMany("Mails")
                .HasForeignKey("BatchId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailChangeBatchEntity", entity =>
        {
            entity.Navigation("Mails");
        });

        modelBuilder.Entity("AIStudio.Tools.Databases.ProvenanceStore.MailboxChangeEntity", entity =>
        {
            entity.Navigation("Batches");
        });
#pragma warning restore 612, 618
    }
}