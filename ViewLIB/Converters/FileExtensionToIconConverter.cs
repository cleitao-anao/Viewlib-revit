using System.Globalization;
using System.Windows.Data;

namespace ViewLIB.Converters
{
    /// <summary>
    /// Converte a extensão do arquivo para um emoji de ícone representativo.
    /// </summary>
    [ValueConversion(typeof(string), typeof(string))]
    public class FileExtensionToIconConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value?.ToString()?.ToLowerInvariant() switch
            {
                ".glb"  => "🧊",
                ".gltf" => "🧊",
                ".obj"  => "📐",
                ".dwg"  => "📄",
                ".dxf"  => "📄",
                ".rvt"  => "🏛️",
                ".rfa"  => "🔩",
                ".step" => "⚙️",
                ".stp"  => "⚙️",
                ".fbx"  => "🎬",
                ".3ds"  => "🎬",
                ".jpg"  => "🖼️",
                ".jpeg" => "🖼️",
                ".png"  => "🖼️",
                ".bmp"  => "🖼️",
                _       => "📁"
            };
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
