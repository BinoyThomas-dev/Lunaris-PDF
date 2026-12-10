using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Docnet.Core;
using Docnet.Core.Models;
using LunarisPDF.Models;

namespace LunarisPDF.Services;

/// <summary>
/// Static bitmap PDF renderer with bounded LRU caching and adaptive hardware scaling
/// so Lunaris PDF stays fast and memory-light even on 4 GB RAM / dual-core PCs.
/// </summary>
public sealed class PdfRenderService
{
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource Bitmap)>> _pageCache = new();
    private readonly LinkedList<(string Key, BitmapSource Bitmap)> _lruOrder = new();
    private readonly int _maxCachedPages = StoreEnvironmentService.IsLowHardwareMachine ? 4 : 8;

    public void InvalidateFileCache(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        string prefix = Path.GetFullPath(filePath) + "|";
        lock (_cacheLock)
        {
            var keysToRemove = _pageCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var key in keysToRemove)
            {
                if (_pageCache.Remove(key, out var node))
                    _lruOrder.Remove(node);
            }
        }
    }

    public void ClearCache()
    {
        lock (_cacheLock)
        {
            _pageCache.Clear();
            _lruOrder.Clear();
        }
    }

    public int GetPageCount(string filePath)
    {
        using var reader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(1080, 1920));
        return reader.GetPageCount();
    }

    public BitmapSource RenderPage(string filePath, int pageIndexZeroBased, double zoom, ReadingMode mode)
    {
        string fullPath = Path.GetFullPath(filePath);
        int zoomBucket = (int)Math.Round(zoom * 100);
        string cacheKey = $"{fullPath}|{pageIndexZeroBased}|{zoomBucket}|{(int)mode}";

        lock (_cacheLock)
        {
            if (_pageCache.TryGetValue(cacheKey, out var existing))
            {
                _lruOrder.Remove(existing);
                _lruOrder.AddFirst(existing);
                return existing.Value.Bitmap;
            }
        }

        int maxW = StoreEnvironmentService.IsLowHardwareMachine ? 2200 : 3400;
        int maxH = StoreEnvironmentService.IsLowHardwareMachine ? 3000 : 4600;
        int baseWidth = Math.Clamp((int)(1100 * zoom), 400, maxW);
        int baseHeight = Math.Clamp((int)(1550 * zoom), 500, maxH);

        using var docReader = DocLib.Instance.GetDocReader(fullPath, new PageDimensions(baseWidth, baseHeight));
        using var pageReader = docReader.GetPageReader(pageIndexZeroBased);

        byte[] rawBytes = pageReader.GetImage();
        int width = pageReader.GetPageWidth();
        int height = pageReader.GetPageHeight();

        ApplyReadingFilter(rawBytes, mode);

        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), rawBytes, width * 4, 0);
        bitmap.Freeze();

        lock (_cacheLock)
        {
            if (!_pageCache.ContainsKey(cacheKey))
            {
                var node = new LinkedListNode<(string, BitmapSource)>((cacheKey, bitmap));
                _lruOrder.AddFirst(node);
                _pageCache[cacheKey] = node;
                while (_lruOrder.Count > _maxCachedPages && _lruOrder.Last is { } last)
                {
                    _pageCache.Remove(last.Value.Key);
                    _lruOrder.RemoveLast();
                }
            }
        }

        return bitmap;
    }

    public BitmapSource RenderThumbnail(string filePath, int pageIndexZeroBased)
    {
        int thumbW = StoreEnvironmentService.IsLowHardwareMachine ? 140 : 180;
        int thumbH = StoreEnvironmentService.IsLowHardwareMachine ? 196 : 250;

        using var docReader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(thumbW, thumbH));
        using var pageReader = docReader.GetPageReader(pageIndexZeroBased);

        byte[] rawBytes = pageReader.GetImage();
        int width = pageReader.GetPageWidth();
        int height = pageReader.GetPageHeight();

        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), rawBytes, width * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    public int ExportAllPagesToPng(string filePath, string outputFolder) =>
        ExportAllPagesToImages(filePath, outputFolder, "png", 200);

    public int ExportAllPagesToImages(string filePath, string outputFolder, string format, int dpi = 200)
    {
        Directory.CreateDirectory(outputFolder);
        string stem = Path.GetFileNameWithoutExtension(filePath);
        double scale = Math.Clamp(dpi, 96, 300) / 72.0;
        int targetW = (int)(595 * scale);
        int targetH = (int)(842 * scale);

        bool isJpg = format.Equals("jpg", StringComparison.OrdinalIgnoreCase) ||
                     format.Equals("jpeg", StringComparison.OrdinalIgnoreCase);

        using var docReader = DocLib.Instance.GetDocReader(filePath, new PageDimensions(targetW, targetH));
        int count = docReader.GetPageCount();

        for (int i = 0; i < count; i++)
        {
            using var pageReader = docReader.GetPageReader(i);
            byte[] raw = pageReader.GetImage();
            int w = pageReader.GetPageWidth();
            int h = pageReader.GetPageHeight();

            using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(raw, 0, data.Scan0, raw.Length);
            bmp.UnlockBits(data);

            if (isJpg)
            {
                using var rgb = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(rgb))
                {
                    g.Clear(System.Drawing.Color.White);
                    g.DrawImage(bmp, 0, 0, w, h);
                }
                rgb.Save(Path.Combine(outputFolder, $"{stem}_page_{i + 1:D3}.jpg"), ImageFormat.Jpeg);
            }
            else
            {
                bmp.Save(Path.Combine(outputFolder, $"{stem}_page_{i + 1:D3}.png"), ImageFormat.Png);
            }
        }
        return count;
    }

    private static void ApplyReadingFilter(byte[] bgra, ReadingMode mode)
    {
        if (mode == ReadingMode.Daylight) return;

        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            switch (mode)
            {
                case ReadingMode.Sepia:
                    bgra[i + 2] = (byte)Math.Min(255, r * 0.96);
                    bgra[i + 1] = (byte)Math.Min(255, g * 0.91);
                    bgra[i]     = (byte)Math.Min(255, b * 0.80);
                    break;
                case ReadingMode.SmartDark:
                    int max = Math.Max(r, Math.Max(g, b));
                    int min = Math.Min(r, Math.Min(g, b));
                    if (max - min < 35)
                    {
                        double inv = 1.0 - (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                        bgra[i + 2] = (byte)(20 + inv * 206);
                        bgra[i + 1] = (byte)(26 + inv * 206);
                        bgra[i]     = (byte)(38 + inv * 202);
                    }
                    else
                    {
                        bgra[i + 2] = (byte)(r * 0.88);
                        bgra[i + 1] = (byte)(g * 0.88);
                        bgra[i]     = (byte)(b * 0.90);
                    }
                    break;
                case ReadingMode.InkSaver:
                    int gray = (int)(0.299 * r + 0.587 * g + 0.114 * b);
                    byte clean = gray > 205 ? (byte)255 : (byte)Math.Max(0, gray - 25);
                    bgra[i] = clean; bgra[i + 1] = clean; bgra[i + 2] = clean;
                    break;
            }
        }
    }
}
