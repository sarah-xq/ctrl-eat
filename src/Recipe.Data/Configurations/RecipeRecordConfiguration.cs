using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Recipe.Data.Entities;

namespace Recipe.Data.Configurations;

public sealed class RecipeRecordConfiguration : IEntityTypeConfiguration<RecipeRecord>
{
    public void Configure(EntityTypeBuilder<RecipeRecord> builder)
    {
        builder.ToTable("Recipes");
        builder.HasKey(recipe => recipe.Id);
        builder.Property(recipe => recipe.Name).HasMaxLength(200).IsRequired();
        builder.Property(recipe => recipe.Author).HasMaxLength(200);
        builder.Property(recipe => recipe.Description).HasMaxLength(4000).IsRequired();
        builder.Property(recipe => recipe.TotalCalories).HasPrecision(18, 3);
        builder.HasMany(recipe => recipe.RecipeIngredients)
            .WithOne(ingredient => ingredient.Recipe)
            .HasForeignKey(ingredient => ingredient.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(recipe => recipe.Name);
        builder.HasIndex(recipe => recipe.Author);
    }
}
