using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpriteProcessor;

internal static class Program
{
    private const int CanvasSize = 420;
    private const int MarginPad = 16;
    private const int BottomAlignY = 404;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: SpriteProcessor <outDir> <gridOutPath> <name[@scale]=inputPath>...");
            return 1;
        }

        string outDir = args[0];
        string gridOutPath = args[1];
        Directory.CreateDirectory(outDir);
        string? gridDir = Path.GetDirectoryName(gridOutPath);
        if (!string.IsNullOrEmpty(gridDir)) Directory.CreateDirectory(gridDir);

        var processed = new List<(string Name, WriteableBitmap Bitmap)>();

        for (int i = 2; i < args.Length; i++)
        {
            int eq = args[i].IndexOf('=');
            if (eq <= 0) continue;
            string nameSpec = args[i][..eq];
            string srcPath = args[i][(eq + 1)..];
            string name = nameSpec;
            double scaleFactor = 1.0;
            bool edgeRight = false;
            int at = nameSpec.IndexOf('@');
            if (at > 0)
            {
                name = nameSpec[..at];
                string spec = nameSpec[(at + 1)..];
                if (spec.StartsWith("edge-right", StringComparison.OrdinalIgnoreCase))
                {
                    edgeRight = true;
                    scaleFactor = 0.74;
                    int colon = spec.IndexOf(':');
                    if (colon > 0 && double.TryParse(spec[(colon + 1)..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double ps))
                        scaleFactor = Math.Clamp(ps, 0.35, 1.0);
                }
                else if (double.TryParse(spec, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed))
                {
                    scaleFactor = Math.Clamp(parsed, 0.4, 1.2);
                }
            }
            Console.WriteLine($"Processing {name} (scale={scaleFactor:F2}, edgeRight={edgeRight}) from {srcPath}...");

            var result = ProcessSprite(srcPath, scaleFactor, edgeRight);
            string dstPath = Path.Combine(outDir, $"{name}.png");
            SavePng(result, dstPath);
            processed.Add((nameSpec, result));
            Console.WriteLine($"  Saved -> {dstPath} ({new FileInfo(dstPath).Length / 1024.0:F1} KB)");
        }

        if (processed.Count > 0)
        {
            SaveQcGrid(processed, gridOutPath);
            Console.WriteLine($"QC grid saved -> {gridOutPath}");
        }

        return 0;
    }

    private static (double H, double S, double V) RgbToHsv(byte r, byte g, byte b)
    {
        double rd = r / 255.0;
        double gd = g / 255.0;
        double bd = b / 255.0;
        double max = Math.Max(rd, Math.Max(gd, bd));
        double min = Math.Min(rd, Math.Min(gd, bd));
        double delta = max - min;

        double h = 0;
        if (delta > 1e-6)
        {
            if (max == rd) h = 60.0 * (((gd - bd) / delta) % 6.0);
            else if (max == gd) h = 60.0 * (((bd - rd) / delta) + 2.0);
            else h = 60.0 * (((rd - gd) / delta) + 4.0);
            if (h < 0) h += 360.0;
        }
        double s = max <= 1e-6 ? 0 : delta / max;
        return (h, s, max);
    }

    private static bool IsBgGreen(byte r, byte g, byte b, out int excess, out double h, out double s, out double v)
    {
        excess = g - Math.Max(r, b);
        (h, s, v) = RgbToHsv(r, g, b);
        if (h >= 72.0 && h <= 168.0 && s >= 0.25 && v >= 0.22 && excess >= 22)
            return true;
        // Very saturated bright green near pure chroma key
        if (g >= 150 && excess >= 40)
            return true;
        return false;
    }

    private static WriteableBitmap ProcessSprite(string srcPath, double scaleFactor = 1.0, bool edgeRight = false)
    {
        var decoder = BitmapDecoder.Create(
            new Uri(srcPath, UriKind.Absolute),
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);
        var formatted = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        int w = formatted.PixelWidth;
        int h = formatted.PixelHeight;
        int stride = w * 4;
        byte[] px = new byte[h * stride];
        formatted.CopyPixels(px, stride, 0);

        int count = w * h;
        bool[] isBg = new bool[count];
        bool[] visited = new bool[count];

        // 1. Sample average corner chroma green reference for adaptive safety logging
        var q = new Queue<int>(w * 4);
        void TrySeed(int x, int y)
        {
            int idx = y * w + x;
            if (visited[idx]) return;
            int o = idx * 4;
            if (IsBgGreen(px[o + 2], px[o + 1], px[o], out _, out _, out _, out _))
            {
                visited[idx] = true;
                isBg[idx] = true;
                q.Enqueue(idx);
            }
        }

        for (int x = 0; x < w; x++) { TrySeed(x, 0); TrySeed(x, h - 1); }
        for (int y = 0; y < h; y++) { TrySeed(0, y); TrySeed(w - 1, y); }

        // 2. Flood-fill exterior connected green background
        ReadOnlySpan<int> dx = [-1, 1, 0, 0];
        ReadOnlySpan<int> dy = [0, 0, -1, 1];
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            int cx = cur % w;
            int cy = cur / w;
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d];
                int ny = cy + dy[d];
                if ((uint)nx >= (uint)w || (uint)ny >= (uint)h) continue;
                int ni = ny * w + nx;
                if (visited[ni]) continue;
                visited[ni] = true;
                int o = ni * 4;
                if (IsBgGreen(px[o + 2], px[o + 1], px[o], out _, out _, out _, out _))
                {
                    isBg[ni] = true;
                    q.Enqueue(ni);
                }
            }
        }

        // 3. Punch out enclosed chroma-green holes (between hair/arms/legs)
        for (int i = 0; i < count; i++)
        {
            if (isBg[i]) continue;
            int o = i * 4;
            byte b = px[o], g = px[o + 1], r = px[o + 2];
            int excess = g - Math.Max(r, b);
            if (excess > 40 && g > 115)
            {
                var (hue, sat, val) = RgbToHsv(r, g, b);
                if (hue >= 80.0 && hue <= 156.0 && sat >= 0.36 && val >= 0.35)
                {
                    isBg[i] = true;
                }
            }
        }

        // Apply hard alpha 0 to background
        for (int i = 0; i < count; i++)
        {
            if (isBg[i])
            {
                int o = i * 4;
                px[o] = 0; px[o + 1] = 0; px[o + 2] = 0; px[o + 3] = 0;
            }
        }

        // 4. Compute distance-to-bg (up to 3px) for smooth edge feathering + chroma despill
        byte[] dist = new byte[count];
        Array.Fill(dist, (byte)255);
        var dq = new Queue<int>();
        for (int i = 0; i < count; i++)
        {
            if (isBg[i]) { dist[i] = 0; dq.Enqueue(i); }
        }
        while (dq.Count > 0)
        {
            int cur = dq.Dequeue();
            byte cd = dist[cur];
            if (cd >= 3) continue;
            int cx = cur % w;
            int cy = cur / w;
            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d];
                int ny = cy + dy[d];
                if ((uint)nx >= (uint)w || (uint)ny >= (uint)h) continue;
                int ni = ny * w + nx;
                if (dist[ni] > cd + 1)
                {
                    dist[ni] = (byte)(cd + 1);
                    dq.Enqueue(ni);
                }
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (isBg[i]) continue;
            byte d = dist[i];
            int o = i * 4;
            byte b = px[o], g = px[o + 1], r = px[o + 2];
            int maxRb = Math.Max(r, b);
            int excess = g - maxRb;

            if (d <= 3)
            {
                // Soft alpha attenuation on green-tinted edge pixels
                if (excess > 6)
                {
                    double alphaFactor = Math.Clamp(1.0 - (excess - 6.0) / 38.0, 0.0, 1.0);
                    if (d == 1 && excess > 14) alphaFactor *= 0.35;
                    px[o + 3] = (byte)Math.Clamp(Math.Round(px[o + 3] * alphaFactor), 0, 255);
                }
                // Despill green halo
                if (g > maxRb)
                {
                    int newG = maxRb;
                    // Blend slightly toward neutral average for cleaner dark outlines
                    if (d == 1 && excess > 10)
                        newG = (int)(maxRb * 0.85 + Math.Min(r, b) * 0.15);
                    px[o + 1] = (byte)Math.Clamp(newG, 0, 255);
                }
            }
            else if (excess > 12)
            {
                // Gentle despill on interior reflections near hair edges
                var (hue, sat, _) = RgbToHsv(r, g, b);
                if (hue >= 85 && hue <= 155 && sat > 0.25)
                    px[o + 1] = (byte)Math.Min(g, maxRb + 4);
            }
        }

        // 5. Remove tiny isolated floating islands (< 80 pixels)
        bool[] seen = new bool[count];
        var comp = new List<int>(256);
        for (int i = 0; i < count; i++)
        {
            if (seen[i] || px[i * 4 + 3] < 20) continue;
            comp.Clear();
            var cq = new Queue<int>();
            seen[i] = true;
            cq.Enqueue(i);
            comp.Add(i);
            while (cq.Count > 0)
            {
                int cur = cq.Dequeue();
                int cx = cur % w;
                int cy = cur / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + dx[d];
                    int ny = cy + dy[d];
                    if ((uint)nx >= (uint)w || (uint)ny >= (uint)h) continue;
                    int ni = ny * w + nx;
                    if (seen[ni] || px[ni * 4 + 3] < 20) continue;
                    seen[ni] = true;
                    cq.Enqueue(ni);
                    comp.Add(ni);
                }
            }
            if (comp.Count < 80)
            {
                foreach (int idx in comp)
                {
                    int o = idx * 4;
                    px[o] = 0; px[o + 1] = 0; px[o + 2] = 0; px[o + 3] = 0;
                }
            }
        }

        // 6. Bounding box of remaining subject
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (px[(y * w + x) * 4 + 3] > 24)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        if (maxX < minX || maxY < minY)
            throw new InvalidOperationException($"No foreground subject remained in {srcPath}");

        int cropW = maxX - minX + 1;
        int cropH = maxY - minY + 1;
        var rawWb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        rawWb.WritePixels(new Int32Rect(0, 0, w, h), px, stride, 0);
        var cropped = new CroppedBitmap(rawWb, new Int32Rect(minX, minY, cropW, cropH));

        double drawW, drawH, drawX, drawY;
        if (edgeRight)
        {
            double maxDrawW = CanvasSize * 0.92;
            double maxDrawH = CanvasSize * scaleFactor;
            double scale = Math.Min(maxDrawW / cropW, maxDrawH / cropH);
            drawW = cropW * scale;
            drawH = cropH * scale;
            drawX = CanvasSize - drawW; // Flush tightly against the right screen edge!
            drawY = (CanvasSize - drawH) * 0.55;
        }
        else
        {
            double maxDrawW = (CanvasSize - MarginPad * 2) * Math.Min(1.0, scaleFactor + 0.12);
            double maxDrawH = (BottomAlignY - MarginPad) * scaleFactor;
            double scale = Math.Min(maxDrawW / cropW, maxDrawH / cropH);
            drawW = cropW * scale;
            drawH = cropH * scale;
            drawX = (CanvasSize - drawW) / 2.0;
            drawY = BottomAlignY - drawH;
        }

        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(cropped, new Rect(drawX, drawY, drawW, drawH));
        }

        var rtb = new RenderTargetBitmap(CanvasSize, CanvasSize, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        return new WriteableBitmap(rtb);
    }

    private static void SavePng(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    private static void SaveQcGrid(List<(string Name, WriteableBitmap Bitmap)> items, string outPath)
    {
        int cell = 240;
        int labelH = 28;
        int cols = Math.Min(6, Math.Max(1, items.Count));
        int groups = (int)Math.Ceiling(items.Count / (double)cols);
        int groupH = labelH + cell * 2;
        int totalW = cols * cell;
        int totalH = groups * groupH;

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var lightA = new SolidColorBrush(Color.FromRgb(235, 232, 245));
            var lightB = new SolidColorBrush(Color.FromRgb(208, 202, 226));
            var darkA = new SolidColorBrush(Color.FromRgb(24, 22, 46));
            var darkB = new SolidColorBrush(Color.FromRgb(42, 38, 72));
            var guidePen = new Pen(new SolidColorBrush(Color.FromArgb(140, 255, 110, 175)), 1.0)
            {
                DashStyle = DashStyles.Dash
            };
            int sq = 16;
            var typeface = new Typeface("Segoe UI");

            for (int g = 0; g < groups; g++)
            {
                int gy = g * groupH;
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18, 16, 36)), null, new Rect(0, gy, totalW, labelH));

                for (int row = 0; row < 2; row++)
                {
                    int yOff = gy + labelH + row * cell;
                    var bA = row == 0 ? lightA : darkA;
                    var bB = row == 0 ? lightB : darkB;
                    for (int y = 0; y < cell; y += sq)
                    {
                        for (int x = 0; x < totalW; x += sq)
                        {
                            bool alt = ((x / sq) + (y / sq)) % 2 == 0;
                            dc.DrawRectangle(alt ? bA : bB, null, new Rect(x, yOff + y, Math.Min(sq, totalW - x), Math.Min(sq, cell - y)));
                        }
                    }
                    // Faint horizontal reference lines (head height / baseline) to inspect consistent scale
                    dc.DrawLine(guidePen, new Point(0, yOff + cell * 0.16), new Point(totalW, yOff + cell * 0.16));
                    dc.DrawLine(guidePen, new Point(0, yOff + cell * 0.92), new Point(totalW, yOff + cell * 0.92));
                }

                for (int c = 0; c < cols; c++)
                {
                    int idx = g * cols + c;
                    if (idx >= items.Count) break;
                    int xOff = c * cell;
                    var ft = new FormattedText(
                        items[idx].Name,
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        15,
                        Brushes.White,
                        1.0);
                    dc.DrawText(ft, new Point(xOff + (cell - ft.Width) / 2.0, gy + 4));
                    dc.DrawImage(items[idx].Bitmap, new Rect(xOff + 8, gy + labelH + 8, cell - 16, cell - 16));
                    dc.DrawImage(items[idx].Bitmap, new Rect(xOff + 8, gy + labelH + cell + 8, cell - 16, cell - 16));
                }
            }
        }

        var rtb = new RenderTargetBitmap(totalW, totalH, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        SavePng(rtb, outPath);
    }
}
