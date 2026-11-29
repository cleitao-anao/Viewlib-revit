using System.Globalization;
using System.IO;
using System.Numerics;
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

        public bool IsOfflineRfaConverterAvailable => _offlineConverter.IsNativeDllAvailable;

        public string OfflineConverterEngineName => _offlineConverter.EngineName;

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
                ".obj" => LoadObj(filePath),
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
            return GetLegacyCachedModelPath(sourceFilePath);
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

        private static List<RawMeshData>? LoadObj(string filePath)
        {
            try
            {
                var srcPositions = new List<(float X, float Y, float Z)>();
                var srcNormals = new List<(float X, float Y, float Z)>();
                var outPositions = new List<float>();
                var outNormals = new List<float>();
                var outIndices = new List<int>();
                var vertexMap = new Dictionary<(int V, int N), int>();
                Span<int> faceVertices = stackalloc int[64];

                foreach (var rawLine in File.ReadLines(filePath))
                {
                    var line = rawLine.AsSpan().Trim();
                    if (line.IsEmpty || line[0] == '#')
                        continue;

                    if (line.StartsWith("v ") || line.StartsWith("v\t"))
                    {
                        if (TryParseVec3(line[2..], out var v))
                            srcPositions.Add(v);
                    }
                    else if (line.StartsWith("vn ") || line.StartsWith("vn\t"))
                    {
                        if (TryParseVec3(line[3..], out var n))
                            srcNormals.Add(n);
                    }
                    else if (line.StartsWith("f ") || line.StartsWith("f\t"))
                    {
                        var faceSpan = line[2..].Trim();
                        int faceCount = 0;

                        while (!faceSpan.IsEmpty && faceCount < faceVertices.Length)
                        {
                            int spaceIdx = faceSpan.IndexOfAny(' ', '\t');
                            ReadOnlySpan<char> token;
                            if (spaceIdx < 0)
                            {
                                token = faceSpan;
                                faceSpan = ReadOnlySpan<char>.Empty;
                            }
                            else
                            {
                                token = faceSpan[..spaceIdx];
                                faceSpan = faceSpan[(spaceIdx + 1)..].TrimStart();
                            }

                            if (token.IsEmpty)
                                continue;

                            ParseFaceVertex(token, srcPositions.Count, srcNormals.Count, out int vIdx, out int nIdx);
                            if (vIdx < 0 || vIdx >= srcPositions.Count)
                                continue;

                            var key = (vIdx, nIdx);
                            if (!vertexMap.TryGetValue(key, out int outIdx))
                            {
                                outIdx = outPositions.Count / 3;
                                var p = srcPositions[vIdx];
                                outPositions.Add(p.X);
                                outPositions.Add(p.Y);
                                outPositions.Add(p.Z);

                                if (nIdx >= 0 && nIdx < srcNormals.Count)
                                {
                                    var n = srcNormals[nIdx];
                                    outNormals.Add(n.X);
                                    outNormals.Add(n.Y);
                                    outNormals.Add(n.Z);
                                }

                                vertexMap[key] = outIdx;
                            }

                            faceVertices[faceCount++] = outIdx;
                        }

                        // Triangulação em leque (fan triangulation) para polígonos com 3+ vértices
                        for (int i = 1; i + 1 < faceCount; i++)
                        {
                            outIndices.Add(faceVertices[0]);
                            outIndices.Add(faceVertices[i]);
                            outIndices.Add(faceVertices[i + 1]);
                        }
                    }
                }

                if (outPositions.Count == 0 || outIndices.Count == 0)
                    return null;

                float[]? normals = outNormals.Count == outPositions.Count ? outNormals.ToArray() : null;

                return
                [
                    new RawMeshData
                    {
                        Positions = outPositions.ToArray(),
                        Indices = outIndices.ToArray(),
                        Normals = normals
                    }
                ];
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ModelLoaderService.LoadObj] {ex.Message}");
                return null;
            }
        }

        private static bool TryParseVec3(ReadOnlySpan<char> span, out (float X, float Y, float Z) vec)
        {
            vec = default;
            span = span.Trim();

            if (!TryNextFloat(ref span, out float x) ||
                !TryNextFloat(ref span, out float y) ||
                !TryNextFloat(ref span, out float z))
                return false;

            vec = (x, y, z);
            return true;
        }

        private static bool TryNextFloat(ref ReadOnlySpan<char> span, out float value)
        {
            span = span.TrimStart();
            if (span.IsEmpty)
            {
                value = 0f;
                return false;
            }

            int spaceIdx = span.IndexOfAny(' ', '\t');
            ReadOnlySpan<char> token;
            if (spaceIdx < 0)
            {
                token = span;
                span = ReadOnlySpan<char>.Empty;
            }
            else
            {
                token = span[..spaceIdx];
                span = span[(spaceIdx + 1)..];
            }

            return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static void ParseFaceVertex(ReadOnlySpan<char> token, int posCount, int normCount, out int vIdx, out int nIdx)
        {
            vIdx = -1;
            nIdx = -1;

            int firstSlash = token.IndexOf('/');
            ReadOnlySpan<char> vPart = firstSlash < 0 ? token : token[..firstSlash];
            if (int.TryParse(vPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawV))
                vIdx = rawV > 0 ? rawV - 1 : posCount + rawV;

            if (firstSlash >= 0)
            {
                var rest = token[(firstSlash + 1)..];
                int secondSlash = rest.IndexOf('/');
                if (secondSlash >= 0)
                {
                    var nPart = rest[(secondSlash + 1)..];
                    if (!nPart.IsEmpty && int.TryParse(nPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawN))
                        nIdx = rawN > 0 ? rawN - 1 : normCount + rawN;
                }
            }
        }

        private static List<RawMeshData>? LoadGltf(string filePath)
        {
            try
            {
                var modelRoot = ModelRoot.Load(filePath);
                var result = new List<RawMeshData>();

                var meshNodes = modelRoot.LogicalNodes.Where(n => n.Mesh != null).ToList();
                if (meshNodes.Count > 0)
                {
                    foreach (var node in meshNodes)
                    {
                        ExtractMeshPrimitives(node.Mesh!, node.WorldMatrix, result);
                    }
                }
                else
                {
                    foreach (var mesh in modelRoot.LogicalMeshes)
                    {
                        ExtractMeshPrimitives(mesh, Matrix4x4.Identity, result);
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

        private static void ExtractMeshPrimitives(Mesh mesh, Matrix4x4 worldMatrix, List<RawMeshData> result)
        {
            bool hasTransform = worldMatrix != Matrix4x4.Identity;

            foreach (var primitive in mesh.Primitives)
            {
                var posArray = primitive.GetVertexAccessor("POSITION")?.AsVector3Array();
                var idxArray = primitive.GetIndexAccessor()?.AsIndicesArray();
                if (posArray == null || idxArray == null) continue;

                // Posições como float[] (aplicando WorldMatrix do nó glTF)
                var positions = new float[posArray.Count * 3];
                for (int i = 0; i < posArray.Count; i++)
                {
                    var p = hasTransform ? Vector3.Transform(posArray[i], worldMatrix) : posArray[i];
                    positions[i * 3]     = p.X;
                    positions[i * 3 + 1] = p.Y;
                    positions[i * 3 + 2] = p.Z;
                }

                // Índices
                var indices = idxArray.Select(x => (int)x).ToArray();

                // Normais (opcional, rotacionadas pela WorldMatrix quando presente)
                float[]? normals = null;
                var normArray = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
                if (normArray != null)
                {
                    normals = new float[normArray.Count * 3];
                    for (int i = 0; i < normArray.Count; i++)
                    {
                        var n = hasTransform
                            ? Vector3.Normalize(Vector3.TransformNormal(normArray[i], worldMatrix))
                            : normArray[i];
                        normals[i * 3]     = n.X;
                        normals[i * 3 + 1] = n.Y;
                        normals[i * 3 + 2] = n.Z;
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
    }
}
