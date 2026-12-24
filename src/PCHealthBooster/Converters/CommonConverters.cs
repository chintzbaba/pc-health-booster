using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PCHealthBooster.Converters;

/// <summary>Visible for true, a non-empty string, a non-empty list or any other object. ConverterParameter=Not inverts it.</summary>
public sealed class VisibleWhenConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var show = value switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            ICollection c => c.Count > 0,
            _ => true
        };
        return show != (parameter as string == "Not") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
