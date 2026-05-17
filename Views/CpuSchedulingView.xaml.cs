using System;
using System.Windows.Controls;
using System.Windows.Data;
using System.Globalization;

namespace SyncCity.Views;

public partial class CpuSchedulingView : UserControl
{
    public CpuSchedulingView()
    {
        InitializeComponent();
    }
}

public class DurationToWidthConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int duration)
        {
            return Math.Max(30, duration * 30.0);
        }
        return 30.0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}

public class ProcessIdToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int id)
        {
            if (id == -999) return "MAL";
            if (id == -2) return "IDLE";
            return id < 0 ? "CS" : $"P{id}";
        }
        return "?";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}

/// <summary>
/// Returns a lighter foreground color for dark Gantt blocks (CS, IDLE) 
/// and dark text for bright process blocks.
/// </summary>
public class GanttForegroundConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int id)
        {
            // CS and IDLE have dark backgrounds — use light text
            if (id < 0) return "#D9F3FF";
        }
        return "#050510"; // Dark text for bright neon process bars
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}
