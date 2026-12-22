using System.Text.Json;
using EgxAnalyzer.Api.Domain;

namespace EgxAnalyzer.Api.Services;

public record MembershipInfo(string? AsOf, string? Source, string? Note, int Egx30Count, int Egx70Count, int Egx100Count, int ShariaCount);

/// <summary>
/// عضوية الأسهم في EGX70 / EGX100 والمتوافق مع الشريعة (EGX33) من ملف memberships.json.
/// الملف بيتقرأ تلقائيًا لما يتغير، فتقدر تعدّله من غير إعادة تشغيل.
/// EGX30 جاي من TradingView، وEGX100 = EGX30 + EGX70.
/// </summary>
public class MembershipStore(string path, ILogger? log = null)
{
    private record FileModel(string? AsOf, string? Source, string? Note, List<string>? Egx70, List<string>? Sharia);

    private readonly string _path = path;
    private readonly object _lock = new();
    private DateTime _loadedAt = DateTime.MinValue;
    private FileModel _model = new(null, null, null, [], []);
    private HashSet<string> _egx70 = [];
    private HashSet<string> _sharia = [];

    private void Refresh()
    {
        lock (_lock)
        {
            if (!File.Exists(_path)) return;
            var stamp = File.GetLastWriteTimeUtc(_path);
            if (stamp == _loadedAt) return;
            try
            {
                var m = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(_path),
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? _model;
                _model = m;
                _egx70 = Normalize(m.Egx70);
                _sharia = Normalize(m.Sharia);
                _loadedAt = stamp;
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // ملف نص مكتوب غلط أو بيتكتب دلوقتي: نكمّل بآخر نسخة سليمة
                log?.LogWarning("memberships.json could not be read: {Msg}", ex.Message);
            }
        }
    }

    private static HashSet<string> Normalize(List<string>? l) =>
        (l ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim().ToUpperInvariant()).ToHashSet();

    public void Apply(Stock s)
    {
        Refresh();
        s.Egx70 = _egx70.Contains(s.Symbol);
        s.Egx100 = s.Egx30 || s.Egx70;
        s.Sharia = _sharia.Contains(s.Symbol);
    }

    public void Apply(IEnumerable<Stock> stocks)
    {
        foreach (var s in stocks) Apply(s);
    }

    public bool IsSharia(string symbol) { Refresh(); return _sharia.Contains(symbol.ToUpperInvariant()); }

    public MembershipInfo Info(IEnumerable<Stock> stocks)
    {
        Refresh();
        var list = stocks.ToList();
        var e30 = list.Count(s => s.Egx30);
        return new MembershipInfo(_model.AsOf, _model.Source, _model.Note,
            e30, _egx70.Count, list.Count(s => s.Egx30 || _egx70.Contains(s.Symbol)), _sharia.Count);
    }
}
