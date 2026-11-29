using System.Text.Json;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// The unit portraits and cards in wwwroot/images/units/{faction}/ and the slug list in
/// wwwroot/data/portrait-manifest.json that PortraitService checks before it shows one. The
/// files are WebP and nginx serves them by extension, so a file whose name and bytes disagree
/// reaches the browser with the wrong content type.
/// </summary>
public class PortraitAssetTests
{
    private static string Wwwroot => Path.Combine(TestHelpers.FindProjectRoot(), "wwwroot");

    private static string UnitsDir => Path.Combine(Wwwroot, "images", "units");

    [Fact]
    public void EveryUnitImage_IsAWebPFileNamedWebP()
    {
        var files = Directory.EnumerateFiles(UnitsDir, "*", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);

        var bad = files
            .Where(path => Path.GetExtension(path) != ".webp" || !StartsWithWebPMagic(path))
            .Select(path => Path.GetRelativePath(UnitsDir, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(bad.Count == 0, $"Not a WebP file named .webp: {string.Join(", ", bad)}");
    }

    [Fact]
    public void Manifest_ListsExactlyTheFilesInEachFactionFolder()
    {
        var manifest = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(
            File.ReadAllText(Path.Combine(Wwwroot, "data", "portrait-manifest.json")))!;
        var problems = new List<string>();

        foreach (var folder in Directory.EnumerateDirectories(UnitsDir).Select(Path.GetFileName))
        {
            if (!manifest.ContainsKey(folder!))
                problems.Add($"{folder}: folder has no manifest entry");
        }

        foreach (var (faction, slugs) in manifest)
        {
            var dir = Path.Combine(UnitsDir, faction);
            var onDisk = Directory.Exists(dir)
                ? Directory.EnumerateFiles(dir).Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal)
                : new HashSet<string?>(StringComparer.Ordinal);
            var listed = slugs.ToHashSet<string?>(StringComparer.Ordinal);

            var notOnDisk = listed.Except(onDisk).Order(StringComparer.Ordinal).ToList();
            var notListed = onDisk.Except(listed).Order(StringComparer.Ordinal).ToList();
            if (notOnDisk.Count > 0)
                problems.Add($"{faction}: in the manifest, no file: {string.Join(", ", notOnDisk)}");
            if (notListed.Count > 0)
                problems.Add($"{faction}: file, not in the manifest: {string.Join(", ", notListed)}");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void GetPortraitUrl_PointsAtTheWebPFile()
    {
        using var http = new HttpClient();
        var portraits = new PortraitService(http);

        Assert.Equal(
            "images/units/the-empire/karl-franz.webp",
            portraits.GetPortraitUrl(FactionKey.TheEmpire, "Karl Franz"));
    }

    // A WebP file is a RIFF container: "RIFF" at byte 0, "WEBP" at byte 8.
    private static bool StartsWithWebPMagic(string path)
    {
        var header = new byte[12];
        using var stream = File.OpenRead(path);
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            && header.AsSpan(8, 4).SequenceEqual("WEBP"u8);
    }
}
