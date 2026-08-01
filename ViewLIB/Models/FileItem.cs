using System.IO;

namespace ViewLIB.Models
{
    /// <summary>
    /// Representa um arquivo de componente CAD na árvore de pastas.
    /// </summary>
    public class FileItem
    {
        public string Name { get; }
        public string FullPath { get; }
        public string Extension { get; }

        /// <summary>
        /// Caminho para a miniatura PNG gerada, se existir.
        /// </summary>
        public string? ThumbnailPath { get; }

        /// <summary>
        /// Indica se o arquivo pode ser aberto diretamente no viewport 3D.
        /// </summary>
        public bool IsViewable { get; }

        private static readonly HashSet<string> ViewableExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".glb", ".gltf", ".obj" };

        private static readonly HashSet<string> KnownExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".glb", ".gltf", ".obj", ".dwg", ".rvt", ".rfa" };

        public FileItem(string fullPath)
        {
            FullPath = fullPath;
            Name = Path.GetFileName(fullPath);
            Extension = Path.GetExtension(fullPath);
            IsViewable = ViewableExtensions.Contains(Extension);

            // Procura por uma miniatura PNG com mesmo nome base na mesma pasta
            var thumbnailPath = Path.ChangeExtension(fullPath, ".png");
            ThumbnailPath = File.Exists(thumbnailPath) ? thumbnailPath : null;
        }

        public static bool IsSupported(string filePath)
        {
            var ext = Path.GetExtension(filePath);
            return KnownExtensions.Contains(ext);
        }

        public override string ToString() => Name;
    }
}
