using System;
using System.Collections.Generic;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ViewLIB.Models
{
    /// <summary>
    /// Status de conversão de um arquivo Revit (RFA/RVT) para GLB.
    /// </summary>
    public enum ConversionStatus
    {
        /// <summary>Não aplicável (GLB, OBJ, imagens, etc.).</summary>
        NotApplicable,
        /// <summary>GLB existe no cache local.</summary>
        Converted,
        /// <summary>GLB ainda não foi gerado.</summary>
        Pending,
        /// <summary>Conversão em andamento.</summary>
        Converting,
        /// <summary>Conversão falhou.</summary>
        Error
    }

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

        /// <summary>
        /// Status de conversão para arquivos Revit (RFA/RVT).
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanRenderNow))]
        [NotifyPropertyChangedFor(nameof(StatusIcon))]
        private ConversionStatus _conversionStatus = ConversionStatus.NotApplicable;

        /// <summary>
        /// Mensagem de erro da última tentativa de conversão.
        /// </summary>
        [ObservableProperty]
        private string? _conversionErrorMessage;

        /// <summary>
        /// Versão do Revit extraída nativamente do arquivo (ex: "2024").
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(MetadataSummary))]
        private string? _revitVersion;

        /// <summary>
        /// Categoria extraída do PartAtom (arquivos .rfa).
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(MetadataSummary))]
        private string? _revitCategory;

        /// <summary>
        /// Nome da família extraído do PartAtom.
        /// </summary>
        [ObservableProperty]
        private string? _familyName;

        /// <summary>
        /// Lista de tipos da família extraídos do PartAtom.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(MetadataSummary))]
        private List<string> _familyTypes = new();

        public bool IsRfa => Extension.Equals(".rfa", StringComparison.OrdinalIgnoreCase);

        public bool IsRvt => Extension.Equals(".rvt", StringComparison.OrdinalIgnoreCase);

        public string MetadataSummary
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(RevitVersion))
                    parts.Add($"Revit {RevitVersion}");
                if (!string.IsNullOrWhiteSpace(RevitCategory))
                    parts.Add(RevitCategory);
                if (FamilyTypes.Count > 0)
                    parts.Add($"{FamilyTypes.Count} tipo(s)");
                return string.Join(" • ", parts);
            }
        }

        /// <summary>
        /// Indica se o arquivo é RFA ou RVT (candidato a conversão).
        /// </summary>
        public bool IsConvertible => Extension.Equals(".rfa", StringComparison.OrdinalIgnoreCase) ||
                                     Extension.Equals(".rvt", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Indica se o botão 'Renderizar Agora' deve aparecer.
        /// </summary>
        public bool CanRenderNow => ConversionStatus == ConversionStatus.Pending ||
                                    ConversionStatus == ConversionStatus.Error;

        /// <summary>
        /// Ícone indicador do status de conversão.
        /// </summary>
        public string StatusIcon => ConversionStatus switch
        {
            ConversionStatus.Converted => "✅",
            ConversionStatus.Pending => "⏳",
            ConversionStatus.Converting => "🔄",
            ConversionStatus.Error => "❌",
            _ => ""
        };

        private static readonly HashSet<string> ViewableExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".glb", ".gltf", ".obj", ".rfa", ".rvt" };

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
        }

        public static bool IsSupported(string filePath)
        {
            var ext = Path.GetExtension(filePath);
            return KnownExtensions.Contains(ext) || ImageExtensions.Contains(ext);
        }

        public override string ToString() => Name;
    }
}
