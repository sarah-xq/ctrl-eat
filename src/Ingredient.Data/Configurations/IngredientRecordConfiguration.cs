using Ingredient.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ingredient.Data.Configurations;

public sealed class IngredientRecordConfiguration : IEntityTypeConfiguration<IngredientRecord>
{
    private static readonly ValueConverter<DateTime, long> UtcTicksConverter = new(
        value => value.Ticks,
        ticks => new DateTime(ticks, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, long?> NullableUtcTicksConverter = new(
        value => value.HasValue ? value.Value.Ticks : null,
        ticks => ticks.HasValue ? new DateTime(ticks.Value, DateTimeKind.Utc) : null);

    public void Configure(EntityTypeBuilder<IngredientRecord> builder)
    {
        builder.ToTable("Ingredients");
        builder.HasKey(ingredient => ingredient.Id);

        builder.Property(ingredient => ingredient.Id)
            .ValueGeneratedOnAdd();
        builder.Property(ingredient => ingredient.Name)
            .HasColumnType("TEXT")
            .IsRequired();
        builder.Property(ingredient => ingredient.FoodGroup)
            .HasColumnType("TEXT")
            .IsRequired();
        builder.Property(ingredient => ingredient.ExpiryDate)
            .HasConversion(NullableUtcTicksConverter)
            .HasColumnType("INTEGER");
        builder.Property(ingredient => ingredient.Calories)
            .HasColumnType("TEXT")
            .IsRequired();
        builder.Property(ingredient => ingredient.CreatedAt)
            .HasConversion(UtcTicksConverter)
            .HasColumnType("INTEGER")
            .IsRequired();
        builder.Property(ingredient => ingredient.UpdatedAt)
            .HasConversion(UtcTicksConverter)
            .HasColumnType("INTEGER")
            .IsRequired();
    }
}
