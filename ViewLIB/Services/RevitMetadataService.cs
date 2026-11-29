using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using OpenMcdf;

namespace ViewLIB.Services;

/// <summary>
/// Informações básicas extraídas do stream <c>BasicFileInfo</c> de arquivos Revit.
/// </summary>
public sealed class RevitBasicInfo
{
    public string? RevitVersion { get; init; }
    public string? Build { get; init; }
    public string? Format { get; init; }
    public bool? IsWorkshared { get; init; }
    public string? Username { get; init; }
    public string RawText { get; init; } = string.Empty;
}

/// <summary>
/// Informações de família extraídas do stream XML <c>PartAtom</c> de arquivos <c>.rfa</c>.
/// </summary>
public sealed class RevitPartAtomInfo
{
    public string? FamilyName { get; init; }
    public string? Category { get; init; }
    public List<string> Types { get; init; } = new();
}

/// <summary>
/// Metadados consolidados e persistidos em cache para um arquivo <c>.rvt</c> ou <c>.rfa</c>.
/// </summary>
public sealed class RevitFileMetadata
{
    public string SourceFilePath { get; set; } = string.Empty;
    public DateTime SourceLastWriteUtc { get; set; }
    public long SourceFileSize { get; set; }
    public DateTime ExtractedAtUtc { get; set; }
    public string? RevitVersion { get; set; }
    public string? Build { get; set; }
    public string? Format { get; set; }
    public string? Category { get; set; }
    public string? FamilyName { get; set; }
    public List<string> FamilyTypes { get; set; } = new();
    public List<string> SuggestedTags { get; set; } = new();
    public string? ThumbnailCachePath { get; set; }
    public bool HasEmbeddedThumbnail { get; set; }
}

/// <summary>
/// Serviço responsável pela leitura nativa de arquivos <c>.rvt</c> e <c>.rfa</c>
/// via container OLE/CFB (<see cref="RootStorage"/>), sem dependência do Autodesk Revit.
/// </summary>
public sealed partial class RevitMetadataService
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] PngIendTrailer = [0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _cacheRootDir;
    private readonly string _metadataCacheDir;
    private readonly string _thumbnailCacheDir;
    private readonly string _logFilePath;

    /// <summary>
    /// Inicializa o serviço utilizando o diretório padrão em <c>%LocalAppData%\ViewLIB\Cache</c>.
    /// </summary>
    public RevitMetadataService()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "Cache"))
    {
    }

    /// <summary>
    /// Inicializa o serviço com um diretório de cache customizado (útil para testes).
    /// </summary>
    public RevitMetadataService(string cacheRootDir)
    {
        if (string.IsNullOrWhiteSpace(cacheRootDir))
            throw new ArgumentException("Cache directory cannot be empty.", nameof(cacheRootDir));

        _cacheRootDir = cacheRootDir;
        _metadataCacheDir = Path.Combine(_cacheRootDir, "Metadata");
        _thumbnailCacheDir = Path.Combine(_cacheRootDir, "Thumbnails");
        _logFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ViewLIB",
            "debug_log.txt");

        Directory.CreateDirectory(_metadataCacheDir);
        Directory.CreateDirectory(_thumbnailCacheDir);
    }

    /// <summary>
    /// Extrai a miniatura PNG embutida no stream <c>RevitPreview4.0</c> de um arquivo <c>.rvt</c> ou <c>.rfa</c>.
    /// </summary>
    public byte[]? ExtractThumbnail(string filePath)
    {
        var streamBytes = TryReadOleStream(filePath, "RevitPreview4.0");
        return ExtractPngFromPreviewBytes(streamBytes, filePath);
    }

    /// <summary>
    /// Extrai informações de versão e formato do stream <c>BasicFileInfo</c>.
    /// </summary>
    public RevitBasicInfo? ExtractBasicInfo(string filePath)
    {
        var streamBytes = TryReadOleStream(filePath, "BasicFileInfo");
        return ParseBasicInfoBytes(streamBytes);
    }

    /// <summary>
    /// Extrai categoria, nome da família e lista de tipos do stream XML <c>PartAtom</c> (comum em arquivos <c>.rfa</c>).
    /// </summary>
    public RevitPartAtomInfo? ExtractPartAtom(string filePath)
    {
        var streamBytes = TryReadOleStream(filePath, "PartAtom");
        return ParsePartAtomBytes(streamBytes, filePath);
    }

    private byte[]? ExtractPngFromPreviewBytes(byte[]? streamBytes, string filePath)
    {
        if (streamBytes == null || streamBytes.Length < PngSignature.Length)
            return null;

        int startIndex = FindSequence(streamBytes, PngSignature, 0);
        if (startIndex < 0)
        {
            LogWarning($"Stream RevitPreview4.0 sem assinatura PNG válida em '{filePath}'.");
            return null;
        }

        int iendIndex = FindSequence(streamBytes, PngIendTrailer, startIndex + PngSignature.Length);
        int length = iendIndex >= 0
            ? (iendIndex + PngIendTrailer.Length) - startIndex
            : streamBytes.Length - startIndex;

        var pngBytes = new byte[length];
        Buffer.BlockCopy(streamBytes, startIndex, pngBytes, 0, length);
        return pngBytes;
    }

    [GeneratedRegex(@"Format\s*:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex FormatFieldRegex();

    [GeneratedRegex(@"(?:Revit\s+)?Build\s*:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex BuildFieldRegex();

    [GeneratedRegex(@"Username\s*:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex UsernameFieldRegex();

    [GeneratedRegex(@"Worksharing\s*:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex WorksharingFieldRegex();

    [GeneratedRegex(@"\b(20\d{2})\b")]
    private static partial Regex RevitYearRegex();

    private static RevitBasicInfo? ParseBasicInfoBytes(byte[]? streamBytes)
    {
        if (streamBytes == null || streamBytes.Length == 0)
            return null;

        string text = DecodeBasicFileInfoText(streamBytes);
        if (string.IsNullOrWhiteSpace(text))
            return null;

        string? format = MatchField(text, FormatFieldRegex());
        string? build = MatchField(text, BuildFieldRegex());
        string? username = MatchField(text, UsernameFieldRegex());
        string? worksharing = MatchField(text, WorksharingFieldRegex());

        string? revitVersion = ExtractYearFromVersionText(format)
                               ?? ExtractYearFromVersionText(build)
                               ?? ExtractYearFromVersionText(text);

        bool? isWorkshared = worksharing != null
            ? !worksharing.Contains("Not enabled", StringComparison.OrdinalIgnoreCase)
            : null;

        return new RevitBasicInfo
        {
            RevitVersion = revitVersion,
            Build = build,
            Format = format,
            IsWorkshared = isWorkshared,
            Username = username,
            RawText = text
        };
    }

    private RevitPartAtomInfo? ParsePartAtomBytes(byte[]? streamBytes, string filePath)
    {
        if (streamBytes == null || streamBytes.Length == 0)
            return null;

        string? xmlText = ExtractXmlPayload(streamBytes);
        if (string.IsNullOrWhiteSpace(xmlText))
            return null;

        try
        {
            var doc = XDocument.Parse(xmlText, LoadOptions.None);
            var root = doc.Root;
            if (root == null)
                return null;

            string? familyName = root.Elements()
                .FirstOrDefault(e => e.Name.LocalName.Equals("title", StringComparison.OrdinalIgnoreCase))
                ?.Value.Trim();

            string? category = root.Descendants()
                .Where(e => e.Name.LocalName.Equals("category", StringComparison.OrdinalIgnoreCase))
                .Select(e =>
                    e.Elements().FirstOrDefault(c => c.Name.LocalName.Equals("term", StringComparison.OrdinalIgnoreCase))?.Value
                    ?? e.Attribute("term")?.Value
                    ?? e.Value)
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))
                ?.Trim();

            if (string.IsNullOrWhiteSpace(category))
            {
                category = root.Descendants()
                    .FirstOrDefault(e => e.Name.LocalName.Equals("family", StringComparison.OrdinalIgnoreCase))
                    ?.Elements()
                    .FirstOrDefault(e => e.Name.LocalName.Equals("category", StringComparison.OrdinalIgnoreCase))
                    ?.Value.Trim();
            }

            var types = new List<string>();
            foreach (var part in root.Descendants().Where(e =>
                         e.Name.LocalName.Equals("part", StringComparison.OrdinalIgnoreCase) ||
                         e.Name.LocalName.Equals("type", StringComparison.OrdinalIgnoreCase)))
            {
                var typeName = part.Elements()
                    .FirstOrDefault(e =>
                        e.Name.LocalName.Equals("title", StringComparison.OrdinalIgnoreCase) ||
                        e.Name.LocalName.Equals("name", StringComparison.OrdinalIgnoreCase))
                    ?.Value.Trim();

                if (string.IsNullOrWhiteSpace(typeName))
                    typeName = part.Attribute("name")?.Value.Trim();

                if (!string.IsNullOrWhiteSpace(typeName) &&
                    !types.Contains(typeName, StringComparer.OrdinalIgnoreCase))
                {
                    types.Add(typeName);
                }
            }

            return new RevitPartAtomInfo
            {
                FamilyName = familyName,
                Category = category,
                Types = types
            };
        }
        catch (Exception ex)
        {
            LogWarning($"Falha ao interpretar XML PartAtom de '{filePath}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Obtém os metadados e a miniatura de um arquivo Revit usando o cache persistente,
    /// ou extrai novamente em background caso o arquivo tenha sido modificado.
    /// </summary>
    public async Task<RevitFileMetadata?> GetOrExtractMetadataAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        return await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            FileInfo info;
            try
            {
                info = new FileInfo(filePath);
            }
            catch (Exception ex)
            {
                LogWarning($"Não foi possível ler informações de '{filePath}': {ex.Message}");
                return null;
            }

            string hash = ComputeFileHash(filePath);
            string metadataPath = Path.Combine(_metadataCacheDir, $"{hash}.json");
            string thumbnailPath = Path.Combine(_thumbnailCacheDir, $"{hash}.png");

            // Verifica cache persistente e invalida por data de modificação / tamanho
            if (File.Exists(metadataPath))
            {
                try
                {
                    var cached = JsonSerializer.Deserialize<RevitFileMetadata>(File.ReadAllText(metadataPath));
                    if (cached != null &&
                        cached.SourceLastWriteUtc == info.LastWriteTimeUtc &&
                        cached.SourceFileSize == info.Length)
                    {
                        if (cached.HasEmbeddedThumbnail && !File.Exists(thumbnailPath))
                            cached.ThumbnailCachePath = null;
                        else if (File.Exists(thumbnailPath))
                            cached.ThumbnailCachePath = thumbnailPath;

                        return cached;
                    }
                }
                catch
                {
                    // Cache corrompido: reextrai normalmente
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Abre o container OLE uma única vez para extrair BasicFileInfo, PartAtom e RevitPreview4.0 (RNF02)
            var (basicInfo, partAtom, pngBytes) = ExtractAllInSinglePass(
                filePath,
                readPartAtom: Path.GetExtension(filePath).Equals(".rfa", StringComparison.OrdinalIgnoreCase));

            string? savedThumbPath = null;
            if (pngBytes is { Length: > 0 })
            {
                try
                {
                    File.WriteAllBytes(thumbnailPath, pngBytes);
                    savedThumbPath = thumbnailPath;
                }
                catch (Exception ex)
                {
                    LogWarning($"Falha ao salvar thumbnail em cache para '{filePath}': {ex.Message}");
                }
            }

            var suggestedTags = BuildSuggestedTags(basicInfo, partAtom);

            var metadata = new RevitFileMetadata
            {
                SourceFilePath = filePath,
                SourceLastWriteUtc = info.LastWriteTimeUtc,
                SourceFileSize = info.Length,
                ExtractedAtUtc = DateTime.UtcNow,
                RevitVersion = basicInfo?.RevitVersion,
                Build = basicInfo?.Build,
                Format = basicInfo?.Format,
                Category = partAtom?.Category,
                FamilyName = partAtom?.FamilyName,
                FamilyTypes = partAtom?.Types ?? new List<string>(),
                SuggestedTags = suggestedTags,
                ThumbnailCachePath = savedThumbPath,
                HasEmbeddedThumbnail = savedThumbPath != null
            };

            try
            {
                File.WriteAllText(metadataPath, JsonSerializer.Serialize(metadata, JsonOptions), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                LogWarning($"Falha ao salvar metadados em cache para '{filePath}': {ex.Message}");
            }

            return metadata;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Atualiza as chaves de cache de metadados e miniatura ao renomear ou mover um arquivo.
    /// </summary>
    public void RenameCache(string oldFilePath, string newFilePath)
    {
        if (string.IsNullOrWhiteSpace(oldFilePath) || string.IsNullOrWhiteSpace(newFilePath))
            return;

        string oldHash = ComputeFileHash(oldFilePath);
        string newHash = ComputeFileHash(newFilePath);

        TryMoveFile(Path.Combine(_metadataCacheDir, $"{oldHash}.json"), Path.Combine(_metadataCacheDir, $"{newHash}.json"));
        TryMoveFile(Path.Combine(_thumbnailCacheDir, $"{oldHash}.png"), Path.Combine(_thumbnailCacheDir, $"{newHash}.png"));
    }

    private static void TryMoveFile(string source, string destination)
    {
        if (!File.Exists(source)) return;
        try
        {
            if (File.Exists(destination)) File.Delete(destination);
            File.Move(source, destination);
        }
        catch { }
    }

    private (RevitBasicInfo? BasicInfo, RevitPartAtomInfo? PartAtom, byte[]? PngBytes) ExtractAllInSinglePass(
        string filePath,
        bool readPartAtom)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var root = RootStorage.Open(fs, StorageModeFlags.LeaveOpen);

            var basicInfo = ParseBasicInfoBytes(ReadStreamBytes(root, "BasicFileInfo"));

            RevitPartAtomInfo? partAtom = null;
            if (readPartAtom)
            {
                partAtom = ParsePartAtomBytes(ReadStreamBytes(root, "PartAtom"), filePath);
            }

            var pngBytes = ExtractPngFromPreviewBytes(ReadStreamBytes(root, "RevitPreview4.0"), filePath);

            return (basicInfo, partAtom, pngBytes);
        }
        catch (Exception ex)
        {
            LogWarning($"Falha ao abrir container OLE de '{filePath}': {ex.Message}");
            return (null, null, null);
        }
    }

    private byte[]? TryReadOleStream(string filePath, string streamName)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var root = RootStorage.Open(fs, StorageModeFlags.LeaveOpen);

            return ReadStreamBytes(root, streamName);
        }
        catch (Exception ex)
        {
            LogWarning($"Falha ao ler stream OLE '{streamName}' de '{filePath}': {ex.Message}");
            return null;
        }
    }

    private static byte[]? ReadStreamBytes(Storage storage, string streamName)
    {
        if (!storage.TryOpenStream(streamName, out var cfStream))
            return null;

        using (cfStream)
        {
            var data = new byte[cfStream.Length];
            int totalRead = 0;
            while (totalRead < data.Length)
            {
                int read = cfStream.Read(data, totalRead, data.Length - totalRead);
                if (read <= 0) break;
                totalRead += read;
            }
            return data;
        }
    }

    private static List<string> BuildSuggestedTags(RevitBasicInfo? basicInfo, RevitPartAtomInfo? partAtom)
    {
        var tags = new List<string>();

        if (!string.IsNullOrWhiteSpace(partAtom?.Category))
            tags.Add(partAtom.Category);

        if (!string.IsNullOrWhiteSpace(basicInfo?.RevitVersion))
            tags.Add($"Revit {basicInfo.RevitVersion}");

        return tags.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string DecodeBasicFileInfoText(byte[] bytes)
    {
        // BasicFileInfo geralmente inicia com um cabeçalho de 4 bytes (tamanho) seguido de UTF-16LE
        int offset = 0;
        if (bytes.Length >= 6 && bytes[4] == 0xFF && bytes[5] == 0xFE)
            offset = 6;
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            offset = 2;

        // Verifica heurística de UTF-16LE (muitos bytes 0x00 em posições ímpares)
        int zeroOddCount = 0;
        int sampleLen = Math.Min(bytes.Length, 128);
        for (int i = offset + 1; i < sampleLen; i += 2)
        {
            if (bytes[i] == 0) zeroOddCount++;
        }

        string decoded = zeroOddCount >= 4
            ? Encoding.Unicode.GetString(bytes, offset, bytes.Length - offset)
            : Encoding.UTF8.GetString(bytes);

        return decoded.Replace("\0", string.Empty).Trim();
    }

    private static string? ExtractXmlPayload(byte[] bytes)
    {
        string utf8 = Encoding.UTF8.GetString(bytes);
        int xmlStart = utf8.IndexOf('<');
        if (xmlStart < 0)
            return null;

        int xmlEnd = utf8.LastIndexOf('>');
        if (xmlEnd <= xmlStart)
            return null;

        return utf8.Substring(xmlStart, xmlEnd - xmlStart + 1);
    }

    private static string? MatchField(string text, Regex regex)
    {
        var match = regex.Match(text);
        if (!match.Success)
            return null;

        var value = match.Groups[1].Value.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string? ExtractYearFromVersionText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var match = RevitYearRegex().Match(value);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static int FindSequence(byte[] buffer, byte[] pattern, int startIndex)
    {
        int index = buffer.AsSpan(startIndex).IndexOf(pattern);
        return index >= 0 ? startIndex + index : -1;
    }

    public static string ComputeFileHash(string filePath)
    {
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(filePath.ToLowerInvariant()));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private void LogWarning(string message)
    {
        Debug.WriteLine($"[RevitMetadataService] {message}");
        try
        {
            var dir = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.AppendAllText(_logFilePath, $"[{DateTime.Now:HH:mm:ss}] [RevitMetadataService] {message}{Environment.NewLine}");
        }
        catch
        {
            // Nunca propagar falha de log
        }
    }
}
