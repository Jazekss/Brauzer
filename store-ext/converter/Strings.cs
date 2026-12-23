using System.Text.Json;

namespace Brauzer;

/// <summary>Moduļa tulkojumi: pieliek Brauzer vārdnīcai (arī pēc valodas maiņas)</summary>
static class Strings
{
    static object? seen;
    public static void Ensure()
    {
        if (ReferenceEquals(seen, L.Map)) return;
        seen = L.Map;
        using var s = typeof(Strings).Assembly.GetManifestResourceStream(L.Code + ".json");
        if (s == null) return; // latviešu – atslēgas
        foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(s)!) L.Map.TryAdd(k, v);
    }
}
