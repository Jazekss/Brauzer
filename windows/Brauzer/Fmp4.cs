using System.IO;
using System.Text;

namespace Brauzer;

/// <summary>Divu fragmentētu MP4 (YouTube DASH: video un audio) apvienošana vienā MP4 bez pārkodēšanas</summary>
public static class Fmp4
{
    record Box(string Type, int Start, int End, int Hdr);

    static IEnumerable<Box> Boxes(byte[] b, int s, int e)
    {
        var i = s;
        while (i + 8 <= e)
        {
            long sz = U32(b, i); var t = Encoding.ASCII.GetString(b, i + 4, 4); int h = 8;
            if (sz == 1) { sz = (long)U64(b, i + 8); h = 16; }
            if (sz == 0) sz = e - i;
            if (sz < h || i + sz > e) yield break;
            yield return new Box(t, i, (int)(i + sz), h);
            i += (int)sz;
        }
    }

    static Box? Find(byte[] b, int s, int e, params string[] path)
    {
        foreach (var x in Boxes(b, s, e))
            if (x.Type == path[0]) return path.Length == 1 ? x : Find(b, x.Start + x.Hdr, x.End, path[1..]);
        return null;
    }

    static uint U32(byte[] b, int i) => (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]);
    static ulong U64(byte[] b, int i) => (ulong)U32(b, i) << 32 | U32(b, i + 4);
    static void W32(byte[] b, int i, uint v) { b[i] = (byte)(v >> 24); b[i + 1] = (byte)(v >> 16); b[i + 2] = (byte)(v >> 8); b[i + 3] = (byte)v; }
    static byte[] Slice(byte[] b, Box x) => b[x.Start..x.End];
    static byte[] MakeBox(string t, params byte[][] parts)
    {
        var len = 8 + parts.Sum(p => p.Length);
        var r = new byte[len]; W32(r, 0, (uint)len); Encoding.ASCII.GetBytes(t).CopyTo(r, 4);
        var o = 8; foreach (var p in parts) { p.CopyTo(r, o); o += p.Length; }
        return r;
    }

    record Track(byte[] Moov, byte[] Trak, byte[] Trex, uint Timescale, List<(byte[] Moof, Box Mdat)> Frags, byte[] File);

    static Track Parse(byte[] b)
    {
        var moov = Find(b, 0, b.Length, "moov") ?? throw new InvalidDataException("moov");
        var mv = Slice(b, moov);
        var trak = Find(mv, 8, mv.Length, "trak") ?? throw new InvalidDataException("trak");
        var mdhd = Find(mv, 8, mv.Length, "trak", "mdia", "mdhd") ?? throw new InvalidDataException("mdhd");
        var v = mv[mdhd.Start + 8];
        var ts = U32(mv, mdhd.Start + 8 + 4 + (v == 1 ? 16 : 8));
        var trex = Find(mv, 8, mv.Length, "mvex", "trex") ?? throw new InvalidDataException("trex");
        var frags = new List<(byte[], Box)>(); byte[]? moof = null;
        foreach (var x in Boxes(b, 0, b.Length))
            if (x.Type == "moof") moof = Slice(b, x);
            else if (x.Type == "mdat" && moof != null) { frags.Add((moof, x)); moof = null; }
        return new Track(mv, Slice(mv, trak), Slice(mv, trex), ts, frags, b);
    }

    static ulong Tfdt(byte[] moof)
    {
        var x = Find(moof, 8, moof.Length, "traf", "tfdt");
        if (x == null) return 0;
        return moof[x.Start + 8] == 1 ? U64(moof, x.Start + 12) : U32(moof, x.Start + 12);
    }

    public static void Merge(string videoPath, string audioPath, string outPath)
    {
        var vb = File.ReadAllBytes(videoPath); var ab = File.ReadAllBytes(audioPath);
        var v = Parse(vb); var a = Parse(ab);
        // audio celiņš kļūst par 2. celiņu
        var atrak = (byte[])a.Trak.Clone();
        var tkhd = Find(atrak, 8, atrak.Length, "tkhd") ?? throw new InvalidDataException("tkhd");
        W32(atrak, tkhd.Start + 8 + 4 + (atrak[tkhd.Start + 8] == 1 ? 16 : 8), 2);
        var atrex = (byte[])a.Trex.Clone(); W32(atrex, 12, 2);
        var mvhdBox = Find(v.Moov, 8, v.Moov.Length, "mvhd") ?? throw new InvalidDataException("mvhd");
        var mvhd = Slice(v.Moov, mvhdBox); W32(mvhd, mvhd.Length - 4, 3); // next_track_ID
        var moov = MakeBox("moov", mvhd, v.Trak, atrak, MakeBox("mvex", v.Trex, atrex));
        var ftyp = Find(vb, 0, vb.Length, "ftyp") ?? throw new InvalidDataException("ftyp");

        var items = v.Frags.Select(f => (T: Tfdt(f.Moof) / (double)v.Timescale, Id: 1u, f.Moof, f.Mdat, Src: vb))
            .Concat(a.Frags.Select(f => (T: Tfdt(f.Moof) / (double)a.Timescale, Id: 2u, f.Moof, f.Mdat, Src: ab)))
            .OrderBy(x => x.T).ThenBy(x => x.Id).ToList();

        using var o = File.Create(outPath);
        o.Write(vb, ftyp.Start, ftyp.End - ftyp.Start);
        o.Write(moov);
        uint seq = 1;
        foreach (var x in items)
        {
            var m = (byte[])x.Moof.Clone();
            if (Find(m, 8, m.Length, "mfhd") is { } mf) W32(m, mf.Start + 12, seq++);
            if (Find(m, 8, m.Length, "traf", "tfhd") is { } th) W32(m, th.Start + 12, x.Id);
            o.Write(m);
            o.Write(x.Src, x.Mdat.Start, x.Mdat.End - x.Mdat.Start);
        }
    }
}
