using System.Diagnostics.CodeAnalysis;

namespace AIStudio.Tools.Databases.ProvenanceStore;

internal static class ProvenanceStoreSchemaMigrator
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Migrations.InitialProvenanceStore))]
    public static Task MigrateAsync(ProvenanceStoreDbContext context, CancellationToken token) => SqliteSchemaMigration.MigrateAsync(context, token);
}