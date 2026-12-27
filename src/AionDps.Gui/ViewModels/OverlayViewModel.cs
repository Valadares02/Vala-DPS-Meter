using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using AionDps.Core.Configuration;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;

namespace AionDps.Gui.ViewModels;

public sealed class OverlayViewModel : Notifier
{
	private readonly Dictionary<uint, ActorRowVm> _pool = new Dictionary<uint, ActorRowVm>(64);

	private string _encLabel = UiMessages.Format("FightLabel", UiMessages.Get("NoFight"));

	private string _summary = "";

	private string _targetLabel = UiMessages.Get("TargetsAll");

	private IReadOnlyList<SummaryRun> _summaryRuns = Array.Empty<SummaryRun>();

	private string _scopeLabel = UiMessages.Get("Everyone");

	private bool _showClientPicker;

	private string _clientLabel = UiMessages.Get("Client");

	private string _status = "";

	private string _toast = "";

	private bool _inCombat;

	private bool _hasStatus;

	private bool _hasToast;

	private bool _hasTargetFilter;

	private bool _viewingHistory;

	private string _encounterTitle = "";

	private string _encounterMeta = "";

	private string _totalsLine = "";

	private bool _fitHeightToRows;

	private int _maximumVisibleRows;

	private bool _compactClassFilter;

	private bool _compactTakenTab = true;

	private string _totalText = "";

	private string _rateText = "";

	private string _durationText = "";

	private string _participantText = "";

	private string _qualityLabel = "";

	private string _qualityTooltip = "";

	private bool _hasQualityNotice;

	private bool _attached;

	private bool _canResetSession;

	private bool _isEmpty = true;

	public bool ShowElyos = MeterDefaults.Flag("ui.ShowFightsElyos");

	public bool ShowAsmodian = MeterDefaults.Flag("ui.ShowFightsAsmodian");

	public bool ShowCommon = MeterDefaults.Flag("ui.ShowFightsCommon");

	public bool ShowElite = MeterDefaults.Flag("ui.ShowFightsElite");

	public bool ShowBoss = MeterDefaults.Flag("ui.ShowFightsBoss");

	private string _encounterSearch = "";

	private bool _showHits = MeterDefaults.Flag("ui.ShowHits");

	private bool _showCrit = MeterDefaults.Flag("ui.ShowCrit");

	private bool _showShare = MeterDefaults.Flag("ui.ShowShare");

	private bool _compactNumbers = MeterDefaults.Flag("ui.CompactNumbers");

	private double _rowHeight;

	private double _fontMain;

	private double _fontSmall;

	private MeterMode _mode;

	private bool _showKd;

	private bool _runView;

	private double _width = MeterDefaults.Number("ui.Width");

	private bool _sortByKd;

	public const long SessionKey = 1000000L;

	public ObservableCollection<ActorRowVm> Actors { get; } = new ObservableCollection<ActorRowVm>();

	public ObservableCollection<ChoiceVm> EncounterChoices { get; } = new ObservableCollection<ChoiceVm>();

	public ObservableCollection<ChoiceVm> TargetChoices { get; } = new ObservableCollection<ChoiceVm>();

	public MeterSnapshot Last { get; private set; } = MeterSnapshot.Empty;

	public string EncounterLabel
	{
		get
		{
			return _encLabel;
		}
		private set
		{
			Set(ref _encLabel, value, "EncounterLabel");
		}
	}

	public string EncounterTitle
	{
		get
		{
			return _encounterTitle;
		}
		private set
		{
			Set(ref _encounterTitle, value, "EncounterTitle");
		}
	}

	public string EncounterMeta
	{
		get
		{
			return _encounterMeta;
		}
		private set
		{
			Set(ref _encounterMeta, value, "EncounterMeta");
		}
	}

	public string TotalsLine
	{
		get
		{
			return _totalsLine;
		}
		private set
		{
			Set(ref _totalsLine, value, "TotalsLine");
		}
	}

	public double FontRate => FontMain + 1.0;

	public double FontAmount => FontMain - 0.5;

	public double FontShare => FontMain - 3.0;

	public double AmountLineHeight => FontAmount + 2.0;

	public double ShareLineHeight => FontShare + 1.0;

	public bool FitHeightToRows
	{
		get
		{
			return _fitHeightToRows;
		}
		set
		{
			if (Set(ref _fitHeightToRows, value, "FitHeightToRows"))
			{
				Raise("MaximumListHeight");
			}
		}
	}

	public int MaximumVisibleRows
	{
		get
		{
			return _maximumVisibleRows;
		}
		set
		{
			if (Set(ref _maximumVisibleRows, Math.Max(1, value), "MaximumVisibleRows"))
			{
				Raise("MaximumListHeight");
			}
		}
	}

	public double MaximumListHeight
	{
		get
		{
			if (!FitHeightToRows)
			{
				return double.PositiveInfinity;
			}
			return RowHeight * (double)MaximumVisibleRows;
		}
	}

	public string ScopeLabel
	{
		get
		{
			return _scopeLabel;
		}
		set
		{
			Set(ref _scopeLabel, value, "ScopeLabel");
		}
	}

	public string BattleFilterLabel
	{
		get
		{
			if (Last.SelectedBossEncounter > 0 && !string.IsNullOrWhiteSpace(Last.SelectedBossName))
			{
				string n = Last.SelectedBossName;
				return (n.Length > 18) ? (n.Substring(0, 17) + "…") : n;
			}
			return (Last.SelectedBattle > 0) ? $"Fight {Last.SelectedBattle}" : "All fights";
		}
	}

	public int FriendlyKills => Last.FriendlyKills;

	public int EnemyKills => Last.EnemyKills;

	public bool HasTeamKills => Last.FriendlyKills > 0 || Last.EnemyKills > 0;

	public Brush FriendlyKillBrush => TeamColors.FriendlyBrush;

	public Brush EnemyKillBrush => TeamColors.EnemyBrush;

	private static readonly SolidColorBrush WinBgBrush = FreezeBrush(Color.FromArgb(45, 34, 197, 94));
	private static readonly SolidColorBrush WinBorderBrush = FreezeBrush(Color.FromArgb(140, 34, 197, 94));
	private static readonly SolidColorBrush WinFgBrush = FreezeBrush(Color.FromRgb(74, 222, 128));
	private static readonly SolidColorBrush LoseBgBrush = FreezeBrush(Color.FromArgb(45, 239, 68, 68));
	private static readonly SolidColorBrush LoseBorderBrush = FreezeBrush(Color.FromArgb(140, 239, 68, 68));
	private static readonly SolidColorBrush LoseFgBrush = FreezeBrush(Color.FromRgb(248, 113, 113));

	private static SolidColorBrush FreezeBrush(Color c)
	{
		SolidColorBrush b = new SolidColorBrush(c);
		b.Freeze();
		return b;
	}

	public bool HasSessionOutcome => Last.SessionOutcome != SessionOutcome.Unknown;

	public string SessionOutcomeText => PvpOutcomeDetector.FormatOutcomeBadge(Last.MapId, Last.SessionOutcome, Last.SessionGpGained);

	public Brush SessionOutcomeBackground => (Last.SessionOutcome == SessionOutcome.Win) ? WinBgBrush : LoseBgBrush;

	public Brush SessionOutcomeBorder => (Last.SessionOutcome == SessionOutcome.Win) ? WinBorderBrush : LoseBorderBrush;

	public Brush SessionOutcomeForeground => (Last.SessionOutcome == SessionOutcome.Win) ? WinFgBrush : LoseFgBrush;

	public bool ShowHudResultRow => !ShowBossTimers && (HasSessionOutcome || HasTeamKills);

	public string ClassFilterLabel
	{
		get
		{
			PlayerClass? classFilter = Last.ClassFilter;
			if (classFilter.HasValue)
			{
				PlayerClass valueOrDefault = classFilter.GetValueOrDefault();
				return UiMessages.ClassName(valueOrDefault, _compactClassFilter);
			}
			return UiMessages.Get(_compactClassFilter ? "AllClassesCompact" : "AllClasses");
		}
	}

	public string ClassFilterTooltip
	{
		get
		{
			PlayerClass? classFilter = Last.ClassFilter;
			if (classFilter.HasValue)
			{
				PlayerClass valueOrDefault = classFilter.GetValueOrDefault();
				return UiMessages.Format("SelectClassFilter", UiMessages.ClassName(valueOrDefault));
			}
			return UiMessages.Get("AllClasses");
		}
	}

	public ImageSource? ClassFilterIcon
	{
		get
		{
			PlayerClass? classFilter = Last.ClassFilter;
			if (classFilter.HasValue)
			{
				PlayerClass valueOrDefault = classFilter.GetValueOrDefault();
				return ActorRowVm.IconFor(valueOrDefault);
			}
			return null;
		}
	}

	public bool HasClassFilter => Last.ClassFilter.HasValue;

	public bool ShowClientPicker
	{
		get
		{
			return _showClientPicker;
		}
		set
		{
			Set(ref _showClientPicker, value, "ShowClientPicker");
		}
	}

	public string ClientLabel
	{
		get
		{
			return _clientLabel;
		}
		set
		{
			Set(ref _clientLabel, value, "ClientLabel");
		}
	}

	public string SummaryText
	{
		get
		{
			return _summary;
		}
		private set
		{
			Set(ref _summary, value, "SummaryText");
		}
	}

	public string TotalText
	{
		get
		{
			return _totalText;
		}
		private set
		{
			Set(ref _totalText, value, "TotalText");
		}
	}

	public string RateText
	{
		get
		{
			return _rateText;
		}
		private set
		{
			Set(ref _rateText, value, "RateText");
		}
	}

	public string DurationText
	{
		get
		{
			return _durationText;
		}
		private set
		{
			Set(ref _durationText, value, "DurationText");
		}
	}

	public string ParticipantText
	{
		get
		{
			return _participantText;
		}
		private set
		{
			Set(ref _participantText, value, "ParticipantText");
		}
	}

	public string ConnectionLabel
	{
		get
		{
			if (Attached)
			{
				string name = Last.SelfName;
				if (!string.IsNullOrWhiteSpace(name) && !string.Equals(name, MeterMeasure.Text("You"), StringComparison.OrdinalIgnoreCase))
				{
					return $"Connected as {name}";
				}
				return UiMessages.Get("ConnectionReady");
			}
			return UiMessages.Get("ConnectionWaiting");
		}
	}

	public string QualityLabel
	{
		get
		{
			return _qualityLabel;
		}
		private set
		{
			Set(ref _qualityLabel, value, "QualityLabel");
		}
	}

	public string QualityTooltip
	{
		get
		{
			return _qualityTooltip;
		}
		private set
		{
			Set(ref _qualityTooltip, value, "QualityTooltip");
		}
	}

	public bool HasQualityNotice
	{
		get
		{
			return _hasQualityNotice;
		}
		private set
		{
			Set(ref _hasQualityNotice, value, "HasQualityNotice");
		}
	}

	public IReadOnlyList<SummaryRun> SummaryRuns
	{
		get
		{
			return _summaryRuns;
		}
		private set
		{
			Set(ref _summaryRuns, value, "SummaryRuns");
		}
	}

	public string TargetLabel
	{
		get
		{
			return _targetLabel;
		}
		private set
		{
			Set(ref _targetLabel, value, "TargetLabel");
		}
	}

	public bool InCombat
	{
		get
		{
			return _inCombat;
		}
		private set
		{
			Set(ref _inCombat, value, "InCombat");
		}
	}

	public bool Attached
	{
		get
		{
			return _attached;
		}
		private set
		{
			Set(ref _attached, value, "Attached");
		}
	}

	public bool HasTargetFilter
	{
		get
		{
			return _hasTargetFilter;
		}
		private set
		{
			Set(ref _hasTargetFilter, value, "HasTargetFilter");
		}
	}

	public bool ViewingHistory
	{
		get
		{
			return _viewingHistory;
		}
		private set
		{
			Set(ref _viewingHistory, value, "ViewingHistory");
		}
	}

	public bool CanResetSession
	{
		get
		{
			return _canResetSession;
		}
		private set
		{
			Set(ref _canResetSession, value, "CanResetSession");
		}
	}

	public string StatusText
	{
		get
		{
			return _status;
		}
		private set
		{
			Set(ref _status, value, "StatusText");
		}
	}

	public bool HasStatus
	{
		get
		{
			return _hasStatus;
		}
		private set
		{
			Set(ref _hasStatus, value, "HasStatus");
		}
	}

	public string ClientHint { get; set; } = "";

	public string ToastText
	{
		get
		{
			return _toast;
		}
		private set
		{
			Set(ref _toast, value, "ToastText");
		}
	}

	public bool HasToast
	{
		get
		{
			return _hasToast;
		}
		private set
		{
			Set(ref _hasToast, value, "HasToast");
		}
	}

	public bool IsEmpty
	{
		get
		{
			return _isEmpty;
		}
		private set
		{
			Set(ref _isEmpty, value, "IsEmpty");
		}
	}

	public int SelectedEncounterKey { get; private set; }

	public uint TargetFilter { get; private set; }

	public bool IsFollowing => Last.Selection == 0;

	public bool CanStopFollowing => Last.EncounterIndex > 0;

	public string FightCategoryLabel
	{
		get
		{
			int num = new bool[5] { ShowElyos, ShowAsmodian, ShowCommon, ShowElite, ShowBoss }.Count((bool v) => v);
			if (num != 5)
			{
				return UiMessages.Format("TargetsCount", num);
			}
			return UiMessages.Get("TargetsAll");
		}
	}

	public MeterMode Mode
	{
		get
		{
			return _mode;
		}
		set
		{
			if (Set(ref _mode, value, "Mode"))
			{
				Raise("DamageMode");
				Raise("HealingMode");
				Raise("DamageTakenMode");
				Raise("CcMode");
				Raise("CcTakenMode");
				Raise("AmountLabel");
				Raise("RateLabel");
				Raise("CritColumnLabel");
				Raise("HitsColumnLabel");
				Raise("EmptyText");
				SortByKd = false;
				SetWidth(_width);
				Update(Last);
			}
		}
	}

	public bool HealingMode
	{
		get
		{
			return _mode == MeterMode.Healing;
		}
		set
		{
			if (value)
			{
				Mode = MeterMode.Healing;
			}
			else if (_mode == MeterMode.Healing)
			{
				Mode = MeterMode.Damage;
			}
		}
	}

	public bool DamageMode => _mode == MeterMode.Damage;

	public bool DamageTakenMode => _mode == MeterMode.DamageTaken;

	public bool CcMode => _mode == MeterMode.Cc;

	public bool CcTakenMode => _mode == MeterMode.CcTaken;

	public string DamageTakenTabLabel => "Damage Taken";

	public string CcTabLabel => "CC Applied";

	public string CcTakenTabLabel => "CC Taken";

	public string AmountLabel => MeterMeasure.AmountLabel(_mode);

	public string RateLabel => MeterMeasure.RateLabel(_mode);

	public string CritColumnLabel => (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken) ? "GS" : UiMessages.Get("Crit2");

	public string HitsColumnLabel => (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken) ? "GS s" : UiMessages.Get("Hits2");

	public string EmptyText => (Last.DummyState == 1)
		? $"Training Dummy ({Math.Max(1, (int)Math.Round(Last.DummyTargetMs / 60000.0))}m) — hit the dummy to start!"
		: _mode switch
		{
			MeterMode.Cc => "No CC applied yet",
			MeterMode.CcTaken => "No CC taken yet",
			MeterMode.Healing => UiMessages.Get("NoHealingRecorded"),
			MeterMode.DamageTaken => UiMessages.Get("NoDamageTakenRecorded"),
			_ => UiMessages.Get("NoDamageRecorded"),
		};

	public bool ShowHits
	{
		get
		{
			return _showHits;
		}
		private set
		{
			Set(ref _showHits, value, "ShowHits");
		}
	}

	public bool ShowCrit
	{
		get
		{
			return _showCrit;
		}
		private set
		{
			Set(ref _showCrit, value, "ShowCrit");
		}
	}

	public bool ShowShare
	{
		get
		{
			return _showShare;
		}
		set
		{
			Set(ref _showShare, value, "ShowShare");
		}
	}

	public bool ShowKd
	{
		get
		{
			return _showKd;
		}
		private set
		{
			Set(ref _showKd, value, "ShowKd");
		}
	}

	public bool SortByKd
	{
		get
		{
			return _sortByKd;
		}
		private set
		{
			Set(ref _sortByKd, value, "SortByKd");
		}
	}

	public double RowHeight
	{
		get
		{
			return _rowHeight;
		}
		private set
		{
			Set(ref _rowHeight, value, "RowHeight");
		}
	}

	public double FontMain
	{
		get
		{
			return _fontMain;
		}
		private set
		{
			Set(ref _fontMain, value, "FontMain");
		}
	}

	public double FontSmall
	{
		get
		{
			return _fontSmall;
		}
		private set
		{
			Set(ref _fontSmall, value, "FontSmall");
		}
	}

	public bool CompactNumbers
	{
		get
		{
			return _compactNumbers;
		}
		set
		{
			if (Set(ref _compactNumbers, value, "CompactNumbers"))
			{
				Update(Last);
			}
		}
	}

	public SolidColorBrush PanelBrush { get; } = new SolidColorBrush(Skins.PanelColor(MeterDefaults.Text("ui.Skin")));

	public int PanelAlpha
	{
		get
		{
			return PanelBrush.Color.A;
		}
		set
		{
			byte b = (byte)Math.Clamp(value, 77, 255);
			if (b != PanelBrush.Color.A)
			{
				Color color = PanelBrush.Color;
				PanelBrush.Color = Color.FromArgb(b, color.R, color.G, color.B);
				Raise("PanelAlpha");
			}
		}
	}

	public OverlayViewModel()
	{
		SetRowSize(MeterDefaults.Int("ui.RowSize"));
		FitHeightToRows = MeterDefaults.Flag("ui.FitHeightToRows");
		MaximumVisibleRows = MeterDefaults.Int("ui.MaximumVisibleRows");
		PanelAlpha = MeterDefaults.Int("ui.PanelAlpha");
		TeamColors.Changed += () => Update(Last);
	}

	public void SetEncounterSearch(string search)
	{
		_encounterSearch = search.Trim();
		SyncEncounters(Last);
	}

	public void RefilterEncounters()
	{
		Raise("FightCategoryLabel");
		SyncEncounters(Last);
	}

	private bool CategoryVisible(FightCategory c)
	{
		return c switch
		{
			FightCategory.PlayerElyos => ShowElyos, 
			FightCategory.PlayerAsmodian => ShowAsmodian, 
			FightCategory.PlayerUnknownSide => ShowElyos || ShowAsmodian, 
			FightCategory.MobCommon => ShowCommon, 
			FightCategory.MobElite => ShowElite, 
			FightCategory.MobBoss => ShowBoss, 
			_ => true, 
		};
	}

	private static string FactionTally(IReadOnlyList<ActorRow> rows)
	{
		int num = 0;
		int num2 = 0;
		foreach (ActorRow row in rows)
		{
			if (row.Race == 1)
			{
				num++;
			}
			else if (row.Race == 0)
			{
				num2++;
			}
		}
		if (num == 0 && num2 == 0)
		{
			return "";
		}
		if (num > 0 && num2 > 0)
		{
			return UiMessages.Format("Symbol79", num, num2);
		}
		if (num <= 0)
		{
			return UiMessages.Format("Symbol81", num2);
		}
		return UiMessages.Format("Symbol80", num);
	}

	public void ToggleKdSort()
	{
		SortByKd = !SortByKd;
		Update(Last);
	}

	public void SetPanelColor(Color rgb)
	{
		Color color = PanelBrush.Color;
		PanelBrush.Color = Color.FromArgb(color.A, rgb.R, rgb.G, rgb.B);
	}

	public void SetRowSize(int size)
	{
		RowHeight = size switch
		{
			0 => 27, 
			2 => 34, 
			_ => 30, 
		};
		FontMain = size switch
		{
			0 => 12, 
			2 => 14, 
			_ => 13, 
		};
		FontSmall = size switch
		{
			0 => 10.5, 
			2 => 12.0, 
			_ => 11.0, 
		};
		Raise("FontRate");
		Raise("FontAmount");
		Raise("FontShare");
		Raise("AmountLineHeight");
		Raise("ShareLineHeight");
		Raise("MaximumListHeight");
	}

	public void SetWidth(double w)
	{
		_width = w;
		_compactClassFilter = w < 380.0;
		_compactTakenTab = w < 580.0;
		Raise("ClassFilterLabel");
		Raise("BattleFilterLabel");
		Raise("FriendlyKills");
		Raise("EnemyKills");
		Raise("HasTeamKills");
		Raise("FriendlyKillBrush");
		Raise("EnemyKillBrush");
		Raise("HasSessionOutcome");
		Raise("SessionOutcomeText");
		Raise("SessionOutcomeBackground");
		Raise("SessionOutcomeBorder");
		Raise("SessionOutcomeForeground");
		Raise("ShowHudResultRow");
		Raise("DamageTakenTabLabel");
		Raise("CcTabLabel");
		Raise("CcTakenTabLabel");
		ShowHits = _mode != MeterMode.Healing && w >= 560.0;
		ShowCrit = _mode != MeterMode.Healing && w >= 500.0;
		ShowKd = _mode == MeterMode.Damage && w >= 640.0 && _runView;
	}

	private static readonly SolidColorBrush DummyArmedBrush = MakeFrozenBrush(Color.FromRgb(251, 191, 36));
	private static readonly SolidColorBrush DummyRunningBrush = MakeFrozenBrush(Color.FromRgb(56, 189, 248));
	private static readonly SolidColorBrush DummyFinishedBrush = MakeFrozenBrush(Color.FromRgb(74, 222, 128));
	private static readonly SolidColorBrush BossTimerNormalBrush = MakeFrozenBrush(Color.FromRgb(248, 250, 252));
	private static readonly SolidColorBrush BossTimerFaintBrush = MakeFrozenBrush(Color.FromRgb(148, 163, 184));
	private static readonly SolidColorBrush BossTimerWarnBrush = MakeFrozenBrush(Color.FromRgb(251, 191, 36));
	private static readonly SolidColorBrush BossTimerDangerBrush = MakeFrozenBrush(Color.FromRgb(248, 113, 113));
	private static readonly SolidColorBrush BossTimerGoodBrush = MakeFrozenBrush(Color.FromRgb(74, 222, 128));
	private static readonly SolidColorBrush BossTimerBehindBrush = MakeFrozenBrush(Color.FromRgb(251, 146, 60));

	private bool _isTransparentMode;

	public void SetTransparentMode(bool on)
	{
		if (_isTransparentMode != on)
		{
			_isTransparentMode = on;
			Raise("ShowNormalBossTimers");
		}
	}

	private static string FormatBossTime(long ms)
	{
		long sec = Math.Max(0L, (ms + 500L) / 1000L);
		return (sec >= 3600L)
			? $"{sec / 3600L}:{(sec % 3600L) / 60L:00}:{sec % 60L:00}"
			: $"{sec / 60L}:{sec % 60L:00}";
	}

	public bool ShowBossTimers => Last.ShowBossTimers;

	public bool ShowNormalBossTimers => Last.ShowBossTimers && !_isTransparentMode;

	public string BossEnrageText => !Last.HasBossEnrage
		? "—"
		: ((Last.BossEnrageRemainingMs <= 0L) ? "ENRAGED" : FormatBossTime(Last.BossEnrageRemainingMs));

	public Brush BossEnrageBrush => !Last.HasBossEnrage
		? BossTimerFaintBrush
		: ((Last.BossEnrageRemainingMs <= 30_000L) ? BossTimerDangerBrush : ((Last.BossEnrageRemainingMs <= 120_000L) ? BossTimerWarnBrush : BossTimerNormalBrush));

	public string BossKillingInText => (Last.BossKillingInMs < 0L) ? "—" : FormatBossTime(Last.BossKillingInMs);

	public Brush BossKillingInBrush
	{
		get
		{
			if (Last.BossKillingInMs < 0L)
			{
				return BossTimerFaintBrush;
			}
			if (Last.HasBossEnrage)
			{
				return (Last.BossEnrageRemainingMs > 0L && Last.BossKillingInMs < Last.BossEnrageRemainingMs) ? BossTimerGoodBrush : BossTimerBehindBrush;
			}
			return BossTimerGoodBrush;
		}
	}

	public string BossTimerTooltip =>
		(Last.HasBossEnrage ? $"Enrage timer: {FormatBossTime(Last.BossEnrageTotalMs)}" : "No timed enrage")
		+ ((Last.BossGroupDps >= 1.0) ? $" · Group DPS: {Fmt(Last.BossGroupDps)}/s" : "");

	public bool IsDummyMode => Last.DummyActive;

	public bool IsDummy1m => Last.DummyActive && Last.DummyTargetMs == 60000L;

	public bool IsDummy3m => Last.DummyActive && Last.DummyTargetMs == 180000L;

	public bool IsDummy5m => Last.DummyActive && Last.DummyTargetMs == 300000L;

	private bool ShowLiveTargetHp => Last.SelectedBossEncounter > 0 || (!Last.DummyActive && Last.Selection >= 0);

	public double TargetHpFrac => ShowLiveTargetHp
		? ((Last.TargetHpPct <= 100) ? (Last.TargetHpPct / 100.0) : 0.0)
		: 1.0;

	public bool HasTargetHpFill => !ShowLiveTargetHp || (Last.TargetHpPct <= 100 && Last.TargetHpPct > 0);

	public string TargetHpTooltip => ShowLiveTargetHp
		? ((Last.TargetHpPct <= 100) ? $"Target HP: {Last.TargetHpPct}%" : "Target HP: —")
		: (Last.DummyActive ? "Training Dummy" : "Session mode");

	public double DummyProgressFrac => (!Last.DummyActive || Last.DummyTargetMs <= 0L)
		? 0.0
		: (Last.DummyState == 3 ? 1.0 : Math.Clamp((double)Last.DummyElapsedMs / (double)Last.DummyTargetMs, 0.0, 1.0));

	public string DummyStatusText => Last.DummyState switch
	{
		1 => "ARMED · Hit dummy to start",
		2 => $"RUNNING · {Num.Dur(Last.DummyElapsedMs)} / {Num.Dur(Last.DummyTargetMs)} (-{Num.Dur(Math.Max(0L, Last.DummyTargetMs - Last.DummyElapsedMs))})",
		3 => $"FINISHED · {Num.Dur(Last.DummyTargetMs)}",
		_ => "",
	};

	public Brush DummyStatusBrush => Last.DummyState switch
	{
		1 => DummyArmedBrush,
		2 => DummyRunningBrush,
		3 => DummyFinishedBrush,
		_ => DummyRunningBrush,
	};

	private static SolidColorBrush MakeFrozenBrush(Color c)
	{
		SolidColorBrush b = new SolidColorBrush(c);
		b.Freeze();
		return b;
	}

	private int _prevDummyState;

	private bool _dummySaveDismissed;

	public bool ShowDummySaveActions => Last.DummyState == 3 && Last.TotalDamage > 0L && !_dummySaveDismissed;

	public void DismissDummySaveActions()
	{
		if (!_dummySaveDismissed)
		{
			_dummySaveDismissed = true;
			Raise("ShowDummySaveActions");
		}
	}

	public void ResetDummySaveActions()
	{
		if (_dummySaveDismissed)
		{
			_dummySaveDismissed = false;
			Raise("ShowDummySaveActions");
		}
	}

	public void SelectEncounter(int key)
	{
		SelectedEncounterKey = key;
		Update(Last);
	}

	public void ShowToast(string text)
	{
		ToastText = text;
		HasToast = !string.IsNullOrEmpty(text);
	}

	public void ClearToast()
	{
		ToastText = "";
		HasToast = false;
	}

	public void Update(MeterSnapshot s)
	{
		DamageQuality damageQuality = s.DamageQuality;
		QualityTooltip = UiMessages.Format("MeasurementQualityDetail", Num.Exact(damageQuality.Confirmed), Num.Exact(damageQuality.Estimated), Num.Exact(damageQuality.Unassigned), Num.Exact(s.UnassignedHealing), Num.Exact(s.Actors.Sum((ActorRow a) => a.EstimatedHealing)), s.PacketsLost, s.EventsUnparsed, s.PacketsTruncated);
		bool flag = s.PacketsLost > 0 || s.EventsUnparsed > 0 || s.PacketsTruncated > 0;
		HasQualityNotice = (HealingMode || !damageQuality.IsCertain) | flag;
		OverlayViewModel overlayViewModel = this;
		string qualityLabel;
		if (HealingMode)
		{
			qualityLabel = ((s.UnassignedHealing > 0) ? UiMessages.Format("UnassignedHealingNotice", Num.Abbrev(s.UnassignedHealing)) : UiMessages.Get("ObservedHealingNotice"));
		}
		else
		{
			qualityLabel = (flag ? UiMessages.Get("IncompleteCaptureNotice") : UiMessages.Format("DamageQualityNotice", Num.Abbrev(damageQuality.Estimated), Num.Abbrev(damageQuality.Unassigned)));
		}
		overlayViewModel.QualityLabel = qualityLabel;
		Last = s;
		ScopeLabel = UiMessages.Get(s.MemberScope switch
		{
			1 => "Alliance", 
			2 => "Party", 
			3 => "Elyos", 
			4 => "Asmodian", 
			_ => "Everyone", 
		});
		Raise("ClassFilterLabel");
		Raise("BattleFilterLabel");
		Raise("FriendlyKills");
		Raise("EnemyKills");
		Raise("HasTeamKills");
		Raise("FriendlyKillBrush");
		Raise("EnemyKillBrush");
		Raise("HasSessionOutcome");
		Raise("SessionOutcomeText");
		Raise("SessionOutcomeBackground");
		Raise("SessionOutcomeBorder");
		Raise("SessionOutcomeForeground");
		Raise("ClassFilterTooltip");
		Raise("ClassFilterIcon");
		Raise("HasClassFilter");
		Raise("IsDummyMode");
		Raise("IsDummy1m");
		Raise("IsDummy3m");
		Raise("IsDummy5m");
		Raise("DummyProgressFrac");
		Raise("TargetHpFrac");
		Raise("HasTargetHpFill");
		Raise("TargetHpTooltip");
		Raise("ShowBossTimers");
		Raise("ShowHudResultRow");
		Raise("ShowNormalBossTimers");
		Raise("BossEnrageText");
		Raise("BossEnrageBrush");
		Raise("BossKillingInText");
		Raise("BossKillingInBrush");
		Raise("BossTimerTooltip");
		if (s.DummyState != 3 && _dummySaveDismissed)
		{
			_dummySaveDismissed = false;
		}
		Raise("DummyStatusText");
		Raise("DummyStatusBrush");
		Raise("ShowDummySaveActions");
		Raise("EmptyText");
		if (_prevDummyState == 2 && s.DummyState == 3)
		{
			ShowToast($"Training Dummy finished! {Fmt(s.RaidDps)} DPS ({Fmt(s.TotalDamage)} total)");
		}
		_prevDummyState = s.DummyState;
		IReadOnlyList<ActorRow> readOnlyList = s.Actors.Where((ActorRow r) => r.Id != 4294901761u).ToArray();
		long durationMs = s.DurationMs;
		long num = s.TotalDamage;
		double v = s.RaidDps;
		string encounterTitle = s.EncounterTitle;
		if (_mode == MeterMode.Healing)
		{
			readOnlyList = (from r in readOnlyList
				where r.Healing > 0 && (r.Kind != "Npc" || r.OwnerId != 0)
				orderby r.Healing descending, r.Id
				select r).ToArray();
			num = readOnlyList.Sum((ActorRow r) => r.Healing);
			v = MeterMeasure.Rate(num, durationMs);
		}
		else if (_mode == MeterMode.DamageTaken)
		{
			readOnlyList = (from r in readOnlyList
				where r.DamageTaken > 0 && (r.Kind != "Npc" || r.OwnerId != 0)
				orderby r.DamageTaken descending, r.Id
				select r).ToArray();
			num = readOnlyList.Sum((ActorRow r) => r.DamageTaken);
			v = MeterMeasure.Rate(num, durationMs);
		}
		else if (_mode == MeterMode.Cc)
		{
			readOnlyList = (from r in readOnlyList
				where r.CcMs > 0 && (r.Kind != "Npc" || r.OwnerId != 0)
				orderby r.CcMs descending, r.CcCount descending, r.Id
				select r).ToArray();
			num = readOnlyList.Sum((ActorRow r) => r.CcMs);
			v = readOnlyList.Sum((ActorRow r) => r.CcCount);
		}
		else if (_mode == MeterMode.CcTaken)
		{
			readOnlyList = (from r in readOnlyList
				where r.CcTakenMs > 0 && (r.Kind != "Npc" || r.OwnerId != 0)
				orderby r.CcTakenMs descending, r.CcTakenCount descending, r.Id
				select r).ToArray();
			num = readOnlyList.Sum((ActorRow r) => r.CcTakenMs);
			v = readOnlyList.Sum((ActorRow r) => r.CcTakenCount);
		}
		else
		{
			readOnlyList = readOnlyList.Where((ActorRow r) => r.Damage > 0 || r.Healing > 0).ToArray();
			if (readOnlyList.Count != s.Actors.Count)
			{
				num = readOnlyList.Sum((ActorRow r) => r.Damage);
				v = ((durationMs > 0) ? ((double)num / ((double)durationMs / 1000.0)) : 0.0);
			}
		}
		ViewingHistory = s.Selection > 0 && !s.InCombat;
		string text;
		if (s.Selection == -1)
		{
			text = UiMessages.Get("AllSession");
		}
		else if (s.Selection == -2)
		{
			text = UiMessages.Get("PvpSession");
		}
		else if (readOnlyList.Count == 0 && num == 0L)
		{
			text = UiMessages.Get("NoFight");
		}
		else if (s.InCombat)
		{
			text = UiMessages.Format("LiveFight", encounterTitle);
		}
		else
		{
			text = ((s.Selection > 0) ? UiMessages.Format("SelectedFight", s.EncounterIndex, encounterTitle) : UiMessages.Format("LastFight", encounterTitle));
		}
		EncounterLabel = UiMessages.Format("FightLabel", text);
		Raise("IsFollowing");
		Raise("CanStopFollowing");
		CanResetSession = s.Selection == -1 || s.Selection == -2;
		_runView = CanResetSession;
		ShowKd = _mode == MeterMode.Damage && _width >= 640.0 && _runView;
		InCombat = s.InCombat;
		Attached = s.Attached;
		Raise("ConnectionLabel");
		bool isCcMode = _mode == MeterMode.Cc || _mode == MeterMode.CcTaken;
		TotalText = ((readOnlyList.Count == 0) ? UiMessages.Get("MetricUnavailable") : (isCcMode ? CcRules.FormatSeconds(num) : Fmt(num)));
		RateText = ((readOnlyList.Count == 0) ? UiMessages.Get("MetricUnavailable") : (isCcMode ? ((long)v).ToString() : Fmt(v)));
		DurationText = s.DummyActive
			? ((s.DummyState == 2) ? $"{Num.Dur(s.DummyElapsedMs)} / {Num.Dur(s.DummyTargetMs)}" : Num.Dur(s.DummyState == 3 ? s.DummyTargetMs : 0L))
			: Num.Dur(durationMs);
		ParticipantText = UiMessages.Format((readOnlyList.Count == 1) ? "PlayerCountOne" : "PlayerCountMany", readOnlyList.Count);
		OverlayViewModel overlayViewModel2 = this;
		string encounterTitle2;
		bool bossLocked = s.SelectedBossEncounter > 0;
		if (s.DummyActive)
		{
			encounterTitle2 = encounterTitle;
		}
		else if (bossLocked)
		{
			string bossLabel = !string.IsNullOrWhiteSpace(s.SelectedBossName) ? s.SelectedBossName : encounterTitle;
			encounterTitle2 = string.IsNullOrWhiteSpace(bossLabel) ? UiMessages.Get("NoFight") : bossLabel;
		}
		else if (CanResetSession)
		{
			string sessionBase = UiMessages.Get((s.Selection == -2) ? "PvpSession" : "AllSession");
			encounterTitle2 = string.IsNullOrWhiteSpace(s.MapName) ? sessionBase : $"{sessionBase} : {s.MapName}";
		}
		else
		{
			encounterTitle2 = (string.IsNullOrWhiteSpace(encounterTitle) ? UiMessages.Get("NoFight") : encounterTitle);
		}
		overlayViewModel2.EncounterTitle = encounterTitle2;
		EncounterMeta = UiMessages.Format("EncounterMeta", UiMessages.Get((CanResetSession && !bossLocked) ? "SessionState" : (s.InCombat ? "LiveState" : "LastEncounterState")), ParticipantText);
		if (isCcMode)
		{
			int totalGs = readOnlyList.Sum((ActorRow r) => (_mode == MeterMode.CcTaken) ? r.GodstoneCcTakenProcs : r.GodstoneCcProcs);
			string ccTag = (_mode == MeterMode.CcTaken) ? "CC Taken" : "CC";
			TotalsLine = (readOnlyList.Count == 0)
				? UiMessages.Get("MetricUnavailable")
				: ((totalGs > 0) ? $"{TotalText} {ccTag} · {RateText} CCs · {totalGs} GS" : $"{TotalText} {ccTag} · {RateText} CCs");
		}
		else
		{
			TotalsLine = UiMessages.Format("TotalsLine", TotalText, RateText, RateLabel);
		}
		IsEmpty = readOnlyList.Count == 0;
		List<SummaryRun> list = new List<SummaryRun>(14);
		if (readOnlyList.Count == 0)
		{
			List<SummaryRun> list2 = list;
			string text2;
			if (_mode != MeterMode.Damage && s.Actors.Count > 0)
			{
				text2 = EmptyText;
			}
			else if (s.Attached)
			{
				text2 = ((s.SelfId != 0) ? UiMessages.Format("Symbol78", s.SelfName) : UiMessages.Get("Ready"));
			}
			else
			{
				text2 = UiMessages.Get("NotAttached");
			}
			list2.Add(new SummaryRun(text2, Strong: false));
		}
		else
		{
			list.Add(new SummaryRun(Num.Dur(durationMs), Strong: false));
			list.Add(new SummaryRun("   ", Strong: false));
			if (isCcMode)
			{
				int totalGs = readOnlyList.Sum((ActorRow r) => (_mode == MeterMode.CcTaken) ? r.GodstoneCcTakenProcs : r.GodstoneCcProcs);
				list.Add(new SummaryRun(CcRules.FormatSeconds(num), Strong: true));
				list.Add(new SummaryRun((_mode == MeterMode.CcTaken) ? " CC Taken" : " CC", Strong: false));
				list.Add(new SummaryRun("   ", Strong: false));
				list.Add(new SummaryRun(((long)v).ToString(), Strong: true));
				list.Add(new SummaryRun(" CCs", Strong: false));
				if (totalGs > 0)
				{
					list.Add(new SummaryRun("   ", Strong: false));
					list.Add(new SummaryRun(totalGs.ToString(), Strong: true));
					list.Add(new SummaryRun(" GS", Strong: false));
				}
			}
			else
			{
				list.Add(new SummaryRun(Fmt(num), Strong: true));
				list.Add(new SummaryRun(MeterMeasure.AmountSuffix(_mode), Strong: false));
				list.Add(new SummaryRun("   ", Strong: false));
				list.Add(new SummaryRun(Fmt(v), Strong: true));
				list.Add(new SummaryRun(MeterMeasure.RateSuffix(_mode), Strong: false));
				if (_mode == MeterMode.Damage && s.TotalHealing > 0)
				{
					list.Add(new SummaryRun("   ", Strong: false));
					list.Add(new SummaryRun(Fmt(s.TotalHealing), Strong: true));
					list.Add(new SummaryRun(MeterMeasure.Text("HealingSuffix"), Strong: false));
				}
			}
			list.Add(new SummaryRun("   ", Strong: false));
			list.Add(new SummaryRun(UiMessages.Format((readOnlyList.Count == 1) ? "PlayerCountOne" : "PlayerCountMany", readOnlyList.Count), Strong: false));
			string text3 = FactionTally(readOnlyList);
			if (text3.Length > 0)
			{
				list.Add(new SummaryRun(text3, Strong: true));
			}
		}
		SummaryRuns = list;
		SummaryText = string.Concat(list.ConvertAll((SummaryRun r) => r.Text));
		HasTargetFilter = false;
		TargetLabel = "";
		if (SortByKd && ShowKd)
		{
			readOnlyList = (from r in readOnlyList
				orderby r.Kills descending, r.Deaths, r.Damage descending
				select r).ToList();
		}
		SyncActors(readOnlyList, targetFiltered: false);
		SyncEncounters(s);
		SyncStatus(s);
	}

	private string Fmt(double v)
	{
		if (!CompactNumbers)
		{
			return Num.Exact(v);
		}
		return Num.Abbrev(v);
	}

	private static string NameOfTarget(MeterSnapshot s, uint id)
	{
		foreach (TargetRow target in s.Targets)
		{
			if (target.Id == id)
			{
				return target.Name;
			}
		}
		return MeterMeasure.Text("Unnamed");
	}

	private static bool IsPvpSnapshot(MeterSnapshot snap, IReadOnlyList<ActorRow> rows)
	{
		if (snap.DummyActive || snap.SelectedBossEncounter > 0)
		{
			return false;
		}
		if (snap.SelectedBattle > 0)
		{
			BattleSummary? b = snap.Battles.FirstOrDefault((BattleSummary x) => x.Index == snap.SelectedBattle);
			if (b != null)
			{
				return b.IsPvp;
			}
		}
		if (snap.EncounterIndex == -2 || PvpOutcomeDetector.IsPvpOutcomeMap(snap.MapId))
		{
			return true;
		}
		if (snap.FriendlyKills > 0 || snap.EnemyKills > 0 || snap.SessionKills > 0 || snap.SessionDeaths > 0)
		{
			return true;
		}
		if (snap.Battles.Any((BattleSummary b) => b.IsPvp))
		{
			return true;
		}
		if (snap.SelfRace <= 1)
		{
			for (int i = 0; i < rows.Count; i++)
			{
				ActorRow r = rows[i];
				if (r.Kind != "Npc" && r.Race <= 1 && r.Race != snap.SelfRace)
				{
					return true;
				}
			}
		}
		return false;
	}

	private void SyncActors(IReadOnlyList<ActorRow> rows, bool targetFiltered)
	{
		long num = 1L;
		long totalForMode = 0L;
		foreach (ActorRow row in rows)
		{
			long amount = _mode switch
			{
				MeterMode.Healing => row.Healing,
				MeterMode.DamageTaken => row.DamageTaken,
				MeterMode.Cc => row.CcMs,
				MeterMode.CcTaken => row.CcTakenMs,
				_ => row.Damage,
			};
			num = Math.Max(num, amount);
			totalForMode += amount;
		}
		bool isPvpView = IsPvpSnapshot(Last, rows);
		bool useTeamColors = Last.MemberScope == 0 && isPvpView;
		for (int num2 = 0; num2 < rows.Count; num2++)
		{
			ActorRow actorRow = rows[num2];
			if (!_pool.TryGetValue(actorRow.Id, out ActorRowVm value2))
			{
				value2 = (_pool[actorRow.Id] = new ActorRowVm());
			}
			value2.Update(actorRow, num2 + 1, num, CompactNumbers, targetFiltered, _mode, Last.DurationMs, totalForMode, useTeamColors);
			if (num2 < Actors.Count)
			{
				if (Actors[num2] != value2)
				{
					int num3 = IndexOfFrom(value2, num2 + 1);
					if (num3 >= 0)
					{
						Actors.Move(num3, num2);
					}
					else
					{
						Actors.Insert(num2, value2);
					}
				}
			}
			else
			{
				Actors.Add(value2);
			}
		}
		while (Actors.Count > rows.Count)
		{
			Actors.RemoveAt(Actors.Count - 1);
		}
		if (_pool.Count <= rows.Count + 512)
		{
			return;
		}
		HashSet<uint> hashSet = new HashSet<uint>(rows.Count);
		foreach (ActorRow row2 in rows)
		{
			hashSet.Add(row2.Id);
		}
		List<uint> list = new List<uint>();
		foreach (uint key in _pool.Keys)
		{
			if (!hashSet.Contains(key))
			{
				list.Add(key);
			}
		}
		foreach (uint item in list)
		{
			_pool.Remove(item);
		}
	}

	private int IndexOfFrom(ActorRowVm vm, int start)
	{
		for (int i = start; i < Actors.Count; i++)
		{
			if (Actors[i] == vm)
			{
				return i;
			}
		}
		return -1;
	}

	private void SyncEncounters(MeterSnapshot s)
	{
		EncounterChoices.Clear();
		EncounterChoices.Add(new ChoiceVm
		{
			Key = -1L,
			Label = UiMessages.Get("AllSession"),
			IsCurrent = (s.Selection == -1)
		});
		EncounterChoices.Add(new ChoiceVm
		{
			Key = -2L,
			Label = UiMessages.Get("PvpSession"),
			IsCurrent = (s.Selection == -2)
		});
		int num = 0;
		foreach (EncounterRow item in s.History)
		{
			bool flag = s.Selection == item.Index;
			if ((flag || CategoryVisible(item.Category)) && (_encounterSearch.Length <= 0 || item.Title.Contains(_encounterSearch, StringComparison.OrdinalIgnoreCase) || item.Index.ToString(CultureInfo.InvariantCulture).Contains(_encounterSearch.TrimStart('#'), StringComparison.OrdinalIgnoreCase)) && (flag || num < 60))
			{
				EncounterChoices.Add(new ChoiceVm
				{
					Key = item.Index,
					Label = UiMessages.Format(item.IsLive ? "LiveFightChoice" : "FightChoice", item.Index, item.Title, Num.Dur(item.DurationMs), Num.Abbrev(item.Damage)),
					IsCurrent = flag
				});
				num++;
			}
		}
		if (s.Sessions.Count <= 1 && (s.Sessions.Count != 1 || s.Sessions[0].IsCurrent))
		{
			return;
		}
		foreach (SessionRow session in s.Sessions)
		{
			string mapPrefix = string.IsNullOrWhiteSpace(session.MapName) ? "" : (session.MapName + " - ");
			EncounterChoices.Add(new ChoiceVm
			{
				Key = 1000000L + (long)session.Index,
				Label = mapPrefix + UiMessages.Format("SessionChoice", session.Index, Num.Dur(session.DurationMs), Num.Abbrev(session.Damage), session.FightCount),
				IsCurrent = session.IsCurrent
			});
		}
	}

	private void SyncStatus(MeterSnapshot s)
	{
		string text = "";
		if (s.ModuleRejected)
		{
			text = UiMessages.Get("MeterModuleVerificationFailed");
		}
		else if (!s.Attached)
		{
			if (ClientHint.Length > 0)
			{
				text = ClientHint;
			}
			else
			{
				text = (s.SourceName.StartsWith("shm:", StringComparison.Ordinal) ? UiMessages.Get("WaitingForTheGame") : UiMessages.Get("SourceFinished"));
			}
		}
		else if (s.PacketsLost > 0)
		{
			text = UiMessages.Format("Symbol82", s.PacketsLost);
		}
		else if (s.KnownEntities == 0 && s.PacketsRead > 0)
		{
			text = UiMessages.Get("AttachedNoEntitiesYet");
		}
		StatusText = text;
		HasStatus = text.Length > 0;
	}

	public ExportFight BuildExportFight(ExportOptions opt, MeterSnapshot? snapshot = null)
	{
		MeterSnapshot snap = snapshot ?? Last;
		return ChatExporter.FromLive(snap, new ExportOptions
		{
			Mode = _mode,
			PlayersOnly = opt.PlayersOnly,
			MaxActors = opt.MaxActors,
			ClassFilter = (opt.ClassFilter ?? snap.ClassFilter),
			Race = opt.Race
		});
	}
}
