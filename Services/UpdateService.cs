using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MyReDesk.Services;

public sealed class UpdateCheckResult
{
    public bool Succeeded { get; init; }
    public bool IsUpdateAvailable { get; init; }
    public string CurrentVersion { get; init; } = string.Empty;
    public string LatestTag { get; init; } = string.Empty;
    public string ReleaseTitle { get; init; } = string.Empty;
    public string ReleasePageUrl { get; init; } = "https://github.com/jimbreckel/DesktopOrg/releases/latest";
    public string DownloadUrl { get; init; } = string.Empty;
    public string AssetName { get; init; } = string.Empty;
    public long AssetSizeBytes { get; init; }
    public string Sha256Hex { get; init; } = string.Empty;
    public DateTime AssetUpdatedAtUtc { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
}

public static class UpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/jimbreckel/DesktopOrg/releases/latest";

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("DesktopOrg", GetCurrentVersionText()));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static string UpdatesStagingFolder =>
        Path.Combine(DeskManagerService.AppDataFolder, "updates");

    public static Version GetCurrentVersion()
    {
        var ver = Assembly.GetEntryAssembly()?.GetName().Version
                  ?? Assembly.GetExecutingAssembly().GetName().Version
                  ?? new Version(1, 0, 0);
        return new Version(
            Math.Max(0, ver.Major),
            Math.Max(0, ver.Minor),
            Math.Max(0, ver.Build));
    }

    public static string GetCurrentVersionText()
    {
        var v = GetCurrentVersion();
        return $"{v.Major}.{v.Minor}.{v.Build}";
    }

    public static void CleanupStagingFiles()
    {
        try
        {
            if (!Directory.Exists(UpdatesStagingFolder)) return;
            foreach (var file in Directory.EnumerateFiles(UpdatesStagingFolder))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        string currentVerText = $"v{GetCurrentVersionText()}";
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

            using var resp = await SharedHttp.GetAsync(LatestReleaseApiUrl, timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Succeeded = false,
                    CurrentVersion = currentVerText,
                    ErrorMessage = $"GitHub API returned HTTP {(int)resp.StatusCode}."
                };
            }

            string json = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? string.Empty) : string.Empty;
            string releaseTitle = root.TryGetProperty("name", out var nameEl) ? (nameEl.GetString() ?? tagName) : tagName;
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl)
                ? (urlEl.GetString() ?? "https://github.com/jimbreckel/DesktopOrg/releases/latest")
                : "https://github.com/jimbreckel/DesktopOrg/releases/latest";

            string downloadUrl = string.Empty;
            string assetName = string.Empty;
            string sha256Hex = string.Empty;
            long assetSize = 0;
            DateTime assetUpdatedUtc = DateTime.MinValue;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                JsonElement? chosenAsset = null;
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string aName = asset.TryGetProperty("name", out var an) ? (an.GetString() ?? string.Empty) : string.Empty;
                    if (string.Equals(aName, "DesktopOrg-Setup.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        chosenAsset = asset;
                        break;
                    }
                    if (string.Equals(aName, "DesktopOrg.exe", StringComparison.OrdinalIgnoreCase) && chosenAsset == null)
                    {
                        chosenAsset = asset;
                    }
                }

                if (chosenAsset.HasValue)
                {
                    var a = chosenAsset.Value;
                    assetName = a.TryGetProperty("name", out var an) ? (an.GetString() ?? string.Empty) : string.Empty;
                    downloadUrl = a.TryGetProperty("browser_download_url", out var bdu) ? (bdu.GetString() ?? string.Empty) : string.Empty;
                    assetSize = a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out long sVal) ? sVal : 0;

                    if (a.TryGetProperty("updated_at", out var upd) &&
                        DateTimeOffset.TryParse(upd.GetString(), out var dto))
                    {
                        assetUpdatedUtc = dto.UtcDateTime;
                    }

                    if (a.TryGetProperty("digest", out var dig) && dig.ValueKind == JsonValueKind.String)
                    {
                        string rawDigest = dig.GetString() ?? string.Empty;
                        if (rawDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                            sha256Hex = rawDigest["sha256:".Length..].Trim();
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                return new UpdateCheckResult
                {
                    Succeeded = false,
                    CurrentVersion = currentVerText,
                    LatestTag = tagName,
                    ErrorMessage = "No executable asset found on the latest GitHub Release."
                };
            }

            string currentExe = Environment.ProcessPath ?? string.Empty;
            string localSha256 = ComputeFileSha256Hex(currentExe);
            DateTime localWriteUtc = !string.IsNullOrWhiteSpace(currentExe) && File.Exists(currentExe)
                ? File.GetLastWriteTimeUtc(currentExe)
                : DateTime.MinValue;

            bool exactBinaryMatch = !string.IsNullOrWhiteSpace(sha256Hex) &&
                                    !string.IsNullOrWhiteSpace(localSha256) &&
                                    string.Equals(localSha256, sha256Hex, StringComparison.OrdinalIgnoreCase);

            bool updateAvailable = false;
            if (!exactBinaryMatch)
            {
                Version localVer = GetCurrentVersion();
                if (TryParseReleaseVersion(tagName, out Version remoteVer))
                {
                    if (remoteVer > localVer)
                    {
                        updateAvailable = true;
                    }
                    else if (remoteVer == localVer &&
                             assetUpdatedUtc != DateTime.MinValue &&
                             localWriteUtc != DateTime.MinValue &&
                             assetUpdatedUtc > localWriteUtc.AddMinutes(2))
                    {
                        // Same release tag was re-published with a newer binary build
                        updateAvailable = true;
                    }
                }
            }

            return new UpdateCheckResult
            {
                Succeeded = true,
                IsUpdateAvailable = updateAvailable,
                CurrentVersion = currentVerText,
                LatestTag = string.IsNullOrWhiteSpace(tagName) ? currentVerText : tagName,
                ReleaseTitle = releaseTitle,
                ReleasePageUrl = htmlUrl,
                DownloadUrl = downloadUrl,
                AssetName = assetName,
                AssetSizeBytes = assetSize,
                Sha256Hex = sha256Hex,
                AssetUpdatedAtUtc = assetUpdatedUtc
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Succeeded = false,
                CurrentVersion = currentVerText,
                ErrorMessage = ex.Message
            };
        }
    }

    public static async Task<(bool Success, string StagedExePath, string Error)> DownloadUpdateAsync(
        UpdateCheckResult updateInfo,
        IProgress<int>? percentProgress = null,
        CancellationToken ct = default)
    {
        try
        {
            Directory.CreateDirectory(UpdatesStagingFolder);
            string partPath = Path.Combine(UpdatesStagingFolder, "DesktopOrg-Setup.exe.part");
            string finalPath = Path.Combine(UpdatesStagingFolder, "DesktopOrg-Setup.exe");

            if (File.Exists(partPath))
            {
                try { File.Delete(partPath); } catch { }
            }

            using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            downloadClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("DesktopOrg", GetCurrentVersionText()));

            using var resp = await downloadClient.GetAsync(updateInfo.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            long totalBytes = resp.Content.Headers.ContentLength ?? updateInfo.AssetSizeBytes;
            await using (var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int lastPct = -1;
                int read;
                while ((read = await netStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    totalRead += read;
                    if (totalBytes > 0)
                    {
                        int pct = (int)Math.Clamp(totalRead * 100L / totalBytes, 0, 100);
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            percentProgress?.Report(pct);
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(updateInfo.Sha256Hex))
            {
                string downloadedSha = ComputeFileSha256Hex(partPath);
                if (!string.Equals(downloadedSha, updateInfo.Sha256Hex, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(partPath); } catch { }
                    return (false, string.Empty, "Downloaded file SHA-256 did not match GitHub release digest.");
                }
            }

            File.Move(partPath, finalPath, overwrite: true);
            if (updateInfo.AssetUpdatedAtUtc != DateTime.MinValue)
            {
                try { File.SetLastWriteTimeUtc(finalPath, updateInfo.AssetUpdatedAtUtc); } catch { }
            }

            return (true, finalPath, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, string.Empty, ex.Message);
        }
    }

    public static bool LaunchStagedInstaller(string stagedExePath, bool launchMinimizedToTray)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(stagedExePath) || !File.Exists(stagedExePath))
                return false;

            string args = launchMinimizedToTray
                ? "--install --from-updater --tray"
                : "--install --from-updater";

            Process.Start(new ProcessStartInfo
            {
                FileName = stagedExePath,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(stagedExePath) ?? UpdatesStagingFolder,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryParseReleaseVersion(string? tagName, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tagName)) return false;

        string clean = tagName.Trim().TrimStart('v', 'V');
        int dashIdx = clean.IndexOf('-');
        if (dashIdx > 0) clean = clean[..dashIdx];

        var parts = clean.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && int.TryParse(parts[0], out int maj1))
        {
            version = new Version(maj1, 0, 0);
            return true;
        }
        if (parts.Length == 2 && int.TryParse(parts[0], out int maj2) && int.TryParse(parts[1], out int min2))
        {
            version = new Version(maj2, min2, 0);
            return true;
        }
        if (parts.Length >= 3 &&
            int.TryParse(parts[0], out int maj3) &&
            int.TryParse(parts[1], out int min3) &&
            int.TryParse(parts[2], out int bld3))
        {
            version = new Version(maj3, min3, bld3);
            return true;
        }
        return false;
    }

    private static string ComputeFileSha256Hex(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return string.Empty;

        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch
        {
            return string.Empty;
        }
    }
}
