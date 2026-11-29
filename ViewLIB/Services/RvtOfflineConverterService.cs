using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ViewLIB.Services;

/// <summary>
/// Resultado da conversão offline de um arquivo <c>.rvt</c> via <c>rvt-gltf</c>.
/// </summary>
public sealed class RvtConversionResult
{
    public bool Success { get; init; }
    public string? GlbPath { get; init; }
    public string? ErrorMessage { get; init; }
    public bool WasCanceled { get; init; }
    public bool FromCache { get; init; }
}

internal sealed class GlbCacheMeta
{
    public DateTime SourceLastWriteUtc { get; set; }
    public long SourceFileSize { get; set; }
}

/// <summary>
/// Gerencia a conversão offline de arquivos <c>.rvt</c> para <c>.glb</c>
/// utilizando prioritariamente a biblioteca nativa <c>viewlib_rvt.dll</c> (Rust / BIMCraft, em processo)
/// e, como fallback opcional, o executável externo <c>Tools/rvt-gltf.exe</c> (sem necessidade do Autodesk Revit).
/// </summary>
public sealed class RvtOfflineConverterService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _modelsCacheDir;
    private readonly string _logFilePath;
    private readonly bool _allowNativeDll;

    /// <summary>Caminho esperado para o executável legado <c>rvt-gltf.exe</c> (fallback).</summary>
    public string ToolPath { get; }

    /// <summary>Indica se a DLL nativa <c>viewlib_rvt.dll</c> está carregada em processo.</summary>
    public bool IsNativeDllAvailable => _allowNativeDll && NativeRevitInterop.IsAvailable();

    /// <summary>Indica se o conversor offline (DLL nativa ou executável fallback) está disponível.</summary>
    public bool IsAvailable => IsNativeDllAvailable || (!string.IsNullOrWhiteSpace(ToolPath) && File.Exists(ToolPath));

    /// <summary>Nome do motor offline ativo no momento.</summary>
    public string EngineName => IsNativeDllAvailable
        ? (NativeRevitInterop.GetVersion() ?? "viewlib_rvt.dll (BIMCraft)")
        : (!string.IsNullOrWhiteSpace(ToolPath) && File.Exists(ToolPath) ? Path.GetFileName(ToolPath) : "Indisponível");

    /// <summary>Timeout máximo para conversão de um arquivo <c>.rvt</c> (padrão: 3 minutos).</summary>
    public TimeSpan ConversionTimeout { get; set; } = TimeSpan.FromMinutes(3);

    public RvtOfflineConverterService()
        : this(
            Path.Combine(AppContext.BaseDirectory, "Tools", "rvt-gltf.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "Cache"),
            allowNativeDll: true)
    {
    }

    public RvtOfflineConverterService(string toolPath, string cacheRootDir, bool allowNativeDll = false)
    {
        if (string.IsNullOrWhiteSpace(cacheRootDir))
            throw new ArgumentException("Cache directory cannot be empty.", nameof(cacheRootDir));

        ToolPath = toolPath ?? string.Empty;
        _allowNativeDll = allowNativeDll;
        _modelsCacheDir = Path.Combine(cacheRootDir, "Models");
        _logFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ViewLIB",
            "debug_log.txt");

        Directory.CreateDirectory(_modelsCacheDir);
    }

    /// <summary>
    /// Retorna o caminho do <c>.glb</c> em cache caso exista e seja válido para o arquivo de origem atual.
    /// </summary>
    public string? GetValidCachedGlbPath(string rvtFilePath)
    {
        if (string.IsNullOrWhiteSpace(rvtFilePath) || !File.Exists(rvtFilePath))
            return null;

        try
        {
            var info = new FileInfo(rvtFilePath);
            string hash = RevitMetadataService.ComputeFileHash(rvtFilePath);
            string glbPath = Path.Combine(_modelsCacheDir, $"{hash}.glb");
            string metaPath = Path.Combine(_modelsCacheDir, $"{hash}.meta.json");

            if (!File.Exists(glbPath))
                return null;

            if (File.Exists(metaPath))
            {
                var meta = JsonSerializer.Deserialize<GlbCacheMeta>(File.ReadAllText(metaPath));
                if (meta != null &&
                    (meta.SourceLastWriteUtc != info.LastWriteTimeUtc || meta.SourceFileSize != info.Length))
                {
                    return null;
                }
            }

            return glbPath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Converte um arquivo <c>.rvt</c> para <c>.glb</c> em segundo plano utilizando <c>rvt-gltf.exe</c>.
    /// </summary>
    public async Task<RvtConversionResult> ConvertToGlbAsync(string rvtFilePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rvtFilePath) || !File.Exists(rvtFilePath))
        {
            return new RvtConversionResult
            {
                Success = false,
                ErrorMessage = "Arquivo Revit (.rvt / .rfa) não encontrado."
            };
        }

        // 1. Verificar cache persistente válido
        var cachedGlb = GetValidCachedGlbPath(rvtFilePath);
        if (cachedGlb != null)
        {
            return new RvtConversionResult
            {
                Success = true,
                GlbPath = cachedGlb,
                FromCache = true
            };
        }

        // 2. Verificar disponibilidade do motor offline (DLL nativa ou fallback CLI)
        if (!IsAvailable)
        {
            return new RvtConversionResult
            {
                Success = false,
                ErrorMessage = $"Motor de conversão offline ({NativeRevitInterop.LibraryName} ou Tools/rvt-gltf.exe) não encontrado."
            };
        }

        var sourceInfo = new FileInfo(rvtFilePath);
        string hash = RevitMetadataService.ComputeFileHash(rvtFilePath);
        string finalGlbPath = Path.Combine(_modelsCacheDir, $"{hash}.glb");
        string tempGlbPath = Path.Combine(_modelsCacheDir, $"{hash}.{Guid.NewGuid():N}.tmp.glb");
        string metaPath = Path.Combine(_modelsCacheDir, $"{hash}.meta.json");

        // 3. Caminho preferencial: conversão em processo via viewlib_rvt.dll (Rust / BIMCraft)
        if (IsNativeDllAvailable)
        {
            return await ConvertViaNativeDllAsync(
                rvtFilePath,
                sourceInfo,
                tempGlbPath,
                finalGlbPath,
                metaPath,
                cancellationToken).ConfigureAwait(false);
        }

        // 4. Fallback legado: processo externo rvt-gltf.exe
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ConversionTimeout);

        Process? process = null;
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = ToolPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add(rvtFilePath);
            startInfo.ArgumentList.Add("-o");
            startInfo.ArgumentList.Add(tempGlbPath);

            process = Process.Start(startInfo);
            if (process == null)
            {
                return new RvtConversionResult
                {
                    Success = false,
                    ErrorMessage = "Não foi possível iniciar o processo rvt-gltf."
                };
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);

            string stderr = string.Empty;
            try { stderr = await stderrTask.ConfigureAwait(false); } catch { }
            try { _ = await stdoutTask.ConfigureAwait(false); } catch { }

            if (process.ExitCode != 0 || !File.Exists(tempGlbPath))
            {
                string detail = string.IsNullOrWhiteSpace(stderr)
                    ? $"Código de saída {process.ExitCode}."
                    : stderr.Trim();
                Log($"Falha ao converter '{rvtFilePath}': {detail}");

                return new RvtConversionResult
                {
                    Success = false,
                    ErrorMessage = $"Falha na conversão offline: {detail}"
                };
            }

            if (File.Exists(finalGlbPath))
                File.Delete(finalGlbPath);
            File.Move(tempGlbPath, finalGlbPath);

            var meta = new GlbCacheMeta
            {
                SourceLastWriteUtc = sourceInfo.LastWriteTimeUtc,
                SourceFileSize = sourceInfo.Length
            };
            File.WriteAllText(metaPath, JsonSerializer.Serialize(meta, JsonOptions), Encoding.UTF8);

            return new RvtConversionResult
            {
                Success = true,
                GlbPath = finalGlbPath,
                FromCache = false
            };
        }
        catch (OperationCanceledException)
        {
            TryKillProcess(process);
            bool callerCanceled = cancellationToken.IsCancellationRequested;
            return new RvtConversionResult
            {
                Success = false,
                WasCanceled = callerCanceled,
                ErrorMessage = callerCanceled
                    ? "Conversão cancelada."
                    : $"Conversão excedeu o tempo limite de {ConversionTimeout.TotalMinutes:0} minutos."
            };
        }
        catch (Exception ex)
        {
            TryKillProcess(process);
            Log($"Erro inesperado ao executar rvt-gltf para '{rvtFilePath}': {ex.Message}");
            return new RvtConversionResult
            {
                Success = false,
                ErrorMessage = $"Erro ao converter .rvt: {ex.Message}"
            };
        }
        finally
        {
            process?.Dispose();
            TryDeleteFile(tempGlbPath);
        }
    }

    private async Task<RvtConversionResult> ConvertViaNativeDllAsync(
        string rvtFilePath,
        FileInfo sourceInfo,
        string tempGlbPath,
        string finalGlbPath,
        string metaPath,
        CancellationToken cancellationToken)
    {
        try
        {
            var (code, err) = await Task.Run(
                () => NativeRevitInterop.ConvertToGlb(rvtFilePath, tempGlbPath),
                cancellationToken).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                return new RvtConversionResult
                {
                    Success = false,
                    WasCanceled = true,
                    ErrorMessage = "Conversão cancelada."
                };
            }

            if (code != NativeRevitInterop.ErrOk || !File.Exists(tempGlbPath))
            {
                string detail = string.IsNullOrWhiteSpace(err) ? $"Código de erro {code}." : err;
                Log($"Falha na conversão nativa ({EngineName}) para '{rvtFilePath}': {detail}");
                return new RvtConversionResult
                {
                    Success = false,
                    ErrorMessage = detail
                };
            }

            if (File.Exists(finalGlbPath))
                File.Delete(finalGlbPath);
            File.Move(tempGlbPath, finalGlbPath);

            var meta = new GlbCacheMeta
            {
                SourceLastWriteUtc = sourceInfo.LastWriteTimeUtc,
                SourceFileSize = sourceInfo.Length
            };
            File.WriteAllText(metaPath, JsonSerializer.Serialize(meta, JsonOptions), Encoding.UTF8);

            return new RvtConversionResult
            {
                Success = true,
                GlbPath = finalGlbPath,
                FromCache = false
            };
        }
        catch (OperationCanceledException)
        {
            return new RvtConversionResult
            {
                Success = false,
                WasCanceled = true,
                ErrorMessage = "Conversão cancelada."
            };
        }
        catch (Exception ex)
        {
            Log($"Erro inesperado na conversão nativa para '{rvtFilePath}': {ex.Message}");
            return new RvtConversionResult
            {
                Success = false,
                ErrorMessage = $"Erro ao converter .rvt: {ex.Message}"
            };
        }
        finally
        {
            TryDeleteFile(tempGlbPath);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    /// <summary>
    /// Move o cache (.glb e .meta.json) quando o arquivo de origem é renomeado ou movido.
    /// </summary>
    public void RenameCache(string oldFilePath, string newFilePath)
    {
        if (string.IsNullOrWhiteSpace(oldFilePath) || string.IsNullOrWhiteSpace(newFilePath))
            return;

        string oldHash = RevitMetadataService.ComputeFileHash(oldFilePath);
        string newHash = RevitMetadataService.ComputeFileHash(newFilePath);

        TryMoveFile(Path.Combine(_modelsCacheDir, $"{oldHash}.glb"), Path.Combine(_modelsCacheDir, $"{newHash}.glb"));
        TryMoveFile(Path.Combine(_modelsCacheDir, $"{oldHash}.meta.json"), Path.Combine(_modelsCacheDir, $"{newHash}.meta.json"));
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

    private static void TryKillProcess(Process? process)
    {
        try
        {
            if (process != null && !process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch { }
    }

    private void Log(string message)
    {
        Debug.WriteLine($"[RvtOfflineConverterService] {message}");
        try
        {
            var dir = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.AppendAllText(_logFilePath, $"[{DateTime.Now:HH:mm:ss}] [RvtOfflineConverter] {message}{Environment.NewLine}");
        }
        catch { }
    }
}
