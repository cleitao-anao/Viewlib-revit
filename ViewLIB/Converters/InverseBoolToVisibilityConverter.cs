using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace ViewLIB.Converters
{
    /// <summary>
    /// Converte bool → Visibility de forma invertida (true = Collapsed, false = Visible).
    /// </summary>
    [ValueConversion(typeof(bool), typeof(Visibility))]
    public class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is true ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
