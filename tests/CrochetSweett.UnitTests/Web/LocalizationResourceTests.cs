using System.Xml.Linq;

namespace CrochetSweett.UnitTests.Web;

/// <summary>Her çeviri anahtarı hem EN hem TR dosyasında olmalı ve boş olmamalı.</summary>
public sealed class LocalizationResourceTests
{
    private static readonly string ResourceDir = Path.Combine(FindRepoRoot(), "src", "CrochetSweett.Web", "Resources");

    public static TheoryData<string> ResourceBaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(ResourceDir, "*.en.resx", SearchOption.AllDirectories))
        {
            data.Add(Path.GetRelativePath(ResourceDir, file)[..^".en.resx".Length]);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ResourceBaseNames))]
    public void English_and_Turkish_have_the_same_non_empty_keys(string baseName)
    {
        var en = ReadEntries(Path.Combine(ResourceDir, baseName + ".en.resx"));
        var trPath = Path.Combine(ResourceDir, baseName + ".tr.resx");
        Assert.True(File.Exists(trPath), $"{baseName}.tr.resx eksik.");
        var tr = ReadEntries(trPath);

        Assert.Empty(en.Keys.Except(tr.Keys, StringComparer.Ordinal));
        Assert.Empty(tr.Keys.Except(en.Keys, StringComparer.Ordinal));
        Assert.DoesNotContain(en, kv => string.IsNullOrWhiteSpace(kv.Value));
        Assert.DoesNotContain(tr, kv => string.IsNullOrWhiteSpace(kv.Value));
    }

    private static Dictionary<string, string> ReadEntries(string path) =>
        XDocument.Load(path).Root!
            .Elements("data")
            .ToDictionary(
                e => (string)e.Attribute("name")!,
                e => (string?)e.Element("value") ?? string.Empty,
                StringComparer.Ordinal);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CrochetSweett.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repo kökü bulunamadı.");
    }
}
