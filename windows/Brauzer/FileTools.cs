using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Brauzer;

/// <summary>Faila rīki: kontrolsummas (SHA-256 / SHA-1 / MD5) un metadatu tīrīšana (EXIF, PNG/WebP teksts, Office autors)</summary>
public static class FileTools
{
    // ---------- kopīgs logs ----------

    internal static (Window W, StackPanel Body) Card(Window owner, string title, double width = 520)
    {
        var w = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, Owner = owner, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, FontFamily = owner.FontFamily, FontSize = 13,
        };
        var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(12),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.35 } };
        card.SetResourceReference(Border.BackgroundProperty, "Popup");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var body = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
        var head = new DockPanel();
        var close = UI.IconButton("\uE711", () => w.Close(), L.T("Aizvērt"));
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(UI.Text(title, 16, "Text", FontWeights.SemiBold));
        head.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { w.DragMove(); } catch { } };
        body.Children.Add(head);
        card.Child = body;
        w.Content = card;
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        return (w, body);
    }

    static string? PickFile(Window owner, string title, string filter = "")
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter.Length > 0 ? filter + "|" + L.T("Visi faili") + " (*.*)|*.*" : L.T("Visi faili") + " (*.*)|*.*" };
        return d.ShowDialog(owner) == true ? d.FileName : null;
    }

    // ---------- kontrolsummas ----------

    public static void ChecksumPick(MainWindow w) { if (PickFile(w, L.T("Faila kontrolsumma")) is { } f) Checksum(w, f); }

    public static void Checksum(MainWindow owner, string path)
    {
        var (w, body) = Card(owner, L.T("Faila kontrolsumma"));
        body.Children.Add(UI.Text(Path.GetFileName(path) + "  ·  " + Fmt.Size(new FileInfo(path).Length), 12.5, "Dim", margin: new Thickness(0, 4, 0, 10)));
        var rows = new Dictionary<string, TextBox>();
        foreach (var n in new[] { "SHA-256", "SHA-1", "MD5" })
        {
            var tb = UI.Input(L.T("Aprēķina…"));
            tb.IsReadOnly = true; tb.FontFamily = new FontFamily("Consolas"); tb.FontSize = 12;
            var copy = UI.IconButton("\uE8C8", () => { try { Clipboard.SetText(tb.Text); owner.Toast(L.T("Nokopēts")); } catch { } }, L.T("Kopēt"));
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var lbl = UI.Text(n, 12, "Dim"); lbl.Width = 62; lbl.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(lbl, Dock.Left); DockPanel.SetDock(copy, Dock.Right);
            dp.Children.Add(lbl); dp.Children.Add(copy); dp.Children.Add(tb);
            body.Children.Add(dp);
            rows[n] = tb;
        }
        body.Children.Add(UI.Text(L.T("Salīdzināt ar (ielīmē no vietnes):"), 12, "Dim", margin: new Thickness(0, 8, 0, 4)));
        var cmp = UI.Input();
        cmp.FontFamily = new FontFamily("Consolas"); cmp.FontSize = 12;
        body.Children.Add(cmp);
        var verdict = UI.Text("", 13, "Text", FontWeights.SemiBold, margin: new Thickness(0, 8, 0, 0));
        body.Children.Add(verdict);
        void Compare()
        {
            var v = cmp.Text.Trim().Replace(" ", "").ToLowerInvariant();
            if (v.Length == 0) { verdict.Text = ""; return; }
            var hit = rows.FirstOrDefault(r => r.Value.Text.Equals(v, StringComparison.OrdinalIgnoreCase));
            verdict.Text = hit.Key != null ? "✓ " + L.T("Sakrīt ({0})", hit.Key) : "✗ " + L.T("Nesakrīt");
            verdict.Foreground = new SolidColorBrush(hit.Key != null ? Color.FromRgb(0x3F, 0xBF, 0x7F) : Color.FromRgb(0xE5, 0x48, 0x4D));
        }
        cmp.TextChanged += (_, _) => Compare();
        var cts = new CancellationTokenSource();
        w.Closed += (_, _) => cts.Cancel();
        w.Show();
        _ = Task.Run(() =>
        {
            using var sha256 = SHA256.Create(); using var sha1 = SHA1.Create(); using var md5 = MD5.Create();
            var buf = new byte[1 << 20];
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan);
            int n;
            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
            {
                cts.Token.ThrowIfCancellationRequested();
                sha256.TransformBlock(buf, 0, n, null, 0); sha1.TransformBlock(buf, 0, n, null, 0); md5.TransformBlock(buf, 0, n, null, 0);
            }
            sha256.TransformFinalBlock(buf, 0, 0); sha1.TransformFinalBlock(buf, 0, 0); md5.TransformFinalBlock(buf, 0, 0);
            return (Convert.ToHexString(sha256.Hash!).ToLowerInvariant(), Convert.ToHexString(sha1.Hash!).ToLowerInvariant(), Convert.ToHexString(md5.Hash!).ToLowerInvariant());
        }, cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            if (t.Exception != null) { rows["SHA-256"].Text = L.T("Neizdevās nolasīt failu"); return; }
            rows["SHA-256"].Text = t.Result.Item1; rows["SHA-1"].Text = t.Result.Item2; rows["MD5"].Text = t.Result.Item3;
            Compare();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    // ---------- metadatu tīrīšana ----------

    static readonly string[] CleanExts = { ".jpg", ".jpeg", ".png", ".webp", ".docx", ".xlsx", ".pptx" };
    public static bool CanClean(string path) => CleanExts.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static void CleanPick(MainWindow w)
    {
        if (PickFile(w, L.T("Notīrīt faila metadatus"), L.T("Attēli un Office faili") + "|*.jpg;*.jpeg;*.png;*.webp;*.docx;*.xlsx;*.pptx") is { } f) Clean(w, f);
    }

    /// <summary>Izveido blakus tīru kopiju «nosaukums-clean.ext» un parāda, kas noņemts</summary>
    public static void Clean(MainWindow owner, string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var dst = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "-clean" + ext);
        List<string> removed;
        try
        {
            var data = File.ReadAllBytes(path);
            byte[] outp;
            removed = new();
            switch (ext)
            {
                case ".jpg": case ".jpeg": outp = CleanJpeg(data, removed); break;
                case ".png": outp = CleanPng(data, removed); break;
                case ".webp": outp = CleanWebp(data, removed); break;
                case ".docx": case ".xlsx": case ".pptx": outp = CleanOffice(data, removed); break;
                default: owner.Toast(L.T("Šo faila veidu vēl nevar notīrīt")); return;
            }
            if (removed.Count == 0) { owner.Toast(L.T("Metadatu nav – fails jau ir tīrs")); return; }
            File.WriteAllBytes(dst, outp);
        }
        catch (Exception ex) { owner.Toast(L.T("Neizdevās notīrīt: {0}", ex.Message)); return; }

        var (w, body) = Card(owner, L.T("Metadati notīrīti"));
        body.Children.Add(UI.Text(L.T("Noņemts:"), 12.5, "Dim", margin: new Thickness(0, 6, 0, 4)));
        foreach (var r in removed.Distinct()) body.Children.Add(UI.Text("•  " + r, 13, wrap: true));
        body.Children.Add(UI.Text(L.T("Tīrā kopija: {0}", Path.GetFileName(dst)), 12.5, "Dim", wrap: true, margin: new Thickness(0, 10, 0, 10)));
        body.Children.Add(UI.HStack(8,
            UI.Button(L.T("Rādīt mapē"), () => { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + dst + "\""); w.Close(); }, "Btn", "\uE838"),
            UI.Button(L.T("Kopēt failu"), () => { try { Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { dst }); owner.Toast(L.T("Nokopēts")); } catch { } }, "Btn", "\uE8C8")));
        w.Show();
    }

    // JPEG: izmet APP1 (EXIF/XMP), APP12–APP15, APP13 (IPTC/Photoshop), COM; ICC (APP2) un JFIF (APP0) paliek.
    // Orientāciju saglabā mazā EXIF blokā, lai bilde nesagrieztos.
    static byte[] CleanJpeg(byte[] d, List<string> removed)
    {
        if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) throw new InvalidDataException("JPEG?");
        var o = new MemoryStream();
        o.WriteByte(0xFF); o.WriteByte(0xD8);
        int i = 2, orient = 0;
        long insAt = 2;
        while (i + 4 <= d.Length)
        {
            if (d[i] != 0xFF) throw new InvalidDataException("JPEG");
            var m = d[i + 1];
            if (m == 0xDA || m == 0xD9) { o.Write(d, i, d.Length - i); break; }
            int len = (d[i + 2] << 8) | d[i + 3];
            var seg = new ReadOnlySpan<byte>(d, i + 4, Math.Max(0, Math.Min(len - 2, d.Length - i - 4)));
            bool drop = false;
            if (m == 0xE1)
            {
                drop = true;
                if (seg.StartsWith("Exif\0\0"u8)) { var ex = seg[6..].ToArray(); orient = ExifOrientation(ex); removed.Add(ExifSummary(ex)); }
                else removed.Add(L.T("XMP metadati (redaktors, vēsture)"));
            }
            else if (m == 0xED) { drop = true; removed.Add(L.T("IPTC (autors, atslēgvārdi)")); }
            else if (m == 0xFE) { drop = true; removed.Add(L.T("Komentārs")); }
            else if (m >= 0xE3 && m <= 0xEF && m != 0xEE) { drop = true; removed.Add(L.T("Ražotāja dati (APP{0})", m - 0xE0)); }
            if (!drop) { o.Write(d, i, len + 2); if (m == 0xE0 && insAt == 2 && i == 2) insAt = o.Position; }
            i += len + 2;
        }
        var res = o.ToArray();
        if (orient <= 1) return res;
        var oe = new MemoryStream();
        WriteOrient(oe, orient);
        return res[..(int)insAt].Concat(oe.ToArray()).Concat(res[(int)insAt..]).ToArray();
    }

    static void WriteOrient(Stream o, int v)
    {
        // "Exif\0\0" + TIFF (II) + IFD ar vienu ierakstu 0x0112 Orientation
        byte[] b = { 0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0,
            1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)v, 0, 0, 0, 0, 0, 0, 0 };
        o.Write(b);
    }

    static int ExifOrientation(byte[] t)
    {
        try
        {
            bool le = t[0] == 'I';
            int U16(int p) => le ? t[p] | (t[p + 1] << 8) : (t[p] << 8) | t[p + 1];
            int U32(int p) => le ? t[p] | (t[p + 1] << 8) | (t[p + 2] << 16) | (t[p + 3] << 24) : (t[p] << 24) | (t[p + 1] << 16) | (t[p + 2] << 8) | t[p + 3];
            int ifd = U32(4), n = U16(ifd);
            for (int k = 0; k < n; k++) { int e = ifd + 2 + k * 12; if (U16(e) == 0x0112) return U16(e + 8); }
        }
        catch { }
        return 0;
    }

    /// <summary>Ko EXIF saturēja: GPS, kamera, laiks (lai lietotājs redz, kas noņemts)</summary>
    static string ExifSummary(byte[] t)
    {
        var parts = new List<string>();
        try
        {
            bool le = t[0] == 'I';
            int U16(byte[] s, int p) => le ? s[p] | (s[p + 1] << 8) : (s[p] << 8) | s[p + 1];
            int ifd = le ? t[4] | (t[5] << 8) | (t[6] << 16) | (t[7] << 24) : (t[4] << 24) | (t[5] << 16) | (t[6] << 8) | t[7];
            int n = U16(t, ifd);
            for (int k = 0; k < n; k++)
            {
                var tag = U16(t, ifd + 2 + k * 12);
                if (tag == 0x8825) parts.Add(L.T("GPS atrašanās vieta"));
                else if (tag == 0x010F || tag == 0x0110) { if (!parts.Contains(L.T("kameras modelis"))) parts.Add(L.T("kameras modelis")); }
                else if (tag == 0x0132 || tag == 0x8769) { if (!parts.Contains(L.T("uzņemšanas laiks"))) parts.Add(L.T("uzņemšanas laiks")); }
                else if (tag == 0x013B || tag == 0x8298) parts.Add(L.T("autors"));
                else if (tag == 0x0131) parts.Add(L.T("programma"));
            }
        }
        catch { }
        return "EXIF" + (parts.Count > 0 ? " (" + string.Join(", ", parts) + ")" : "");
    }

    // PNG: paliek tikai attēla un krāsu bloki
    static readonly HashSet<string> PngKeep = new() { "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "sBIT", "pHYs", "acTL", "fcTL", "fdAT" };
    static byte[] CleanPng(byte[] d, List<string> removed)
    {
        if (d.Length < 8 || d[1] != 'P' || d[2] != 'N' || d[3] != 'G') throw new InvalidDataException("PNG?");
        var o = new MemoryStream();
        o.Write(d, 0, 8);
        int i = 8;
        while (i + 12 <= d.Length)
        {
            int len = (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];
            var type = Encoding.ASCII.GetString(d, i + 4, 4);
            if (PngKeep.Contains(type)) o.Write(d, i, len + 12);
            else removed.Add(type switch
            {
                "eXIf" => "EXIF",
                "tEXt" or "zTXt" or "iTXt" => L.T("Teksta metadati (programma, autors, XMP)"),
                "tIME" => L.T("Izmaiņu laiks"),
                _ => L.T("Bloks {0}", type),
            });
            i += len + 12;
            if (type == "IEND") break;
        }
        return o.ToArray();
    }

    // WebP: izmet EXIF un XMP blokus, notīra VP8X karogus
    static byte[] CleanWebp(byte[] d, List<string> removed)
    {
        if (d.Length < 12 || Encoding.ASCII.GetString(d, 8, 4) != "WEBP") throw new InvalidDataException("WebP?");
        var o = new MemoryStream();
        o.Write(d, 0, 12);
        int i = 12;
        while (i + 8 <= d.Length)
        {
            var type = Encoding.ASCII.GetString(d, i, 4);
            int len = d[i + 4] | (d[i + 5] << 8) | (d[i + 6] << 16) | (d[i + 7] << 24);
            int total = 8 + len + (len & 1);
            if (type == "EXIF") removed.Add("EXIF");
            else if (type == "XMP ") removed.Add(L.T("XMP metadati (redaktors, vēsture)"));
            else
            {
                var start = (int)o.Position;
                o.Write(d, i, Math.Min(total, d.Length - i));
                if (type == "VP8X") { var buf = o.GetBuffer(); buf[start + 8] &= unchecked((byte)~0x0C); }
            }
            i += total;
        }
        var r = o.ToArray();
        BitConverter.TryWriteBytes(new Span<byte>(r, 4, 4), r.Length - 8);
        return r;
    }

    // Office (docx/xlsx/pptx): notīra autoru, pēdējo labotāju, datumus, uzņēmumu, vadītāju; izmet custom.xml saturu un komentāru autorus neaiztiek
    static byte[] CleanOffice(byte[] d, List<string> removed)
    {
        var ms = new MemoryStream();
        ms.Write(d);
        using (var z = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
        {
            string Rewrite(string name, Func<System.Xml.Linq.XDocument, bool> fix)
            {
                var e = z.GetEntry(name);
                if (e == null) return "";
                System.Xml.Linq.XDocument x;
                using (var s = e.Open()) x = System.Xml.Linq.XDocument.Load(s);
                if (!fix(x)) return "";
                e.Delete();
                var ne = z.CreateEntry(name, CompressionLevel.Optimal);
                using (var s = ne.Open()) x.Save(s);
                return name;
            }
            Rewrite("docProps/core.xml", x =>
            {
                bool ch = false;
                foreach (var el in x.Root!.Elements().ToList())
                {
                    var n = el.Name.LocalName;
                    if (n is "creator" or "lastModifiedBy" or "created" or "modified" or "lastPrinted" or "revision" or "keywords" or "description" or "subject" or "category" or "contentStatus")
                    {
                        if (el.Value.Length == 0) continue;
                        removed.Add(n switch
                        {
                            "creator" => L.T("Autors"), "lastModifiedBy" => L.T("Pēdējais labotājs"),
                            "created" or "modified" or "lastPrinted" => L.T("Izveides / labošanas laiki"), "revision" => L.T("Labojumu skaits"),
                            _ => L.T("Apraksts, tēma, atslēgvārdi"),
                        });
                        el.Remove(); ch = true;
                    }
                }
                return ch;
            });
            Rewrite("docProps/app.xml", x =>
            {
                bool ch = false;
                foreach (var el in x.Root!.Elements().ToList())
                    if (el.Name.LocalName is "Company" or "Manager" or "TotalTime" or "Template" or "HyperlinkBase")
                    {
                        if (el.Value.Length == 0 || el.Value == "0") continue;
                        removed.Add(el.Name.LocalName switch { "Company" => L.T("Uzņēmums"), "Manager" => L.T("Vadītājs"), "TotalTime" => L.T("Rediģēšanas laiks"), _ => L.T("Veidne") });
                        el.Remove(); ch = true;
                    }
                return ch;
            });
            Rewrite("docProps/custom.xml", x =>
            {
                if (!x.Root!.Elements().Any()) return false;
                x.Root.RemoveNodes(); removed.Add(L.T("Pielāgotās īpašības")); return true;
            });
            // Word: rsid (labošanas sesiju identifikatori) settings.xml
            Rewrite("word/settings.xml", x =>
            {
                var r = x.Root!.Elements().FirstOrDefault(e => e.Name.LocalName == "rsids");
                if (r == null) return false;
                r.Remove(); removed.Add(L.T("Labošanas sesiju pēdas (rsid)")); return true;
            });
        }
        return ms.ToArray();
    }
}
