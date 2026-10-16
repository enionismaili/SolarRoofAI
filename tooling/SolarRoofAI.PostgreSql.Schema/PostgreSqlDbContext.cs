using Microsoft.EntityFrameworkCore;

namespace SolarRoofAI.PostgreSql.Schema;

public sealed class PostgreSqlDbContext(DbContextOptions<PostgreSqlDbContext> options) : DbContext(options);
