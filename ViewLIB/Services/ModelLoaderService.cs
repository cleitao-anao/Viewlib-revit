using System.IO;
using System.Security.Cryptography;
using System.Text;
using SharpGLTF.Schema2;

namespace ViewLIB.Services
{
    /// <summary>
    /// Dados crus de geometria extraídos de um arquivo glTF,
    /// usando apenas tipos do BCL (.NET puro) para evitar conflitos de assembly.
    /// </summary>
    public sealed class RawMeshData
    {
        public float[] Positions { get; init; } = [];   // X,Y,Z x n vértices
        public int[] Indices { get; init; } = [];
        public float[]? Normals { get; init; }          // X,Y,Z x n vértices (nullable)
        public float R { get; init; } = 0.75f;
        public float G { get; init; } = 0.75f;
        public float B { get; init; } = 0.75f;
        public float A { get; init; } = 1.0f;
    }

    /// <summary>
    /// Carrega arquivos glTF/GLB retornando dados geométricos em tipos puros do .NET.
    /// A conversão para tipos HelixToolkit é feita no ViewModel (contexto WPF).
    /// </summary>
    public class ModelLoaderService
    {
        private readonly RvtOfflineConverterService _offlineConverter;

        public ModelLoaderService() : this(new RvtOfflineConverterService())
        {
        }

        public ModelLoaderService(RvtOfflineConverterService offlineConverter)
        {
            _offlineConverter = offlineConverter ?? throw new ArgumentNullException(nameof(offlineConverter));
        }

        public bool IsOfflineRvtConverterAvailable => _offlineConverter.IsAvailable;

        public IReadOnlyList<RawMeshData>? Load(string filePath)
        {
            if (!File.Exists(filePath)) return null;

            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            
            if (ext == ".rfa" || ext == ".rvt")
            {
                var cachedGlb = GetCachedModelPath(filePath);
                if (cachedGlb != null && File.Exists(cachedGlb))
                {
                    return LoadGltf(cachedGlb);
                }
                return null;
            }

            return ext switch
            {
                ".glb" or ".gltf" => LoadGltf(filePath),
                _ => null
            };
        }

        /// <summary>
        /// Converte um arquivo <c>.rvt</c> offline via <c>rvt-gltf</c> (se necessário) e carrega a malha resultante.
        /// </summary>
        public async Task<(IReadOnlyList<RawMeshData>? Meshes, string? ErrorMessage, bool WasCanceled)> LoadRvtOfflineAsync(
            string rvtFilePath,
            CancellationToken cancellationToken = default)
        {
            var conversion = await _offlineConverter.ConvertToGlbAsync(rvtFilePath, cancellationToken).ConfigureAwait(false);
            if (!conversion.Success || string.IsNullOrEmpty(conversion.GlbPath))
            {
                return (null, conversion.ErrorMessage, conversion.WasCanceled);
            }

            var meshes = LoadGltf(conversion.GlbPath);
            if (meshes == null || meshes.Count == 0)
            {
                return (null, "Arquivo GLB gerado não contém geometria válida.", false);
            }

            return (meshes, null, false);
        }

        public string? GetCachedModelPath(string sourceFilePath)
        {
            if (string.IsNullOrEmpty(sourceFilePath)) return null;

            // 1. Prioriza o cache persistente com validação de data/tamanho do conversor nativo
            var validNativeCache = _offlineConverter.GetValidCachedGlbPath(sourceFilePath);
            if (validNativeCache != null)
                return validNativeCache;

            // 2. Fallback para o cache legado gerado pelo Add-in do Revit
            using (var sha256 = SHA256.Create())
            {
                var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(sourceFilePath.ToLowerInvariant()));
                var sb = new StringBuilder();
                foreach (var b in hashBytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                
                string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "ModelCache");
                return Path.Combine(cacheDir, $"{sb.ToString()}.glb");
            }
        }

        /// <summary>
        /// Verifica se existe um modelo GLB em cache para o arquivo de origem.
        /// </summary>
        public bool HasCachedModel(string sourceFilePath)
        {
            var cachePath = GetCachedModelPath(sourceFilePath);
            return cachePath != null && File.Exists(cachePath);
        }

        public void RenameCache(string oldFilePath, string newFilePath)
        {
            _offlineConverter.RenameCache(oldFilePath, newFilePath);

            var oldLegacyPath = GetLegacyCachedModelPath(oldFilePath);
            var newLegacyPath = GetLegacyCachedModelPath(newFilePath);

            if (oldLegacyPath != null && newLegacyPath != null && File.Exists(oldLegacyPath))
            {
                try
                {
                    if (File.Exists(newLegacyPath)) File.Delete(newLegacyPath);
                    File.Move(oldLegacyPath, newLegacyPath);
                }
                catch { }
            }
        }

        private static string? GetLegacyCachedModelPath(string sourceFilePath)
        {
            if (string.IsNullOrEmpty(sourceFilePath)) return null;

            string hash = RevitMetadataService.ComputeFileHash(sourceFilePath);
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViewLIB", "ModelCache");
            return Path.Combine(cacheDir, $"{hash}.glb");
        }

        private static List<RawMeshData>? LoadGltf(string filePath)
        {
            try
            {
                var modelRoot = ModelRoot.Load(filePath);
                var result = new List<RawMeshData>();

                foreach (var mesh in modelRoot.LogicalMeshes)
                {
                    foreach (var primitive in mesh.Primitives)
                    {
                        var posArray = primitive.GetVertexAccessor("POSITION")?.AsVector3Array();
                        var idxArray = primitive.GetIndexAccessor()?.AsIndicesArray();
                        if (posArray == null || idxArray == null) continue;

                        // Posições como float[]
                        var positions = new float[posArray.Count * 3];
                        for (int i = 0; i < posArray.Count; i++)
                        {
                            positions[i * 3]     = posArray[i].X;
                            positions[i * 3 + 1] = posArray[i].Y;
                            positions[i * 3 + 2] = posArray[i].Z;
                        }

                        // Índices
                        var indices = idxArray.Select(x => (int)x).ToArray();

                        // Normais (opcional)
                        float[]? normals = null;
                        var normArray = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
                        if (normArray != null)
                        {
                            normals = new float[normArray.Count * 3];
                            for (int i = 0; i < normArray.Count; i++)
                            {
                                normals[i * 3]     = normArray[i].X;
                                normals[i * 3 + 1] = normArray[i].Y;
                                normals[i * 3 + 2] = normArray[i].Z;
                            }
                        }

                        // Cor base do material
                        float r = 0.75f, g = 0.75f, b = 0.75f, a = 1.0f;
                        var baseColor = primitive.Material?.FindChannel("BaseColor");
                        if (baseColor.HasValue)
                        {
                            var c = baseColor.Value.Color;
                            r = c.X; g = c.Y; b = c.Z; a = c.W;
                        }

                        result.Add(new RawMeshData
                        {
                            Positions = positions,
                            Indices   = indices,
                            Normals   = normals,
                            R = r, G = g, B = b, A = a
                        });
                    }
                }

                return result.Count > 0 ? result : null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ModelLoaderService] {ex.Message}");
                return null;
            }
        }
    }
}
