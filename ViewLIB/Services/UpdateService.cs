using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace ViewLIB.Services;

public class UpdateInfo
{
    public string NewVersion { get; set; } = string.Empty;
    public string CurrentVersion { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string ReleasePageUrl { get; set; } = string.Empty;
}

public static class UpdateService
{
    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        var client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ViewLIB-UpdateChecker", "1.0"));
        return client;
    }

    private static Version NormalizeVersion(Version v) =>
        new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

    public static async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var response = await SharedHttpClient.GetAsync(
                "https://api.github.com/repos/cleitao-anao/Viewlib-revit/releases/latest",
                cts.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var tagName = root.GetProperty("tag_name").GetString();
            if (string.IsNullOrEmpty(tagName))
                return null;

            // Remove o 'v' inicial e eventual sufixo pré-release (ex: -beta)
            var versionString = tagName.TrimStart('v', 'V').Split('-')[0];
            if (!Version.TryParse(versionString, out var parsedNewVersion))
                return null;

            var newVersion = NormalizeVersion(parsedNewVersion);
            var rawCurrent = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0, 0);
            var currentVersion = NormalizeVersion(rawCurrent);

            if (newVersion <= currentVersion)
                return null; // Nenhuma atualização disponível

            var body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() : string.Empty;
            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : string.Empty;

            string downloadUrl = string.Empty;
            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var browserUrl = asset.GetProperty("browser_download_url").GetString();
                    if (browserUrl != null && browserUrl.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = browserUrl;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(downloadUrl))
                return null; // Nenhum instalador encontrado

            return new UpdateInfo
            {
                NewVersion = $"{newVersion.Major}.{newVersion.Minor}.{newVersion.Build}",
                CurrentVersion = $"{currentVersion.Major}.{currentVersion.Minor}.{currentVersion.Build}",
                DownloadUrl = downloadUrl,
                ReleaseNotes = body ?? string.Empty,
                ReleasePageUrl = htmlUrl ?? string.Empty
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Erro ao verificar atualizações: {ex.Message}");
            return null;
        }
    }

    public static async Task<string?> DownloadUpdateAsync(string downloadUrl, IProgress<double> progress)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), "ViewLIB-Setup-latest.exe");
        var partPath = tempPath + ".downloading";

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var response = await SharedHttpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            var canReportProgress = totalBytes > 0 && progress != null;

            using (var contentStream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false))
            using (var fileStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true))
            {
                var buffer = new byte[8192];
                var totalRead = 0L;

                while (true)
                {
                    var read = await contentStream.ReadAsync(buffer, cts.Token).ConfigureAwait(false);
                    if (read == 0) break;

                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cts.Token).ConfigureAwait(false);
                    totalRead += read;

                    if (canReportProgress && progress != null)
                    {
                        progress.Report((double)totalRead / totalBytes * 100);
                    }
                }
            }

            if (File.Exists(tempPath)) File.Delete(tempPath);
            File.Move(partPath, tempPath);
            return tempPath;
        }
        catch (Exception ex)
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            Debug.WriteLine($"Erro ao baixar atualização: {ex.Message}");
            return null;
        }
    }
}
