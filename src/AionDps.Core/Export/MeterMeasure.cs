using System.Globalization;
using System.Resources;

namespace AionDps.Core.Export;

public static class MeterMeasure
{
	private static readonly ResourceManager Messages = new ResourceManager("AionDps.Core.Export.MeterMessages", typeof(MeterMeasure).Assembly);

	public static string Text(string key)
	{
		return Messages.GetString(key) ?? throw new MissingManifestResourceException(key);
	}

	public static string Format(string key, params object[] values)
	{
		return string.Format(CultureInfo.InvariantCulture, Text(key), values);
	}

	public static string AmountLabel(bool healing)
	{
		return AmountLabel(healing ? MeterMode.Healing : MeterMode.Damage);
	}

	public static string AmountLabel(MeterMode mode)
	{
		if (mode == MeterMode.Cc)
		{
			return "CC";
		}
		if (mode == MeterMode.CcTaken)
		{
			return "CC Taken";
		}
		return Text(mode switch
		{
			MeterMode.Healing => "Healing",
			MeterMode.DamageTaken => "DamageTaken",
			_ => "Damage",
		});
	}

	public static string RateLabel(bool healing)
	{
		return RateLabel(healing ? MeterMode.Healing : MeterMode.Damage);
	}

	public static string RateLabel(MeterMode mode)
	{
		if (mode == MeterMode.Cc || mode == MeterMode.CcTaken)
		{
			return "CCs";
		}
		return Text(mode switch
		{
			MeterMode.Healing => "Hps",
			MeterMode.DamageTaken => "Dtps",
			_ => "Dps",
		});
	}

	public static string AmountSuffix(MeterMode mode)
	{
		if (mode == MeterMode.Cc)
		{
			return " CC";
		}
		if (mode == MeterMode.CcTaken)
		{
			return " CC Taken";
		}
		return Text(mode switch
		{
			MeterMode.Healing => "HealingSuffix",
			MeterMode.DamageTaken => "TakenSuffix",
			_ => "DamageSuffix",
		});
	}

	public static string RateSuffix(MeterMode mode)
	{
		if (mode == MeterMode.Cc || mode == MeterMode.CcTaken)
		{
			return " CCs";
		}
		return Text(mode switch
		{
			MeterMode.Healing => "HpsSuffix",
			MeterMode.DamageTaken => "DtpsSuffix",
			_ => "DpsSuffix",
		});
	}

	public static double Rate(long amount, long durationMs)
	{
		if (durationMs <= 0)
		{
			return 0.0;
		}
		return (double)amount * 1000.0 / (double)durationMs;
	}

	public static double HealingRate(long amount, long durationMs)
	{
		return Rate(amount, durationMs);
	}
}
