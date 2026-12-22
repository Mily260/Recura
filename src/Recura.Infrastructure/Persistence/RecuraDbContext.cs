using Microsoft.EntityFrameworkCore;

namespace Recura.Infrastructure.Persistence;

public sealed class RecuraDbContext(DbContextOptions<RecuraDbContext> options) : DbContext(options)
{
}
