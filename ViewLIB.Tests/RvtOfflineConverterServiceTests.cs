using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ViewLIB.Services;
using Xunit.Abstractions;

namespace ViewLIB.Tests;

public class RvtOfflineConverterServiceTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _tempDir;
    private readonly string _cacheDir;

    public RvtOfflineConverterServiceTests(ITestOutputHelper output)
    {
        _output = output;
        _tempDir = Path.Combine(Path.GetTempPath(), $"ViewLIB_RvtConvTests_{Guid.NewGuid():N}");
        _cacheDir = Path.Combine(_tempDir, "Cache");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ConvertToGlbAsync_ReturnsFailure_WhenToolIsNotAvailable()
    {
        // Arrange
        string rvtPath = Path.Combine(_tempDir, "model.rvt");
        File.WriteAllBytes(rvtPath, [0x01, 0x02]);
        var service = new RvtOfflineConverterService(Path.Combine(_tempDir, "missing-rvt-gltf.exe"), _cacheDir);

        // Act
        var result = await service.ConvertToGlbAsync(rvtPath);

        // Assert
        Assert.False(service.IsAvailable);
        Assert.False(service.IsNativeDllAvailable);
        Assert.False(result.Success);
        Assert.False(result.WasCanceled);
        Assert.Contains("viewlib_rvt.dll", result.ErrorMessage);
    }

    [Fact]
    public async Task ConvertToGlbAsync_ReturnsCachedGlb_EvenWithoutTool()
    {
        // Arrange
        string rvtPath = Path.Combine(_tempDir, "cached_model.rvt");
        File.WriteAllBytes(rvtPath, [0x10, 0x20, 0x30]);

        string modelsCacheDir = Path.Combine(_cacheDir, "Models");
        Directory.CreateDirectory(modelsCacheDir);
        string hash = RevitMetadataService.ComputeFileHash(rvtPath);
        string cachedGlb = Path.Combine(modelsCacheDir, $"{hash}.glb");
        File.WriteAllBytes(cachedGlb, [0x67, 0x6C, 0x54, 0x46]);

        var service = new RvtOfflineConverterService(Path.Combine(_tempDir, "missing-rvt-gltf.exe"), _cacheDir);

        // Act
        var result = await service.ConvertToGlbAsync(rvtPath, CancellationToken.None);

        // Assert
        Assert.True(result.Success);
        Assert.True(result.FromCache);
        Assert.Equal(cachedGlb, result.GlbPath);
    }

    [Fact]
    public async Task ConvertToGlbAsync_NativeDll_ConvertsRealRvtAndRfaSamples_WhenPresent()
    {
        string samplesDir = @"C:\Users\joaov\Downloads\components";
        var converter = new RvtOfflineConverterService(string.Empty, _cacheDir, allowNativeDll: true);
        if (!converter.IsNativeDllAvailable || !Directory.Exists(samplesDir))
        {
            _output.WriteLine($"Skipping real file sample check (IsNativeDllAvailable={converter.IsNativeDllAvailable}).");
            return;
        }

        _output.WriteLine($"Engine ativa: {converter.EngineName}");
        var loader = new ModelLoaderService(converter);

        var sampleFiles = Directory.GetFiles(samplesDir, "*.*")
            .Where(f => f.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        int convertedCount = 0;
        foreach (var file in sampleFiles)
        {
            var (meshes, err, canceled) = await loader.LoadRvtOfflineAsync(file);
            int totalTris = meshes?.Sum(m => m.Indices.Length / 3) ?? 0;
            _output.WriteLine($"Arquivo: {Path.GetFileName(file)} -> Meshes={meshes?.Count ?? 0}, Triangulos={totalTris}, Erro={err ?? "nenhum"}");
            if (meshes is { Count: > 0 })
            {
                convertedCount++;
            }
        }

        Assert.True(convertedCount > 0, "Pelo menos um arquivo real deve ser convertido com sucesso pela viewlib_rvt.dll.");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch { }
    }
}
