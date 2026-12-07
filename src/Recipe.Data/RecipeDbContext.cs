using Microsoft.EntityFrameworkCore;
using Recipe.Data.Entities;

namespace Recipe.Data;

public sealed class RecipeDbContext(DbContextOptions<RecipeDbContext> options) : DbContext(options)
{
    public DbSet<RecipeRecord> Recipes => Set<RecipeRecord>();
    public DbSet<RecipeIngredientRecord> RecipeIngredients => Set<RecipeIngredientRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RecipeDbContext).Assembly);
}
