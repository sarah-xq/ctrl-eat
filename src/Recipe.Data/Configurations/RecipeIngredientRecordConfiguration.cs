using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recipe.Data.Entities;

namespace Recipe.Data.Configurations;

public sealed class RecipeIngredientRecordConfiguration : IEntityTypeConfiguration<RecipeIngredientRecord>
{
    public void Configure(EntityTypeBuilder<RecipeIngredientRecord> builder)
    {
        builder.ToTable("RecipeIngredients");
        builder.HasKey(ingredient => ingredient.Id);
        builder.Property(ingredient => ingredient.Unit).HasMaxLength(100).IsRequired();
        builder.Property(ingredient => ingredient.Quantity).HasPrecision(18, 3);
        builder.Property(ingredient => ingredient.CaloriesPerUnitAtSave).HasPrecision(18, 3);
        builder.HasIndex(ingredient => new { ingredient.RecipeId, ingredient.IngredientId }).IsUnique();
    }
}
