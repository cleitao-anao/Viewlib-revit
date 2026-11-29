using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using OpenMcdf;
using ViewLIB.Services;

namespace ViewLIB.Tests;

public class RevitMetadataServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _cacheDir;
    private readonly RevitMetadataService _service;

    public RevitMetadataServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ViewLIB_MetaTests_{Guid.NewGuid():N}");
        _cacheDir = Path.Combine(_tempDir, "Cache");
        Directory.CreateDirectory(_tempDir);
        _service = new RevitMetadataService(_cacheDir);
    }

    [Fact]
    public void ExtractThumbnail_ExtractsPngFromRevitPreviewStream()
    {
        // Arrange
        string rfaPath = Path.Combine(_tempDir, "sample.rfa");
        byte[] prefix = [0x01, 0x02, 0x03, 0x04, 0x00, 0x00];
        byte[] fakePng =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
        ];
        byte[] trailing = [0xFF, 0xEE, 0xDD];

        using (var cf = new CompoundFile())
        {
            var stream = cf.RootStorage.AddStream("RevitPreview4.0");
            stream.SetData([.. prefix, .. fakePng, .. trailing]);
            cf.Save(rfaPath);
        }

        // Act
        var extracted = _service.ExtractThumbnail(rfaPath);

        // Assert
        Assert.NotNull(extracted);
        Assert.Equal(fakePng, extracted);
    }

    [Fact]
    public void ExtractBasicInfo_ParsesUtf16LeStreamCorrectly()
    {
        // Arrange
        string rvtPath = Path.Combine(_tempDir, "project.rvt");
        string content = "Worksharing: Not enabled\r\nUsername: joao\r\nBuild: 20240501_1515(x64)\r\nFormat: 2024\r\n";
        byte[] utf16 = Encoding.Unicode.GetBytes(content);
        byte[] prefixWithBom = [0x10, 0x00, 0x00, 0x00, 0xFF, 0xFE];

        using (var cf = new CompoundFile())
        {
            var stream = cf.RootStorage.AddStream("BasicFileInfo");
            stream.SetData([.. prefixWithBom, .. utf16]);
            cf.Save(rvtPath);
        }

        // Act
        var info = _service.ExtractBasicInfo(rvtPath);

        // Assert
        Assert.NotNull(info);
        Assert.Equal("2024", info.RevitVersion);
        Assert.Equal("2024", info.Format);
        Assert.Equal("20240501_1515(x64)", info.Build);
        Assert.Equal("joao", info.Username);
        Assert.False(info.IsWorkshared);
    }

    [Fact]
    public void ExtractPartAtom_ParsesCategoryAndTypes()
    {
        // Arrange
        string rfaPath = Path.Combine(_tempDir, "chair.rfa");
        string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <entry xmlns="http://www.w3.org/2005/Atom" xmlns:A="urn:schemas-autodesk-com:partatom">
              <title>Cadeira Escritório</title>
              <category>
                <term>Mobiliário</term>
              </category>
              <A:family>
                <A:part>
                  <title>Tipo Padrão</title>
                </A:part>
                <A:part>
                  <title>Tipo Executivo</title>
                </A:part>
              </A:family>
            </entry>
            """;

        using (var cf = new CompoundFile())
        {
            var stream = cf.RootStorage.AddStream("PartAtom");
            stream.SetData(Encoding.UTF8.GetBytes(xml));
            cf.Save(rfaPath);
        }

        // Act
        var partAtom = _service.ExtractPartAtom(rfaPath);

        // Assert
        Assert.NotNull(partAtom);
        Assert.Equal("Cadeira Escritório", partAtom.FamilyName);
        Assert.Equal("Mobiliário", partAtom.Category);
        Assert.Equal(["Tipo Padrão", "Tipo Executivo"], partAtom.Types);
    }

    [Fact]
    public void ExtractMethods_ReturnNullGracefully_WhenFileIsCorruptOrMissing()
    {
        // Arrange
        string corruptPath = Path.Combine(_tempDir, "corrupt.rvt");
        File.WriteAllBytes(corruptPath, [0x00, 0x01, 0x02, 0x03, 0x04]);
        string missingPath = Path.Combine(_tempDir, "does_not_exist.rfa");

        // Act & Assert
        Assert.Null(_service.ExtractThumbnail(corruptPath));
        Assert.Null(_service.ExtractBasicInfo(corruptPath));
        Assert.Null(_service.ExtractPartAtom(corruptPath));
        Assert.Null(_service.ExtractThumbnail(missingPath));
    }

    [Fact]
    public async Task GetOrExtractMetadataAsync_CachesAndInvalidatesOnFileModification()
    {
        // Arrange
        string rfaPath = Path.Combine(_tempDir, "cached.rfa");
        using (var cf = new CompoundFile())
        {
            cf.RootStorage.AddStream("BasicFileInfo").SetData(Encoding.Unicode.GetBytes("Format: 2023\r\n"));
            cf.Save(rfaPath);
        }

        // Act 1: First extraction
        var first = await _service.GetOrExtractMetadataAsync(rfaPath);
        Assert.NotNull(first);
        Assert.Equal("2023", first.RevitVersion);

        // Act 2: Modify file on disk -> cache must invalidate
        using (var cf = new CompoundFile())
        {
            cf.RootStorage.AddStream("BasicFileInfo").SetData(Encoding.Unicode.GetBytes("Format: 2025\r\n"));
            cf.Save(rfaPath);
        }
        File.SetLastWriteTimeUtc(rfaPath, first.SourceLastWriteUtc.AddMinutes(5));

        var second = await _service.GetOrExtractMetadataAsync(rfaPath);

        // Assert
        Assert.NotNull(second);
        Assert.Equal("2025", second.RevitVersion);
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
