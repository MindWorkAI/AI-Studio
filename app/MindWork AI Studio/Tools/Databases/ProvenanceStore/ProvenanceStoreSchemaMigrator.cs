using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.Databases.ProvenanceStore;

internal static class ProvenanceStoreSchemaMigrator
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.InitialProvenanceStore))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.MailboxChanges))]
    public static Task MigrateAsync(ProvenanceStoreDbContext context, ILogger logger, CancellationToken token) => SqliteSchemaMigration.MigrateAsync(context, logger, token);
}