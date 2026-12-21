using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AionDps.Gui.Infrastructure;

public sealed class FracToStarConverter : IValueConverter
{
	public string Mode { get; set; } = "Fill";

	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		double num = ((value is double num2 && !double.IsNaN(num2)) ? Math.Clamp(num2, 0.0, 1.0) : 0.0);
		return new GridLength((Mode == "Rest") ? (1.0 - num) : num, GridUnitType.Star);
	}

	public object ConvertBack(object value, Type t, object p, CultureInfo c)
	{
		throw new NotSupportedException();
	}
}
