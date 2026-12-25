using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TehranWidget.Services
{
    public sealed class UpdateInfo
    {
        public Version LatestVersion { get; init; } = new Version(1, 0, 0);
        public string TagName { get; init; } = "v1.0.0";
        public string ReleaseNotes { get; init; } = "";
        public string HtmlUrl { get; init; } = UpdateService.RepoUrl;
        public string? InstallerDownloadUrl { get; init; }
        public string? InstallerAssetName { get; init; }
        public string? ChecksumsUrl { get; init; }
    }

    public sealed class UpdateService
    {
        public const string RepoOwner = "morezaGeek";
        public const string RepoName = "IranClock-DesktopWidget";
        public const string RepoUrl = "https://github.com/" + RepoOwner + "/" + RepoName;
        public const string LatestReleaseApiUrl =
            "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";

        private readonly HttpClient _httpClient;

        public UpdateService()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"IranClockDesktopWidget/{GetCurrentVersion()}");
            _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            _httpClient.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue
            {
                NoCache = true
            };
        }

        public static Version GetCurrentVersion()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string? infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer))
            {
                int plusIdx = infoVer.IndexOf('+');
                if (plusIdx > 0) infoVer = infoVer.Substring(0, plusIdx);
                int dashIdx = infoVer.IndexOf('-');
                if (dashIdx > 0) infoVer = infoVer.Substring(0, dashIdx);
                if (Version.TryParse(infoVer.TrimStart('v', 'V'), out Version? parsed))
                {
                    return NormalizeVersion(parsed);
                }
            }

            Version? asmVer = asm.GetName().Version;
            return asmVer != null ? NormalizeVersion(asmVer) : new Version(1, 0, 0);
        }

        public static string GetCurrentVersionDisplay()
        {
            Version v = GetCurrentVersion();
            return $"v{v.Major}.{v.Minor}.{v.Build}";
        }

        public async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default, Version? overrideCurrentVersion = null)
        {
            Version current = NormalizeVersion(overrideCurrentVersion ?? GetCurrentVersion());
            using HttpResponseMessage resp = await _httpClient.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            if (root.TryGetProperty("draft", out JsonElement draftEl) && draftEl.ValueKind == JsonValueKind.True)
            {
                return null;
            }

            string tagName = root.TryGetProperty("tag_name", out JsonElement tagEl) ? (tagEl.GetString() ?? "") : "";
            string cleanTag = tagName.Trim().TrimStart('v', 'V');
            int dashIdx = cleanTag.IndexOf('-');
            if (dashIdx > 0) cleanTag = cleanTag.Substring(0, dashIdx);

            if (!Version.TryParse(cleanTag, out Version? latestRaw))
            {
                return null;
            }

            Version latest = NormalizeVersion(latestRaw);
            if (latest <= current)
            {
                return null;
            }

            string htmlUrl = root.TryGetProperty("html_url", out JsonElement htmlEl)
                ? (htmlEl.GetString() ?? RepoUrl)
                : RepoUrl;
            string notes = root.TryGetProperty("body", out JsonElement bodyEl)
                ? (bodyEl.GetString() ?? "")
                : "";

            string? setupUrl = null;
            string? setupName = null;
            string? checksumsUrl = null;

            if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out JsonElement nEl) ? (nEl.GetString() ?? "") : "";
                    string dlUrl = asset.TryGetProperty("browser_download_url", out JsonElement uEl) ? (uEl.GetString() ?? "") : "";
                    if (!IsTrustedGitHubUrl(dlUrl)) continue;

                    if (string.Equals(name, "IranClockDesktopWidgetSetup.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        setupUrl = dlUrl;
                        setupName = name;
                    }
                    else if (setupUrl == null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                             name.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        setupUrl = dlUrl;
                        setupName = name;
                    }
                    else if (string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumsUrl = dlUrl;
                    }
                }
            }

            return new UpdateInfo
            {
                LatestVersion = latest,
                TagName = string.IsNullOrWhiteSpace(tagName) ? $"v{latest.Major}.{latest.Minor}.{latest.Build}" : tagName,
                ReleaseNotes = notes,
                HtmlUrl = htmlUrl,
                InstallerDownloadUrl = setupUrl,
                InstallerAssetName = setupName,
                ChecksumsUrl = checksumsUrl
            };
        }

        public async Task<bool> DownloadAndLaunchUpdateAsync(
            UpdateInfo update,
            IProgress<int>? percentProgress = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(update.InstallerDownloadUrl) || !IsTrustedGitHubUrl(update.InstallerDownloadUrl))
            {
                return false;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "IranClockDesktopWidgetUpdate");
            Directory.CreateDirectory(tempDir);
            string installerPath = Path.Combine(tempDir, "IranClockDesktopWidgetSetup.exe");

            using (var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                dlClient.DefaultRequestHeaders.UserAgent.ParseAdd($"IranClockDesktopWidget/{GetCurrentVersion()}");

                using HttpResponseMessage response = await dlClient.GetAsync(
                    update.InstallerDownloadUrl,
                    HttpCompletionOption.ResponseHeadersRead,
                    ct).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength;
                await using Stream src = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using (var dst = new FileStream(installerPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buffer = new byte[81920];
                    long readTotal = 0;
                    int lastReported = -1;
                    int bytesRead;
                    while ((bytesRead = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                    {
                        await dst.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                        readTotal += bytesRead;
                        if (totalBytes.HasValue && totalBytes.Value > 0)
                        {
                            int pct = (int)Math.Min(100, Math.Round((readTotal * 100.0) / totalBytes.Value));
                            if (pct != lastReported)
                            {
                                lastReported = pct;
                                percentProgress?.Report(pct);
                            }
                        }
                    }
                }
                percentProgress?.Report(100);

                if (!string.IsNullOrWhiteSpace(update.ChecksumsUrl) &&
                    !string.IsNullOrWhiteSpace(update.InstallerAssetName) &&
                    IsTrustedGitHubUrl(update.ChecksumsUrl))
                {
                    string sumsText = await dlClient.GetStringAsync(update.ChecksumsUrl, ct).ConfigureAwait(false);
                    string? expectedHash = FindExpectedSha256(sumsText, update.InstallerAssetName);
                    if (!string.IsNullOrWhiteSpace(expectedHash))
                    {
                        await using FileStream verifyStream = File.OpenRead(installerPath);
                        byte[] actualHashBytes = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
                        string actualHash = Convert.ToHexString(actualHashBytes);
                        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException("Downloaded installer SHA-256 verification failed.");
                        }
                    }
                }
            }

            string installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            int currentPid = Environment.ProcessId;
            string args = $"--silent-update --wait-pid {currentPid} --install-dir \"{installDir}\" --relaunch";

            Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = args,
                UseShellExecute = true
            });

            return true;
        }

        private static string? FindExpectedSha256(string sumsText, string fileName)
        {
            string[] lines = sumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                int spaceIdx = line.IndexOfAny(new[] { ' ', '\t' });
                if (spaceIdx <= 0) continue;

                string hash = line.Substring(0, spaceIdx).Trim();
                string namePart = line.Substring(spaceIdx).Trim().TrimStart('*');
                if (string.Equals(namePart, fileName, StringComparison.OrdinalIgnoreCase) && hash.Length == 64)
                {
                    return hash;
                }
            }
            return null;
        }

        private static bool IsTrustedGitHubUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "github.com" ||
                   host.EndsWith(".github.com", StringComparison.Ordinal) ||
                   host.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
        }

        private static Version NormalizeVersion(Version v)
        {
            int major = Math.Max(0, v.Major);
            int minor = Math.Max(0, v.Minor);
            int build = Math.Max(0, v.Build);
            return new Version(major, minor, build);
        }
    }
}
