using System;
using System.Collections.Generic;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ViewLIB.Models
{
    /// <summary>
    /// Representa um arquivo de componente CAD na árvore de pastas.
    /// </summary>
    public partial class FileItem : ObservableObject
    {
        public string Name { get; }
        public string FullPath { get; }
        public string Extension { get; }

        /// <summary>
        /// Caminho para a miniatura PNG gerada, se existir.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasThumbnail))]
        private string? _thumbnailPath;

        public bool HasThumbnail => ThumbnailPath != null;

        /// <summary>
        /// Indica se o arquivo pode ser aberto diretamente no viewport 3D.
        /// </summary>
        public bool IsViewable { get; }

        public bool IsImage { get; }

        /// <summary>
        /// Indica se o arquivo é um desenho CAD 2D (DWG/DXF).
        /// </summary>
        public bool Is2DFile { get; }

        /// <summary>
        /// Indica se o arquivo é favorito.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(FavoriteIcon))]
        private bool _isFavorite;

        public string FavoriteIcon => IsFavorite ? "⭐" : "☆";

        /// <summary>
        /// Tags associadas ao arquivo.
        /// </summary>
        [ObservableProperty]
        private List<string> _tags = new();

        private static readonly HashSet<string> ViewableExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".glb", ".gltf", ".obj", ".rfa", ".rvt", ".dwg", ".dxf" };

        private static readonly HashSet<string> CadDrawingExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".dwg", ".dxf" };

        private static readonly HashSet<string> KnownExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".glb", ".gltf", ".obj", ".dwg", ".rvt", ".rfa", ".step", ".stp", ".fbx", ".3ds", ".dxf" };

        private static readonly HashSet<string> ImageExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp" };

        public FileItem(string fullPath)
        {
            FullPath = fullPath;
            Name = Path.GetFileName(fullPath);
            Extension = Path.GetExtension(fullPath);
            IsViewable = ViewableExtensions.Contains(Extension);
            IsImage = ImageExtensions.Contains(Extension);
            Is2DFile = CadDrawingExtensions.Contains(Extension);
        }

        public static bool IsSupported(string filePath)
        {
            var ext = Path.GetExtension(filePath);
            return KnownExtensions.Contains(ext) || ImageExtensions.Contains(ext);
        }

        public override string ToString() => Name;
    }
}
