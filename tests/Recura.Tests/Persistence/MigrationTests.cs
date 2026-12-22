using Microsoft.EntityFrameworkCore;
using Recura.Infrastructure.Persistence;

namespace Recura.Tests.Persistence;

public sealed class MigrationTests
{
    [Fact]
    public void PostgresModelHasNoPendingMigrationChanges()
    {
        DbContextOptions<RecuraDbContext> options = new DbContextOptionsBuilder<RecuraDbContext>()
            .UseNpgsql("Host=localhost;Database=recura;Username=recura;Password=test")
            .Options;

        using RecuraDbContext dbContext = new(options);

        Assert.False(dbContext.Database.HasPendingModelChanges());
    }
}
