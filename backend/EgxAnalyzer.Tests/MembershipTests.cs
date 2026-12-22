using EgxAnalyzer.Api.Domain;
using EgxAnalyzer.Api.Services;
using Xunit;

namespace EgxAnalyzer.Tests;

public class MembershipTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"memberships-{Guid.NewGuid():N}.json");

    public void Dispose() { if (File.Exists(_file)) File.Delete(_file); }

    private static Stock S(string symbol, bool egx30 = false) => new() { Symbol = symbol, Name = symbol, Egx30 = egx30 };

    [Fact]
    public void Apply_SetsEgx70_Egx100_AndSharia_CaseInsensitive()
    {
        File.WriteAllText(_file, """{"egx70":["elec","ASPI"],"sharia":["TMGH","aaaa"]}""");
        var store = new MembershipStore(_file);

        var elec = S("ELEC"); var tmgh = S("TMGH", egx30: true); var comi = S("COMI", egx30: true); var none = S("ZZZZ");
        store.Apply([elec, tmgh, comi, none]);

        Assert.True(elec.Egx70);  Assert.True(elec.Egx100);  Assert.False(elec.Sharia);
        Assert.False(tmgh.Egx70); Assert.True(tmgh.Egx100);  Assert.True(tmgh.Sharia);   // EGX100 = EGX30 + EGX70
        Assert.True(comi.Egx100); Assert.False(comi.Sharia);
        Assert.False(none.Egx70 || none.Egx100 || none.Sharia);
    }

    [Fact]
    public void MissingFile_MeansNoMemberships()
    {
        var store = new MembershipStore(_file);
        var s = S("ELEC");
        store.Apply(s);
        Assert.False(s.Egx70 || s.Sharia);
    }

    [Fact]
    public void EditingTheFile_IsPickedUpWithoutRestart()
    {
        File.WriteAllText(_file, """{"sharia":["TMGH"]}""");
        var store = new MembershipStore(_file);
        Assert.True(store.IsSharia("TMGH"));
        Assert.False(store.IsSharia("COMI"));

        File.WriteAllText(_file, """{"sharia":["COMI"]}""");
        File.SetLastWriteTimeUtc(_file, DateTime.UtcNow.AddMinutes(1)); // نضمن إن الـ timestamp اتغير
        Assert.True(store.IsSharia("COMI"));
        Assert.False(store.IsSharia("TMGH"));
    }

    [Fact]
    public void BrokenFile_KeepsLastGoodData()
    {
        File.WriteAllText(_file, """{"sharia":["TMGH"]}""");
        var store = new MembershipStore(_file);
        Assert.True(store.IsSharia("TMGH"));

        File.WriteAllText(_file, "{ not json");
        File.SetLastWriteTimeUtc(_file, DateTime.UtcNow.AddMinutes(2));
        Assert.True(store.IsSharia("TMGH"));
    }

    [Fact]
    public void ShippedMembershipFile_IsValidAndConsistent()
    {
        // الملف اللي بيتشحن مع المشروع: 70 سهم EGX70 بدون تكرار، ومفيش تداخل مع بعض بشكل غلط
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "EgxAnalyzer.Api", "memberships.json"));
        var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        var e70 = doc.GetProperty("egx70").EnumerateArray().Select(x => x.GetString()!).ToList();
        var sharia = doc.GetProperty("sharia").EnumerateArray().Select(x => x.GetString()!).ToList();

        Assert.Equal(70, e70.Count);
        Assert.Equal(e70.Count, e70.Distinct().Count());
        Assert.Equal(sharia.Count, sharia.Distinct().Count());
    }
}
