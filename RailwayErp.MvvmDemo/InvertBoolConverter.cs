using System.Globalization;

namespace RailwayErp.MvvmDemo;

// Інверсія bool для IsVisible («Фото не додано» тощо)
public class InvertBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
