using Microsoft.EntityFrameworkCore.Design;

namespace AIStudio.Tools.Databases.IndexStore;

internal sealed class IndexStoreDesignTimeDbContextFactory : IDesignTimeDbContextFactory<IndexStoreDbContext>
{
    public IndexStoreDbContext CreateDbContext(string[] args)
    {
        var databasePath = args.FirstOrDefault(argument => argument.EndsWith(".sqlite3", StringComparison.OrdinalIgnoreCase));
        // Only dotnet ef runs this, while it creates a migration, so neither AI Studio nor its data directory is there:
#pragma warning disable MWAIS0019
        if (string.IsNullOrWhiteSpace(databasePath))
            databasePath = Path.Combine(Path.GetTempPath(), "mindwork-ai-studio-rag-index-design.sqlite3");
#pragma warning restore MWAIS0019

        return new IndexStoreDbContext(IndexStoreDbContext.CreateOptions(databasePath));
    }
}
