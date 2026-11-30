using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Eventide.Core.Geo;

/// <summary>One city of the offline list.</summary>
public sealed record City(string Name, string CountryCode, double Latitude, double Longitude, int Population)
{
    /// <summary>"Bremen, Germany" (country name in the Windows display language when available).</summary>
    public string DisplayName => $"{Name}, {CountryName(CountryCode)}";

    public static string CountryName(string code)
    {
        try
        {
            return new RegionInfo(code).DisplayName;
        }
        catch (ArgumentException)
        {
            return code;
        }
    }
}

/// <summary>
/// Offline city search for the location of the automatic mode. Data: GeoNames "cities1000" dump
/// (CC BY, © GeoNames, https://www.geonames.org), reduced to ≈ 25,600 places with 15,000+ inhabitants plus
/// capitals and seats of first-order administrations (build/build-cities.py). Embedded, no network access.
/// Matching ignores case and accents and also checks alternate names (e.g. "München", "Wien", "Köln").
/// </summary>
public static class CityDatabase
{
    private const string ResourceName = "Eventide.Core.Data.cities.tsv.gz";
    private static readonly Lazy<Entry[]> Entries = new(Load, isThreadSafe: true);

    public static int Count => Entries.Value.Length;

    /// <summary>Best matches, most relevant first (exact &gt; starts with &gt; word start &gt; contains; then population).</summary>
    public static IReadOnlyList<City> Search(string query, int max = 8)
    {
        var q = Fold(query);
        if (q.Length < 2)
        {
            return [];
        }

        var hits = new List<(int Rank, Entry Entry)>();
        foreach (var e in Entries.Value)
        {
            var rank = Rank(e, q);
            if (rank < int.MaxValue)
            {
                hits.Add((rank, e));
            }
        }

        return hits
            .OrderBy(h => h.Rank)
            .ThenByDescending(h => h.Entry.City.Population)
            .Take(max)
            .Select(h => h.Entry.City)
            .ToList();
    }

    /// <summary>Lower case, no accents, ß → ss, umlaut transcriptions (ae/oe/ue) unified.</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var normalized = text.Trim().ToLowerInvariant().Replace("ß", "ss").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Replace("ae", "a").Replace("oe", "o").Replace("ue", "u");
    }

    private static int Rank(Entry e, string q)
    {
        var best = int.MaxValue;
        foreach (var name in e.Folded)
        {
            int rank;
            if (name == q)
            {
                rank = 0;
            }
            else if (name.StartsWith(q, StringComparison.Ordinal))
            {
                rank = 1;
            }
            else if (name.Contains(" " + q, StringComparison.Ordinal) || name.Contains("-" + q, StringComparison.Ordinal))
            {
                rank = 2;
            }
            else if (q.Length >= 4 && name.Contains(q, StringComparison.Ordinal))
            {
                rank = 3;
            }
            else
            {
                continue;
            }

            // Primary name counts a little more than an alternate spelling.
            if (!ReferenceEquals(name, e.Folded[0]))
            {
                rank = (rank * 2) + 1;
            }
            else
            {
                rank *= 2;
            }

            best = Math.Min(best, rank);
        }

        return best;
    }

    private static Entry[] Load()
    {
        using var stream = typeof(CityDatabase).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return [];
        }

        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        var list = new List<Entry>(26_000);
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('\t');
            if (f.Length < 6
                || !double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
                || !double.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
            {
                continue;
            }

            _ = int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var population);
            var folded = new List<string> { Fold(f[0]) };
            if (f[1].Length > 0)
            {
                folded.AddRange(f[1].Split('|').Select(Fold));
            }

            list.Add(new Entry(new City(f[0], f[2], lat, lon, population), folded.ToArray()));
        }

        return list.ToArray();
    }

    private sealed record Entry(City City, string[] Folded);
}
