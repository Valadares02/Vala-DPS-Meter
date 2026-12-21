using AionDps.Core.Configuration;

namespace AionDps.Core.Model;

public sealed class MeterOptions
{
	public int IdleGapMs = MeterDefaults.Int("engine.IdleGapMs");

	public int AbandonMs = MeterDefaults.Int("engine.AbandonMs");

	public int DeathGraceMs = MeterDefaults.Int("engine.DeathGraceMs");

	public int BossPhaseWindowMs = MeterDefaults.Int("engine.BossPhaseWindowMs");

	public byte ResetEngageHp = MeterDefaults.Byte("engine.ResetEngageHp");

	public int ResetQuietMs = MeterDefaults.Int("engine.ResetQuietMs");

	public bool IncludeNpcAttackers = MeterDefaults.Flag("engine.IncludeNpcAttackers");

	public bool AttributeSummonsToOwner = MeterDefaults.Flag("engine.AttributeSummonsToOwner");

	public int DotWindowMs = MeterDefaults.Int("engine.DotWindowMs");

	public int HistoryDepth = MeterDefaults.Int("engine.HistoryDepth");

	public bool PlayersOnly = MeterDefaults.Flag("engine.PlayersOnly");

	public bool AutoTargetSelf = MeterDefaults.Flag("engine.AutoTargetSelf");

	public int SessionDepth = MeterDefaults.Int("engine.SessionDepth");

	public bool AutoNewSessionOnMapChange = true;

	public bool IgnoreDamageItems = true;

	public bool PvpSessionsOnly;

	public bool SaveInstanceSessionsOnly;

	public double ApMultiplier = PvpOutcomeDetector.DefaultApMultiplier;
}
