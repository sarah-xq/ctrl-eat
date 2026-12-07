using Ingredient.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ingredient.Data;

public sealed class IngredientDbContext(DbContextOptions<IngredientDbContext> options) : DbContext(options)
{
    public DbSet<IngredientRecord> Ingredients => Set<IngredientRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IngredientDbContext).Assembly);
    }
}
