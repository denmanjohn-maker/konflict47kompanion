using Microsoft.EntityFrameworkCore;

namespace Kompanion.Data;

public class KompanionDbContext(DbContextOptions<KompanionDbContext> options) : DbContext(options);
