using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.Databases.ProvenanceStore;

internal static class ProvenanceStoreSchemaMigrator
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.InitialProvenanceStore))]
    public static Task MigrateAsync(ProvenanceStoreDbContext context, ILogger logger, CancellationToken token) => SqliteSchemaMigration.MigrateAsync(context, logger, token);
}