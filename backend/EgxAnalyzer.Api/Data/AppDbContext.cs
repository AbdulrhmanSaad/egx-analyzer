using EgxAnalyzer.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EgxAnalyzer.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Stock> Stocks => Set<Stock>();
    public DbSet<Candle> Candles => Set<Candle>();
    public DbSet<NewsItem> NewsItems => Set<NewsItem>();
    public DbSet<AiAnalysis> AiAnalyses => Set<AiAnalysis>();
    public DbSet<Recommendation> Recommendations => Set<Recommendation>();

    // SQLite بيرجّع DateTime بدون Kind؛ بنثبّتها UTC عشان الـ JSON يطلع بـ Z والمتصفح يحوّلها صح.
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTime>().HaveConversion<UtcConverter>();
        c.Properties<DateTime?>().HaveConversion<NullableUtcConverter>();
    }

    private class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private class NullableUtcConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v == null ? v : v.Value.ToUniversalTime(), v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Stock>().HasKey(x => x.Symbol);
        b.Entity<Stock>().HasIndex(x => x.Sector);

        b.Entity<Candle>().HasKey(x => new { x.Symbol, x.Date });

        b.Entity<NewsItem>().HasIndex(x => new { x.Symbol, x.PublishedAt });

        b.Entity<AiAnalysis>().HasIndex(x => new { x.Symbol, x.Date }).IsUnique();

        b.Entity<Recommendation>().HasIndex(x => new { x.Date, x.Rank });
    }
}
