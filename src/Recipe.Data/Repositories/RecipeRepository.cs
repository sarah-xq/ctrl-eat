using Microsoft.EntityFrameworkCore;
using Recipe.Data.Entities;
using RecipeIngredient = Recipe.Domain.Entities.RecipeIngredient;
using DomainRecipe = Recipe.Domain.Entities.Recipe;

namespace Recipe.Data.Repositories;

public sealed class RecipeRepository(RecipeDbContext dbContext) : IRecipeRepository
{
    public async Task<IReadOnlyList<DomainRecipe>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var records = await dbContext.Recipes.AsNoTracking()
            .Include(recipe => recipe.RecipeIngredients)
            .OrderBy(recipe => recipe.Id)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<DomainRecipe>> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        var pattern = $"%{EscapeLikePattern(name)}%";
        var query = dbContext.Recipes.AsNoTracking();
        query = dbContext.Database.IsNpgsql()
            ? query.Where(recipe => EF.Functions.ILike(recipe.Name, pattern, "\\"))
            : query.Where(recipe => EF.Functions.Like(recipe.Name, pattern, "\\"));
        var records = await query
            .Include(recipe => recipe.RecipeIngredients)
            .OrderBy(recipe => recipe.Id)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<DomainRecipe>> FindByAuthorAsync(string author, CancellationToken cancellationToken = default)
    {
        var pattern = $"%{EscapeLikePattern(author)}%";
        var query = dbContext.Recipes.AsNoTracking();
        query = dbContext.Database.IsNpgsql()
            ? query.Where(recipe => recipe.Author != null && EF.Functions.ILike(recipe.Author, pattern, "\\"))
            : query.Where(recipe => recipe.Author != null && EF.Functions.Like(recipe.Author, pattern, "\\"));
        var records = await query
            .Include(recipe => recipe.RecipeIngredients)
            .OrderBy(recipe => recipe.Id)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToList();
    }

    public async Task<DomainRecipe?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var record = await dbContext.Recipes.AsNoTracking()
            .Include(recipe => recipe.RecipeIngredients)
            .SingleOrDefaultAsync(recipe => recipe.Id == id, cancellationToken);
        return record is null ? null : ToDomain(record);
    }

    public async Task<DomainRecipe> CreateAsync(DomainRecipe recipe, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var record = ToRecord(recipe);
        dbContext.Recipes.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken);
        SetIds(recipe, record);
        return recipe;
    }

    public async Task<bool> UpdateAsync(DomainRecipe recipe, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var record = await dbContext.Recipes.Include(existing => existing.RecipeIngredients)
            .SingleOrDefaultAsync(existing => existing.Id == recipe.Id, cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Name = recipe.Name;
        record.Author = recipe.Author;
        record.TotalTimeMinutes = recipe.TotalTimeMinutes;
        record.CookTimeMinutes = recipe.CookTimeMinutes;
        record.Description = recipe.Description;
        record.TotalCalories = recipe.TotalCalories;
        record.CreatedAt = recipe.CreatedAt;
        record.UpdatedAt = recipe.UpdatedAt;
        dbContext.RecipeIngredients.RemoveRange(record.RecipeIngredients);
        record.RecipeIngredients = recipe.RecipeIngredients.Select(ToRecord).ToList();
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var record = await dbContext.Recipes.SingleOrDefaultAsync(recipe => recipe.Id == id, cancellationToken);
        if (record is null)
        {
            return false;
        }

        dbContext.Recipes.Remove(record);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static RecipeRecord ToRecord(DomainRecipe recipe) => new()
    {
        Name = recipe.Name,
        Author = recipe.Author,
        TotalTimeMinutes = recipe.TotalTimeMinutes,
        CookTimeMinutes = recipe.CookTimeMinutes,
        Description = recipe.Description,
        TotalCalories = recipe.TotalCalories,
        CreatedAt = recipe.CreatedAt,
        UpdatedAt = recipe.UpdatedAt,
        RecipeIngredients = recipe.RecipeIngredients.Select(ToRecord).ToList()
    };

    private static RecipeIngredientRecord ToRecord(RecipeIngredient ingredient) => new()
    {
        IngredientId = ingredient.IngredientId,
        Quantity = ingredient.Quantity,
        Unit = ingredient.Unit,
        CaloriesPerUnitAtSave = ingredient.CaloriesPerUnitAtSave
    };

    private static DomainRecipe ToDomain(RecipeRecord record) => DomainRecipe.Rehydrate(
        record.Id,
        record.Name,
        record.Author,
        record.TotalTimeMinutes,
        record.CookTimeMinutes,
        record.Description,
        record.TotalCalories,
        record.CreatedAt,
        record.UpdatedAt,
        record.RecipeIngredients.Select(item => Recipe.Domain.Entities.RecipeIngredient.Rehydrate(
            item.Id,
            item.RecipeId,
            item.IngredientId,
            item.Quantity,
            item.Unit,
            item.CaloriesPerUnitAtSave)));

    private static void SetIds(DomainRecipe recipe, RecipeRecord record)
    {
        recipe.Id = record.Id;
        for (var index = 0; index < recipe.RecipeIngredients.Count; index++)
        {
            recipe.RecipeIngredients[index].Id = record.RecipeIngredients[index].Id;
            recipe.RecipeIngredients[index].RecipeId = record.Id;
        }
    }

    private static string EscapeLikePattern(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal);
}
