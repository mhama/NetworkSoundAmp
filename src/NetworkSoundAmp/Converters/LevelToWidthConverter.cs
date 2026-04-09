using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace NetworkSoundAmp.Converters;

public class LevelToWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2 &&
            values[0] is float level &&
            values[1] is double maxWidth)
        {
            return Math.Max(0, Math.Min(maxWidth, level * maxWidth));
        }
        return 0.0;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class FloatToPercentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is float f)
            return $"{(int)(f * 100)}%";
        return "0%";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class BoolToMuteTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? "Unmute" : "Mute";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class ChannelStateToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string colorStr;
        if (value is Models.ChannelState state)
        {
            colorStr = state switch
            {
                Models.ChannelState.Receiving => "#4CAF50",
                Models.ChannelState.Connecting => "#FF9800",
                Models.ChannelState.Error => "#F44336",
                Models.ChannelState.Muted => "#9E9E9E",
                _ => "#757575"
            };
        }
        else
        {
            colorStr = "#757575";
        }

        // Return a Brush so it can be used directly as Background
        var converter = new BrushConverter();
        return converter.ConvertFromString(colorStr) ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is bool b && !b;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is bool b && !b;
    }
}
