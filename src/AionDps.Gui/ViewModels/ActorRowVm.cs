using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;

namespace AionDps.Gui.ViewModels;

public sealed class ActorRowVm : Notifier
{
	private string _qualityTooltip = "";

	private string _qualityDetail = "";

	private bool _hasQualityDetail;

	private static readonly Dictionary<PlayerClass, Brush> ClassBrushes = MakeClasses();

	private static readonly Brush NoClass = new SolidColorBrush(Color.FromArgb(85, 136, 146, 160));

	private string _name = "";

	private string _rank = "";

	private string _total = "";

	private string _dps = "";

	private string _share = "";

	private string _crit = "";

	private string _hits = "";

	private string _kd = "";

	private string _classTag = "";

	private Brush _classBrush = NoClass;

	private Brush _rowBarBrush = NoClass;

	private double _rowBarOpacity = 0.12;

	private Brush _teamStripeBrush = Brushes.Transparent;

	private bool _hasClass;

	private ImageSource? _classIcon;

	private static readonly Dictionary<PlayerClass, ImageSource> ClassIcons = new Dictionary<PlayerClass, ImageSource>();

	private double _barFrac;

	private Brush _bar = RankBrushes[^1];

	private bool _isSelf;

	private bool _isPet;

	private bool _expanded;

	private bool _detailsOpen;

	private string _className = "";

	private bool _timelineTruncated;

	public const int TimelinePageSize = 100;

	public const int TimelineMaxLoaded = 300;

	private IReadOnlyList<TimelineRow> _fullTimeline = Array.Empty<TimelineRow>();

	private int _timelineStart;

	private int _timelineEnd;

	private bool _timelineWindowInitialized;

	private uint? _selectedCounterpartId;

	private string _selectedCounterpartName = "";

	private ImageSource? _selectedCounterpartIcon;

	private string _selectedCounterpartSummary = "";

	private IReadOnlyList<CounterpartRow> _lastCounterparts = Array.Empty<CounterpartRow>();

	private bool _lastCompact;

	private bool _lastTargetFiltered;

	private MeterMode _mode;

	public string QualityDetail
	{
		get
		{
			return _qualityDetail;
		}
		private set
		{
			Set(ref _qualityDetail, value, "QualityDetail");
		}
	}

	public bool HasQualityDetail
	{
		get
		{
			return _hasQualityDetail;
		}
		private set
		{
			Set(ref _hasQualityDetail, value, "HasQualityDetail");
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

	private static SolidColorBrush[] RankBrushes => Skins.RankBrushes;

	public uint Id { get; private set; }

	public string DisplayName
	{
		get
		{
			return _name;
		}
		set
		{
			Set(ref _name, value, "DisplayName");
		}
	}

	public string RankText
	{
		get
		{
			return _rank;
		}
		set
		{
			Set(ref _rank, value, "RankText");
		}
	}

	public string TotalText
	{
		get
		{
			return _total;
		}
		set
		{
			Set(ref _total, value, "TotalText");
		}
	}

	public string DpsText
	{
		get
		{
			return _dps;
		}
		set
		{
			Set(ref _dps, value, "DpsText");
		}
	}

	public string ShareText
	{
		get
		{
			return _share;
		}
		set
		{
			Set(ref _share, value, "ShareText");
		}
	}

	public string CritText
	{
		get
		{
			return _crit;
		}
		set
		{
			Set(ref _crit, value, "CritText");
		}
	}

	public string HitsText
	{
		get
		{
			return _hits;
		}
		set
		{
			Set(ref _hits, value, "HitsText");
		}
	}

	public string KdText
	{
		get
		{
			return _kd;
		}
		set
		{
			Set(ref _kd, value, "KdText");
		}
	}

	public double BarFrac
	{
		get
		{
			return _barFrac;
		}
		set
		{
			Set(ref _barFrac, value, "BarFrac");
		}
	}

	public Brush BarBrush
	{
		get
		{
			return _bar;
		}
		set
		{
			Set(ref _bar, value, "BarBrush");
		}
	}

	public bool IsSelf
	{
		get
		{
			return _isSelf;
		}
		set
		{
			Set(ref _isSelf, value, "IsSelf");
		}
	}

	public string ClassName
	{
		get
		{
			return _className;
		}
		private set
		{
			Set(ref _className, value, "ClassName");
		}
	}

	public string ClassTag
	{
		get
		{
			return _classTag;
		}
		set
		{
			Set(ref _classTag, value, "ClassTag");
		}
	}

	public Brush ClassBrush
	{
		get
		{
			return _classBrush;
		}
		set
		{
			Set(ref _classBrush, value, "ClassBrush");
		}
	}

	public Brush RowBarBrush
	{
		get
		{
			return _rowBarBrush;
		}
		set
		{
			Set(ref _rowBarBrush, value, "RowBarBrush");
		}
	}

	public double RowBarOpacity
	{
		get
		{
			return _rowBarOpacity;
		}
		set
		{
			Set(ref _rowBarOpacity, value, "RowBarOpacity");
		}
	}

	public Brush TeamStripeBrush
	{
		get
		{
			return _teamStripeBrush;
		}
		set
		{
			Set(ref _teamStripeBrush, value, "TeamStripeBrush");
		}
	}

	public bool HasClass
	{
		get
		{
			return _hasClass;
		}
		set
		{
			Set(ref _hasClass, value, "HasClass");
		}
	}

	public ImageSource? ClassIcon
	{
		get
		{
			return _classIcon;
		}
		set
		{
			if (Set(ref _classIcon, value, "ClassIcon"))
			{
				Raise("HasIcon");
			}
		}
	}

	public bool HasIcon => _classIcon != null;

	public bool IsPet
	{
		get
		{
			return _isPet;
		}
		set
		{
			Set(ref _isPet, value, "IsPet");
		}
	}

	public bool IsExpanded
	{
		get
		{
			return _expanded;
		}
		set
		{
			if (Set(ref _expanded, value, "IsExpanded"))
			{
				Raise("HasSkills");
			}
		}
	}

	public bool DetailsOpen
	{
		get
		{
			return _detailsOpen;
		}
		set
		{
			Set(ref _detailsOpen, value, "DetailsOpen");
		}
	}

	public bool HasSkills
	{
		get
		{
			if (_expanded)
			{
				return Skills.Count > 0;
			}
			return false;
		}
	}

	public ObservableCollection<SkillRowVm> Skills { get; } = new ObservableCollection<SkillRowVm>();

	public ObservableCollection<CounterpartRowVm> Counterparts { get; } = new ObservableCollection<CounterpartRowVm>();

	public ObservableCollection<SkillRowVm> SelectedCounterpartSkills { get; } = new ObservableCollection<SkillRowVm>();

	public ObservableCollection<TimelineRowVm> Timeline { get; } = new ObservableCollection<TimelineRowVm>();

	public ObservableCollection<PvpRowVm> PvpHistory { get; } = new ObservableCollection<PvpRowVm>();

	public bool PvpEmpty => PvpHistory.Count == 0;

	public bool HasCounterparts => Counterparts.Count > 0;

	public bool IsCounterpartSelected => _selectedCounterpartId.HasValue && Counterparts.Count > 0;

	public bool ShowCounterpartList => Counterparts.Count > 0 && !_selectedCounterpartId.HasValue;

	public bool ShowDrilldownSkills => Counterparts.Count > 0 && _selectedCounterpartId.HasValue;

	public bool ShowFallbackSkills => Counterparts.Count == 0;

	public string PrimaryTabLabel
	{
		get
		{
			if (Counterparts.Count == 0)
			{
				return UiMessages.Get("Skills");
			}
			return (_mode == MeterMode.DamageTaken || _mode == MeterMode.CcTaken) ? UiMessages.Get("AttackersTab") : UiMessages.Get("TargetsTab");
		}
	}

	public string TimelineTargetHeader => (_mode == MeterMode.DamageTaken || _mode == MeterMode.CcTaken) ? UiMessages.Get("TimelineFrom") : UiMessages.Get("Target");

	public string SelectedCounterpartName
	{
		get => _selectedCounterpartName;
		private set => Set(ref _selectedCounterpartName, value, "SelectedCounterpartName");
	}

	public ImageSource? SelectedCounterpartIcon
	{
		get => _selectedCounterpartIcon;
		private set
		{
			if (Set(ref _selectedCounterpartIcon, value, "SelectedCounterpartIcon"))
			{
				Raise("HasSelectedCounterpartIcon");
			}
		}
	}

	public bool HasSelectedCounterpartIcon => _selectedCounterpartIcon != null;

	public string SelectedCounterpartSummary
	{
		get => _selectedCounterpartSummary;
		private set => Set(ref _selectedCounterpartSummary, value, "SelectedCounterpartSummary");
	}

	public void SelectCounterpart(uint id)
	{
		_selectedCounterpartId = id;
		RefreshSelectedCounterpart();
		RaiseDrilldownState();
	}

	public void ClearSelectedCounterpart()
	{
		_selectedCounterpartId = null;
		if (SelectedCounterpartSkills.Count > 0)
		{
			SelectedCounterpartSkills.Clear();
		}
		SelectedCounterpartName = "";
		SelectedCounterpartIcon = null;
		SelectedCounterpartSummary = "";
		RaiseDrilldownState();
	}

	private void RaiseDrilldownState()
	{
		Raise("HasCounterparts");
		Raise("IsCounterpartSelected");
		Raise("ShowCounterpartList");
		Raise("ShowDrilldownSkills");
		Raise("ShowFallbackSkills");
		Raise("PrimaryTabLabel");
	}

	public bool TimelineTruncated
	{
		get
		{
			return _timelineTruncated;
		}
		set
		{
			Set(ref _timelineTruncated, value, "TimelineTruncated");
		}
	}

	public bool TimelineEmpty => _fullTimeline.Count == 0;

	public IReadOnlyList<TimelineRow> FullTimeline => _fullTimeline;

	public MeterMode CurrentMode => _mode;

	public IReadOnlyList<CounterpartRow> RawCounterparts => _lastCounterparts;

	public event Action? TimelineDataChanged;

	public bool HasTimelineAbove => _timelineStart > 0;

	public bool HasTimelineBelow => _timelineEnd < _fullTimeline.Count;

	public string TimelineLoadAboveText
	{
		get
		{
			int hidden = _timelineStart;
			if (hidden <= 0)
			{
				return "";
			}
			int step = Math.Min(TimelinePageSize, hidden);
			return $"▲ Load {step} earlier ({hidden} hidden above · showing {_timelineStart + 1}–{_timelineEnd} of {_fullTimeline.Count})";
		}
	}

	public string TimelineLoadBelowText
	{
		get
		{
			int remaining = Math.Max(0, _fullTimeline.Count - _timelineEnd);
			if (remaining <= 0)
			{
				return "";
			}
			int step = Math.Min(TimelinePageSize, remaining);
			return $"▼ Load {step} more ({remaining} remaining · showing {_timelineStart + 1}–{_timelineEnd} of {_fullTimeline.Count})";
		}
	}

	public void ResetTimelineWindow()
	{
		_timelineWindowInitialized = false;
		_timelineStart = 0;
		_timelineEnd = 0;
		RaiseTimelinePaging();
	}

	public int LoadTimelineUp()
	{
		int total = _fullTimeline.Count;
		if (_timelineStart <= 0 || total == 0)
		{
			return 0;
		}
		int oldStart = _timelineStart;
		int nextStart = Math.Max(0, _timelineStart - TimelinePageSize);
		int nextEnd = Math.Min(total, _timelineEnd);
		if (nextEnd - nextStart > TimelineMaxLoaded)
		{
			nextEnd = nextStart + TimelineMaxLoaded;
		}
		_timelineStart = nextStart;
		_timelineEnd = nextEnd;
		_timelineWindowInitialized = true;
		RebuildTimelineSlice(_lastCompact);
		return oldStart - nextStart;
	}

	public int LoadTimelineDown()
	{
		int total = _fullTimeline.Count;
		if (_timelineEnd >= total || total == 0)
		{
			return 0;
		}
		int oldStart = _timelineStart;
		int nextEnd = Math.Min(total, _timelineEnd + TimelinePageSize);
		int nextStart = _timelineStart;
		if (nextEnd - nextStart > TimelineMaxLoaded)
		{
			nextStart = nextEnd - TimelineMaxLoaded;
		}
		_timelineStart = nextStart;
		_timelineEnd = nextEnd;
		_timelineWindowInitialized = true;
		RebuildTimelineSlice(_lastCompact);
		return nextStart - oldStart;
	}

	private void RaiseTimelinePaging()
	{
		Raise("HasTimelineAbove");
		Raise("HasTimelineBelow");
		Raise("TimelineLoadAboveText");
		Raise("TimelineLoadBelowText");
	}

	public string AmountLabel => MeterMeasure.AmountLabel(_mode);

	public string RateLabel => MeterMeasure.RateLabel(_mode);

	public string DetailMetric1Label => (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken) ? "GS Procs" : UiMessages.Get("Hits");

	public string DetailMetric2Label => (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken) ? "GS Time" : UiMessages.Get("Crit");

	public string DetailMetric1Value => (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken) ? CritText : HitsText;

	public string DetailMetric2Value => (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken) ? HitsText : CritText;

	public bool ShowCombatMetrics => _mode != MeterMode.Healing;

	public double SkillCountWidth => (_mode != MeterMode.Healing) ? 46 : 0;

	public double SkillMissWidth => (_mode != MeterMode.Healing) ? 62 : 0;

	public double SkillMaxWidth => (_mode != MeterMode.Healing) ? 56 : 0;

	private static Dictionary<PlayerClass, Brush> MakeClasses()
	{
		(PlayerClass, string)[] array = new (PlayerClass, string)[17]
		{
			// Plates (2 dark tones of blue)
			(PlayerClass.Gladiator, "#1E5C99"),
			(PlayerClass.Templar, "#153B73"),
			// Scouts (2 dark tones of green)
			(PlayerClass.Ranger, "#297A4E"),
			(PlayerClass.Assassin, "#195434"),
			// Mages (2 dark tones of purple)
			(PlayerClass.Sorcerer, "#633587"),
			(PlayerClass.Spiritmaster, "#472166"),
			// Priests (2 dark tones of yellow / brown)
			(PlayerClass.Cleric, "#8F7629"),
			(PlayerClass.Chanter, "#694B26"),
			// Technists (2 dark tones of orange/copper)
			(PlayerClass.Gunner, "#8E3E12"),
			(PlayerClass.Aethertech, "#6A2E0E"),
			// Muses (dark orchid/magenta)
			(PlayerClass.Bard, "#783874"),
			(PlayerClass.Artist, "#5D2459"),
			// Base classes
			(PlayerClass.Warrior, "#194C86"),
			(PlayerClass.Scout, "#216741"),
			(PlayerClass.Mage, "#552B76"),
			(PlayerClass.Priest, "#7C6028"),
			(PlayerClass.Engineer, "#7C3610")
		};
		Dictionary<PlayerClass, Brush> dictionary = new Dictionary<PlayerClass, Brush>(array.Length);
		(PlayerClass, string)[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			(PlayerClass, string) tuple = array2[i];
			PlayerClass item = tuple.Item1;
			SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tuple.Item2));
			((Freezable)solidColorBrush).Freeze();
			dictionary[item] = solidColorBrush;
		}
		return dictionary;
	}

	internal static Brush BrushFor(PlayerClass c)
	{
		return (c != PlayerClass.Unknown && ClassBrushes.TryGetValue(c, out Brush? value)) ? value : NoClass;
	}

	internal static ImageSource? IconFor(PlayerClass c)
	{
		if (c == PlayerClass.Unknown)
		{
			return null;
		}
		lock (ClassIcons)
		{
			if (ClassIcons.TryGetValue(c, out ImageSource value))
			{
				return value;
			}
			try
			{
				Uri uriSource = UiAssets.At("Assets/Classes/" + c.ToString().ToLowerInvariant() + ".png");
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.UriSource = uriSource;
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.EndInit();
				((Freezable)bitmapImage).Freeze();
				ClassIcons[c] = bitmapImage;
				return bitmapImage;
			}
			catch
			{
				ClassIcons[c] = null;
				return null;
			}
		}
	}

	public void Update(ActorRow a, int rank, long topAmount, bool compact, bool targetFiltered, bool healingMode = false, long durationMs = 0L, long totalHealing = 0L, long? totalDamage = null)
	{
		Update(a, rank, topAmount, compact, targetFiltered, healingMode ? MeterMode.Healing : MeterMode.Damage, durationMs, healingMode ? totalHealing : totalDamage);
	}

	public void Update(ActorRow a, int rank, long topAmount, bool compact, bool targetFiltered, MeterMode mode, long durationMs = 0L, long? totalForMode = null, bool useTeamColors = false, IReadOnlyList<ActorRow>? allActors = null)
	{
		if (_mode != mode)
		{
			_mode = mode;
			Raise("AmountLabel");
			Raise("RateLabel");
			Raise("DetailMetric1Label");
			Raise("DetailMetric2Label");
			Raise("DetailMetric1Value");
			Raise("DetailMetric2Value");
			Raise("ShowCombatMetrics");
			Raise("SkillCountWidth");
			Raise("SkillMissWidth");
			Raise("SkillMaxWidth");
			Raise("PrimaryTabLabel");
			Raise("TimelineTargetHeader");
			ResetTimelineWindow();
		}
		bool healingMode = mode == MeterMode.Healing;
		bool takenMode = mode == MeterMode.DamageTaken;
		bool ccTakenMode = mode == MeterMode.CcTaken;
		bool ccMode = mode == MeterMode.Cc || ccTakenMode;
		Id = a.Id;
		RankText = rank + ".";
		IsSelf = a.IsSelf;
		IsPet = a.OwnerId != 0;
		ActorRowVm actorRowVm = this;
		string name = a.Name;
		string? text;
		if (a.IsSelf)
		{
			text = UiMessages.Get("You2");
		}
		else if (a.OwnerId != 0)
		{
			text = UiMessages.Get("Pet");
		}
		else
		{
			text = ((a.Kind == "Npc") ? UiMessages.Get("PetOwnerUnknown") : "");
		}
		actorRowVm.DisplayName = name + text;
		HasQualityDetail = !takenMode && !ccMode && ((healingMode ? (a.EstimatedHealing > 0) : (a.EstimatedDamage > 0)) || a.Id == 4294901761u);
		QualityDetail = ((takenMode || ccMode) ? "" : ((a.Id == 4294901761u) ? UiMessages.Format("ActorUnassignedQuality", Num.Exact(a.Damage)) : UiMessages.Format(healingMode ? "EstimatedHealingDetail" : "EstimatedDamageDetail", Num.Exact(healingMode ? a.EstimatedHealing : a.EstimatedDamage))));
		bool flag = a.Class != PlayerClass.Unknown;
		ActorRowVm actorRowVm2 = this;
		string text2 = UiMessages.Get("ClickForThePerSkillBreakdown");
		string newLine = Environment.NewLine;
		string text3;
		if (healingMode)
		{
			text3 = UiMessages.Format("ActorHealingQuality", Num.Exact(a.Healing));
		}
		else if (takenMode)
		{
			text3 = UiMessages.Format("ActorDamageTakenQuality", Num.Exact(a.DamageTaken), a.HitsTaken, (a.MaxHitTaken > 0) ? Num.Exact(a.MaxHitTaken) : "-");
		}
		else if (ccMode)
		{
			long ccMs = ccTakenMode ? a.CcTakenMs : a.CcMs;
			int ccCnt = ccTakenMode ? a.CcTakenCount : a.CcCount;
			int gsProcs = ccTakenMode ? a.GodstoneCcTakenProcs : a.GodstoneCcProcs;
			long gsMs = ccTakenMode ? a.GodstoneCcTakenMs : a.GodstoneCcMs;
			string gsInfo = (gsProcs > 0) ? $" · Godstone: {gsProcs} procs ({CcRules.FormatSeconds(gsMs)})" : "";
			text3 = $"{(ccTakenMode ? "CC Taken" : "CC Applied")}: {CcRules.FormatSeconds(ccMs)} · {ccCnt} CCs{gsInfo}";
		}
		else
		{
			text3 = ((a.Id == 4294901761u) ? UiMessages.Format("ActorUnassignedQuality", Num.Exact(a.Damage)) : UiMessages.Format("ActorDamageQuality", Num.Exact(a.Damage - a.EstimatedDamage), Num.Exact(a.EstimatedDamage)));
		}
		actorRowVm2.QualityTooltip = text2 + newLine + text3;
		HasClass = flag;
		ClassName = (flag ? PlayerClasses.Name(a.Class) : "");
		ClassTag = (flag ? PlayerClasses.Tag(a.Class) : "");
		ClassBrush = ((flag && ClassBrushes.TryGetValue(a.Class, out Brush value)) ? value : NoClass);
		if (useTeamColors && (a.Kind != "Npc" || a.OwnerId != 0))
		{
			bool isFriendly = a.IsSelf || a.InParty || a.InAlliance;
			Brush teamBrush = isFriendly ? TeamColors.FriendlyBrush : TeamColors.EnemyBrush;
			RowBarBrush = teamBrush;
			RowBarOpacity = 0.24;
			TeamStripeBrush = teamBrush;
		}
		else
		{
			RowBarBrush = ClassBrush;
			RowBarOpacity = 0.12;
			TeamStripeBrush = Brushes.Transparent;
		}
		ClassIcon = (flag ? IconFor(a.Class) : null);
		long num = mode switch
		{
			MeterMode.Healing => a.Healing,
			MeterMode.DamageTaken => a.DamageTaken,
			MeterMode.Cc => a.CcMs,
			MeterMode.CcTaken => a.CcTakenMs,
			_ => a.Damage,
		};
		double v = mode switch
		{
			MeterMode.Healing => MeterMeasure.Rate(a.Healing, durationMs),
			MeterMode.DamageTaken => MeterMeasure.Rate(a.DamageTaken, durationMs),
			MeterMode.Cc => a.CcCount,
			MeterMode.CcTaken => a.CcTakenCount,
			_ => a.Dps,
		};
		if (ccMode)
		{
			long ccMs = ccTakenMode ? a.CcTakenMs : a.CcMs;
			int ccCnt = ccTakenMode ? a.CcTakenCount : a.CcCount;
			int gsProcs = ccTakenMode ? a.GodstoneCcTakenProcs : a.GodstoneCcProcs;
			TotalText = CcRules.FormatSeconds(ccMs);
			DpsText = (gsProcs > 0) ? $"{ccCnt} ({gsProcs}G)" : ccCnt.ToString();
		}
		else
		{
			TotalText = (compact ? Num.Abbrev(num) : Num.Exact(num));
			DpsText = (compact ? Num.Abbrev(v) : Num.Exact(v));
		}
		ActorRowVm actorRowVm3 = this;
		double share;
		if (totalForMode.HasValue)
		{
			share = ((totalForMode.Value > 0) ? (100.0 * (double)num / (double)totalForMode.Value) : 0.0);
		}
		else
		{
			share = a.Share;
		}
		actorRowVm3.ShareText = Num.Pct(share);
		if (ccMode)
		{
			int gsProcs = ccTakenMode ? a.GodstoneCcTakenProcs : a.GodstoneCcProcs;
			long gsMs = ccTakenMode ? a.GodstoneCcTakenMs : a.GodstoneCcMs;
			CritText = (gsProcs > 0) ? $"{gsProcs}" : "-";
			HitsText = (gsMs > 0) ? CcRules.FormatSeconds(gsMs) : "-";
		}
		else
		{
			int hits = (takenMode ? a.HitsTaken : a.Hits);
			double critPct = (takenMode ? a.CritTakenPct : a.CritPct);
			CritText = ((hits > 0) ? (critPct.ToString("0.0") + "%") : "-");
			HitsText = hits.ToString();
		}
		Raise("DetailMetric1Value");
		Raise("DetailMetric2Value");
		KdText = ((a.Kills == 0 && a.Deaths == 0) ? "" : $"{a.Kills}/{a.Deaths}");
		BarFrac = ((topAmount > 0) ? Math.Clamp((double)num / (double)topAmount, 0.0, 1.0) : 0.0);
		BarBrush = RankBrushes[Math.Min(rank - 1, RankBrushes.Length - 1)];
		_lastCompact = compact;
		_lastTargetFiltered = targetFiltered;
		if (_detailsOpen)
		{
			IReadOnlyList<CounterpartRow> cpSrc = mode switch
			{
				MeterMode.DamageTaken => a.DamageSources,
				MeterMode.Healing => a.HealTargets,
				MeterMode.Cc => a.CcTargets,
				MeterMode.CcTaken => a.CcSources,
				_ => a.DamageTargets,
			};
			SyncCounterparts(cpSrc, num, compact, useTeamColors);
			SyncTimeline(a, compact, allActors);
			SyncPvp(a);
		}
		else
		{
			if (Counterparts.Count > 0)
			{
				Counterparts.Clear();
				_lastCounterparts = Array.Empty<CounterpartRow>();
				ClearSelectedCounterpart();
			}
			if (Timeline.Count > 0 || _fullTimeline.Count > 0)
			{
				_fullTimeline = Array.Empty<TimelineRow>();
				Timeline.Clear();
				ResetTimelineWindow();
				Raise("TimelineEmpty");
			}
			if (PvpHistory.Count > 0)
			{
				PvpHistory.Clear();
				Raise("PvpEmpty");
			}
		}
		if (_expanded || _detailsOpen)
		{
			IReadOnlyList<SkillRow> skillSrc = mode switch
			{
				MeterMode.DamageTaken => a.TakenSkills,
				MeterMode.Cc => a.CcSkills,
				MeterMode.CcTaken => a.CcTakenSkills,
				_ => a.Skills,
			};
			SyncSkills(skillSrc, num, compact, targetFiltered);
		}
		else if (Skills.Count > 0)
		{
			Skills.Clear();
		}
		Raise("HasSkills");
	}

	private void SyncCounterparts(IReadOnlyList<CounterpartRow> src, long totalAmount, bool compact, bool useTeamColors)
	{
		_lastCounterparts = src;
		int count = Math.Min(src.Count, 40);
		long top = 0L;
		for (int i = 0; i < count; i++)
		{
			if (src[i].Amount > top)
			{
				top = src[i].Amount;
			}
		}
		while (Counterparts.Count > count)
		{
			Counterparts.RemoveAt(Counterparts.Count - 1);
		}
		while (Counterparts.Count < count)
		{
			Counterparts.Add(new CounterpartRowVm());
		}
		for (int i = 0; i < count; i++)
		{
			CounterpartRow cp = src[i];
			CounterpartRowVm vm = Counterparts[i];
			vm.Id = cp.Id;
			vm.Name = cp.Name;
			vm.Icon = (cp.Class != PlayerClass.Unknown) ? IconFor(cp.Class) : null;
			if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
			{
				vm.AmountText = CcRules.FormatSeconds(cp.Amount);
				vm.ShareText = (totalAmount > 0) ? Num.Pct(100.0 * (double)cp.Amount / (double)totalAmount) : UiMessages.Get("MetricUnavailable");
				string gsPart = (cp.GodstoneProcs > 0) ? $" · {cp.GodstoneProcs} GS" : "";
				vm.CombatSummary = $"{cp.Hits} CCs · max {CcRules.FormatSeconds(cp.MaxHit)}{gsPart}";
			}
			else
			{
				vm.AmountText = compact ? Num.Abbrev(cp.Amount) : Num.Exact(cp.Amount);
				vm.ShareText = (totalAmount > 0) ? Num.Pct(100.0 * (double)cp.Amount / (double)totalAmount) : UiMessages.Get("MetricUnavailable");
				string critText = (cp.Hits > 0) ? (cp.CritPct.ToString("0.0") + "%") : "-";
				string maxText = (cp.MaxHit > 0) ? (compact ? Num.Abbrev(cp.MaxHit) : Num.Exact(cp.MaxHit)) : "-";
				vm.CombatSummary = (_mode == MeterMode.Healing)
					? $"{cp.Hits} hits · max {maxText}"
					: (UiMessages.Format("SkillCombatSummary", cp.Hits.ToString(), critText, maxText) + FormatDefenseSummary(cp.Hits + cp.Avoided, cp.Blocked, cp.Parried, cp.Dodged, cp.Resisted));
			}
			vm.BarFrac = (top > 0) ? Math.Clamp((double)cp.Amount / (double)top, 0.0, 1.0) : 0.0;
			if (useTeamColors && cp.Kind != "Npc")
			{
				bool isFriendly = cp.IsSelf || cp.InParty || cp.InAlliance;
				vm.BarBrush = isFriendly ? TeamColors.FriendlyBrush : TeamColors.EnemyBrush;
			}
			else if (cp.Class != PlayerClass.Unknown && ClassBrushes.TryGetValue(cp.Class, out Brush? cb))
			{
				vm.BarBrush = cb;
			}
			else
			{
				vm.BarBrush = _bar;
			}
		}
		if (_selectedCounterpartId.HasValue)
		{
			RefreshSelectedCounterpart();
		}
		RaiseDrilldownState();
	}

	private void RefreshSelectedCounterpart()
	{
		if (!_selectedCounterpartId.HasValue)
		{
			return;
		}
		uint targetId = _selectedCounterpartId.Value;
		CounterpartRow? cp = null;
		for (int i = 0; i < _lastCounterparts.Count; i++)
		{
			if (_lastCounterparts[i].Id == targetId)
			{
				cp = _lastCounterparts[i];
				break;
			}
		}
		if (cp == null)
		{
			_selectedCounterpartId = null;
			SelectedCounterpartSkills.Clear();
			SelectedCounterpartName = "";
			SelectedCounterpartIcon = null;
			SelectedCounterpartSummary = "";
			return;
		}
		SelectedCounterpartName = cp.Name;
		SelectedCounterpartIcon = (cp.Class != PlayerClass.Unknown) ? IconFor(cp.Class) : null;
		if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
		{
			string gsPart = (cp.GodstoneProcs > 0) ? $" · {cp.GodstoneProcs} GS" : "";
			SelectedCounterpartSummary = $"{CcRules.FormatSeconds(cp.Amount)} · {cp.Hits} CCs{gsPart}";
		}
		else
		{
			string amt = _lastCompact ? Num.Abbrev(cp.Amount) : Num.Exact(cp.Amount);
			SelectedCounterpartSummary = $"{amt} · {cp.Hits} hits";
		}
		PopulateSkills(SelectedCounterpartSkills, cp.Skills, cp.Amount, _lastCompact, _lastTargetFiltered);
	}

	internal static IReadOnlyList<TimelineRow> ResolveTimelineForMode(ActorRow a, MeterMode mode, out bool truncated, IReadOnlyList<ActorRow>? allActors = null)
	{
		if (mode == MeterMode.DamageTaken)
		{
			truncated = a.TakenTimelineTruncated;
			return a.TakenTimeline;
		}
		if (mode == MeterMode.Healing)
		{
			if (a.HealTimeline.Count > 0)
			{
				truncated = a.HealTimelineTruncated;
				return a.HealTimeline;
			}
			HashSet<ushort> healIds = new HashSet<ushort>();
			foreach (SkillRow sk in a.Skills)
			{
				if (sk.Healing > 0)
				{
					healIds.Add(sk.Id);
				}
			}
			foreach (CounterpartRow cp in a.HealTargets)
			{
				foreach (SkillRow sk in cp.Skills)
				{
					healIds.Add(sk.Id);
				}
			}
			List<TimelineRow> filtered = new List<TimelineRow>();
			foreach (TimelineRow row in a.Timeline)
			{
				if (!(healIds.Count > 0 ? healIds.Contains(row.SkillId) : (a.Damage == 0 && a.Healing > 0)))
				{
					continue;
				}
				// Legacy sessions also logged buff effect remainingMs (e.g. 60000, 3600000) in Timeline — skip those
				if (!row.IsCast && row.Damage >= 30000 && row.Damage % 1000 == 0)
				{
					continue;
				}
				filtered.Add(row);
			}
			truncated = a.TimelineTruncated;
			return filtered;
		}
		if (mode == MeterMode.Cc)
		{
			if (a.CcTimeline.Count > 0)
			{
				truncated = a.CcTimelineTruncated;
				return a.CcTimeline;
			}
			truncated = a.TimelineTruncated;
			return BuildLegacyCcTimeline(a.Timeline, a.CcSkills);
		}
		if (mode == MeterMode.CcTaken)
		{
			if (a.CcTakenTimeline.Count > 0)
			{
				truncated = a.CcTakenTimelineTruncated;
				return a.CcTakenTimeline;
			}
			truncated = a.TakenTimelineTruncated;
			return BuildLegacyCcTakenTimeline(a, allActors);
		}
		truncated = a.TimelineTruncated;
		return BuildDamageOnlyTimeline(a);
	}

	private static List<TimelineRow> BuildDamageOnlyTimeline(ActorRow a)
	{
		HashSet<ushort> dmgIds = new HashSet<ushort>();
		HashSet<ushort> healOnlyIds = new HashSet<ushort>();
		foreach (SkillRow sk in a.Skills)
		{
			if (sk.Damage > 0 || sk.Hits > 0 || sk.Avoided > 0)
			{
				dmgIds.Add(sk.Id);
			}
			else if (sk.Healing > 0)
			{
				healOnlyIds.Add(sk.Id);
			}
		}
		foreach (CounterpartRow cp in a.HealTargets)
		{
			foreach (SkillRow sk in cp.Skills)
			{
				if (!dmgIds.Contains(sk.Id))
				{
					healOnlyIds.Add(sk.Id);
				}
			}
		}

		List<TimelineRow> list = new List<TimelineRow>(a.Timeline.Count);
		for (int i = 0; i < a.Timeline.Count; i++)
		{
			TimelineRow row = a.Timeline[i];
			if (string.Equals(row.Outcome, "Item", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(row);
				continue;
			}
			if (row.IsCast)
			{
				continue;
			}
			bool hasOutcome = row.Miss || !string.IsNullOrEmpty(row.Outcome);
			if (row.Damage <= 0 && !hasOutcome)
			{
				continue;
			}
			if (row.SkillId != 0 && healOnlyIds.Contains(row.SkillId))
			{
				continue;
			}
			// Skip legacy buff-duration remainingMs (e.g. 60000, 3600000) unless it's a known damage skill
			if (row.Damage >= 30000 && row.Damage % 1000 == 0 && !dmgIds.Contains(row.SkillId))
			{
				continue;
			}
			list.Add(row);
		}
		return list;
	}

	internal static IReadOnlyList<TimelineRow> ResolveAllSkillsTimeline(ActorRow a, out bool truncated)
	{
		truncated = a.TimelineTruncated || a.HealTimelineTruncated || a.CcTimelineTruncated;
		HashSet<ushort> dmgIds = new HashSet<ushort>();
		foreach (SkillRow sk in a.Skills)
		{
			if (sk.Damage > 0 || sk.Hits > 0)
			{
				dmgIds.Add(sk.Id);
			}
		}

		List<TimelineRow> merged = new List<TimelineRow>(a.Timeline.Count + a.HealTimeline.Count + a.CcTimeline.Count);
		HashSet<(int, ushort, string, string)> seen = new HashSet<(int, ushort, string, string)>();

		void AddFrom(IReadOnlyList<TimelineRow> src, bool sanitizeBuffMs)
		{
			for (int i = 0; i < src.Count; i++)
			{
				TimelineRow r = src[i];
				string nameKey = string.Equals(r.Outcome, "Item", StringComparison.OrdinalIgnoreCase) ? (r.Name ?? "") : "";
				(int, ushort, string, string) key = (r.OffsetMs / 50, r.SkillId, r.Target ?? "", nameKey);
				if (!seen.Add(key))
				{
					continue;
				}
				if (sanitizeBuffMs && !r.IsCast && r.Damage >= 30000 && r.Damage % 1000 == 0 && !dmgIds.Contains(r.SkillId))
				{
					merged.Add(new TimelineRow
					{
						OffsetMs = r.OffsetMs,
						Time = r.Time,
						SkillId = r.SkillId,
						Name = r.Name,
						IconName = r.IconName,
						Damage = 0,
						Crit = false,
						Miss = false,
						IsCast = false,
						PetName = r.PetName,
						Target = r.Target,
						Outcome = ""
					});
				}
				else
				{
					merged.Add(r);
				}
			}
		}

		AddFrom(a.Timeline, sanitizeBuffMs: true);
		AddFrom(a.HealTimeline, sanitizeBuffMs: false);
		AddFrom(a.CcTimeline, sanitizeBuffMs: false);
		merged.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
		return merged;
	}

	private static List<TimelineRow> BuildLegacyCcTimeline(IReadOnlyList<TimelineRow> src, IReadOnlyList<SkillRow> ccSkills)
	{
		Dictionary<ushort, SkillRow> byId = new Dictionary<ushort, SkillRow>();
		foreach (SkillRow sk in ccSkills)
		{
			byId[sk.Id] = sk;
		}
		List<TimelineRow> filtered = new List<TimelineRow>();
		if (byId.Count == 0)
		{
			return filtered;
		}
		Dictionary<(ushort, string), int> lastAt = new Dictionary<(ushort, string), int>();
		for (int i = 0; i < src.Count; i++)
		{
			TimelineRow row = src[i];
			if (row.IsCast || row.Miss)
			{
				continue;
			}
			if (!byId.TryGetValue(row.SkillId, out SkillRow? sk))
			{
				continue;
			}
			// Deduplicate SM_ABNORMAL_STATE remaining-duration refresh ticks for the same active CC
			(ushort, string) key = (row.SkillId, row.Target ?? "");
			if (lastAt.TryGetValue(key, out int prevMs) && Math.Abs(row.OffsetMs - prevMs) < 1800)
			{
				continue;
			}
			lastAt[key] = row.OffsetMs;

			int estDurMs = (sk.Hits > 0 && sk.Damage > 0)
				? (int)Math.Clamp(sk.Damage / sk.Hits, 500L, 12000L)
				: ((sk.MaxHit > 0) ? Math.Clamp(sk.MaxHit, 500, 12000) : 2000);
			filtered.Add(new TimelineRow
			{
				OffsetMs = row.OffsetMs,
				Time = row.Time,
				SkillId = row.SkillId,
				Name = row.Name,
				IconName = row.IconName,
				Damage = estDurMs,
				Crit = sk.IsGodstone,
				Miss = false,
				IsCast = false,
				PetName = row.PetName,
				Target = row.Target,
				Outcome = CcRules.CategoryLabel(sk.CcCategory)
			});
		}
		return filtered;
	}

	private static List<TimelineRow> BuildLegacyCcTakenTimeline(ActorRow victim, IReadOnlyList<ActorRow>? allActors)
	{
		List<TimelineRow> list = BuildLegacyCcTimeline(victim.TakenTimeline, victim.CcTakenSkills);
		if (allActors == null || allActors.Count == 0 || string.IsNullOrWhiteSpace(victim.Name))
		{
			return list;
		}

		// Pure-debuff CCs (Fear, Sleep, Root, Silence, Paralyze/Silence Godstones) deal 0 damage so legacy TakenTimeline never stored them;
		// recover them by scanning every applier's Timeline for events targeting this victim.
		Dictionary<ushort, SkillRow> victimCcById = new Dictionary<ushort, SkillRow>();
		foreach (SkillRow sk in victim.CcTakenSkills)
		{
			victimCcById[sk.Id] = sk;
		}

		foreach (ActorRow applier in allActors)
		{
			if (applier.Id == victim.Id || applier.Timeline.Count == 0)
			{
				continue;
			}
			Dictionary<ushort, SkillRow> applierCcById = new Dictionary<ushort, SkillRow>();
			foreach (SkillRow sk in applier.CcSkills)
			{
				applierCcById[sk.Id] = sk;
			}
			for (int i = 0; i < applier.Timeline.Count; i++)
			{
				TimelineRow row = applier.Timeline[i];
				if (row.IsCast || row.Miss)
				{
					continue;
				}
				if (!string.Equals(row.Target, victim.Name, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				if (!victimCcById.TryGetValue(row.SkillId, out SkillRow? sk) && !applierCcById.TryGetValue(row.SkillId, out sk))
				{
					continue;
				}
				// Skip if already present in list within ±1800ms for the same skill + attacker
				bool duplicate = false;
				for (int j = 0; j < list.Count; j++)
				{
					if (list[j].SkillId == row.SkillId
						&& string.Equals(list[j].Target, applier.Name, StringComparison.OrdinalIgnoreCase)
						&& Math.Abs(list[j].OffsetMs - row.OffsetMs) < 1800)
					{
						duplicate = true;
						break;
					}
				}
				if (duplicate)
				{
					continue;
				}
				int estDurMs = (sk.Hits > 0 && sk.Damage > 0)
					? (int)Math.Clamp(sk.Damage / sk.Hits, 500L, 12000L)
					: ((sk.MaxHit > 0) ? Math.Clamp(sk.MaxHit, 500, 12000) : 2000);
				list.Add(new TimelineRow
				{
					OffsetMs = row.OffsetMs,
					Time = row.Time,
					SkillId = row.SkillId,
					Name = row.Name,
					IconName = row.IconName,
					Damage = estDurMs,
					Crit = sk.IsGodstone,
					Miss = false,
					IsCast = false,
					PetName = row.PetName,
					Target = applier.Name,
					Outcome = CcRules.CategoryLabel(sk.CcCategory)
				});
			}
		}

		list.Sort((TimelineRow x, TimelineRow y) => x.OffsetMs.CompareTo(y.OffsetMs));
		return list;
	}

	private void SyncTimeline(ActorRow a, bool compact, IReadOnlyList<ActorRow>? allActors = null)
	{
		IReadOnlyList<TimelineRow> timeline = ResolveTimelineForMode(a, _mode, out bool truncated, allActors);
		_fullTimeline = timeline;
		TimelineTruncated = truncated;
		int total = timeline.Count;
		if (!_timelineWindowInitialized || _timelineEnd == 0)
		{
			_timelineStart = 0;
			_timelineEnd = Math.Min(total, TimelinePageSize);
			_timelineWindowInitialized = total > 0;
		}
		else
		{
			if (_timelineStart == 0 && _timelineEnd < TimelinePageSize && total > _timelineEnd)
			{
				_timelineEnd = Math.Min(total, TimelinePageSize);
			}
			_timelineStart = Math.Clamp(_timelineStart, 0, total);
			_timelineEnd = Math.Clamp(_timelineEnd, _timelineStart, Math.Min(total, _timelineStart + TimelineMaxLoaded));
		}
		RebuildTimelineSlice(compact);
		TimelineDataChanged?.Invoke();
	}

	private void RebuildTimelineSlice(bool compact)
	{
		int count = Math.Max(0, _timelineEnd - _timelineStart);
		while (Timeline.Count > count)
		{
			Timeline.RemoveAt(Timeline.Count - 1);
		}
		while (Timeline.Count < count)
		{
			Timeline.Add(new TimelineRowVm());
		}
		for (int i = 0; i < count; i++)
		{
			TimelineRow timelineRow = _fullTimeline[_timelineStart + i];
			TimelineRowVm timelineRowVm = Timeline[i];
			timelineRowVm.Time = timelineRow.Time;
			timelineRowVm.Name = SkillRowVm.ResolveName(timelineRow.Name, timelineRow.SkillId);
			TimelineRowVm timelineRowVm2 = timelineRowVm;
			string damage;
			if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
			{
				string dur = (timelineRow.Damage > 0) ? CcRules.FormatSeconds(timelineRow.Damage) : UiMessages.Get("Cast");
				string cat = !string.IsNullOrEmpty(timelineRow.Outcome) ? $" ({timelineRow.Outcome})" : "";
				string gs = timelineRow.Crit ? " [GS]" : "";
				damage = dur + cat + gs;
			}
			else if (timelineRow.IsCast)
			{
				damage = UiMessages.Get("Cast");
			}
			else if (timelineRow.Miss)
			{
				damage = !string.IsNullOrEmpty(timelineRow.Outcome) ? timelineRow.Outcome : UiMessages.Get("Miss");
			}
			else
			{
				string amt = compact ? Num.Abbrev(timelineRow.Damage) : Num.Exact(timelineRow.Damage);
				damage = !string.IsNullOrEmpty(timelineRow.Outcome) ? $"{amt} ({timelineRow.Outcome})" : amt;
			}
			timelineRowVm2.Damage = damage;
			timelineRowVm.Crit = timelineRow.Crit;
			timelineRowVm.Miss = timelineRow.Miss;
			timelineRowVm.IsCast = timelineRow.IsCast;
			timelineRowVm.Target = timelineRow.Target;
			timelineRowVm.Pet = timelineRow.PetName;
			timelineRowVm.Icon = SkillRowVm.SkillIcon(timelineRow.IconName, timelineRow.SkillId);
		}
		Raise("TimelineEmpty");
		RaiseTimelinePaging();
	}

	private void SyncPvp(ActorRow a)
	{
		IReadOnlyList<PvpEventRow> pvpHistory = a.PvpHistory;
		while (PvpHistory.Count > pvpHistory.Count)
		{
			PvpHistory.RemoveAt(PvpHistory.Count - 1);
		}
		while (PvpHistory.Count < pvpHistory.Count)
		{
			PvpHistory.Add(new PvpRowVm());
		}
		for (int i = 0; i < pvpHistory.Count; i++)
		{
			PvpEventRow pvpEventRow = pvpHistory[i];
			PvpRowVm pvpRowVm = PvpHistory[i];
			pvpRowVm.Time = pvpEventRow.Time;
			pvpRowVm.IsKill = pvpEventRow.IsKill;
			pvpRowVm.Other = pvpEventRow.Other;
			pvpRowVm.Icon = ((pvpEventRow.OtherClass != PlayerClass.Unknown) ? IconFor(pvpEventRow.OtherClass) : null);
		}
		Raise("PvpEmpty");
	}

	private void SyncSkills(IReadOnlyList<SkillRow> src, long totalAmount, bool compact, bool targetFiltered)
	{
		PopulateSkills(Skills, src, totalAmount, compact, targetFiltered);
	}

	private void PopulateSkills(ObservableCollection<SkillRowVm> dest, IReadOnlyList<SkillRow> src, long totalAmount, bool compact, bool targetFiltered)
	{
		bool healingMode = _mode == MeterMode.Healing;
		IReadOnlyList<SkillRow> readOnlyList;
		if (!healingMode)
		{
			readOnlyList = src;
		}
		else
		{
			IReadOnlyList<SkillRow> readOnlyList2 = (from s in src
				where s.Healing > 0
				orderby s.Healing descending, s.Id
				select s).ToArray();
			readOnlyList = readOnlyList2;
		}
		IReadOnlyList<SkillRow> readOnlyList3 = readOnlyList;
		int num = Math.Min(readOnlyList3.Count, 24);
		long num2 = 0L;
		for (int num3 = 0; num3 < num; num3++)
		{
			num2 = Math.Max(num2, healingMode ? readOnlyList3[num3].Healing : readOnlyList3[num3].Damage);
		}
		while (dest.Count > num)
		{
			dest.RemoveAt(dest.Count - 1);
		}
		while (dest.Count < num)
		{
			dest.Add(new SkillRowVm());
		}
		for (int num4 = 0; num4 < num; num4++)
		{
			SkillRow skillRow = readOnlyList3[num4];
			long num5 = (healingMode ? skillRow.Healing : skillRow.Damage);
			SkillRowVm skillRowVm = dest[num4];
			skillRowVm.Id = skillRow.Id;
			string baseName = SkillRowVm.ResolveName(skillRow.Name, skillRow.Id);
			if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
			{
				string catLabel = CcRules.CategoryLabel(skillRow.CcCategory);
				string tag = skillRow.IsGodstone
					? (string.IsNullOrEmpty(catLabel) ? " [GS]" : $" [GS · {catLabel}]")
					: (string.IsNullOrEmpty(catLabel) ? "" : $" [{catLabel}]");
				skillRowVm.Name = baseName + tag;
				skillRowVm.Damage = CcRules.FormatSeconds(num5);
				skillRowVm.ShareText = ((totalAmount > 0) ? Num.Pct(100.0 * (double)num5 / (double)totalAmount) : UiMessages.Get("MetricUnavailable"));
				skillRowVm.Hits = skillRow.Hits.ToString();
				skillRowVm.Crit = skillRow.IsGodstone ? "GS" : "-";
				skillRowVm.Miss = "-";
				skillRowVm.MissDetail = "";
				skillRowVm.Pet = "";
				skillRowVm.Icon = SkillRowVm.SkillIcon(skillRow.IconName, skillRow.Id);
				skillRowVm.Max = (skillRow.MaxHit > 0) ? CcRules.FormatSeconds(skillRow.MaxHit) : "-";
				skillRowVm.CombatSummary = $"{skillRow.Hits}x · max {skillRowVm.Max}" + (skillRow.IsGodstone ? " · Godstone Proc" : "");
				skillRowVm.Extra = "";
				skillRowVm.BarFrac = ((num2 > 0) ? Math.Clamp((double)num5 / (double)num2, 0.0, 1.0) : 0.0);
				skillRowVm.BarBrush = _bar;
				continue;
			}
			skillRowVm.Name = baseName;
			skillRowVm.Damage = (compact ? Num.Abbrev(num5) : Num.Exact(num5));
			skillRowVm.ShareText = ((totalAmount > 0) ? Num.Pct(100.0 * (double)num5 / (double)totalAmount) : UiMessages.Get("MetricUnavailable"));
			skillRowVm.Hits = skillRow.Hits.ToString();
			skillRowVm.Crit = ((skillRow.Hits > 0) ? (skillRow.CritPct.ToString("0.0") + "%") : "-");
			int num6 = skillRow.Hits + skillRow.Avoided;
			skillRowVm.Miss = ((skillRow.Avoided == 0) ? "-" : $"{skillRow.Avoided} ({((num6 > 0) ? (100.0 * (double)skillRow.Avoided / (double)num6) : 0.0):0}%)");
			skillRowVm.MissDetail = ((skillRow.Avoided == 0) ? "" : UiMessages.Format("AvoidanceDetail", skillRow.Dodged, skillRow.Parried, skillRow.Resisted, num6));
			skillRowVm.Pet = skillRow.PetName;
			skillRowVm.Icon = SkillRowVm.SkillIcon(skillRow.IconName, skillRow.Id);
			SkillRowVm skillRowVm2 = skillRowVm;
			string max;
			if (skillRow.MaxHit <= 0)
			{
				max = "-";
			}
			else
			{
				max = (compact ? Num.Abbrev(skillRow.MaxHit) : Num.Exact(skillRow.MaxHit));
			}
			skillRowVm2.Max = max;
			skillRowVm.CombatSummary = UiMessages.Format("SkillCombatSummary", skillRowVm.Hits, skillRowVm.Crit, skillRowVm.Max) + FormatDefenseSummary(num6, skillRow.Blocked, skillRow.Parried, skillRow.Dodged, skillRow.Resisted);
			string text = "";
			if (!targetFiltered && _mode == MeterMode.Damage && skillRow.Healing > 0)
			{
				text = text + ((text.Length > 0) ? "  " : "") + UiMessages.Format("Heal0", Num.Abbrev(skillRow.Healing));
			}
			skillRowVm.Extra = text;
			skillRowVm.BarFrac = ((num2 > 0) ? Math.Clamp((double)num5 / (double)num2, 0.0, 1.0) : 0.0);
			skillRowVm.BarBrush = _bar;
		}
	}

	private static string FormatDefenseSummary(int attempts, int blocked, int parried, int dodged, int resisted)
	{
		if (blocked <= 0 && parried <= 0 && dodged <= 0 && resisted <= 0)
		{
			return "";
		}
		int denom = Math.Max(1, Math.Max(attempts, blocked + parried + dodged + resisted));
		List<string> parts = new List<string>(4);
		if (blocked > 0)
		{
			parts.Add($"Block: {100.0 * (double)blocked / (double)denom:0.0}%");
		}
		if (parried > 0)
		{
			parts.Add($"Parry: {100.0 * (double)parried / (double)denom:0.0}%");
		}
		if (dodged > 0)
		{
			parts.Add($"Dodge: {100.0 * (double)dodged / (double)denom:0.0}%");
		}
		if (resisted > 0)
		{
			parts.Add($"Resist: {100.0 * (double)resisted / (double)denom:0.0}%");
		}
		return " · " + string.Join(", ", parts);
	}
}
