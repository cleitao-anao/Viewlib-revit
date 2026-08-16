using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace ViewLIB.Services
{
    /// <summary>
    /// Converte arquivos DWG para DXF usando o ODA File Converter (gratuito).
    /// Os DXF convertidos são armazenados em cache local.
    /// </summary>
    public class DwgConversionService
    {
        private readonly string _cacheDir;

        public DwgConversionService()
        {
            _cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ViewLIB", "DxfCache");
            if (!Directory.Exists(_cacheDir))
                Directory.CreateDirectory(_cacheDir);
        }

        /// <summary>
        /// Verifica se o ODA File Converter está instalado.
        /// </summary>
        public bool IsConverterInstalled() => FindConverterPath() != null;

        /// <summary>
        /// Converte um arquivo DWG para DXF. Retorna o caminho do DXF no cache.
        /// Se já estiver em cache, retorna imediatamente.
        /// </summary>
        public async Task<string?> ConvertAsync(string dwgPath)
        {
            var cachedDxf = GetCachePath(dwgPath);
            if (File.Exists(cachedDxf))
                return cachedDxf;

            var converterPath = FindConverterPath();
            if (converterPath == null)
                return null;

            // ODA File Converter trabalha com diretórios, não arquivos individuais.
            // Estratégia: copiar o DWG para uma pasta temporária, converter, pegar o resultado.
            var tempInputDir = Path.Combine(_cacheDir, "_tmp_input_" + Guid.NewGuid().ToString("N")[..8]);
            var tempOutputDir = Path.Combine(_cacheDir, "_tmp_output_" + Guid.NewGuid().ToString("N")[..8]);

            try
            {
                Directory.CreateDirectory(tempInputDir);
                Directory.CreateDirectory(tempOutputDir);

                // Copiar o DWG para a pasta temporária
                var tempDwg = Path.Combine(tempInputDir, Path.GetFileName(dwgPath));
                File.Copy(dwgPath, tempDwg, overwrite: true);

                // Executar o ODA File Converter
                // Sintaxe: ODAFileConverter "InputDir" "OutputDir" "OutputVersion" "OutputType" "Recursive" "InputFilter"
                var args = $"\"{tempInputDir}\" \"{tempOutputDir}\" \"ACAD2018\" \"DXF\" \"0\" \"*.dwg\"";

                var psi = new ProcessStartInfo
                {
                    FileName = converterPath,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                var process = Process.Start(psi);
                if (process == null)
                    return null;

                // Aguardar com timeout de 60 segundos
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));

                // Procurar o DXF gerado
                var outputFiles = Directory.GetFiles(tempOutputDir, "*.dxf");
                if (outputFiles.Length > 0)
                {
                    // Mover para o cache com nome definitivo
                    File.Move(outputFiles[0], cachedDxf, overwrite: true);
                    return cachedDxf;
                }

                return null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[DwgConversionService] Erro: {ex.Message}");
                return null;
            }
            finally
            {
                // Limpar pastas temporárias
                try { if (Directory.Exists(tempInputDir)) Directory.Delete(tempInputDir, true); } catch { }
                try { if (Directory.Exists(tempOutputDir)) Directory.Delete(tempOutputDir, true); } catch { }
            }
        }

        /// <summary>
        /// Retorna o caminho esperado do DXF em cache para um dado DWG.
        /// </summary>
        public string GetCachePath(string sourcePath)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sourcePath.ToLowerInvariant()));
            var hashStr = Convert.ToHexString(hash)[..16];
            var baseName = Path.GetFileNameWithoutExtension(sourcePath);
            return Path.Combine(_cacheDir, $"{baseName}_{hashStr}.dxf");
        }

        public void RenameCache(string oldPath, string newPath)
        {
            var oldCachePath = GetCachePath(oldPath);
            var newCachePath = GetCachePath(newPath);

            if (File.Exists(oldCachePath))
            {
                try
                {
                    if (File.Exists(newCachePath)) File.Delete(newCachePath);
                    File.Move(oldCachePath, newCachePath);
                }
                catch { }
            }
        }

        /// <summary>
        /// Verifica se já existe um DXF em cache.
        /// </summary>
        public bool HasCachedDxf(string dwgPath) => File.Exists(GetCachePath(dwgPath));

        /// <summary>
        /// Tenta encontrar o ODA File Converter no sistema.
        /// </summary>
        private static string? FindConverterPath()
        {
            // Procurar nas pastas padrão de instalação
            var searchPaths = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            };

            foreach (var basePath in searchPaths)
            {
                var odaDir = Path.Combine(basePath, "ODA");
                if (!Directory.Exists(odaDir)) continue;

                // Procurar em todas as subpastas do ODA
                try
                {
                    var exePaths = Directory.GetFiles(odaDir, "ODAFileConverter.exe", SearchOption.AllDirectories);
                    if (exePaths.Length > 0)
                        return exePaths.OrderByDescending(f => f).First(); // Pega a versão mais recente
                }
                catch { }
            }

            // Tentar diretamente no Program Files (algumas versões instalam sem subpasta ODA)
            foreach (var basePath in searchPaths)
            {
                try
                {
                    var dirs = Directory.GetDirectories(basePath, "ODAFileConverter*");
                    foreach (var dir in dirs.OrderByDescending(d => d))
                    {
                        var exe = Path.Combine(dir, "ODAFileConverter.exe");
                        if (File.Exists(exe)) return exe;
                    }
                }
                catch { }
            }

            return null;
        }
    }
}
