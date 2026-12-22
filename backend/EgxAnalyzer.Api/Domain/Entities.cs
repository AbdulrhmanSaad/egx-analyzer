namespace EgxAnalyzer.Api.Domain;

/// <summary>سهم + آخر سعر والمؤشرات المالية (من TradingView، متأخرة 15 دقيقة).</summary>
public class Stock
{
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>الاسم بالعربي (من TradingView)؛ null لو مش متاح.</summary>
    public string? NameAr { get; set; }
    public string? Sector { get; set; }
    public string? Industry { get; set; }

    public double? Price { get; set; }
    public double? ChangePercent { get; set; }
    public double? Open { get; set; }
    public double? High { get; set; }
    public double? Low { get; set; }
    public double? Volume { get; set; }
    public double? MarketCap { get; set; }

    public double? PriceEarnings { get; set; }
    public double? Eps { get; set; }
    public double? PriceBook { get; set; }
    public double? ReturnOnEquity { get; set; }
    public double? DebtToEquity { get; set; }
    public double? DividendYield { get; set; }
    public double? Revenue { get; set; }
    public double? NetIncome { get; set; }

    public DateTime? QuoteUpdatedAt { get; set; }

    /// <summary>عضو في EGX30 (من TradingView).</summary>
    public bool Egx30 { get; set; }

    // العضويات التالية بتتحسب وقت الطلب من memberships.json (مش بتتخزن في القاعدة)
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool Egx70 { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool Egx100 { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool Sharia { get; set; }
}

public class Candle
{
    public string Symbol { get; set; } = "";
    public DateOnly Date { get; set; }
    public double Open { get; set; }
    public double High { get; set; }
    public double Low { get; set; }
    public double Close { get; set; }
    public double Volume { get; set; }
}

public class NewsItem
{
    public int Id { get; set; }
    public string Symbol { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string? Source { get; set; }
    public DateTime PublishedAt { get; set; }
    public DateTime FetchedAt { get; set; }
}

/// <summary>ترشيح يومي (بيتولد الساعة 8 مساءً): سهم + خطة (أهداف ووقف خسارة) + أسباب.</summary>
public class Recommendation
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public int Rank { get; set; }
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
    public double Price { get; set; }
    public double Score { get; set; }
    public double Target1 { get; set; }
    public double Target2 { get; set; }
    public double StopLoss { get; set; }
    public double RewardRisk { get; set; }
    public string ReasonsJson { get; set; } = "[]";
    public string? Summary { get; set; }
    public string? Model { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AiAnalysis
{
    public int Id { get; set; }
    public string Symbol { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Model { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
