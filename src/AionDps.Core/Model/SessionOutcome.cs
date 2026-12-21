using System;

namespace AionDps.Core.Model;

public enum SessionOutcome
{
	Unknown = 0,
	Win = 1,
	Lose = 2
}

public static class PvpOutcomeDetector
{
	public const double DefaultApMultiplier = 1.5;

	private readonly record struct GpRule(long MinLoseGp, long WinGp);

	// Base (1.0x) AP thresholds — actual AP is divided by the configured AP multiplier before comparison.
	private readonly record struct ApRule(long MinLoseTotalAp, long WinTotalAp, long MinLoseSingleAp, long WinSingleAp);

	public static double ClampMultiplier(double mult)
	{
		if (double.IsNaN(mult) || double.IsInfinity(mult) || mult <= 0.0)
		{
			return 1.0;
		}
		return Math.Clamp(mult, 0.1, 20.0);
	}

	public static bool IsPvpOutcomeMap(uint mapId)
	{
		return mapId is
			// Dredgions
			300110000u or 300210000u or 300440000u
			// Battlefields & Warfronts
			or 301120000u // Kamar Battlefield
			or 301210000u // Engulfed Ophidan Bridge
			or 301220000u // Iron Wall Warfront
			or 301310000u // Idgel Dome (Runatorium)
			// Origin Aion custom 1v1 / 2v2 / 3v3 arenas
			or 300630000u or 300640000u or 300650000u or 300670000u
			or 300680000u or 300690000u or 300710000u or 300720000u or 300730000u
			// Retail arenas & training grounds
			or 300350000u or 300360000u or 300420000u or 300430000u
			or 300450000u or 300550000u or 300570000u;
	}

	public static bool HasGpRule(uint mapId)
	{
		return TryGetGpRule(mapId, out _);
	}

	public static bool HasApRule(uint mapId)
	{
		return TryGetApRule(mapId, out _);
	}

	private static bool TryGetGpRule(uint mapId, out GpRule rule)
	{
		switch (mapId)
		{
		// Kamar Battlefield, Engulfed Ophidan Bridge, Idgel Dome (Runatorium):
		// Win = 50 GP, Lose = 10 GP
		case 301120000u:
		case 301210000u:
		case 301310000u:
			rule = new GpRule(MinLoseGp: 5L, WinGp: 30L);
			return true;

		// Iron Wall Warfront:
		// Win = 100 GP, Lose = 10 or 20 GP
		case 301220000u:
			rule = new GpRule(MinLoseGp: 5L, WinGp: 50L);
			return true;

		default:
			rule = default;
			return false;
		}
	}

	private static bool TryGetApRule(uint mapId, out ApRule rule)
	{
		switch (mapId)
		{
		// Terath / Chantra / Baranath Dredgion (no GP awarded):
		// Observed at 1.5x AP: Win = ~24,046-24,429 AP (+22k group), Lose = ~14,782-15,112 AP (+14k group)
		// Base 1.0x equivalent: Win ~= 16,000 AP, Lose ~= 10,000 AP
		case 300110000u:
		case 300210000u:
		case 300440000u:
			rule = new ApRule(MinLoseTotalAp: 6500L, WinTotalAp: 12800L, MinLoseSingleAp: 6500L, WinSingleAp: 12000L);
			return true;

		// Kamar Battlefield (fallback when GP is unavailable, e.g. older saved sessions):
		// Observed at 1.5x AP: Win = ~40,247-43,738 AP, Lose = ~15,894 AP
		case 301120000u:
			rule = new ApRule(MinLoseTotalAp: 5000L, WinTotalAp: 18500L, MinLoseSingleAp: 5000L, WinSingleAp: 17000L);
			return true;

		// Idgel Dome / Runatorium (fallback when GP is unavailable):
		// Observed at 1.5x AP: Win = ~29,319-29,391 AP, Lose = ~8,253 AP
		case 301310000u:
			rule = new ApRule(MinLoseTotalAp: 2500L, WinTotalAp: 12000L, MinLoseSingleAp: 2500L, WinSingleAp: 11000L);
			return true;

		// Engulfed Ophidan Bridge (fallback when GP is unavailable):
		// Observed at 1.5x AP: Lose = ~8,535 AP
		case 301210000u:
			rule = new ApRule(MinLoseTotalAp: 2500L, WinTotalAp: 10000L, MinLoseSingleAp: 2500L, WinSingleAp: 9000L);
			return true;

		// Iron Wall Warfront (fallback when GP is unavailable):
		// Observed at 1.5x AP: Win = 70,000 AP
		case 301220000u:
			rule = new ApRule(MinLoseTotalAp: 7000L, WinTotalAp: 33000L, MinLoseSingleAp: 7000L, WinSingleAp: 33000L);
			return true;

		// Origin Aion custom 1v1 / 2v2 / 3v3 arenas (no GP awarded):
		// Observed: Win = 3,200 AP, Lose = 1,200 AP
		case 300630000u:
		case 300640000u:
		case 300650000u:
		case 300670000u:
		case 300680000u:
		case 300690000u:
		case 300710000u:
		case 300730000u:
			rule = new ApRule(MinLoseTotalAp: 500L, WinTotalAp: 1450L, MinLoseSingleAp: 500L, WinSingleAp: 1450L);
			return true;

		default:
			rule = default;
			return false;
		}
	}

	public static SessionOutcome InferFromGp(uint mapId, long gpGained)
	{
		if (gpGained <= 0L || !TryGetGpRule(mapId, out GpRule rule))
		{
			return SessionOutcome.Unknown;
		}
		if (gpGained >= rule.WinGp)
		{
			return SessionOutcome.Win;
		}
		if (gpGained >= rule.MinLoseGp)
		{
			return SessionOutcome.Lose;
		}
		return SessionOutcome.Unknown;
	}

	public static SessionOutcome InferFromSingleApGain(uint mapId, long singleApGain, double apMultiplier = DefaultApMultiplier)
	{
		if (singleApGain <= 0L || !TryGetApRule(mapId, out ApRule rule))
		{
			return SessionOutcome.Unknown;
		}
		double norm = (double)singleApGain / ClampMultiplier(apMultiplier);
		if (norm >= (double)rule.WinSingleAp)
		{
			return SessionOutcome.Win;
		}
		if (norm >= (double)rule.MinLoseSingleAp)
		{
			return SessionOutcome.Lose;
		}
		return SessionOutcome.Unknown;
	}

	public static SessionOutcome Infer(uint mapId, long totalApGained, long maxSingleApGain = 0L, long gpGained = 0L, double apMultiplier = DefaultApMultiplier)
	{
		SessionOutcome fromGp = InferFromGp(mapId, gpGained);
		if (fromGp != SessionOutcome.Unknown)
		{
			return fromGp;
		}
		if (!TryGetApRule(mapId, out ApRule rule))
		{
			return SessionOutcome.Unknown;
		}
		double mult = ClampMultiplier(apMultiplier);
		if (maxSingleApGain > 0L)
		{
			SessionOutcome fromSingle = InferFromSingleApGain(mapId, maxSingleApGain, mult);
			if (fromSingle != SessionOutcome.Unknown)
			{
				return fromSingle;
			}
		}
		double normTotal = (double)totalApGained / mult;
		if (normTotal >= (double)rule.WinTotalAp)
		{
			return SessionOutcome.Win;
		}
		if (normTotal >= (double)rule.MinLoseTotalAp)
		{
			return SessionOutcome.Lose;
		}
		return SessionOutcome.Unknown;
	}
}
