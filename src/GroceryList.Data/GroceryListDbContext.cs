using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using GroceryList.Data.Entities;

namespace GroceryList.Data;

public sealed class GroceryListDbContext(DbContextOptions<GroceryListDbContext> options) : DbContext(options)
{
    public DbSet<GroceryListRecord> GroceryLists => Set<GroceryListRecord>();
    public DbSet<GroceryListIngredientRecord> GroceryListIngredients => Set<GroceryListIngredientRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GroceryListDbContext).Assembly);
        if (Database.IsNpgsql())
        {
            modelBuilder.Entity<GroceryListRecord>()
                .Property(list => list.Date)
                .HasConversion(new ValueConverter<DateTime, DateOnly>(
                    date => DateOnly.FromDateTime(date),
                    date => date.ToDateTime(TimeOnly.MinValue)))
                .HasColumnType("date");
        }
    }
}