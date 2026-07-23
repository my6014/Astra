using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Astra.Hud.Converters;

public class PercentToWidthConverter : IValueConverter
{
    public double MaxWidth { get; set; } = 200;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is double percent)
            return Math.Clamp(percent / 100.0 * MaxWidth, 0, MaxWidth);
        return 0.0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
