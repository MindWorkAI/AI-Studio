using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.Databases.IndexStore;

internal static class IndexStoreSchemaMigrator
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.InitialRagIndex))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.PermanentIndexingFailures))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.DropFileConfidenceLevel))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.DropDataSourceName))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.MailboxIndex))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.MediaTranscriptKey))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.ChunkMetadata))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.GitRepositories))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.ChunkingSignature))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.MailTrustRatings))]
    public static Task MigrateAsync(IndexStoreDbContext context, ILogger logger, CancellationToken token) => SqliteSchemaMigration.MigrateAsync(context, logger, token);
}