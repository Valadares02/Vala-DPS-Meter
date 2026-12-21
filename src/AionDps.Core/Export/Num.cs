using System;
using System.Globalization;

namespace AionDps.Core.Export;

public static class Num
{
	private static readonly CultureInfo C = CultureInfo.InvariantCulture;

	public static string Abbrev(double v)
	{
		if (double.IsNaN(v) || double.IsInfinity(v))
		{
			return "0";
		}
		bool flag = v < 0.0;
		v = Math.Abs(v);
		if (v < 1000.0 && Math.Round(v, MidpointRounding.AwayFromZero) < 1000.0)
		{
			return (flag ? "-" : "") + v.ToString("0", C);
		}
		double num;
		string text;
		if (v >= 1000000000.0)
		{
			num = 1000000000.0;
			text = "B";
		}
		else if (v >= 1000000.0)
		{
			num = 1000000.0;
			text = "M";
		}
		else
		{
			num = 1000.0;
			text = "k";
		}
		double num2 = v / num;
		int num3 = ((num2 < 10.0) ? 2 : ((num2 < 100.0) ? 1 : 0));
		double num4 = Math.Round(num2, num3, MidpointRounding.AwayFromZero);
		if (num3 == 2 && num4 >= 10.0)
		{
			num3 = 1;
			num4 = Math.Round(num2, num3, MidpointRounding.AwayFromZero);
		}
		if (num3 == 1 && num4 >= 100.0)
		{
			num3 = 0;
			num4 = Math.Round(num2, num3, MidpointRounding.AwayFromZero);
		}
		if (num4 >= 1000.0)
		{
			if (text == "k")
			{
				text = "M";
			}
			else
			{
				text = ((text == "M") ? "B" : text);
			}
			num4 = 1.0;
			num3 = 2;
		}
		return (flag ? "-" : "") + num4.ToString(num3 switch
		{
			1 => "0.0", 
			2 => "0.00", 
			_ => "0", 
		}, C) + text;
	}

	public static string Exact(double v)
	{
		return Math.Round(v).ToString("N0", C);
	}

	public static string Pct(double share)
	{
		if (!(share > 0.0) || !(share < 0.05))
		{
			return share.ToString("0.0", C) + "%";
		}
		return "<0.1%";
	}

	public static string Offset(int ms)
	{
		string value = ((ms < 0) ? "-" : "");
		if (ms < 0)
		{
			ms = -ms;
		}
		int num = ms / 100;
		return $"{value}{num / 600}:{num / 10 % 60:00}.{num % 10}";
	}

	public static string Clock(long ms)
	{
		long num = ms / 1000;
		if (num < 3600)
		{
			return $"{num / 60}:{num % 60:00}";
		}
		return $"{num / 3600}:{num % 3600 / 60:00}:{num % 60:00}";
	}

	public static string Dur(long ms)
	{
		double num = (double)ms / 1000.0;
		if (num >= 3600.0)
		{
			return $"{(int)(num / 3600.0)}:{(int)(num % 3600.0 / 60.0):00}:{(int)(num % 60.0):00}";
		}
		if (num >= 60.0)
		{
			return $"{(int)(num / 60.0)}:{(int)(num % 60.0):00}";
		}
		return num.ToString("0.0", C) + "s";
	}
}
