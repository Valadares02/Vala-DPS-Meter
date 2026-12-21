using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AionDps.Gui.Infrastructure;

public sealed class BoolToCollapsedConverter : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
	{
		bool flag = default;
		int num;
		if (value is bool)
		{
			flag = (bool)value;
			num = 1;
		}
		else
		{
			num = 0;
		}
		bool flag2 = (byte)((uint)num & (flag ? 1u : 0u)) != 0;
		if (parameter as string == "invert")
		{
			flag2 = !flag2;
		}
		return (!flag2) ? Visibility.Collapsed : Visibility.Visible;
	}

	public object ConvertBack(object value, Type t, object p, CultureInfo c)
	{
		throw new NotSupportedException();
	}
}
