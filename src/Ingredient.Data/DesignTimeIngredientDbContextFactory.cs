using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ingredient.Data;

public sealed class DesignTimeIngredientDbContextFactory : IDesignTimeDbContextFactory<IngredientDbContext>
{
    public IngredientDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<IngredientDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        return new IngredientDbContext(options);
    }
}
