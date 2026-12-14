using System.IO;
using System.Text;
using NAudio.Wave;

namespace Brauzer;

/// <summary>
/// M4A (AAC) → MP3 ar Windows iebūvēto Media Foundation MP3 kodētāju (Windows 8+; nekas papildus nav jāinstalē).
/// Failam pievieno ID3v2.3 tagu ar nosaukumu, lai atskaņotājos redzams dziesmas vārds.
/// </summary>
public static class Mp3
{
    public static void FromM4a(string src, string dest, string title, int bitrate = 192_000)
    {
        var raw = dest + ".enc.mp3"; // Media Foundation izvēlas rakstītāju pēc paplašinājuma
        try
        {
            using (var reader = new MediaFoundationReader(src))
                MediaFoundationEncoder.EncodeToMp3(reader, raw, bitrate);
            using var outF = File.Create(dest);
            var tag = Id3(title);
            outF.Write(tag, 0, tag.Length);
            using var inF = File.OpenRead(raw);
            // kodētāja paša (tukšo) ID3 tagu izlaiž – lai failā ir tikai viens tags
            var h = new byte[10];
            if (inF.Read(h, 0, 10) == 10 && h[0] == 'I' && h[1] == 'D' && h[2] == '3')
                inF.Position = 10 + ((h[6] & 0x7F) << 21 | (h[7] & 0x7F) << 14 | (h[8] & 0x7F) << 7 | (h[9] & 0x7F)) + ((h[5] & 0x10) != 0 ? 10 : 0);
            else inF.Position = 0;
            inF.CopyTo(outF);
        }
        catch (Exception ex) when (ex is not IOException)
        {
            throw new InvalidOperationException(L.T("Šajā Windows nav MP3 kodētāja – izvēlies «Tikai audio (M4A)»"), ex);
        }
        finally { try { File.Delete(raw); } catch { } }
    }

    /// <summary>ID3v2.3 ar TIT2 (nosaukums, UTF-16 ar BOM) un, ja nosaukumā ir " - ", arī TPE1 (izpildītājs)</summary>
    static byte[] Id3(string title)
    {
        var frames = new MemoryStream();
        void Frame(string id, string text)
        {
            var data = new List<byte> { 1 }; // UTF-16 ar BOM
            data.AddRange(Encoding.Unicode.GetPreamble());
            data.AddRange(Encoding.Unicode.GetBytes(text));
            frames.Write(Encoding.ASCII.GetBytes(id));
            var n = data.Count;
            frames.Write(new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n, (byte)0, (byte)0 });
            frames.Write(data.ToArray());
        }
        var dash = title.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0) { Frame("TPE1", title[..dash].Trim()); Frame("TIT2", title[(dash + 3)..].Trim()); }
        else Frame("TIT2", title);
        var body = frames.ToArray();
        var size = body.Length; // sinhrdrošais izmērs: 4 × 7 biti
        var head = new byte[] { (byte)'I', (byte)'D', (byte)'3', 3, 0, 0,
            (byte)((size >> 21) & 0x7F), (byte)((size >> 14) & 0x7F), (byte)((size >> 7) & 0x7F), (byte)(size & 0x7F) };
        return head.Concat(body).ToArray();
    }
}
