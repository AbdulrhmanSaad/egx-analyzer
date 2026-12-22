using System.Globalization;
using System.Xml.Linq;

namespace EgxAnalyzer.Api.Providers;

/// <summary>عناوين الأخبار من Google News RSS (عربي / مصر).</summary>
public class GoogleNewsProvider(HttpClient http) : INewsProvider
{
    public async Task<List<NewsHeadline>> SearchAsync(string query, CancellationToken ct)
    {
        var url = $"https://news.google.com/rss/search?q={Uri.EscapeDataString(query)}&hl=ar&gl=EG&ceid=EG:ar";
        var xml = await http.GetStringAsync(url, ct);
        return Parse(xml);
    }

    public static List<NewsHeadline> Parse(string xml)
    {
        var list = new List<NewsHeadline>();
        foreach (var item in XDocument.Parse(xml).Descendants("item"))
        {
            var title = item.Element("title")?.Value;
            var link = item.Element("link")?.Value;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(link)) continue;

            var published = DateTime.TryParse(item.Element("pubDate")?.Value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var p) ? p : DateTime.UtcNow;
            list.Add(new NewsHeadline(title.Trim(), link.Trim(), item.Element("source")?.Value, published));
        }
        return list.OrderByDescending(n => n.PublishedAt).ToList();
    }
}
