using Microsoft.EntityFrameworkCore;
using SoapAndSoul.Data.Entities;
using SoapAndSoul.Domain.Validation;

namespace SoapAndSoul.Data;

public class SoapAndSoulDbContext : DbContext
{
    public SoapAndSoulDbContext(DbContextOptions<SoapAndSoulDbContext> options) : base(options) =>
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;

    public DbSet<Ingredient> Ingredients => Set<Ingredient>();
    public DbSet<IngredientPack> IngredientPacks => Set<IngredientPack>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeItem> RecipeItems => Set<RecipeItem>();
    public DbSet<RecipeBatch> RecipeBatches => Set<RecipeBatch>();
    public DbSet<AppSettings> Settings => Set<AppSettings>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(18, 4);
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Ingredient>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.PhotoUrl).HasMaxLength(500);
            e.Property(x => x.Color).HasMaxLength(7);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.Category);
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasMany(x => x.Packs).WithOne(x => x.Ingredient).HasForeignKey(x => x.IngredientId).OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Packs).AutoInclude();
        });

        b.Entity<IngredientPack>(e =>
        {
            // Ids come from the client or the migration: a pack added to a loaded ingredient is new, not an update.
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Site).HasMaxLength(PackSource.MaxSiteLength);
            e.Property(x => x.SourceUrl).HasMaxLength(PackSource.MaxUrlLength);
            e.HasIndex(x => x.IngredientId);
            // A deleted ingredient hides its packs (they stay stored, so a restore brings them back).
            e.HasQueryFilter(x => !x.Ingredient.IsDeleted);
        });

        b.Entity<Recipe>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.PhotoUrl).HasMaxLength(500);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.Line);
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasMany(x => x.Items).WithOne(x => x.Recipe).HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Batches).WithOne().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RecipeBatch>(e =>
        {
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.RecipeId);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<AppSettings>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasData(new AppSettings { Id = AppSettings.SingleId, HourlyRate = 0, Version = AppSettings.InitialVersion, UpdatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero) });
        });

        b.Entity<RecipeItem>(e =>
        {
            e.HasKey(x => new { x.RecipeId, x.IngredientId });
            e.HasOne(x => x.Ingredient).WithMany().HasForeignKey(x => x.IngredientId).OnDelete(DeleteBehavior.Restrict);
            // A deleted ingredient hides its items from recipes (they stay stored, so a restore brings them back).
            e.HasQueryFilter(x => !x.Ingredient.IsDeleted);
        });
    }
}
