using Ingredient.Data.Entities;
using Microsoft.EntityFrameworkCore;
using DomainIngredient = Ingredient.Domain.Entities.Ingredient;

namespace Ingredient.Data.Repositories;

public sealed class IngredientRepository(IngredientDbContext dbContext) : IIngredientRepository
{
    public async Task<IReadOnlyList<DomainIngredient>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var records = await dbContext.Ingredients
            .AsNoTracking()
            .OrderBy(ingredient => ingredient.Id)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<DomainIngredient>> FindByNameAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var pattern = $"%{EscapeLikePattern(name)}%";
        var query = dbContext.Ingredients.AsNoTracking();
        query = dbContext.Database.IsNpgsql()
            ? query.Where(ingredient => EF.Functions.ILike(ingredient.Name, pattern, "\\"))
            : query.Where(ingredient => EF.Functions.Like(ingredient.Name, pattern, "\\"));
        var records = await query
            .OrderBy(ingredient => ingredient.Id)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<DomainIngredient>> FindByFoodGroupAsync(
        string foodGroup,
        CancellationToken cancellationToken = default)
    {
        var pattern = EscapeLikePattern(foodGroup);
        var query = dbContext.Ingredients.AsNoTracking();
        query = dbContext.Database.IsNpgsql()
            ? query.Where(ingredient => EF.Functions.ILike(ingredient.FoodGroup, pattern, "\\"))
            : query.Where(ingredient => EF.Functions.Like(ingredient.FoodGroup, pattern, "\\"));
        var records = await query
            .OrderBy(ingredient => ingredient.Id)
            .ToListAsync(cancellationToken);
        return records.Select(ToDomain).ToList();
    }

    public async Task<DomainIngredient?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var record = await dbContext.Ingredients
            .AsNoTracking()
            .SingleOrDefaultAsync(ingredient => ingredient.Id == id, cancellationToken);
        return record is null ? null : ToDomain(record);
    }

    public async Task<DomainIngredient> CreateAsync(
        DomainIngredient ingredient,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ingredient);

        var record = ToRecord(ingredient);
        dbContext.Ingredients.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken);
        ingredient.Id = record.Id;
        return ingredient;
    }

    public async Task<bool> UpdateAsync(
        DomainIngredient ingredient,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ingredient);

        var record = await dbContext.Ingredients
            .SingleOrDefaultAsync(existing => existing.Id == ingredient.Id, cancellationToken);
        if (record is null)
        {
            return false;
        }

        record.Name = ingredient.Name;
        record.FoodGroup = ingredient.FoodGroup;
        record.ExpiryDate = ingredient.ExpiryDate;
        record.Calories = ingredient.Calories;
        record.CreatedAt = ingredient.CreatedAt;
        record.UpdatedAt = ingredient.UpdatedAt;

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var record = await dbContext.Ingredients
            .SingleOrDefaultAsync(ingredient => ingredient.Id == id, cancellationToken);
        if (record is null)
        {
            return false;
        }

        dbContext.Ingredients.Remove(record);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static IngredientRecord ToRecord(DomainIngredient ingredient) => new()
    {
        Name = ingredient.Name,
        FoodGroup = ingredient.FoodGroup,
        ExpiryDate = ingredient.ExpiryDate,
        Calories = ingredient.Calories,
        CreatedAt = ingredient.CreatedAt,
        UpdatedAt = ingredient.UpdatedAt
    };

    private static DomainIngredient ToDomain(IngredientRecord record) => DomainIngredient.Rehydrate(
        record.Id,
        record.Name,
        record.FoodGroup,
        record.ExpiryDate,
        record.Calories,
        record.CreatedAt,
        record.UpdatedAt);

    private static string EscapeLikePattern(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal);
}
