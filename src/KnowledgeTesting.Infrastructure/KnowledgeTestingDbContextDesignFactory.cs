using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace KnowledgeTesting.Infrastructure;

public sealed class KnowledgeTestingDbContextDesignFactory : IDesignTimeDbContextFactory<KnowledgeTestingDbContext>
{
    public KnowledgeTestingDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("KNOWLEDGE_TESTING_MIGRATION_CONNECTION")
            ?? Environment.GetEnvironmentVariable("KNOWLEDGE_TESTING_DB_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=knowledge_testing;Username=knowledge_admin;Password=design-time";
        var options = new DbContextOptionsBuilder<KnowledgeTestingDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new KnowledgeTestingDbContext(options);
    }
}
