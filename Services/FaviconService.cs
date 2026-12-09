using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyReDesk.Services;

public static class FaviconService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    private static readonly ConcurrentDictionary<string, ImageSource?> WpfCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte> InFlightDomains = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim FetchGate = new(4, 4);

    public static event Action? FaviconsUpdated;

    public static string FaviconFolder =>
        Path.Combine(DeskManagerService.AppDataFolder, "favicons");

    public static string GetDomainCacheFilePath(string domain)
    {
        string safe = string.Join("_", domain.Trim().ToLowerInvariant().Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        return Path.Combine(FaviconFolder, $"{safe}.png");
    }

    public static Bitmap? TryGetCachedFaviconBitmap(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain)) return null;
        string clean = NormalizeDomain(domain);
        if (string.IsNullOrWhiteSpace(clean)) return null;

        string path = GetDomainCacheFilePath(clean);
        if (!File.Exists(path))
        {
            PrefetchDomainsInBackground(new[] { clean });
            return null;
        }

        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            using var ms = new MemoryStream(bytes);
            using var raw = Image.FromStream(ms);
            return new Bitmap(raw, new Size(16, 16));
        }
        catch
        {
            return null;
        }
    }

    public static ImageSource? TryGetCachedFaviconImageSource(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain)) return null;
        string clean = NormalizeDomain(domain);
        if (string.IsNullOrWhiteSpace(clean)) return null;

        if (WpfCache.TryGetValue(clean, out var memCached) && memCached != null)
            return memCached;

        string path = GetDomainCacheFilePath(clean);
        if (!File.Exists(path))
        {
            PrefetchDomainsInBackground(new[] { clean });
            return null;
        }

        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(bytes))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
            }
            bmp.Freeze();
            WpfCache[clean] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public static void PrefetchDomainsInBackground(IEnumerable<string?> domains)
    {
        var toFetch = domains
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(d => NormalizeDomain(d!))
            .Where(d => !string.IsNullOrWhiteSpace(d) && d.Contains('.'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(d => !File.Exists(GetDomainCacheFilePath(d)) && InFlightDomains.TryAdd(d, 1))
            .ToList();

        if (toFetch.Count == 0) return;

        _ = Task.Run(async () =>
        {
            bool anyDownloaded = false;
            try
            {
                Directory.CreateDirectory(FaviconFolder);
                var tasks = toFetch.Select(async domain =>
                {
                    await FetchGate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        string url = $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(domain)}&sz=32";
                        byte[] bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
                        if (IsValidImageBytes(bytes))
                        {
                            string dest = GetDomainCacheFilePath(domain);
                            await File.WriteAllBytesAsync(dest, bytes).ConfigureAwait(false);
                            anyDownloaded = true;
                        }
                    }
                    catch
                    {
                        // Ignore transient offline/DNS errors
                    }
                    finally
                    {
                        InFlightDomains.TryRemove(domain, out _);
                        FetchGate.Release();
                    }
                });

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            finally
            {
                if (anyDownloaded)
                {
                    FaviconsUpdated?.Invoke();
                }
            }
        });
    }

    private static string NormalizeDomain(string domain)
    {
        string d = domain.Trim().ToLowerInvariant();
        if (d.StartsWith("http://", StringComparison.Ordinal) || d.StartsWith("https://", StringComparison.Ordinal))
        {
            if (Uri.TryCreate(d, UriKind.Absolute, out var uri))
                d = uri.Host.ToLowerInvariant();
        }
        return d.Trim('.');
    }

    private static bool IsValidImageBytes(byte[]? data)
    {
        if (data == null || data.Length < 24) return false;
        // PNG signature (89 50 4E 47) or ICO signature (00 00 01 00) or JPEG (FF D8 FF) or GIF (47 49 46)
        bool isPng = data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47;
        bool isIco = data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x01 && data[3] == 0x00;
        bool isJpg = data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;
        bool isGif = data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46;
        return isPng || isIco || isJpg || isGif;
    }
}
