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
            Timeout = TimeSpan.FromSeconds(30)
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ViewLIB-UpdateChecker", "1.0"));
        return client;
    }

    public static async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        try
        {
            using var response = await SharedHttpClient.GetAsync("https://api.github.com/repos/cleitao-anao/Viewlib-revit/releases/latest").ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var tagName = root.GetProperty("tag_name").GetString();
            if (string.IsNullOrEmpty(tagName))
                return null;

            // Remove o 'v' inicial se existir
            var versionString = tagName.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tagName.Substring(1) : tagName;
            if (!Version.TryParse(versionString, out var newVersion))
                return null;

            var currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0, 0);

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
                NewVersion = newVersion.ToString(),
                CurrentVersion = currentVersion.ToString(),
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
        try
        {
            using var response = await SharedHttpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            var canReportProgress = totalBytes != -1 && progress != null;

            var tempPath = Path.Combine(Path.GetTempPath(), "ViewLIB-Setup-latest.exe");

            using var contentStream = await response.Content.ReadAsStreamAsync();
            using var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);

            var buffer = new byte[8192];
            var isMoreToRead = true;
            var totalRead = 0L;

            do
            {
                var read = await contentStream.ReadAsync(buffer, 0, buffer.Length);
                if (read == 0)
                {
                    isMoreToRead = false;
                }
                else
                {
                    await fileStream.WriteAsync(buffer, 0, read);
                    totalRead += read;

                    if (canReportProgress && progress != null)
                    {
                        progress.Report((double)totalRead / totalBytes * 100);
                    }
                }
            } while (isMoreToRead);

            return tempPath;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Erro ao baixar atualização: {ex.Message}");
            return null;
        }
    }
}
