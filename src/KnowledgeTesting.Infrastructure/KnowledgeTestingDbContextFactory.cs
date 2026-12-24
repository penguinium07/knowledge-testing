using Microsoft.EntityFrameworkCore;

namespace KnowledgeTesting.Infrastructure;

public sealed class KnowledgeTestingDbContextFactory(DbContextOptions<KnowledgeTestingDbContext> options)
    : IDbContextFactory<KnowledgeTestingDbContext>
{
    public KnowledgeTestingDbContext CreateDbContext() => new(options);

    public Task<KnowledgeTestingDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateDbContext());
    }
}
