using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Core.Storage;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Controls;

public partial class ActorTimelineControl : UserControl
{
	private const double BaseLeftColWidth = 148.0;
	private const double TrackPadLeft = 14.0;
	private const double TrackPadRight = 16.0;
	private const double BaseLaneHeight = 32.0;
	private const double BaseIconSize = 22.0;
	private const double BaseCastIconSize = 18.0;
	private const double MinZoomSpanMs = 2000.0;

	private bool _isMaximized;
	private double _curLaneHeight = BaseLaneHeight;
	private double _curLeftColWidth = BaseLeftColWidth;
	private double _curIconSize = BaseIconSize;
	private double _curCastIconSize = BaseCastIconSize;
	private double _curClassIconSize = 16.0;
	private double _curNameFont = 11.0;
	private double _curSubFont = 9.5;
	private double _curTickFont = 10.0;

	public enum OutcomeFilter
	{
		All,
		Crit,
		Dodge,
		Parry,
		Block,
		Resist,
		Miss,
		Normal,
		Godstone,
		SkillCc,
		Items
	}

	private sealed class LaneEvent
	{
		public int OffsetMs;
		public string TimeText = "";
		public ushort SkillId;
		public string SkillName = "";
		public string IconName = "";
		public ImageSource? Icon;
		public bool IconResolved;
		public int Amount;
		public bool Crit;
		public bool Miss;
		public bool IsCast;
		public string Outcome = "";
		public string PetName = "";
		public string ActorName = "";
		public string TargetName = "";
		public int CcRank;
		public int EffectiveCcMs;
		public List<(double StartMs, double EndMs)>? CcSegments;

		public ImageSource? ResolveIcon()
		{
			if (!IconResolved)
			{
				IconResolved = true;
				Icon = SkillRowVm.SkillIcon(IconName, SkillId);
			}
			return Icon;
		}
	}

	private sealed class TargetLane
	{
		public uint ActorId;
		public string Name = "";
		public PlayerClass Class = PlayerClass.Unknown;
		public ImageSource? ClassIcon;
		public Brush AccentBrush = DefaultAccentBrush;
		public long TotalAmount;
		public List<LaneEvent> Events = new List<LaneEvent>();
		public List<(double OffsetMs, double HpPct)>? HpWave;
		public bool HpWaveEstimated;
		public bool Visible = true;
		public FormattedText? CachedNameFt;
		public FormattedText? CachedSubFt;
		public double CachedFtWidth;
		public double CachedFtDpi;
		public double CachedFtFont;
		public OutcomeFilter CachedFtFilter = (OutcomeFilter)(-1);
	}

	private static readonly SolidColorBrush DefaultAccentBrush = Freeze(Color.FromRgb(96, 165, 250));
	private static readonly SolidColorBrush LaneAltFill = Freeze(Color.FromArgb(9, 255, 255, 255));
	private static readonly SolidColorBrush LaneHoverFill = Freeze(Color.FromArgb(18, 255, 255, 255));
	private static readonly SolidColorBrush LeftColFill = Freeze(Color.FromRgb(13, 18, 28));
	private static readonly SolidColorBrush ChipBgOn = Freeze(Color.FromRgb(20, 27, 38));
	private static readonly SolidColorBrush ChipBgOff = Freeze(Color.FromArgb(140, 14, 19, 28));
	private static readonly SolidColorBrush ChipEdgeOn = Freeze(Color.FromArgb(46, 255, 255, 255));
	private static readonly SolidColorBrush ChipEdgeOff = Freeze(Color.FromArgb(20, 255, 255, 255));
	private static readonly SolidColorBrush LinkBlue = Freeze(Color.FromRgb(96, 165, 250));
	private static readonly SolidColorBrush FgBright = Freeze(Color.FromRgb(232, 239, 248));
	private static readonly SolidColorBrush FgMuted = Freeze(Color.FromRgb(138, 154, 178));
	private static readonly SolidColorBrush FgFaintBrush = Freeze(Color.FromRgb(100, 116, 139));
	private static readonly SolidColorBrush CritGoldBrush = Freeze(Color.FromRgb(250, 204, 21));
	private static readonly SolidColorBrush GodstoneGoldBrush = Freeze(Color.FromRgb(245, 158, 11));
	private static readonly SolidColorBrush DodgeCyanBrush = Freeze(Color.FromRgb(56, 189, 248));
	private static readonly SolidColorBrush ParryOrangeBrush = Freeze(Color.FromRgb(251, 146, 60));
	private static readonly SolidColorBrush BlockIndigoBrush = Freeze(Color.FromRgb(129, 140, 248));
	private static readonly SolidColorBrush ResistMagentaBrush = Freeze(Color.FromRgb(232, 121, 249));
	private static readonly SolidColorBrush MissRedBrush = Freeze(Color.FromRgb(248, 113, 113));
	private static readonly SolidColorBrush HealBorderBrush = Freeze(Color.FromArgb(170, 52, 211, 153));
	private static readonly SolidColorBrush ItemTealBrush = Freeze(Color.FromRgb(45, 212, 191));
	private static readonly SolidColorBrush CastBorderBrush = Freeze(Color.FromArgb(100, 148, 163, 184));
	private static readonly SolidColorBrush CcDurFill = Freeze(Color.FromArgb(56, 168, 85, 247));
	private static readonly SolidColorBrush CcDurEdge = Freeze(Color.FromArgb(150, 192, 132, 252));
	private static readonly SolidColorBrush CcR0Fill = Freeze(Color.FromArgb(68, 168, 85, 247));
	private static readonly SolidColorBrush CcR1Fill = Freeze(Color.FromArgb(64, 59, 130, 246));
	private static readonly SolidColorBrush CcR2Fill = Freeze(Color.FromArgb(58, 56, 189, 248));
	private static readonly SolidColorBrush CcR3Fill = Freeze(Color.FromArgb(56, 34, 197, 94));
	private static readonly SolidColorBrush CcR0TextBrush = Freeze(Color.FromRgb(192, 132, 252));
	private static readonly SolidColorBrush CcR1TextBrush = Freeze(Color.FromRgb(96, 165, 250));
	private static readonly SolidColorBrush CcR2TextBrush = Freeze(Color.FromRgb(125, 211, 252));
	private static readonly SolidColorBrush CcR3TextBrush = Freeze(Color.FromRgb(74, 222, 128));
	private static readonly SolidColorBrush FallbackTileFill = Freeze(Color.FromRgb(28, 39, 56));
	private static readonly SolidColorBrush IconBackFill = Freeze(Color.FromRgb(12, 17, 26));
	private static readonly SolidColorBrush ScrubberBg = Freeze(Color.FromRgb(9, 13, 20));
	private static readonly SolidColorBrush SparkOffBrush = Freeze(Color.FromArgb(120, 100, 116, 139));
	private static readonly SolidColorBrush SparkOnBrush = Freeze(Color.FromArgb(215, 125, 164, 216));
	private static readonly SolidColorBrush SelWindowFill = Freeze(Color.FromArgb(42, 59, 130, 246));
	private static readonly SolidColorBrush SelHandleBrush = Freeze(Color.FromRgb(96, 165, 250));
	private static readonly SolidColorBrush CrosshairBrush = Freeze(Color.FromArgb(80, 255, 255, 255));
	private static readonly SolidColorBrush HpHighBrush = Freeze(Color.FromRgb(52, 211, 153));
	private static readonly SolidColorBrush HpMidBrush = Freeze(Color.FromRgb(251, 191, 36));
	private static readonly SolidColorBrush HpLowBrush = Freeze(Color.FromRgb(248, 113, 113));
	private static readonly SolidColorBrush HpPillBg = Freeze(Color.FromArgb(228, 11, 17, 28));
	private static readonly SolidColorBrush TickNormalBrush = Freeze(Color.FromArgb(190, 148, 163, 184));
	private static readonly SolidColorBrush TickCastBrush = Freeze(Color.FromArgb(110, 100, 116, 139));
	private static readonly SolidColorBrush TickHealBrush = Freeze(Color.FromArgb(215, 52, 211, 153));
	private static readonly Pen HpDotRingPen = FreezePen(Color.FromRgb(10, 14, 22), 1.4);
	private static readonly Pen HpPillEdgePen = FreezePen(Color.FromArgb(75, 255, 255, 255), 1.0);

	private static readonly Pen LaneDividerPen = FreezePen(Color.FromArgb(22, 255, 255, 255), 1.0);
	private static readonly Pen LeftColEdgePen = FreezePen(Color.FromArgb(36, 255, 255, 255), 1.0);
	private static readonly Pen GridPen = FreezePen(Color.FromArgb(16, 255, 255, 255), 1.0);
	private static readonly Pen IconBorderPen = FreezePen(Color.FromArgb(75, 255, 255, 255), 1.0);
	private static readonly Pen CritOutlinePen = FreezePen(Color.FromRgb(250, 204, 21), 1.8);
	private static readonly Pen GodstoneOutlinePen = FreezePen(Color.FromRgb(245, 158, 11), 1.8);
	private static readonly Pen DodgeOutlinePen = FreezePen(Color.FromRgb(56, 189, 248), 1.8);
	private static readonly Pen ParryOutlinePen = FreezePen(Color.FromRgb(251, 146, 60), 1.8);
	private static readonly Pen BlockOutlinePen = FreezePen(Color.FromRgb(129, 140, 248), 1.8);
	private static readonly Pen ResistOutlinePen = FreezePen(Color.FromRgb(232, 121, 249), 1.8);
	private static readonly Pen MissOutlinePen = FreezePen(Color.FromRgb(248, 113, 113), 1.8);
	private static readonly Pen HealBorderPen = FreezePen(Color.FromArgb(170, 52, 211, 153), 1.4);
	private static readonly Pen ItemOutlinePen = FreezePen(Color.FromRgb(45, 212, 191), 1.6);
	private static readonly Pen CastBorderPen = FreezePen(Color.FromArgb(100, 148, 163, 184), 1.0);
	private static readonly Pen CcDurEdgePen = FreezePen(Color.FromArgb(150, 192, 132, 252), 1.2);
	private static readonly Pen CcR0EdgePen = FreezePen(Color.FromArgb(185, 192, 132, 252), 1.4);
	private static readonly Pen CcR1EdgePen = FreezePen(Color.FromArgb(180, 96, 165, 250), 1.3);
	private static readonly Pen CcR2EdgePen = FreezePen(Color.FromArgb(170, 125, 211, 252), 1.3);
	private static readonly Pen CcR3EdgePen = FreezePen(Color.FromArgb(165, 74, 222, 128), 1.3);
	private static readonly Pen IconHoverPen = FreezePen(Color.FromRgb(255, 255, 255), 2.0);
	private static readonly Pen ScrubberBorderPen = FreezePen(Color.FromArgb(36, 255, 255, 255), 1.0);
	private static readonly Pen SelEdgePen = FreezePen(Color.FromArgb(160, 96, 165, 250), 1.0);
	private static readonly Pen CrosshairPen = FreezePen(Color.FromArgb(72, 255, 255, 255), 1.0);

	private static readonly Typeface UiTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
	private static readonly Typeface UiSemiBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

	private readonly SwimlaneCanvas _swimlane;
	private readonly HoverOverlayElement _hoverOverlay;
	private readonly TimeAxisElement _axis;
	private readonly MinimapElement _minimap;

	private readonly List<TargetLane> _lanes = new List<TargetLane>();
	private readonly List<TargetLane> _visibleLanesCache = new List<TargetLane>();
	private readonly HashSet<string> _hiddenLanes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	private readonly List<LaneEvent> _allEvents = new List<LaneEvent>();
	private int _dataVersion;
	private int _visibleLanesVersion = -1;
	private LaneEvent? _tooltipEvent;
	private double _tooltipW;
	private double _tooltipH;

	private MeterMode _mode = MeterMode.Damage;
	private OutcomeFilter _outcomeFilter = OutcomeFilter.All;
	private bool _fightMode;
	private bool _allSkillsMode;
	private bool _showHpWave = true;
	private bool _syncingHScroll;
	private Action<uint>? _onLaneClick;
	private bool _compact = true;
	private double _minMs;
	private double _maxMs = 10000.0;
	private double _viewStartMs;
	private double _viewEndMs = 10000.0;
	private bool _isZoomed;
	private bool _compactTickMode;

	private LaneEvent? _hoveredEvent;
	private int _hoveredLaneIndex = -1;
	private double _hoverX = double.NaN;

	private static SolidColorBrush Freeze(Color c)
	{
		SolidColorBrush b = new SolidColorBrush(c);
		b.Freeze();
		return b;
	}

	private static Pen FreezePen(Color c, double thickness)
	{
		Pen p = new Pen(Freeze(c), thickness);
		p.Freeze();
		return p;
	}

	public ActorTimelineControl()
	{
		InitializeComponent();
		_swimlane = new SwimlaneCanvas(this) { VerticalAlignment = VerticalAlignment.Top };
		_hoverOverlay = new HoverOverlayElement(this) { VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
		_axis = new TimeAxisElement(this);
		_minimap = new MinimapElement(this);
		SwimlaneHost.Children.Add(_swimlane);
		SwimlaneHost.Children.Add(_hoverOverlay);
		AxisHost.Children.Add(_axis);
		MinimapHost.Children.Add(_minimap);
		LaneScroller.ScrollChanged += (object _, ScrollChangedEventArgs e) =>
		{
			if (Math.Abs(e.VerticalChange) > 0.1 || Math.Abs(e.ViewportHeightChange) > 0.1)
			{
				_swimlane.InvalidateVisual();
				_hoverOverlay.InvalidateVisual();
			}
		};
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			UpdateScrollerMaxHeight();
			RedrawAll();
		};
		ChipsPanel.SizeChanged += (object _, SizeChangedEventArgs _) => UpdateScrollerMaxHeight();
	}

	public void SetMaximized(bool maximized)
	{
		if (_isMaximized == maximized)
		{
			return;
		}
		_isMaximized = maximized;
		AxisRowDef.Height = new GridLength(maximized ? 22.0 : 18.0);
		MinimapRowDef.Height = new GridLength(maximized ? 42.0 : 30.0);
		ShowAllBtn.Height = maximized ? 36.0 : 28.0;
		ShowAllBtn.FontSize = maximized ? 12.0 : 11.0;
		RedrawAll();
	}

	private void UpdateLayoutMetrics(int visibleLaneCount)
	{
		double chipsH = ChipsPanel.ActualHeight + 8.0;
		double scrubH = (ScrubberRow.Visibility == Visibility.Visible) ? (_isMaximized ? 72.0 : 54.0) : 0.0;
		double avail = (ActualHeight > 40.0)
			? Math.Max(BaseLaneHeight * 2.0, ActualHeight - chipsH - scrubH - 8.0)
			: (BaseLaneHeight * 6.0);

		if (_isMaximized && visibleLaneCount > 0 && ActualHeight > 120.0)
		{
			double targetH = Math.Floor(avail / visibleLaneCount);
			_curLaneHeight = SafeClamp(targetH, 38.0, 64.0);
			double scale = _curLaneHeight / BaseLaneHeight;
			double iconScale = Math.Min(scale, 1.85);
			_curIconSize = Math.Round(BaseIconSize * iconScale);
			_curCastIconSize = Math.Round(BaseCastIconSize * iconScale);
			_curLeftColWidth = Math.Round(BaseLeftColWidth * Math.Min(1.0 + (scale - 1.0) * 0.60, 1.50));
			_curClassIconSize = Math.Round(16.0 * Math.Min(1.0 + (scale - 1.0) * 0.50, 1.50));
			_curNameFont = Math.Round(11.0 * Math.Min(1.0 + (scale - 1.0) * 0.36, 1.36), 1);
			_curSubFont = Math.Round(9.5 * Math.Min(1.0 + (scale - 1.0) * 0.34, 1.32), 1);
			_curTickFont = 11.5;
		}
		else
		{
			_curLaneHeight = BaseLaneHeight;
			_curIconSize = BaseIconSize;
			_curCastIconSize = BaseCastIconSize;
			_curLeftColWidth = BaseLeftColWidth;
			_curClassIconSize = 16.0;
			_curNameFont = 11.0;
			_curSubFont = 9.5;
			_curTickFont = 10.0;
		}
		if (ActualHeight > 40.0)
		{
			LaneScroller.MaxHeight = avail;
		}
	}

	private void UpdateScrollerMaxHeight()
	{
		UpdateLayoutMetrics(VisibleLanes().Count);
	}

	public void Bind(ActorRowVm row, bool compact = true, SavedChartData? chartData = null, IReadOnlyList<ActorRow>? allSnapshotActors = null)
	{
		_fightMode = false;
		_allSkillsMode = false;
		_onLaneClick = null;
		_compact = compact;
		MeterMode newMode = row.CurrentMode;
		bool modeChanged = newMode != _mode;
		_mode = newMode;
		if (modeChanged)
		{
			_hiddenLanes.Clear();
			_outcomeFilter = OutcomeFilter.All;
			_isZoomed = false;
		}

		IReadOnlyList<TimelineRow> src = row.FullTimeline;
		IReadOnlyList<CounterpartRow> cps = row.RawCounterparts;

		Dictionary<string, CounterpartRow> cpByName = new Dictionary<string, CounterpartRow>(StringComparer.OrdinalIgnoreCase);
		foreach (CounterpartRow cp in cps)
		{
			if (!string.IsNullOrWhiteSpace(cp.Name) && !cpByName.ContainsKey(cp.Name))
			{
				cpByName[cp.Name] = cp;
			}
		}

		Dictionary<string, Brush> cpBrushByName = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);
		foreach (CounterpartRowVm cvm in row.Counterparts)
		{
			if (!string.IsNullOrWhiteSpace(cvm.Name) && cvm.BarBrush != null && !cpBrushByName.ContainsKey(cvm.Name))
			{
				cpBrushByName[cvm.Name] = cvm.BarBrush;
			}
		}

		_lanes.Clear();
		_allEvents.Clear();
		Dictionary<string, TargetLane> laneMap = new Dictionary<string, TargetLane>(StringComparer.OrdinalIgnoreCase);

		int minOff = int.MaxValue;
		int maxOff = int.MinValue;
		bool isCc = _mode == MeterMode.Cc || _mode == MeterMode.CcTaken;

		string selfCleanName = string.IsNullOrWhiteSpace(row.DisplayName)
			? "Self / Other"
			: row.DisplayName.Replace(" (You)", "", StringComparison.OrdinalIgnoreCase).Trim();
		for (int i = 0; i < src.Count; i++)
		{
			TimelineRow r = src[i];
			bool isItem = string.Equals(r.Outcome, "Item", StringComparison.OrdinalIgnoreCase);
			string targetName = string.IsNullOrWhiteSpace(r.Target) ? (isItem ? "Items" : selfCleanName) : r.Target;

			if (!laneMap.TryGetValue(targetName, out TargetLane? lane))
			{
				cpByName.TryGetValue(targetName, out CounterpartRow? cp);
				Brush accent = cpBrushByName.TryGetValue(targetName, out Brush? b) ? b : DefaultAccentBrush;
				PlayerClass cls = cp?.Class ?? PlayerClass.Unknown;
				lane = new TargetLane
				{
					Name = targetName,
					Class = cls,
					ClassIcon = (cls != PlayerClass.Unknown) ? ActorRowVm.IconFor(cls) : null,
					AccentBrush = accent,
					Visible = !_hiddenLanes.Contains(targetName)
				};
				laneMap[targetName] = lane;
				_lanes.Add(lane);
			}

			LaneEvent ev = new LaneEvent
			{
				OffsetMs = r.OffsetMs,
				TimeText = string.IsNullOrEmpty(r.Time) ? Num.Offset(r.OffsetMs) : r.Time,
				SkillId = r.SkillId,
				SkillName = SkillRowVm.ResolveName(r.Name, r.SkillId),
				IconName = r.IconName ?? "",
				Amount = r.Damage,
				Crit = r.Crit,
				Miss = r.Miss,
				IsCast = r.IsCast,
				Outcome = r.Outcome ?? "",
				PetName = r.PetName ?? "",
				TargetName = targetName
			};
			lane.Events.Add(ev);
			if (!ev.IsCast && ev.Amount > 0)
			{
				lane.TotalAmount += ev.Amount;
			}
			_allEvents.Add(ev);

			if (r.OffsetMs < minOff)
			{
				minOff = r.OffsetMs;
			}
			int endOff = isCc && r.Damage > 0 ? r.OffsetMs + Math.Min(r.Damage, 20000) : r.OffsetMs;
			if (endOff > maxOff)
			{
				maxOff = endOff;
			}
		}

		// Ensure chronological order per lane for binary search
		for (int i = 0; i < _lanes.Count; i++)
		{
			_lanes[i].Events.Sort((LaneEvent a, LaneEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		}

		// Order lanes by total amount descending, then event count descending
		_lanes.Sort((TargetLane a, TargetLane b) =>
		{
			int cmp = b.TotalAmount.CompareTo(a.TotalAmount);
			if (cmp != 0)
			{
				return cmp;
			}
			cmp = b.Events.Count.CompareTo(a.Events.Count);
			return (cmp != 0) ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
		});

		LanesHeaderLabel.Text = _mode switch
		{
			MeterMode.Healing => "HEALED",
			MeterMode.DamageTaken => "ATTACKERS",
			MeterMode.Cc => "CC TARGETS",
			MeterMode.CcTaken => "CC SOURCES",
			_ => "TARGETS",
		};

		if (_allEvents.Count == 0)
		{
			EventCountLabel.Text = "";
			EmptyLabel.Visibility = Visibility.Visible;
			ScrubberRow.Visibility = Visibility.Collapsed;
			HpWaveToggle.Visibility = Visibility.Collapsed;
			ChipWrap.Children.Clear();
			OutcomeFilterWrap.Children.Clear();
			_minMs = 0.0;
			_maxMs = 10000.0;
			_viewStartMs = 0.0;
			_viewEndMs = 10000.0;
			_isZoomed = false;
			HideTooltip();
			RedrawAll();
			return;
		}

		EmptyLabel.Visibility = Visibility.Collapsed;
		ScrubberRow.Visibility = Visibility.Visible;
		EventCountLabel.Text = $"· {_lanes.Count} {(_lanes.Count == 1 ? "entity" : "entities")} · {_allEvents.Count} events";

		double span = Math.Max(3000.0, maxOff - minOff);
		double pad = Math.Max(500.0, span * 0.025);
		_minMs = Math.Max(0.0, minOff - pad);
		_maxMs = maxOff + pad;
		if (_maxMs - _minMs < 3000.0)
		{
			_maxMs = _minMs + 3000.0;
		}

		if (chartData != null || allSnapshotActors != null)
		{
			PopulateLaneHpWaves(allSnapshotActors, chartData);
		}
		UpdateHpWaveToggleVisibility();

		if (!_isZoomed)
		{
			// Default view: if timeline is long (> 45s) and dense, still show full range so user sees everything immediately,
			// and can zoom with scroll wheel or drag minimap handles.
			_viewStartMs = _minMs;
			_viewEndMs = _maxMs;
		}
		else
		{
			_viewStartMs = SafeClamp(_viewStartMs, _minMs, _maxMs - MinZoomSpanMs);
			_viewEndMs = SafeClamp(_viewEndMs, _viewStartMs + MinZoomSpanMs, _maxMs);
		}

		if (isCc)
		{
			ResolveCcPrioritySegments();
		}
		RebuildChips();
		RebuildOutcomeFilters();
		UpdateShowAllState();
		HideTooltip();
		RedrawAll();
	}

	private static CcCategory ParseOutcomeCategory(string outcome)
	{
		if (string.IsNullOrWhiteSpace(outcome))
		{
			return CcCategory.None;
		}
		return outcome.Trim().ToLowerInvariant() switch
		{
			"stun" => CcCategory.Stun,
			"kd" or "knockdown" => CcCategory.Knockdown,
			"kb" or "knockback" => CcCategory.Knockback,
			"spin" => CcCategory.Spin,
			"aerial" or "aetherhold" => CcCategory.AetherHold,
			"fear" => CcCategory.Fear,
			"sleep" => CcCategory.Sleep,
			"paralyze" => CcCategory.Paralyze,
			"poly" or "polymorph" => CcCategory.Polymorph,
			"pull" => CcCategory.Pull,
			"root" => CcCategory.Root,
			"silence" => CcCategory.Silence,
			"blind" => CcCategory.Blind,
			"bind" => CcCategory.Bind,
			_ => CcRules.ParseCategory(outcome),
		};
	}

	private void ResolveCcPrioritySegments()
	{
		// Group CCs by victim so Rank 1 > Rank 2 > Rank 3 never count or overlap simultaneously on the same victim
		Dictionary<string, List<LaneEvent>> byVictim = new Dictionary<string, List<LaneEvent>>(StringComparer.OrdinalIgnoreCase);
		foreach (TargetLane lane in _lanes)
		{
			foreach (LaneEvent ev in lane.Events)
			{
				CcCategory cat = ParseOutcomeCategory(ev.Outcome);
				int rank = CcRules.PriorityRank(cat);
				ev.CcRank = (rank >= 0) ? rank : 3;
				ev.EffectiveCcMs = 0;
				ev.CcSegments = new List<(double, double)>(2);
				if (ev.IsCast || ev.Amount <= 0)
				{
					continue;
				}
				string victimKey;
				if (_mode == MeterMode.CcTaken)
				{
					victimKey = _fightMode ? lane.Name : "__self__";
				}
				else
				{
					victimKey = string.IsNullOrWhiteSpace(ev.TargetName) ? lane.Name : ev.TargetName;
				}
				if (!byVictim.TryGetValue(victimKey, out List<LaneEvent>? bucket))
				{
					bucket = new List<LaneEvent>(8);
					byVictim[victimKey] = bucket;
				}
				bucket.Add(ev);
			}
		}

		foreach (List<LaneEvent> group in byVictim.Values)
		{
			if (group.Count == 0)
			{
				continue;
			}
			List<double> cuts = new List<double>(group.Count * 2);
			foreach (LaneEvent ev in group)
			{
				double s = ev.OffsetMs;
				double e = ev.OffsetMs + Math.Clamp(ev.Amount, 100, 12000);
				cuts.Add(s);
				cuts.Add(e);
			}
			cuts.Sort();
			for (int i = 0; i < cuts.Count - 1; i++)
			{
				double a = cuts[i];
				double b = cuts[i + 1];
				if (b - a < 1.0)
				{
					continue;
				}
				LaneEvent? winner = null;
				int winRank = int.MaxValue;
				int winStart = int.MaxValue;
				ushort winSkill = ushort.MaxValue;
				foreach (LaneEvent ev in group)
				{
					double es = ev.OffsetMs;
					double ee = ev.OffsetMs + Math.Clamp(ev.Amount, 100, 12000);
					if (es <= a + 0.01 && a + 0.01 < ee)
					{
						int r = ev.CcRank;
						if (r < winRank || (r == winRank && (ev.OffsetMs < winStart || (ev.OffsetMs == winStart && ev.SkillId < winSkill))))
						{
							winRank = r;
							winStart = ev.OffsetMs;
							winSkill = ev.SkillId;
							winner = ev;
						}
					}
				}
				if (winner != null && winner.CcSegments != null)
				{
					winner.EffectiveCcMs += (int)Math.Round(b - a);
					if (winner.CcSegments.Count > 0 && Math.Abs(winner.CcSegments[winner.CcSegments.Count - 1].EndMs - a) < 1.5)
					{
						var prev = winner.CcSegments[winner.CcSegments.Count - 1];
						winner.CcSegments[winner.CcSegments.Count - 1] = (prev.StartMs, b);
					}
					else
					{
						winner.CcSegments.Add((a, b));
					}
				}
			}
		}

		// Hide duplicate internal generic status echoes (e.g. Stumble 8218, Aether's Hold 8224) when fully overlapped (0ms)
		for (int li = 0; li < _lanes.Count; li++)
		{
			_lanes[li].Events.RemoveAll((LaneEvent ev) => !ev.IsCast && ev.EffectiveCcMs <= 0 && CcRules.IsGenericStatusSkill(ev.SkillId));
		}
		_allEvents.RemoveAll((LaneEvent ev) => !ev.IsCast && ev.EffectiveCcMs <= 0 && CcRules.IsGenericStatusSkill(ev.SkillId));
	}

	public void BindFight(IReadOnlyList<ActorRow> actors, MeterMode mode, bool compact, bool useTeamColors, Action<uint>? onPlayerClick = null, IReadOnlyList<ActorRow>? allSnapshotActors = null, bool allSkillsMode = false, SavedChartData? chartData = null)
	{
		bool modeChanged = mode != _mode || !_fightMode || _allSkillsMode != allSkillsMode;
		_fightMode = true;
		_allSkillsMode = allSkillsMode;
		_onLaneClick = onPlayerClick;
		_compact = compact;
		_mode = mode;
		if (modeChanged)
		{
			_hiddenLanes.Clear();
			_outcomeFilter = OutcomeFilter.All;
			_isZoomed = false;
		}

		_lanes.Clear();
		_allEvents.Clear();

		int minOff = int.MaxValue;
		int maxOff = int.MinValue;
		bool isCc = !allSkillsMode && (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken);

		IReadOnlyList<ActorRow> lookupPool = allSnapshotActors ?? actors;
		for (int i = 0; i < actors.Count; i++)
		{
			ActorRow a = actors[i];
			IReadOnlyList<TimelineRow> src = allSkillsMode
				? ActorRowVm.ResolveAllSkillsTimeline(a, out _)
				: ActorRowVm.ResolveTimelineForMode(a, _mode, out _, lookupPool);
			if (src.Count == 0)
			{
				continue;
			}
			string displayName = a.IsSelf ? $"{a.Name} (You)" : a.Name;
			Brush accent;
			if (useTeamColors && (a.Kind != "Npc" || a.OwnerId != 0))
			{
				bool isFriendly = a.IsSelf || a.InParty || a.InAlliance;
				accent = isFriendly ? Infrastructure.TeamColors.FriendlyBrush : Infrastructure.TeamColors.EnemyBrush;
			}
			else
			{
				accent = ActorRowVm.BrushFor(a.Class);
			}

			long modeTotal = allSkillsMode
				? 0L
				: _mode switch
				{
					MeterMode.Healing => a.Healing,
					MeterMode.DamageTaken => a.DamageTaken,
					MeterMode.Cc => a.CcMs,
					MeterMode.CcTaken => a.CcTakenMs,
					_ => a.Damage,
				};

			TargetLane lane = new TargetLane
			{
				ActorId = a.Id,
				Name = displayName,
				Class = a.Class,
				ClassIcon = (a.Class != PlayerClass.Unknown) ? ActorRowVm.IconFor(a.Class) : null,
				AccentBrush = accent,
				TotalAmount = modeTotal,
				Visible = !_hiddenLanes.Contains(displayName)
			};

			for (int j = 0; j < src.Count; j++)
			{
				TimelineRow r = src[j];
				LaneEvent ev = new LaneEvent
				{
					OffsetMs = r.OffsetMs,
					TimeText = string.IsNullOrEmpty(r.Time) ? Num.Offset(r.OffsetMs) : r.Time,
					SkillId = r.SkillId,
					SkillName = SkillRowVm.ResolveName(r.Name, r.SkillId),
					IconName = r.IconName ?? "",
					Amount = r.Damage,
					Crit = r.Crit,
					Miss = r.Miss,
					IsCast = r.IsCast,
					Outcome = r.Outcome ?? "",
					PetName = r.PetName ?? "",
					ActorName = displayName,
					TargetName = string.IsNullOrWhiteSpace(r.Target) ? a.Name : r.Target
				};
				lane.Events.Add(ev);
				_allEvents.Add(ev);

				if (r.OffsetMs < minOff)
				{
					minOff = r.OffsetMs;
				}
				int endOff = isCc && r.Damage > 0 ? r.OffsetMs + Math.Min(r.Damage, 20000) : r.OffsetMs;
				if (endOff > maxOff)
				{
					maxOff = endOff;
				}
			}

			lane.Events.Sort((LaneEvent a, LaneEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
			_lanes.Add(lane);
		}

		LanesHeaderLabel.Text = "PLAYERS";
		HintText.Text = (onPlayerClick != null)
			? "Click player: details · Scroll: zoom · Drag: pan · Right-click chip: solo"
			: "Scroll: zoom · Drag: pan · Right-click chip: solo";

		if (_allEvents.Count == 0)
		{
			EventCountLabel.Text = "";
			EmptyLabel.Visibility = Visibility.Visible;
			ScrubberRow.Visibility = Visibility.Collapsed;
			HpWaveToggle.Visibility = Visibility.Collapsed;
			ChipWrap.Children.Clear();
			OutcomeFilterWrap.Children.Clear();
			_minMs = 0.0;
			_maxMs = 10000.0;
			_viewStartMs = 0.0;
			_viewEndMs = 10000.0;
			_isZoomed = false;
			HideTooltip();
			RedrawAll();
			return;
		}

		EmptyLabel.Visibility = Visibility.Collapsed;
		ScrubberRow.Visibility = Visibility.Visible;
		EventCountLabel.Text = $"· {_lanes.Count} {(_lanes.Count == 1 ? "player" : "players")} · {_allEvents.Count} events";

		double span = Math.Max(3000.0, maxOff - minOff);
		double pad = Math.Max(500.0, span * 0.025);
		_minMs = Math.Max(0.0, minOff - pad);
		_maxMs = maxOff + pad;
		if (_maxMs - _minMs < 3000.0)
		{
			_maxMs = _minMs + 3000.0;
		}

		PopulateLaneHpWaves(lookupPool, chartData);
		UpdateHpWaveToggleVisibility();

		if (!_isZoomed)
		{
			_viewStartMs = _minMs;
			_viewEndMs = _maxMs;
		}
		else
		{
			_viewStartMs = SafeClamp(_viewStartMs, _minMs, _maxMs - MinZoomSpanMs);
			_viewEndMs = SafeClamp(_viewEndMs, _viewStartMs + MinZoomSpanMs, _maxMs);
		}

		if (isCc)
		{
			ResolveCcPrioritySegments();
		}
		RebuildChips();
		RebuildOutcomeFilters();
		UpdateShowAllState();
		HideTooltip();
		RedrawAll();
	}

	private void HpWaveToggle_Click(object sender, RoutedEventArgs e)
	{
		_showHpWave = HpWaveToggle.IsChecked == true;
		HideTooltip();
		RedrawAll();
	}

	private void UpdateHpWaveToggleVisibility()
	{
		bool anyWave = false;
		for (int i = 0; i < _lanes.Count; i++)
		{
			if (_lanes[i].HpWave != null && _lanes[i].HpWave!.Count >= 2)
			{
				anyWave = true;
				break;
			}
		}
		HpWaveToggle.Visibility = anyWave ? Visibility.Visible : Visibility.Collapsed;
		HpWaveToggle.IsChecked = _showHpWave;
	}

	private static double EstimateClassMaxHp(PlayerClass cls)
	{
		return cls switch
		{
			PlayerClass.Templar => 18500.0,
			PlayerClass.Gladiator => 16800.0,
			PlayerClass.Aethertech => 15500.0,
			PlayerClass.Chanter => 14800.0,
			PlayerClass.Cleric => 14500.0,
			PlayerClass.Assassin => 14000.0,
			PlayerClass.Ranger => 13600.0,
			PlayerClass.Gunner => 13500.0,
			PlayerClass.Bard => 13500.0,
			PlayerClass.Sorcerer => 12800.0,
			PlayerClass.Spiritmaster => 12800.0,
			_ => 14500.0,
		};
	}

	private void PopulateLaneHpWaves(IReadOnlyList<ActorRow>? actorPool, SavedChartData? chartData)
	{
		Dictionary<uint, List<ChartHpSample>> realHpById = new Dictionary<uint, List<ChartHpSample>>();
		if (chartData != null)
		{
			for (int i = 0; i < chartData.Series.Count; i++)
			{
				ChartActorSeries s = chartData.Series[i];
				if (s.ActorId != 0 && s.Hp != null && s.Hp.Count >= 2)
				{
					realHpById[s.ActorId] = s.Hp;
				}
			}
		}

		Dictionary<uint, ActorRow> actorById = new Dictionary<uint, ActorRow>();
		Dictionary<string, ActorRow> actorByName = new Dictionary<string, ActorRow>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, List<(int OffsetMs, int Heal)>> incomingHeals = new Dictionary<string, List<(int, int)>>(StringComparer.OrdinalIgnoreCase);

		if (actorPool != null)
		{
			for (int i = 0; i < actorPool.Count; i++)
			{
				ActorRow a = actorPool[i];
				if (a.Id != 0 && !actorById.ContainsKey(a.Id))
				{
					actorById[a.Id] = a;
				}
				if (!string.IsNullOrWhiteSpace(a.Name) && !actorByName.ContainsKey(a.Name))
				{
					actorByName[a.Name] = a;
				}
				IReadOnlyList<TimelineRow> hList = (a.HealTimeline.Count > 0) ? a.HealTimeline : ((a.Healing > 0) ? a.Timeline : Array.Empty<TimelineRow>());
				for (int j = 0; j < hList.Count; j++)
				{
					TimelineRow r = hList[j];
					if (r.IsCast || r.Miss || r.Damage <= 0)
					{
						continue;
					}
					if (a.HealTimeline.Count == 0 && !string.IsNullOrEmpty(r.Outcome))
					{
						continue;
					}
					string tgt = string.IsNullOrWhiteSpace(r.Target) ? a.Name : r.Target;
					if (string.IsNullOrWhiteSpace(tgt))
					{
						continue;
					}
					if (!incomingHeals.TryGetValue(tgt, out List<(int, int)>? bucket))
					{
						bucket = new List<(int, int)>(16);
						incomingHeals[tgt] = bucket;
					}
					bucket.Add((r.OffsetMs, r.Damage));
				}
			}
		}

		for (int i = 0; i < _lanes.Count; i++)
		{
			TargetLane lane = _lanes[i];
			string cleanName = lane.Name.Replace(" (You)", "", StringComparison.OrdinalIgnoreCase).Trim();
			ActorRow? actor = null;
			if (lane.ActorId != 0)
			{
				actorById.TryGetValue(lane.ActorId, out actor);
			}
			if (actor == null && !string.IsNullOrWhiteSpace(cleanName))
			{
				actorByName.TryGetValue(cleanName, out actor);
			}
			uint lookupId = (lane.ActorId != 0) ? lane.ActorId : (actor?.Id ?? 0u);

			// 1. Exact recorded HP% from packets (all new sessions)
			if (lookupId != 0 && realHpById.TryGetValue(lookupId, out List<ChartHpSample>? realHp) && realHp.Count >= 2)
			{
				lane.HpWave = BuildWaveFromSamples(realHp, _minMs, _maxMs);
				lane.HpWaveEstimated = false;
				continue;
			}

			// 2. Fallback synthesis for legacy saved sessions without per-player HP samples
			if (actor == null || (actor.Kind == "Npc" && actor.OwnerId == 0))
			{
				lane.HpWave = null;
				lane.HpWaveEstimated = false;
				continue;
			}

			incomingHeals.TryGetValue(actor.Name, out List<(int OffsetMs, int Heal)>? healsForActor);
			lane.HpWave = SynthesizeLegacyHpWave(actor, healsForActor, chartData, _minMs, _maxMs);
			lane.HpWaveEstimated = true;
		}
	}

	private static List<(double OffsetMs, double HpPct)> BuildWaveFromSamples(List<ChartHpSample> samples, double minMs, double maxMs)
	{
		List<(double OffsetMs, double HpPct)> pts = new List<(double, double)>(samples.Count + 2);
		for (int i = 0; i < samples.Count; i++)
		{
			ChartHpSample s = samples[i];
			double t = s.OffsetMs;
			double hp = Math.Clamp((double)s.HpPct, 0.0, 100.0);
			if (pts.Count > 0 && Math.Abs(t - pts[pts.Count - 1].OffsetMs) < 1.0)
			{
				pts[pts.Count - 1] = (t, Math.Min(pts[pts.Count - 1].HpPct, hp));
			}
			else
			{
				pts.Add((t, hp));
			}
		}
		pts.Sort(((double OffsetMs, double HpPct) a, (double OffsetMs, double HpPct) b) => a.OffsetMs.CompareTo(b.OffsetMs));
		if (pts.Count > 0 && pts[0].OffsetMs > minMs + 100.0)
		{
			double leadHp = (pts[0].HpPct >= 85.0) ? 100.0 : pts[0].HpPct;
			pts.Insert(0, (minMs, leadHp));
		}
		if (pts.Count > 0 && pts[pts.Count - 1].OffsetMs < maxMs - 100.0)
		{
			pts.Add((maxMs, pts[pts.Count - 1].HpPct));
		}
		return pts;
	}

	private static List<(double OffsetMs, double HpPct)> SynthesizeLegacyHpWave(
		ActorRow actor,
		List<(int OffsetMs, int Heal)>? heals,
		SavedChartData? chartData,
		double minMs,
		double maxMs)
	{
		double maxHp = EstimateClassMaxHp(actor.Class);
		// Event kinds: 0 = Damage, 1 = Heal, 2 = Death, 3 = Res, 4 = AlivePing
		List<(double Ms, int Kind, int Amount)> evs = new List<(double, int, int)>(actor.TakenTimeline.Count + (heals?.Count ?? 0) + 16);

		for (int i = 0; i < actor.TakenTimeline.Count; i++)
		{
			TimelineRow r = actor.TakenTimeline[i];
			if (!r.IsCast && !r.Miss && r.Damage > 0)
			{
				evs.Add((r.OffsetMs, 0, r.Damage));
			}
		}
		if (heals != null)
		{
			for (int i = 0; i < heals.Count; i++)
			{
				evs.Add((heals[i].OffsetMs, 1, heals[i].Heal));
			}
		}
		List<double> deathTimes = new List<double>(4);
		if (chartData != null)
		{
			for (int i = 0; i < chartData.Deaths.Count; i++)
			{
				ChartDeathEvent d = chartData.Deaths[i];
				if ((actor.Id != 0 && d.ActorId == actor.Id) || string.Equals(d.ActorName, actor.Name, StringComparison.OrdinalIgnoreCase))
				{
					evs.Add((d.OffsetMs, 2, 0));
					deathTimes.Add(d.OffsetMs);
				}
			}
			for (int i = 0; i < chartData.Resurrections.Count; i++)
			{
				ChartResEvent r = chartData.Resurrections[i];
				if ((actor.Id != 0 && r.ActorId == actor.Id) || string.Equals(r.ActorName, actor.Name, StringComparison.OrdinalIgnoreCase))
				{
					evs.Add((r.OffsetMs, 3, 0));
				}
			}
		}
		// Sample player's own casts/hits as AlivePing so we detect implicit respawns in legacy logs
		int lastPingMs = int.MinValue;
		for (int i = 0; i < actor.Timeline.Count; i++)
		{
			int off = actor.Timeline[i].OffsetMs;
			if (off - lastPingMs >= 1500)
			{
				evs.Add((off, 4, 0));
				lastPingMs = off;
			}
		}

		if (evs.Count == 0)
		{
			return new List<(double, double)> { (minMs, 100.0), (maxMs, 100.0) };
		}
		evs.Sort(((double Ms, int Kind, int Amount) a, (double Ms, int Kind, int Amount) b) =>
		{
			int cmp = a.Ms.CompareTo(b.Ms);
			return (cmp != 0) ? cmp : a.Kind.CompareTo(b.Kind);
		});

		bool isFriendly = actor.IsSelf || actor.InParty || actor.InAlliance;
		List<(double OffsetMs, double HpPct)> pts = new List<(double, double)>(Math.Min(450, evs.Count * 2 + 12));
		double hp = maxHp;
		bool dead = false;
		double curMs = minMs;
		double lastDmgMs = -999999.0;
		double lastDeathMs = -999999.0;

		void Emit(double t, double pct)
		{
			double clamped = Math.Clamp(pct, 0.0, 100.0);
			if (pts.Count > 0)
			{
				var prev = pts[pts.Count - 1];
				if (t <= prev.OffsetMs + 5.0)
				{
					pts[pts.Count - 1] = (prev.OffsetMs, clamped);
					return;
				}
				if (pts.Count >= 2 && Math.Abs(prev.HpPct - clamped) < 0.4 && Math.Abs(pts[pts.Count - 2].HpPct - clamped) < 0.4)
				{
					pts[pts.Count - 1] = (t, clamped);
					return;
				}
			}
			pts.Add((t, clamped));
		}

		void AdvanceRegenTo(double targetMs)
		{
			if (targetMs <= curMs + 50.0)
			{
				curMs = Math.Max(curMs, targetMs);
				return;
			}
			if (dead || hp >= maxHp - 1.0)
			{
				curMs = targetMs;
				return;
			}
			// Step smoothly in ~1.2s chunks so recoveries form curved waves instead of sudden jumps
			double t = curMs;
			while (t < targetMs - 10.0 && hp < maxHp - 1.0)
			{
				double nextT = Math.Min(targetMs, t + 1200.0);
				double dtSec = (nextT - t) / 1000.0;
				double sinceDmg = nextT - lastDmgMs;
				double ratePerSec = (sinceDmg >= 3500.0)
					? 0.095 // natural out-of-combat regen / post-skirmish recovery
					: (isFriendly ? 0.014 : 0.032); // gentle unlogged potion/HoT drift (higher for enemies whose heals aren't fully logged)
				if (ratePerSec > 0.0)
				{
					hp = Math.Min(maxHp, hp + maxHp * ratePerSec * dtSec);
					Emit(nextT, hp / maxHp * 100.0);
				}
				t = nextT;
			}
			curMs = targetMs;
		}

		bool DeathSoon(double t)
		{
			for (int k = 0; k < deathTimes.Count; k++)
			{
				double dt = deathTimes[k] - t;
				if (dt >= -100.0 && dt <= 1400.0)
				{
					return true;
				}
			}
			return false;
		}

		Emit(minMs, 100.0);
		for (int i = 0; i < evs.Count; i++)
		{
			var (t, kind, amt) = evs[i];
			if (t < minMs)
			{
				t = minMs;
			}
			AdvanceRegenTo(t);

			if (kind == 2) // Death
			{
				if (!dead && t > minMs + 150.0)
				{
					Emit(t - 120.0, hp / maxHp * 100.0);
				}
				hp = 0.0;
				dead = true;
				lastDeathMs = t;
				Emit(t, 0.0);
			}
			else if (kind == 3) // Resurrection
			{
				if (dead && t > minMs + 150.0)
				{
					Emit(t - 100.0, 0.0);
				}
				dead = false;
				hp = maxHp * 0.45;
				lastDmgMs = t - 2000.0;
				Emit(t, 45.0);
			}
			else if (kind == 4) // AlivePing
			{
				if (dead && t - lastDeathMs > 2500.0)
				{
					Emit(Math.Max(lastDeathMs + 200.0, t - 400.0), 0.0);
					dead = false;
					hp = maxHp;
					Emit(t - 80.0, 100.0);
				}
			}
			else if (kind == 0) // Damage taken
			{
				if (dead && t - lastDeathMs > 4000.0)
				{
					Emit(Math.Max(lastDeathMs + 200.0, t - 400.0), 0.0);
					dead = false;
					hp = maxHp;
					Emit(t - 150.0, 100.0);
				}
				if (!dead)
				{
					if (pts.Count > 0 && t - pts[pts.Count - 1].OffsetMs > 300.0)
					{
						Emit(t - 120.0, hp / maxHp * 100.0);
					}
					double floorHp = DeathSoon(t) ? (maxHp * 0.02) : (maxHp * 0.09);
					hp = Math.Max(floorHp, hp - amt);
					lastDmgMs = t;
					Emit(t, hp / maxHp * 100.0);
				}
			}
			else if (kind == 1) // Heal received
			{
				if (!dead)
				{
					if (pts.Count > 0 && t - pts[pts.Count - 1].OffsetMs > 300.0)
					{
						Emit(t - 120.0, hp / maxHp * 100.0);
					}
					hp = Math.Min(maxHp, hp + amt);
					Emit(t, hp / maxHp * 100.0);
				}
			}
		}

		AdvanceRegenTo(maxMs);
		Emit(maxMs, dead ? 0.0 : (hp / maxHp * 100.0));
		return pts;
	}

	private static double? SampleHpAt(TargetLane lane, double ms)
	{
		List<(double OffsetMs, double HpPct)>? wave = lane.HpWave;
		if (wave == null || wave.Count == 0)
		{
			return null;
		}
		if (ms <= wave[0].OffsetMs)
		{
			return wave[0].HpPct;
		}
		int last = wave.Count - 1;
		if (ms >= wave[last].OffsetMs)
		{
			return wave[last].HpPct;
		}
		int lo = 0;
		int hi = last;
		while (lo + 1 < hi)
		{
			int mid = (lo + hi) >> 1;
			if (wave[mid].OffsetMs <= ms)
			{
				lo = mid;
			}
			else
			{
				hi = mid;
			}
		}
		return wave[lo].HpPct;
	}

	private static Brush BrushForHpPct(double hpPct)
	{
		if (hpPct >= 62.0)
		{
			return HpHighBrush;
		}
		if (hpPct >= 30.0)
		{
			return HpMidBrush;
		}
		return HpLowBrush;
	}

	public void ToggleOutcomeFilter(OutcomeFilter filter)
	{
		_outcomeFilter = (_outcomeFilter == filter) ? OutcomeFilter.All : filter;
		RebuildOutcomeFilters();
		HideTooltip();
		RedrawAll();
	}

	private bool MatchesOutcomeFilter(LaneEvent ev)
	{
		if (_outcomeFilter == OutcomeFilter.All)
		{
			return true;
		}
		if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
		{
			return _outcomeFilter switch
			{
				OutcomeFilter.Godstone => ev.Crit,
				OutcomeFilter.SkillCc => !ev.Crit,
				_ => true,
			};
		}
		return _outcomeFilter switch
		{
			OutcomeFilter.Crit => !ev.IsCast && ev.Crit,
			OutcomeFilter.Dodge => !ev.IsCast && string.Equals(ev.Outcome, "Dodge", StringComparison.OrdinalIgnoreCase),
			OutcomeFilter.Parry => !ev.IsCast && string.Equals(ev.Outcome, "Parry", StringComparison.OrdinalIgnoreCase),
			OutcomeFilter.Block => !ev.IsCast && string.Equals(ev.Outcome, "Block", StringComparison.OrdinalIgnoreCase),
			OutcomeFilter.Resist => !ev.IsCast && string.Equals(ev.Outcome, "Resist", StringComparison.OrdinalIgnoreCase),
			OutcomeFilter.Miss => !ev.IsCast && ev.Miss && string.IsNullOrEmpty(ev.Outcome),
			OutcomeFilter.Normal => !ev.IsCast && !ev.Crit && !ev.Miss && string.IsNullOrEmpty(ev.Outcome),
			OutcomeFilter.Items => string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase),
			_ => true,
		};
	}

	private (Brush Brush, int Priority) TickStyleFor(LaneEvent ev, bool isCc, bool isHeal)
	{
		if (isCc)
		{
			if (ev.Crit)
			{
				return (GodstoneGoldBrush, 6);
			}
			return ev.CcRank switch
			{
				0 => (CcR0TextBrush, 6),
				1 => (CcR1TextBrush, 5),
				2 => (CcR2TextBrush, 4),
				_ => (CcR3TextBrush, 3),
			};
		}
		if (string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase))
		{
			return (ItemTealBrush, 5);
		}
		if (ev.IsCast)
		{
			return (TickCastBrush, 0);
		}
		if (isHeal)
		{
			return ev.Crit ? (CritGoldBrush, 5) : (TickHealBrush, 2);
		}
		if (!string.IsNullOrEmpty(ev.Outcome))
		{
			if (string.Equals(ev.Outcome, "Dodge", StringComparison.OrdinalIgnoreCase))
			{
				return (DodgeCyanBrush, 4);
			}
			if (string.Equals(ev.Outcome, "Resist", StringComparison.OrdinalIgnoreCase))
			{
				return (ResistMagentaBrush, 4);
			}
			if (string.Equals(ev.Outcome, "Parry", StringComparison.OrdinalIgnoreCase))
			{
				return (ParryOrangeBrush, 4);
			}
			if (string.Equals(ev.Outcome, "Block", StringComparison.OrdinalIgnoreCase))
			{
				return (BlockIndigoBrush, 4);
			}
		}
		if (ev.Miss)
		{
			return (MissRedBrush, 4);
		}
		if (ev.Crit)
		{
			return (CritGoldBrush, 5);
		}
		return (TickNormalBrush, 1);
	}

	private Pen OutlinePenFor(LaneEvent ev, bool isCc, bool isHeal)
	{
		if (isCc)
		{
			if (ev.Crit)
			{
				return GodstoneOutlinePen;
			}
			return ev.CcRank switch
			{
				0 => CcR0EdgePen,
				1 => CcR1EdgePen,
				2 => CcR2EdgePen,
				_ => CcR3EdgePen,
			};
		}
		if (string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase))
		{
			return ItemOutlinePen;
		}
		if (ev.IsCast)
		{
			return CastBorderPen;
		}
		if (isHeal)
		{
			return ev.Crit ? CritOutlinePen : HealBorderPen;
		}
		if (_outcomeFilter == OutcomeFilter.Crit)
		{
			return CritOutlinePen;
		}
		if (_outcomeFilter == OutcomeFilter.Dodge)
		{
			return DodgeOutlinePen;
		}
		if (_outcomeFilter == OutcomeFilter.Parry)
		{
			return ParryOutlinePen;
		}
		if (_outcomeFilter == OutcomeFilter.Block)
		{
			return BlockOutlinePen;
		}
		if (_outcomeFilter == OutcomeFilter.Resist)
		{
			return ResistOutlinePen;
		}
		if (_outcomeFilter == OutcomeFilter.Miss)
		{
			return MissOutlinePen;
		}
		if (!string.IsNullOrEmpty(ev.Outcome))
		{
			if (string.Equals(ev.Outcome, "Dodge", StringComparison.OrdinalIgnoreCase))
			{
				return DodgeOutlinePen;
			}
			if (string.Equals(ev.Outcome, "Resist", StringComparison.OrdinalIgnoreCase))
			{
				return ResistOutlinePen;
			}
			if (string.Equals(ev.Outcome, "Parry", StringComparison.OrdinalIgnoreCase))
			{
				return ParryOutlinePen;
			}
			if (string.Equals(ev.Outcome, "Block", StringComparison.OrdinalIgnoreCase))
			{
				return BlockOutlinePen;
			}
		}
		if (ev.Miss)
		{
			return MissOutlinePen;
		}
		if (ev.Crit)
		{
			return CritOutlinePen;
		}
		return IconBorderPen;
	}

	private static Brush BrushForOutcome(string outcome, bool crit, bool miss)
	{
		if (!string.IsNullOrEmpty(outcome))
		{
			if (string.Equals(outcome, "Dodge", StringComparison.OrdinalIgnoreCase))
			{
				return DodgeCyanBrush;
			}
			if (string.Equals(outcome, "Parry", StringComparison.OrdinalIgnoreCase))
			{
				return ParryOrangeBrush;
			}
			if (string.Equals(outcome, "Block", StringComparison.OrdinalIgnoreCase))
			{
				return BlockIndigoBrush;
			}
			if (string.Equals(outcome, "Resist", StringComparison.OrdinalIgnoreCase))
			{
				return ResistMagentaBrush;
			}
		}
		if (miss)
		{
			return MissRedBrush;
		}
		if (crit)
		{
			return CritGoldBrush;
		}
		return FgBright;
	}

	private void RebuildOutcomeFilters()
	{
		OutcomeFilterWrap.Children.Clear();
		if (_allEvents.Count == 0 || _mode == MeterMode.Healing)
		{
			return;
		}

		bool isCc = _mode == MeterMode.Cc || _mode == MeterMode.CcTaken;
		if (isCc)
		{
			int total = 0;
			int gs = 0;
			int sk = 0;
			foreach (TargetLane lane in _lanes)
			{
				if (!lane.Visible)
				{
					continue;
				}
				foreach (LaneEvent ev in lane.Events)
				{
					total++;
					if (ev.Crit)
					{
						gs++;
					}
					else
					{
						sk++;
					}
				}
			}
			if (total == 0)
			{
				return;
			}
			if (gs > 0)
			{
				AddOutcomePill(OutcomeFilter.Godstone, $"Godstone {100.0 * gs / total:0.0}%", gs, GodstoneGoldBrush);
			}
			if (sk > 0)
			{
				AddOutcomePill(OutcomeFilter.SkillCc, $"Skill CC {100.0 * sk / total:0.0}%", sk, CcDurEdge);
			}
		}
		else
		{
			int attempts = 0;
			int landedHits = 0;
			int crits = 0;
			int dodges = 0;
			int parries = 0;
			int blocks = 0;
			int resists = 0;
			int misses = 0;
			int normals = 0;
			int items = 0;

			foreach (TargetLane lane in _lanes)
			{
				if (!lane.Visible)
				{
					continue;
				}
				foreach (LaneEvent ev in lane.Events)
				{
					if (string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase))
					{
						items++;
						continue;
					}
					if (ev.IsCast)
					{
						continue;
					}
					attempts++;
					if (!ev.Miss)
					{
						landedHits++;
					}
					if (ev.Crit)
					{
						crits++;
					}
					if (string.Equals(ev.Outcome, "Dodge", StringComparison.OrdinalIgnoreCase))
					{
						dodges++;
					}
					else if (string.Equals(ev.Outcome, "Parry", StringComparison.OrdinalIgnoreCase))
					{
						parries++;
					}
					else if (string.Equals(ev.Outcome, "Block", StringComparison.OrdinalIgnoreCase))
					{
						blocks++;
					}
					else if (string.Equals(ev.Outcome, "Resist", StringComparison.OrdinalIgnoreCase))
					{
						resists++;
					}
					else if (ev.Miss)
					{
						misses++;
					}
					else if (!ev.Crit)
					{
						normals++;
					}
				}
			}
			if (attempts == 0 && items == 0)
			{
				return;
			}
			if (crits > 0)
			{
				double pct = (landedHits > 0) ? (100.0 * crits / landedHits) : (100.0 * crits / attempts);
				AddOutcomePill(OutcomeFilter.Crit, $"Crit {pct:0.0}%", crits, CritGoldBrush);
			}
			if (blocks > 0)
			{
				AddOutcomePill(OutcomeFilter.Block, $"Block {100.0 * blocks / attempts:0.0}%", blocks, BlockIndigoBrush);
			}
			if (parries > 0)
			{
				AddOutcomePill(OutcomeFilter.Parry, $"Parry {100.0 * parries / attempts:0.0}%", parries, ParryOrangeBrush);
			}
			if (dodges > 0)
			{
				AddOutcomePill(OutcomeFilter.Dodge, $"Dodge {100.0 * dodges / attempts:0.0}%", dodges, DodgeCyanBrush);
			}
			if (resists > 0)
			{
				AddOutcomePill(OutcomeFilter.Resist, $"Resist {100.0 * resists / attempts:0.0}%", resists, ResistMagentaBrush);
			}
			if (misses > 0)
			{
				AddOutcomePill(OutcomeFilter.Miss, $"Miss {100.0 * misses / attempts:0.0}%", misses, MissRedBrush);
			}
			if (normals > 0)
			{
				AddOutcomePill(OutcomeFilter.Normal, $"Normal {100.0 * normals / attempts:0.0}%", normals, FgMuted);
			}
			if (items > 0)
			{
				AddOutcomePill(OutcomeFilter.Items, $"Items ({items})", items, ItemTealBrush);
			}
		}

		if (_outcomeFilter != OutcomeFilter.All)
		{
			TextBlock clearBtn = new TextBlock
			{
				Text = "Clear filter",
				FontSize = 10.5,
				Foreground = LinkBlue,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(4.0, 2.0, 0.0, 3.0),
				Cursor = Cursors.Hand
			};
			clearBtn.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				_outcomeFilter = OutcomeFilter.All;
				RebuildOutcomeFilters();
				HideTooltip();
				RedrawAll();
			};
			OutcomeFilterWrap.Children.Add(clearBtn);
		}
	}

	private void AddOutcomePill(OutcomeFilter filter, string label, int count, Brush colorBrush)
	{
		bool active = _outcomeFilter == filter;
		bool dimmed = _outcomeFilter != OutcomeFilter.All && !active;

		Color c = (colorBrush is SolidColorBrush scb) ? scb.Color : Colors.White;
		Brush bg = active ? Freeze(Color.FromArgb(48, c.R, c.G, c.B)) : ChipBgOff;
		Brush border = active ? colorBrush : Freeze(Color.FromArgb(115, c.R, c.G, c.B));

		Border pill = new Border
		{
			CornerRadius = new CornerRadius(4.0),
			BorderThickness = new Thickness(active ? 1.4 : 1.0),
			Padding = new Thickness(6.0, 2.0, 7.0, 2.0),
			Margin = new Thickness(0.0, 0.0, 5.0, 3.0),
			Cursor = Cursors.Hand,
			Background = bg,
			BorderBrush = border,
			Opacity = dimmed ? 0.45 : 1.0,
			ToolTip = active ? "Click to show all skills" : $"Click to show only {label} skills"
		};

		StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
		sp.Children.Add(new Border
		{
			Width = 8.0,
			Height = 8.0,
			CornerRadius = new CornerRadius(2.0),
			BorderBrush = colorBrush,
			BorderThickness = new Thickness(1.6),
			Background = active ? colorBrush : Brushes.Transparent,
			Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		sp.Children.Add(new TextBlock
		{
			Text = label,
			FontSize = 10.5,
			FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
			Foreground = active ? FgBright : colorBrush,
			VerticalAlignment = VerticalAlignment.Center
		});
		sp.Children.Add(new TextBlock
		{
			Text = $"({count})",
			FontSize = 10.0,
			Foreground = FgMuted,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		pill.Child = sp;

		pill.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			ToggleOutcomeFilter(filter);
		};
		OutcomeFilterWrap.Children.Add(pill);
	}

	private void RebuildChips()
	{
		ChipWrap.Children.Clear();
		if (_lanes.Count == 0)
		{
			return;
		}
		foreach (TargetLane lane in _lanes)
		{
			TargetLane captured = lane;
			Border chip = new Border
			{
				CornerRadius = new CornerRadius(4.0),
				BorderThickness = new Thickness(1.0),
				Padding = new Thickness(6.0, 3.0, 7.0, 3.0),
				Margin = new Thickness(0.0, 0.0, 5.0, 4.0),
				Cursor = Cursors.Hand,
				Background = lane.Visible ? ChipBgOn : ChipBgOff,
				BorderBrush = lane.Visible ? ChipEdgeOn : ChipEdgeOff,
				Opacity = lane.Visible ? 1.0 : 0.42,
				ToolTip = $"{lane.Name} · {lane.Events.Count} events (Click: toggle · Right-click: solo)"
			};

			StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
			sp.Children.Add(new Border
			{
				Width = 3.0,
				Height = 12.0,
				CornerRadius = new CornerRadius(1.5),
				Background = lane.AccentBrush,
				Margin = new Thickness(0.0, 0.0, 5.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
			if (lane.ClassIcon != null)
			{
				Image img = new Image
				{
					Source = lane.ClassIcon,
					Width = 13.0,
					Height = 13.0,
					Margin = new Thickness(0.0, 0.0, 4.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				};
				RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
				sp.Children.Add(img);
			}
			sp.Children.Add(new TextBlock
			{
				Text = lane.Name,
				FontSize = 11.0,
				Foreground = FgBright,
				VerticalAlignment = VerticalAlignment.Center,
				MaxWidth = 125.0,
				TextTrimming = TextTrimming.CharacterEllipsis
			});
			sp.Children.Add(new TextBlock
			{
				Text = lane.Events.Count.ToString(CultureInfo.InvariantCulture),
				FontSize = 10.5,
				Foreground = FgMuted,
				Margin = new Thickness(5.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});

			chip.Child = sp;
			chip.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				captured.Visible = !captured.Visible;
				if (captured.Visible)
				{
					_hiddenLanes.Remove(captured.Name);
				}
				else
				{
					_hiddenLanes.Add(captured.Name);
				}
				RebuildChips();
				RebuildOutcomeFilters();
				RedrawAll();
			};
			chip.MouseRightButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				e.Handled = true;
				int visibleCount = _lanes.Count((TargetLane l) => l.Visible);
				bool alreadySolo = visibleCount == 1 && captured.Visible;
				_hiddenLanes.Clear();
				foreach (TargetLane l in _lanes)
				{
					l.Visible = alreadySolo || ReferenceEquals(l, captured);
					if (!l.Visible)
					{
						_hiddenLanes.Add(l.Name);
					}
				}
				RebuildChips();
				RebuildOutcomeFilters();
				RedrawAll();
			};
			ChipWrap.Children.Add(chip);
		}

		bool anyVisible = _lanes.Any((TargetLane l) => l.Visible);
		TextBlock toggleAll = new TextBlock
		{
			Text = anyVisible ? "Hide all" : "Show all",
			FontSize = 11.0,
			Foreground = LinkBlue,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(4.0, 3.0, 0.0, 4.0),
			Cursor = Cursors.Hand
		};
		toggleAll.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			bool nextVisible = !anyVisible;
			_hiddenLanes.Clear();
			foreach (TargetLane l in _lanes)
			{
				l.Visible = nextVisible;
				if (!nextVisible)
				{
					_hiddenLanes.Add(l.Name);
				}
			}
			RebuildChips();
			RebuildOutcomeFilters();
			RedrawAll();
		};
		ChipWrap.Children.Add(toggleAll);
	}

	private static int LowerBound(List<LaneEvent> list, double minMs)
	{
		int lo = 0;
		int hi = list.Count;
		while (lo < hi)
		{
			int mid = lo + ((hi - lo) >> 1);
			if (list[mid].OffsetMs < minMs)
			{
				lo = mid + 1;
			}
			else
			{
				hi = mid;
			}
		}
		return lo;
	}

	private List<TargetLane> VisibleLanes()
	{
		if (_visibleLanesVersion == _dataVersion)
		{
			return _visibleLanesCache;
		}
		_visibleLanesCache.Clear();
		for (int i = 0; i < _lanes.Count; i++)
		{
			TargetLane lane = _lanes[i];
			if (!lane.Visible)
			{
				continue;
			}
			if (_outcomeFilter != OutcomeFilter.All)
			{
				bool any = false;
				for (int j = 0; j < lane.Events.Count; j++)
				{
					if (MatchesOutcomeFilter(lane.Events[j]))
					{
						any = true;
						break;
					}
				}
				if (!any)
				{
					continue;
				}
			}
			_visibleLanesCache.Add(lane);
		}
		_visibleLanesVersion = _dataVersion;
		return _visibleLanesCache;
	}

	private static double SafeClamp(double value, double min, double max)
	{
		if (double.IsNaN(value) || double.IsInfinity(value))
		{
			return min;
		}
		if (max <= min)
		{
			return min;
		}
		return (value < min) ? min : ((value > max) ? max : value);
	}

	private void SetViewWindow(double startMs, double endMs)
	{
		double totalSpan = Math.Max(1.0, _maxMs - _minMs);
		double minSpan = Math.Min(MinZoomSpanMs, totalSpan);
		double span = SafeClamp(endMs - startMs, minSpan, totalSpan);
		startMs = SafeClamp(startMs, _minMs, _maxMs - span);
		endMs = Math.Min(_maxMs, startMs + span);
		if (endMs - startMs < minSpan)
		{
			endMs = Math.Min(_maxMs, startMs + minSpan);
		}
		_viewStartMs = startMs;
		_viewEndMs = endMs;
		_isZoomed = (startMs > _minMs + 50.0) || (endMs < _maxMs - 50.0);
		UpdateShowAllState();
		RedrawViewport();
	}

	private void ResetZoom()
	{
		_viewStartMs = _minMs;
		_viewEndMs = _maxMs;
		_isZoomed = false;
		UpdateShowAllState();
		RedrawViewport();
	}

	private void UpdateShowAllState()
	{
		ShowAllBtn.Opacity = _isZoomed ? 1.0 : 0.45;
		ShowAllBtn.IsEnabled = _isZoomed;
	}

	private void ShowAll_Click(object sender, RoutedEventArgs e)
	{
		ResetZoom();
	}

	private void LaneScroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		// Shift + Wheel scrolls lanes vertically; normal Wheel zooms the timeline horizontally (like WarcraftLogs / reference)
		if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 || _allEvents.Count == 0)
		{
			return;
		}
		Point p = e.GetPosition(_swimlane);
		double trackLeft = _curLeftColWidth + TrackPadLeft;
		double trackRight = Math.Max(trackLeft + 10.0, _swimlane.ActualWidth - TrackPadRight);
		if (p.X < _curLeftColWidth)
		{
			// Scrolling over the left player names scrolls lanes vertically
			return;
		}
		e.Handled = true;
		double frac = Math.Clamp((p.X - trackLeft) / (trackRight - trackLeft), 0.0, 1.0);
		double anchorMs = _viewStartMs + frac * (_viewEndMs - _viewStartMs);
		double factor = (e.Delta > 0) ? 0.78 : 1.28;
		double newSpan = (_viewEndMs - _viewStartMs) * factor;
		double newStart = anchorMs - frac * newSpan;
		SetViewWindow(newStart, newStart + newSpan);
	}

	private void UpdateZoomLod(List<TargetLane> vis)
	{
		double spanMs = Math.Max(1.0, _viewEndMs - _viewStartMs);
		double padMs = spanMs * 0.05;
		double visMin = _viewStartMs - padMs;
		double visMax = _viewEndMs + padMs;
		double approxTrackW = (_swimlane.ActualWidth > _curLeftColWidth + 60.0)
			? (_swimlane.ActualWidth - _curLeftColWidth - TrackPadLeft - TrackPadRight)
			: 760.0;
		double laneIconLimit = Math.Max(55.0, approxTrackW / 8.5);
		int totalVisible = 0;
		int maxInLane = 0;
		bool filterAll = _outcomeFilter == OutcomeFilter.All;
		for (int i = 0; i < vis.Count; i++)
		{
			List<LaneEvent> evs = vis[i].Events;
			int start = LowerBound(evs, visMin);
			int cnt = 0;
			if (filterAll)
			{
				int end = LowerBound(evs, visMax + 0.001);
				cnt = Math.Max(0, end - start);
			}
			else
			{
				for (int j = start; j < evs.Count; j++)
				{
					LaneEvent ev = evs[j];
					if (ev.OffsetMs > visMax)
					{
						break;
					}
					if (MatchesOutcomeFilter(ev))
					{
						cnt++;
					}
				}
			}
			totalVisible += cnt;
			if (cnt > maxInLane)
			{
				maxInLane = cnt;
			}
		}
		_compactTickMode = spanMs > 45000.0 && (totalVisible > 480 || maxInLane > laneIconLimit);
		if (ZoomHintBadge != null)
		{
			Visibility targetVis = (_compactTickMode && vis.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
			if (ZoomHintBadge.Visibility != targetVis)
			{
				ZoomHintBadge.Visibility = targetVis;
			}
		}
	}

	private void SyncHorizontalScrollBar()
	{
		if (TimelineHScroll == null)
		{
			return;
		}
		double total = Math.Max(0.0, _maxMs - _minMs);
		double span = Math.Clamp(_viewEndMs - _viewStartMs, 1.0, Math.Max(1.0, total));
		double maxScroll = Math.Max(0.0, total - span);
		double trackW = Math.Max(120.0, TimelineHScroll.ActualWidth - 4.0);
		double minThumbFrac = Math.Clamp(36.0 / trackW, 0.03, 0.25);
		double minVp = (maxScroll > 0.0) ? (maxScroll * minThumbFrac / (1.0 - minThumbFrac)) : span;
		_syncingHScroll = true;
		try
		{
			TimelineHScroll.Minimum = 0.0;
			TimelineHScroll.Maximum = maxScroll;
			TimelineHScroll.ViewportSize = Math.Max(span, minVp);
			TimelineHScroll.SmallChange = Math.Max(50.0, span * 0.10);
			TimelineHScroll.LargeChange = Math.Max(100.0, span * 0.85);
			TimelineHScroll.Value = Math.Clamp(_viewStartMs - _minMs, 0.0, maxScroll);
			TimelineHScroll.IsEnabled = maxScroll > 1.0;
		}
		finally
		{
			_syncingHScroll = false;
		}
	}

	private void TimelineHScroll_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		SyncHorizontalScrollBar();
	}

	private void TimelineHScroll_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_syncingHScroll || _allEvents.Count == 0)
		{
			return;
		}
		double total = Math.Max(0.0, _maxMs - _minMs);
		double span = Math.Clamp(_viewEndMs - _viewStartMs, 1.0, Math.Max(1.0, total));
		double newStart = Math.Clamp(_minMs + e.NewValue, _minMs, Math.Max(_minMs, _maxMs - span));
		_viewStartMs = newStart;
		_viewEndMs = Math.Min(_maxMs, newStart + span);
		HideTooltip();
		RedrawViewport();
	}

	private void RedrawViewport()
	{
		List<TargetLane> vis = VisibleLanes();
		UpdateZoomLod(vis);
		SyncHorizontalScrollBar();
		_swimlane.InvalidateVisual();
		_hoverOverlay.InvalidateVisual();
		_axis.InvalidateVisual();
		_minimap.InvalidateVisual();
	}

	private void RedrawAll()
	{
		_dataVersion++;
		List<TargetLane> vis = VisibleLanes();
		UpdateLayoutMetrics(vis.Count);
		UpdateZoomLod(vis);
		SyncHorizontalScrollBar();
		double neededHeight = (vis.Count > 0) ? (vis.Count * _curLaneHeight) : 0.0;
		if (double.IsNaN(_swimlane.Height) || Math.Abs(_swimlane.Height - neededHeight) > 0.5)
		{
			_swimlane.Height = neededHeight;
			_hoverOverlay.Height = neededHeight;
		}
		_swimlane.InvalidateVisual();
		_hoverOverlay.InvalidateVisual();
		_axis.InvalidateVisual();
		_minimap.InvalidateVisual();
	}

	private (string Text, Brush Foreground) FormatEventValue(LaneEvent ev)
	{
		if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
		{
			string cat = !string.IsNullOrEmpty(ev.Outcome) ? $" · {ev.Outcome}" : "";
			string gs = ev.Crit ? " · Godstone" : "";
			Brush ccBrush = ev.Crit
				? GodstoneGoldBrush
				: (ev.CcRank switch
				{
					0 => CcR0TextBrush,
					1 => CcR1TextBrush,
					2 => CcR2TextBrush,
					_ => CcR3TextBrush,
				});
			if (ev.EffectiveCcMs <= 0)
			{
				return ($"Overlapped (0s){cat}{gs}", FgMuted);
			}
			int showMs = (ev.EffectiveCcMs > 0) ? ev.EffectiveCcMs : ev.Amount;
			string dur = (showMs > 0) ? CcRules.FormatSeconds(showMs) : "Applied";
			return (dur + cat + gs, ccBrush);
		}
		if (string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase))
		{
			return ("Item used", ItemTealBrush);
		}
		if (ev.IsCast)
		{
			return ("Cast", FgMuted);
		}
		if (ev.Miss)
		{
			string txt = !string.IsNullOrEmpty(ev.Outcome) ? ev.Outcome : "Miss";
			return (txt, BrushForOutcome(ev.Outcome, false, true));
		}
		if (_mode == MeterMode.Healing)
		{
			if (ev.Amount <= 0)
			{
				return ("Full HP", FgMuted);
			}
			string amt = Num.Exact(ev.Amount);
			string txt = !string.IsNullOrEmpty(ev.Outcome) ? $"+{amt} ({ev.Outcome})" : $"+{amt}";
			return (txt, ev.Crit ? CritGoldBrush : HealBorderBrush);
		}
		if (ev.Amount <= 0 && !ev.Miss && string.IsNullOrEmpty(ev.Outcome))
		{
			return ("Skill / Buff", FgMuted);
		}
		string dmg = Num.Exact(ev.Amount);
		string extra = !string.IsNullOrEmpty(ev.Outcome) ? $" ({ev.Outcome})" : "";
		return (ev.Crit ? $"{dmg} CRIT{extra}" : $"{dmg}{extra}", BrushForOutcome(ev.Outcome, ev.Crit, false));
	}

	private List<LaneEvent> CollectSkillGroup(TargetLane lane, LaneEvent anchor)
	{
		// In Fight mode all targets of an AoE are on the caster's lane; in single-player Details mode they span across target lanes
		List<TargetLane> searchLanes = _fightMode ? new List<TargetLane> { lane } : VisibleLanes();

		bool SameSkill(LaneEvent ev) => (anchor.SkillId != 0)
			? (ev.SkillId == anchor.SkillId)
			: string.Equals(ev.SkillName, anchor.SkillName, StringComparison.OrdinalIgnoreCase);

		int centerMs = anchor.OffsetMs;
		if (anchor.IsCast)
		{
			// Find the first actual hit/heal landed after this cast (up to 2.4s cast time)
			int bestAfter = int.MaxValue;
			int minCastWin = anchor.OffsetMs - 50;
			int maxCastWin = anchor.OffsetMs + 2400;
			foreach (TargetLane sl in searchLanes)
			{
				int start = LowerBound(sl.Events, minCastWin);
				for (int i = start; i < sl.Events.Count; i++)
				{
					LaneEvent ev = sl.Events[i];
					if (ev.OffsetMs > maxCastWin)
					{
						break;
					}
					if (ev.IsCast || !MatchesOutcomeFilter(ev) || !SameSkill(ev))
					{
						continue;
					}
					if (ev.OffsetMs < bestAfter)
					{
						bestAfter = ev.OffsetMs;
					}
				}
			}
			if (bestAfter != int.MaxValue)
			{
				centerMs = bestAfter;
			}
		}

		int burstHalfWin = (_mode == MeterMode.Healing) ? 400 : 300;
		int minBurst = centerMs - burstHalfWin;
		int maxBurst = centerMs + burstHalfWin;
		List<LaneEvent> raw = new List<LaneEvent>(6);
		foreach (TargetLane sl in searchLanes)
		{
			int start = LowerBound(sl.Events, minBurst);
			for (int i = start; i < sl.Events.Count; i++)
			{
				LaneEvent ev = sl.Events[i];
				if (ev.OffsetMs > maxBurst)
				{
					break;
				}
				if (ev.IsCast || !MatchesOutcomeFilter(ev) || !SameSkill(ev))
				{
					continue;
				}
				raw.Add(ev);
			}
		}

		if (raw.Count == 0)
		{
			raw.Add(anchor);
			return raw;
		}

		// Deduplicate duplicate entries for the exact same target in the same burst (e.g. Heal + 0-amount effect row on the same player)
		if (_mode == MeterMode.Healing || _mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
		{
			Dictionary<string, LaneEvent> bestPerTarget = new Dictionary<string, LaneEvent>(StringComparer.OrdinalIgnoreCase);
			foreach (LaneEvent ev in raw)
			{
				string key = ev.TargetName;
				if (!bestPerTarget.TryGetValue(key, out LaneEvent? existing) || ev.Amount > existing.Amount)
				{
					bestPerTarget[key] = ev;
				}
			}
			return bestPerTarget.Values.ToList();
		}
		return raw;
	}

	private void ShowTooltip(TargetLane lane, LaneEvent anchor, Point mouseInOverlay)
	{
		if (!ReferenceEquals(anchor, _tooltipEvent) || HoverTooltip.Visibility != Visibility.Visible)
		{
			_tooltipEvent = anchor;
			List<LaneEvent> group = CollectSkillGroup(lane, anchor);
			LaneEvent ev = group[0];
			TipSkill.Text = string.IsNullOrEmpty(ev.PetName) ? ev.SkillName : $"{ev.SkillName} [{ev.PetName}]";
			if (_showHpWave && lane.HpWave != null && lane.HpWave.Count >= 2)
			{
				double? hpAt = SampleHpAt(lane, ev.OffsetMs);
				if (hpAt.HasValue)
				{
					string approx = lane.HpWaveEstimated ? "~" : "";
					TipTime.Text = $"{ev.TimeText} · HP {approx}{(int)Math.Round(hpAt.Value)}%";
				}
				else
				{
					TipTime.Text = ev.TimeText;
				}
			}
			else
			{
				TipTime.Text = ev.TimeText;
			}

			TipTargetsPanel.Children.Clear();
			if (group.Count > 1)
			{
				group.Sort((LaneEvent a, LaneEvent b) =>
				{
					int cmp = b.Amount.CompareTo(a.Amount);
					return (cmp != 0) ? cmp : string.Compare(a.TargetName, b.TargetName, StringComparison.OrdinalIgnoreCase);
				});
				int distinctTargets = group.Select((LaneEvent x) => x.TargetName).Distinct(StringComparer.OrdinalIgnoreCase).Count();
				bool incoming = _mode == MeterMode.DamageTaken || _mode == MeterMode.CcTaken;
				if (_fightMode)
				{
					string countWord = (distinctTargets > 1)
						? $"{distinctTargets} {(incoming ? "sources" : "targets")}"
						: $"{group.Count}x {ev.TargetName}";
					TipTarget.Text = incoming ? $"{ev.ActorName} ← {countWord}" : $"{ev.ActorName} → {countWord}";
				}
				else
				{
					TipTarget.Text = $"{group.Count} hits · {ev.TargetName}";
				}

				bool isCcMode = _mode == MeterMode.Cc || _mode == MeterMode.CcTaken;
				long sumAmt = 0L;
				bool anyCrit = false;
				for (int i = 0; i < group.Count; i++)
				{
					if (!group[i].IsCast)
					{
						int v = isCcMode ? group[i].EffectiveCcMs : group[i].Amount;
						if (v > 0)
						{
							sumAmt += v;
						}
					}
					anyCrit |= group[i].Crit;
				}
				if (isCcMode)
				{
					TipValue.Text = (sumAmt > 0) ? $"{CcRules.FormatSeconds(sumAmt)} effective ({group.Count}x)" : $"{group.Count}x overlapped";
					TipValue.Foreground = anyCrit ? GodstoneGoldBrush : CcDurEdge;
				}
				else if (_mode == MeterMode.Healing)
				{
					TipValue.Text = (sumAmt > 0) ? $"+{Num.Exact(sumAmt)} total ({group.Count} targets)" : $"{group.Count} targets (Full HP / Dispel)";
					TipValue.Foreground = HealBorderBrush;
				}
				else
				{
					TipValue.Text = (sumAmt > 0) ? $"{Num.Exact(sumAmt)} total ({group.Count} hits)" : $"{group.Count} avoided";
					TipValue.Foreground = anyCrit ? CritGoldBrush : FgBright;
				}

				const int maxRows = 12;
				int showCount = Math.Min(group.Count, maxRows);
				for (int i = 0; i < showCount; i++)
				{
					LaneEvent item = group[i];
					(string valText, Brush valBrush) = FormatEventValue(item);
					DockPanel row = new DockPanel { Margin = new Thickness(0.0, 1.5, 0.0, 1.5) };
					TextBlock valTb = new TextBlock
					{
						Text = valText,
						FontSize = 10.5,
						FontWeight = item.Crit ? FontWeights.SemiBold : FontWeights.Normal,
						Foreground = valBrush,
						Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
						VerticalAlignment = VerticalAlignment.Center
					};
					System.Windows.Documents.Typography.SetNumeralAlignment(valTb, FontNumeralAlignment.Tabular);
					DockPanel.SetDock(valTb, Dock.Right);
					row.Children.Add(valTb);

					TextBlock targetTb = new TextBlock
					{
						Text = item.TargetName,
						FontSize = 10.5,
						Foreground = FgBright,
						TextTrimming = TextTrimming.CharacterEllipsis,
						MaxWidth = 155.0,
						VerticalAlignment = VerticalAlignment.Center
					};
					row.Children.Add(targetTb);
					TipTargetsPanel.Children.Add(row);
				}
				if (group.Count > maxRows)
				{
					TipTargetsPanel.Children.Add(new TextBlock
					{
						Text = $"+ {group.Count - maxRows} more...",
						FontSize = 10.0,
						Foreground = FgMuted,
						Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
					});
				}
				TipTargetsDivider.Visibility = Visibility.Visible;
				TipTargetsPanel.Visibility = Visibility.Visible;
			}
			else
			{
				TipTargetsDivider.Visibility = Visibility.Collapsed;
				TipTargetsPanel.Visibility = Visibility.Collapsed;
				if (string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase))
				{
					TipTarget.Text = _fightMode ? $"{ev.ActorName} · Consumable" : "Consumable";
				}
				else if (_fightMode)
				{
					bool incoming = _mode == MeterMode.DamageTaken || _mode == MeterMode.CcTaken;
					TipTarget.Text = incoming ? $"{ev.ActorName} ← {ev.TargetName}" : $"{ev.ActorName} → {ev.TargetName}";
				}
				else
				{
					string rolePrefix = _mode switch
					{
						MeterMode.DamageTaken => "From: ",
						MeterMode.CcTaken => "From: ",
						MeterMode.Healing => "Healed: ",
						_ => "Target: ",
					};
					TipTarget.Text = rolePrefix + ev.TargetName;
				}
				(string valText, Brush valBrush) = FormatEventValue(ev);
				if (_mode == MeterMode.Healing && !ev.IsCast && !ev.Miss && ev.Amount > 0 && string.IsNullOrEmpty(ev.Outcome))
				{
					valText += " Heal";
				}
				TipValue.Text = valText;
				TipValue.Foreground = valBrush;
			}

			ImageSource? tipIcon = ev.ResolveIcon();
			if (tipIcon != null)
			{
				TipIcon.Source = tipIcon;
				TipIconFrame.Visibility = Visibility.Visible;
			}
			else
			{
				TipIcon.Source = null;
				TipIconFrame.Visibility = Visibility.Collapsed;
			}

			HoverTooltip.Visibility = Visibility.Visible;
			HoverTooltip.Measure(new Size(320.0, 420.0));
			_tooltipW = HoverTooltip.DesiredSize.Width;
			_tooltipH = HoverTooltip.DesiredSize.Height;
		}

		double tw = _tooltipW;
		double th = _tooltipH;
		double ow = TooltipOverlay.ActualWidth;
		double oh = TooltipOverlay.ActualHeight;

		double x = mouseInOverlay.X + 14.0;
		if (x + tw > ow - 8.0)
		{
			x = Math.Max(8.0, mouseInOverlay.X - tw - 14.0);
		}
		double y = mouseInOverlay.Y - th - 10.0;
		if (y < 6.0)
		{
			y = Math.Min(Math.Max(6.0, oh - th - 6.0), mouseInOverlay.Y + 16.0);
		}
		Canvas.SetLeft(HoverTooltip, x);
		Canvas.SetTop(HoverTooltip, y);
	}

	private void HideTooltip()
	{
		_hoveredEvent = null;
		_tooltipEvent = null;
		_hoveredLaneIndex = -1;
		_hoverX = double.NaN;
		HoverTooltip.Visibility = Visibility.Collapsed;
	}

	private static double ChooseTickStepMs(double spanMs, double trackWidth)
	{
		double desiredTicks = Math.Max(3.0, trackWidth / 95.0);
		double raw = spanMs / desiredTicks;
		double[] nice = new double[] { 500, 1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000, 600000 };
		for (int i = 0; i < nice.Length; i++)
		{
			if (nice[i] >= raw)
			{
				return nice[i];
			}
		}
		return 600000.0;
	}

	private static string FormatTick(double ms, double stepMs)
	{
		if (ms < 0.0)
		{
			ms = 0.0;
		}
		int totalSec = (int)Math.Round(ms / 1000.0);
		if (stepMs < 1000.0)
		{
			return $"{ms / 1000.0:0.0}s";
		}
		int m = totalSec / 60;
		int s = totalSec % 60;
		return $"{m}:{s:00}";
	}

	private string FormatLaneTotal(long total)
	{
		if (total <= 0)
		{
			return "";
		}
		if (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
		{
			return CcRules.FormatSeconds(total);
		}
		return _compact ? Num.Abbrev(total) : Num.Exact(total);
	}

	private static string SkillInitials(string name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return "?";
		}
		string[] parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length >= 2)
		{
			return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}";
		}
		return (name.Length >= 2) ? name.Substring(0, 2).ToUpperInvariant() : name.ToUpperInvariant();
	}

	// =========================================================================
	// Inner Canvas 1: Main Horizontal Swimlanes (DrawingContext)
	// =========================================================================
	private sealed class SwimlaneCanvas : FrameworkElement
	{
		private readonly ActorTimelineControl _owner;
		private bool _panning;
		private double _panAnchorX;
		private double _panStartMs;
		private double _panEndMs;
		private (Brush? Brush, int Priority, bool IsCast)[] _tickBuckets = Array.Empty<(Brush?, int, bool)>();
		private readonly List<(Brush Brush, List<Rect> Rects)> _tickBatches = new List<(Brush, List<Rect>)>(8);
		private readonly Dictionary<long, (Brush Fill, Pen Stroke)> _hpBrushCache = new Dictionary<long, (Brush, Pen)>();

		public SwimlaneCanvas(ActorTimelineControl owner)
		{
			_owner = owner;
			SnapsToDevicePixels = true;
			Cursor = Cursors.Arrow;
		}

		private (double Left, double Right) TrackBounds()
		{
			double left = _owner._curLeftColWidth + TrackPadLeft;
			double right = Math.Max(left + 20.0, ActualWidth - TrackPadRight);
			return (left, right);
		}

		private double MsToX(double ms, double left, double right)
		{
			double span = Math.Max(1.0, _owner._viewEndMs - _owner._viewStartMs);
			return left + (ms - _owner._viewStartMs) / span * (right - left);
		}

		private double XToMs(double x, double left, double right)
		{
			double w = Math.Max(1.0, right - left);
			double span = Math.Max(1.0, _owner._viewEndMs - _owner._viewStartMs);
			return _owner._viewStartMs + (x - left) / w * span;
		}

		private void DrawHpWave(DrawingContext dc, TargetLane lane, double y0, double laneH, double trackLeft, double trackRight, double visMin, double visMax)
		{
			List<(double OffsetMs, double HpPct)>? wave = lane.HpWave;
			if (wave == null || wave.Count < 2)
			{
				return;
			}
			double waveTop = y0 + 3.0;
			double waveBot = y0 + laneH - 1.5;
			double waveH = Math.Max(4.0, waveBot - waveTop);

			double HpToY(double pct) => waveBot - Math.Clamp(pct, 0.0, 100.0) / 100.0 * waveH;

			// Find visible range with 1 anchor before and 1 anchor after so panning/zooming never clips abruptly
			int startIdx = 0;
			while (startIdx + 1 < wave.Count && wave[startIdx + 1].OffsetMs < visMin)
			{
				startIdx++;
			}
			int endIdx = wave.Count - 1;
			while (endIdx > startIdx && wave[endIdx - 1].OffsetMs > visMax)
			{
				endIdx--;
			}

			int rawCount = endIdx - startIdx + 1;
			if (rawCount < 2)
			{
				return;
			}

			// Build exact step-after vertices with <1px column min/max preservation
			// so sudden burst drops/spikes remain sharp and visible at every zoom level.
			List<Point> pts = new List<Point>(Math.Min(rawCount * 2, 1600));
			void PushPt(double x, double y)
			{
				if (pts.Count > 0)
				{
					Point last = pts[pts.Count - 1];
					if (Math.Abs(last.X - x) < 0.05 && Math.Abs(last.Y - y) < 0.05)
					{
						return;
					}
				}
				pts.Add(new Point(x, y));
			}

			double startX = Math.Clamp(MsToX(wave[startIdx].OffsetMs, trackLeft, trackRight), trackLeft, trackRight);
			double prevY = HpToY(wave[startIdx].HpPct);
			PushPt(startX, prevY);

			bool hasCol = false;
			double colX = 0.0;
			double colMinY = 0.0;
			double colMaxY = 0.0;
			double colLastY = 0.0;

			void FlushCol()
			{
				if (!hasCol)
				{
					return;
				}
				// Hold previous level horizontally until column X
				PushPt(colX, prevY);
				if (Math.Abs(colMaxY - colMinY) > 0.1)
				{
					// Vertical excursion hitting both extrema so rapid bursts are never lost
					PushPt(colX, colMinY);
					PushPt(colX, colMaxY);
				}
				PushPt(colX, colLastY);
				prevY = colLastY;
				hasCol = false;
			}

			for (int k = startIdx + 1; k <= endIdx; k++)
			{
				var (tMs, hpPct) = wave[k];
				if (tMs > visMax)
				{
					break;
				}
				double x = Math.Clamp(MsToX(tMs, trackLeft, trackRight), trackLeft, trackRight);
				double y = HpToY(hpPct);
				if (!hasCol)
				{
					hasCol = true;
					colX = x;
					colMinY = y;
					colMaxY = y;
					colLastY = y;
				}
				else if (x - colX < 1.0)
				{
					if (y < colMinY) colMinY = y;
					if (y > colMaxY) colMaxY = y;
					colLastY = y;
				}
				else
				{
					FlushCol();
					hasCol = true;
					colX = x;
					colMinY = y;
					colMaxY = y;
					colLastY = y;
				}
			}
			FlushCol();

			double endX = Math.Clamp(MsToX(wave[endIdx].OffsetMs, trackLeft, trackRight), trackLeft, trackRight);
			if (endX > pts[pts.Count - 1].X)
			{
				PushPt(endX, prevY);
			}
			if (pts.Count < 2)
			{
				return;
			}

			StreamGeometry fillGeo = new StreamGeometry();
			StreamGeometry strokeGeo = new StreamGeometry();
			using (StreamGeometryContext fc = fillGeo.Open())
			using (StreamGeometryContext sc = strokeGeo.Open())
			{
				fc.BeginFigure(new Point(pts[0].X, waveBot), isFilled: true, isClosed: true);
				fc.LineTo(pts[0], isStroked: false, isSmoothJoin: false);
				sc.BeginFigure(pts[0], isFilled: false, isClosed: false);

				for (int k = 1; k < pts.Count; k++)
				{
					fc.LineTo(pts[k], isStroked: false, isSmoothJoin: false);
					sc.LineTo(pts[k], isStroked: true, isSmoothJoin: false);
				}
				fc.LineTo(new Point(pts[pts.Count - 1].X, waveBot), isStroked: false, isSmoothJoin: false);
			}
			fillGeo.Freeze();
			strokeGeo.Freeze();

			long cacheKey = ((long)Math.Round(waveTop * 4.0) << 32) | (uint)Math.Round(waveBot * 4.0);
			if (!_hpBrushCache.TryGetValue(cacheKey, out (Brush Fill, Pen Stroke) hpBrushes))
			{
				if (_hpBrushCache.Count > 64)
				{
					_hpBrushCache.Clear();
				}
				LinearGradientBrush fillBrush = new LinearGradientBrush
				{
					MappingMode = BrushMappingMode.Absolute,
					StartPoint = new Point(0.0, waveTop),
					EndPoint = new Point(0.0, waveBot)
				};
				fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(58, 52, 211, 153), 0.0));
				fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(44, 251, 191, 36), 0.52));
				fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(52, 248, 113, 113), 0.84));
				fillBrush.GradientStops.Add(new GradientStop(Color.FromArgb(14, 248, 113, 113), 1.0));
				fillBrush.Freeze();

				LinearGradientBrush strokeBrush = new LinearGradientBrush
				{
					MappingMode = BrushMappingMode.Absolute,
					StartPoint = new Point(0.0, waveTop),
					EndPoint = new Point(0.0, waveBot)
				};
				strokeBrush.GradientStops.Add(new GradientStop(Color.FromArgb(175, 52, 211, 153), 0.0));
				strokeBrush.GradientStops.Add(new GradientStop(Color.FromArgb(185, 251, 191, 36), 0.52));
				strokeBrush.GradientStops.Add(new GradientStop(Color.FromArgb(215, 248, 113, 113), 0.86));
				strokeBrush.Freeze();

				Pen strokePen = new Pen(strokeBrush, 1.45)
				{
					LineJoin = PenLineJoin.Round,
					StartLineCap = PenLineCap.Round,
					EndLineCap = PenLineCap.Round
				};
				strokePen.Freeze();

				hpBrushes = (fillBrush, strokePen);
				_hpBrushCache[cacheKey] = hpBrushes;
			}

			dc.DrawGeometry(hpBrushes.Fill, null, fillGeo);
			dc.DrawGeometry(null, hpBrushes.Stroke, strokeGeo);
		}

		private void AddBatchRect(Brush brush, double x, double y, double w, double h)
		{
			List<Rect>? list = null;
			for (int i = 0; i < _tickBatches.Count; i++)
			{
				if (ReferenceEquals(_tickBatches[i].Brush, brush))
				{
					list = _tickBatches[i].Rects;
					break;
				}
			}
			if (list == null)
			{
				list = new List<Rect>(128);
				_tickBatches.Add((brush, list));
			}
			// Merge contiguous horizontal ticks of identical color & height on the same lane
			if (list.Count > 0)
			{
				Rect prev = list[list.Count - 1];
				if (Math.Abs(prev.Y - y) < 0.01 && Math.Abs(prev.Height - h) < 0.01 && x <= prev.X + prev.Width + 0.5)
				{
					double right = Math.Max(prev.X + prev.Width, x + w);
					list[list.Count - 1] = new Rect(prev.X, prev.Y, right - prev.X, prev.Height);
					return;
				}
			}
			list.Add(new Rect(x, y, w, h));
		}

		protected override void OnRender(DrawingContext dc)
		{
			double w = ActualWidth;
			double h = ActualHeight;
			if (w <= 4.0 || h <= 4.0)
			{
				return;
			}
			// Transparent hit-test surface
			dc.DrawRectangle(Brushes.Transparent, null, new Rect(0.0, 0.0, w, h));

			List<TargetLane> lanes = _owner.VisibleLanes();
			if (lanes.Count == 0)
			{
				return;
			}

			double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
			double leftColW = _owner._curLeftColWidth;
			double laneH = _owner._curLaneHeight;
			double iconSz = _owner._curIconSize;
			double castIconSz = _owner._curCastIconSize;
			double classIconSz = _owner._curClassIconSize;
			double nameFont = _owner._curNameFont;
			double subFont = _owner._curSubFont;
			(double trackLeft, double trackRight) = TrackBounds();
			double trackW = trackRight - trackLeft;
			double spanMs = Math.Max(1.0, _owner._viewEndMs - _owner._viewStartMs);
			bool isCc = _owner._mode == MeterMode.Cc || _owner._mode == MeterMode.CcTaken;
			bool isHeal = _owner._mode == MeterMode.Healing;

			// Vertical viewport culling so 40+ player fights only render lanes currently on screen
			int firstLane = 0;
			int lastLane = lanes.Count - 1;
			double vpH = _owner.LaneScroller.ViewportHeight;
			if (vpH > 10.0)
			{
				double scrollY = _owner.LaneScroller.VerticalOffset;
				firstLane = Math.Max(0, (int)Math.Floor(scrollY / laneH) - 1);
				lastLane = Math.Min(lanes.Count - 1, (int)Math.Ceiling((scrollY + vpH) / laneH) + 1);
			}
			double visTopY = firstLane * laneH;
			double visBotY = (lastLane + 1) * laneH;

			// 1. Left label column background
			dc.DrawRectangle(LeftColFill, null, new Rect(0.0, visTopY, leftColW, visBotY - visTopY));

			// 2. Vertical time gridlines
			double stepMs = ChooseTickStepMs(spanMs, trackW);
			double firstTick = Math.Ceiling(_owner._viewStartMs / stepMs) * stepMs;
			for (double t = firstTick; t <= _owner._viewEndMs + 0.5; t += stepMs)
			{
				double gx = Math.Round(MsToX(t, trackLeft, trackRight)) + 0.5;
				if (gx >= leftColW + 2.0 && gx <= w - 2.0)
				{
					dc.DrawLine(GridPen, new Point(gx, visTopY), new Point(gx, visBotY));
				}
			}

			// 3. Draw lane backgrounds, separators, and cached left-column labels
			double padMs = spanMs * 0.05;
			double visMin = _owner._viewStartMs - padMs;
			double visMax = _owner._viewEndMs + padMs;
			double barPadY = Math.Max(5.0, laneH * 0.18);
			double barH = Math.Max(8.0, laneH - barPadY * 2.0);

			for (int i = firstLane; i <= lastLane; i++)
			{
				TargetLane lane = lanes[i];
				double y0 = i * laneH;
				double yMid = y0 + laneH * 0.5;

				if ((i & 1) == 1)
				{
					dc.DrawRectangle(LaneAltFill, null, new Rect(leftColW, y0, w - leftColW, laneH));
				}

				// Bottom lane separator
				double ySep = Math.Round(y0 + laneH) - 0.5;
				dc.DrawLine(LaneDividerPen, new Point(0.0, ySep), new Point(w, ySep));

				// Left column: accent bar, class icon, cached name + summary text
				dc.DrawRectangle(lane.AccentBrush, null, new Rect(5.0, y0 + barPadY, 3.0, barH));
				double textX = 13.0;
				if (lane.ClassIcon != null)
				{
					dc.DrawImage(lane.ClassIcon, new Rect(12.0, yMid - classIconSz * 0.5, classIconSz, classIconSz));
					textX = 12.0 + classIconSz + 6.0;
				}
				double availNameW = Math.Max(30.0, leftColW - textX - 8.0);
				if (lane.CachedNameFt == null || lane.CachedSubFt == null
					|| Math.Abs(lane.CachedFtWidth - availNameW) > 0.5
					|| Math.Abs(lane.CachedFtDpi - dpi) > 0.01
					|| Math.Abs(lane.CachedFtFont - nameFont) > 0.01
					|| lane.CachedFtFilter != _owner._outcomeFilter)
				{
					lane.CachedNameFt = new FormattedText(lane.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiSemiBold, nameFont, FgBright, dpi)
					{
						MaxTextWidth = availNameW,
						MaxLineCount = 1,
						Trimming = TextTrimming.CharacterEllipsis
					};
					long laneSum = lane.TotalAmount;
					int laneCnt = lane.Events.Count;
					if (_owner._outcomeFilter != OutcomeFilter.All)
					{
						laneSum = 0L;
						laneCnt = 0;
						for (int eIdx = 0; eIdx < lane.Events.Count; eIdx++)
						{
							LaneEvent ev = lane.Events[eIdx];
							if (_owner.MatchesOutcomeFilter(ev))
							{
								laneCnt++;
								if (!ev.IsCast && ev.Amount > 0)
								{
									laneSum += ev.Amount;
								}
							}
						}
					}
					string sub = _owner.FormatLaneTotal(laneSum);
					string subText = string.IsNullOrEmpty(sub) ? $"{laneCnt}x" : $"{sub} · {laneCnt}x";
					lane.CachedSubFt = new FormattedText(subText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, subFont, FgMuted, dpi)
					{
						MaxTextWidth = availNameW,
						MaxLineCount = 1,
						Trimming = TextTrimming.CharacterEllipsis
					};
					lane.CachedFtWidth = availNameW;
					lane.CachedFtDpi = dpi;
					lane.CachedFtFont = nameFont;
					lane.CachedFtFilter = _owner._outcomeFilter;
				}
				double blockH = lane.CachedNameFt.Height + lane.CachedSubFt.Height + 1.0;
				double textTop = yMid - blockH * 0.5;
				dc.DrawText(lane.CachedNameFt, new Point(textX, textTop));
				dc.DrawText(lane.CachedSubFt, new Point(textX, textTop + lane.CachedNameFt.Height + 1.0));
			}

			// Single clip rectangle covering the entire right track area
			dc.PushClip(new RectangleGeometry(new Rect(leftColW + 1.0, visTopY, Math.Max(1.0, w - leftColW - 1.0), visBotY - visTopY)));

			// 4. Pass 0 (HP Waves) + Pass A (CC bars)
			for (int i = firstLane; i <= lastLane; i++)
			{
				TargetLane lane = lanes[i];
				double y0 = i * laneH;
				double yMid = y0 + laneH * 0.5;

				if (_owner._showHpWave && lane.HpWave != null && lane.HpWave.Count >= 2)
				{
					DrawHpWave(dc, lane, y0, laneH, trackLeft, trackRight, visMin, visMax);
				}

				if (isCc)
				{
					double ccBarH = Math.Round(iconSz * 0.72);
					int startIdx = LowerBound(lane.Events, visMin - 20000.0);
					for (int eIdx = startIdx; eIdx < lane.Events.Count; eIdx++)
					{
						LaneEvent ev = lane.Events[eIdx];
						if (ev.OffsetMs > visMax)
						{
							break;
						}
						if (ev.IsCast || !_owner.MatchesOutcomeFilter(ev) || ev.CcSegments == null || ev.CcSegments.Count == 0)
						{
							continue;
						}
						Brush barFill = ev.CcRank switch
						{
							0 => CcR0Fill,
							1 => CcR1Fill,
							2 => CcR2Fill,
							_ => CcR3Fill,
						};
						Pen barPen = ev.CcRank switch
						{
							0 => CcR0EdgePen,
							1 => CcR1EdgePen,
							2 => CcR2EdgePen,
							_ => CcR3EdgePen,
						};
						for (int sIdx = 0; sIdx < ev.CcSegments.Count; sIdx++)
						{
							(double segStart, double segEnd) = ev.CcSegments[sIdx];
							if (segEnd < visMin || segStart > visMax)
							{
								continue;
							}
							double x1 = MsToX(segStart, trackLeft, trackRight);
							double x2 = MsToX(segEnd, trackLeft, trackRight);
							double barW = Math.Max(4.0, x2 - x1);
							dc.DrawRectangle(barFill, barPen, new Rect(x1, yMid - ccBarH * 0.5, barW, ccBarH));
						}
					}
				}
			}

			// 5. Pass B & C: Batched StreamGeometry ticks when zoomed out, or crisp fast skill icons when zoomed in
			if (_owner._compactTickMode)
			{
				for (int b = 0; b < _tickBatches.Count; b++)
				{
					_tickBatches[b].Rects.Clear();
				}
				int bucketCount = Math.Max(1, (int)Math.Ceiling(trackW / 2.0) + 2);
				if (_tickBuckets.Length < bucketCount)
				{
					_tickBuckets = new (Brush? Brush, int Priority, bool IsCast)[bucketCount];
				}
				double hitTickH = Math.Max(10.0, laneH * 0.56);
				double castTickH = Math.Max(6.0, laneH * 0.34);

				for (int i = firstLane; i <= lastLane; i++)
				{
					TargetLane lane = lanes[i];
					double yMid = i * laneH + laneH * 0.5;
					Array.Clear(_tickBuckets, 0, bucketCount);

					int startIdx = LowerBound(lane.Events, visMin);
					for (int eIdx = startIdx; eIdx < lane.Events.Count; eIdx++)
					{
						LaneEvent ev = lane.Events[eIdx];
						if (ev.OffsetMs > visMax)
						{
							break;
						}
						if (!_owner.MatchesOutcomeFilter(ev))
						{
							continue;
						}
						double cx = MsToX(ev.OffsetMs, trackLeft, trackRight);
						int bIdx = (int)Math.Floor((cx - trackLeft) / 2.0);
						if (bIdx < 0 || bIdx >= bucketCount)
						{
							continue;
						}
						(Brush brush, int prio) = _owner.TickStyleFor(ev, isCc, isHeal);
						ref (Brush? Brush, int Priority, bool IsCast) slot = ref _tickBuckets[bIdx];
						if (slot.Brush == null || prio >= slot.Priority)
						{
							slot = (brush, prio, ev.IsCast);
						}
					}

					for (int bIdx = 0; bIdx < bucketCount; bIdx++)
					{
						(Brush? brush, _, bool isCastTick) = _tickBuckets[bIdx];
						if (brush == null)
						{
							continue;
						}
						double th = isCastTick ? castTickH : hitTickH;
						double tx = Math.Round(trackLeft + bIdx * 2.0);
						AddBatchRect(brush, tx, Math.Round(yMid - th * 0.5), 2.0, Math.Round(th));
					}
				}

				for (int b = 0; b < _tickBatches.Count; b++)
				{
					List<Rect> rects = _tickBatches[b].Rects;
					if (rects.Count == 0)
					{
						continue;
					}
					StreamGeometry geo = new StreamGeometry();
					using (StreamGeometryContext ctx = geo.Open())
					{
						for (int rIdx = 0; rIdx < rects.Count; rIdx++)
						{
							Rect r = rects[rIdx];
							ctx.BeginFigure(new Point(r.X, r.Y), isFilled: true, isClosed: true);
							ctx.LineTo(new Point(r.X + r.Width, r.Y), isStroked: false, isSmoothJoin: false);
							ctx.LineTo(new Point(r.X + r.Width, r.Y + r.Height), isStroked: false, isSmoothJoin: false);
							ctx.LineTo(new Point(r.X, r.Y + r.Height), isStroked: false, isSmoothJoin: false);
						}
					}
					geo.Freeze();
					dc.DrawGeometry(_tickBatches[b].Brush, null, geo);
				}
			}
			else
			{
				for (int i = firstLane; i <= lastLane; i++)
				{
					TargetLane lane = lanes[i];
					double yMid = i * laneH + laneH * 0.5;
					int startIdx = LowerBound(lane.Events, visMin);

					// Pass B: Casts first (underneath hits), then Pass C: Hits/Heals/CCs on top
					for (int pass = 0; pass < 2; pass++)
					{
						bool drawCasts = pass == 0;
						double lastDrawnX = double.NegativeInfinity;
						ushort lastSkillId = ushort.MaxValue;
						int lastPrio = -1;
						for (int eIdx = startIdx; eIdx < lane.Events.Count; eIdx++)
						{
							LaneEvent ev = lane.Events[eIdx];
							if (ev.OffsetMs > visMax)
							{
								break;
							}
							bool isItemEv = string.Equals(ev.Outcome, "Item", StringComparison.OrdinalIgnoreCase);
							bool isBgCast = ev.IsCast && !isItemEv;
							if (isBgCast != drawCasts || !_owner.MatchesOutcomeFilter(ev))
							{
								continue;
							}
							double sz = isBgCast ? castIconSz : iconSz;
							double cx = MsToX(ev.OffsetMs, trackLeft, trackRight);
							(_, int prio) = _owner.TickStyleFor(ev, isCc, isHeal);
							if (!isItemEv && ev.SkillId == lastSkillId && Math.Abs(cx - lastDrawnX) < 1.5 && prio <= lastPrio)
							{
								continue;
							}
							DrawSkillIcon(_owner, dc, ev, cx, yMid, sz, isHovered: false, isCc, isHeal, dpi);
							lastDrawnX = cx;
							lastSkillId = ev.SkillId;
							lastPrio = prio;
						}
					}
				}
			}

			dc.Pop(); // end track clip

			// 6. Vertical divider separating left labels from timeline track
			double divX = Math.Round(leftColW) + 0.5;
			dc.DrawLine(LeftColEdgePen, new Point(divX, visTopY), new Point(divX, visBotY));
		}

		internal static void DrawSkillIcon(ActorTimelineControl owner, DrawingContext dc, LaneEvent ev, double cx, double yMid, double sz, bool isHovered, bool isCc, bool isHeal, double dpi)
		{
			double ix = Math.Round(cx - sz * 0.5);
			double iy = Math.Round(yMid - sz * 0.5);
			Rect iconRect = new Rect(ix, iy, sz, sz);
			Rect innerRect = new Rect(ix + 1.0, iy + 1.0, sz - 2.0, sz - 2.0);
			dc.DrawRectangle(IconBackFill, null, iconRect);
			ImageSource? icon = ev.ResolveIcon();
			if (icon != null)
			{
				dc.DrawImage(icon, innerRect);
			}
			else
			{
				dc.DrawRectangle(FallbackTileFill, null, innerRect);
				FormattedText initFt = new FormattedText(SkillInitials(ev.SkillName), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiSemiBold, Math.Max(8.5, sz * 0.36), FgBright, dpi);
				dc.DrawText(initFt, new Point(ix + (sz - initFt.Width) * 0.5, iy + (sz - initFt.Height) * 0.5));
			}
			Pen borderPen = isHovered ? IconHoverPen : owner.OutlinePenFor(ev, isCc, isHeal);
			if (isHovered)
			{
				dc.DrawRoundedRectangle(null, borderPen, iconRect, 3.0, 3.0);
			}
			else
			{
				dc.DrawRectangle(null, borderPen, iconRect);
			}
		}

		protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
		{
			base.OnMouseLeftButtonDown(e);
			if (e.ClickCount == 2)
			{
				_owner.ResetZoom();
				return;
			}
			Point p = e.GetPosition(this);
			if (p.X < _owner._curLeftColWidth && _owner._fightMode && _owner._onLaneClick != null)
			{
				List<TargetLane> lanes = _owner.VisibleLanes();
				int idx = (int)(p.Y / _owner._curLaneHeight);
				if (idx >= 0 && idx < lanes.Count && lanes[idx].ActorId != 0)
				{
					_owner._onLaneClick(lanes[idx].ActorId);
					e.Handled = true;
				}
				return;
			}
			if (p.X >= _owner._curLeftColWidth && _owner._allEvents.Count > 0)
			{
				_owner.HideTooltip();
				_panning = true;
				_panAnchorX = p.X;
				_panStartMs = _owner._viewStartMs;
				_panEndMs = _owner._viewEndMs;
				Cursor = Cursors.Hand;
				CaptureMouse();
			}
		}

		protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
		{
			base.OnMouseLeftButtonUp(e);
			if (_panning)
			{
				_panning = false;
				Cursor = Cursors.Arrow;
				ReleaseMouseCapture();
			}
		}

		protected override void OnMouseMove(MouseEventArgs e)
		{
			base.OnMouseMove(e);
			Point p = e.GetPosition(this);
			(double trackLeft, double trackRight) = TrackBounds();

			if (_panning)
			{
				double dx = p.X - _panAnchorX;
				double span = _panEndMs - _panStartMs;
				double msPerPx = span / Math.Max(1.0, trackRight - trackLeft);
				double shift = -dx * msPerPx;
				_owner.SetViewWindow(_panStartMs + shift, _panEndMs + shift);
				return;
			}

			List<TargetLane> lanes = _owner.VisibleLanes();
			double laneH = _owner._curLaneHeight;
			double leftColW = _owner._curLeftColWidth;
			int laneIdx = (int)(p.Y / laneH);
			if (laneIdx < 0 || laneIdx >= lanes.Count)
			{
				laneIdx = -1;
			}

			LaneEvent? hit = null;
			TargetLane? hitLane = null;
			if (laneIdx >= 0 && p.X > leftColW)
			{
				TargetLane lane = lanes[laneIdx];
				double maxDist = _owner._compactTickMode ? 10.0 : Math.Max(15.0, _owner._curIconSize * 0.65);
				double spanMs = Math.Max(1.0, _owner._viewEndMs - _owner._viewStartMs);
				double trackW = Math.Max(1.0, trackRight - trackLeft);
				double msPerPx = spanMs / trackW;
				double cursorMs = XToMs(p.X, trackLeft, trackRight);
				double tolMs = maxDist * msPerPx + 50.0;
				double padMs = spanMs * 0.05;
				double minSearchMs = Math.Max(_owner._viewStartMs - padMs, cursorMs - tolMs);
				double maxSearchMs = Math.Min(_owner._viewEndMs + padMs, cursorMs + tolMs);

				double bestHitDist = maxDist;
				double bestCastDist = maxDist;
				LaneEvent? bestHit = null;
				LaneEvent? bestCast = null;
				int startIdx = LowerBound(lane.Events, minSearchMs);
				int endIdx = startIdx;
				while (endIdx < lane.Events.Count && lane.Events[endIdx].OffsetMs <= maxSearchMs)
				{
					endIdx++;
				}
				// Check in reverse order so top-most drawn icon wins; never let a Cast steal focus from an overlapping Hit
				for (int i = endIdx - 1; i >= startIdx; i--)
				{
					LaneEvent ev = lane.Events[i];
					if (!_owner.MatchesOutcomeFilter(ev))
					{
						continue;
					}
					double ex = MsToX(ev.OffsetMs, trackLeft, trackRight);
					double d = Math.Abs(p.X - ex);
					if (d <= maxDist)
					{
						if (ev.IsCast)
						{
							if (bestCast == null || d < bestCastDist)
							{
								bestCast = ev;
								bestCastDist = d;
							}
						}
						else if (bestHit == null || d < bestHitDist)
						{
							bestHit = ev;
							bestHitDist = d;
						}
					}
				}
				hit = bestHit ?? bestCast;
				if (hit != null)
				{
					hitLane = lane;
				}
			}

			bool changed = laneIdx != _owner._hoveredLaneIndex || !ReferenceEquals(hit, _owner._hoveredEvent) || Math.Abs((_owner._hoverX) - p.X) >= 1.0;
			_owner._hoveredLaneIndex = laneIdx;
			_owner._hoveredEvent = hit;
			_owner._hoverX = (p.X > leftColW) ? p.X : double.NaN;
			Cursor = (p.X < leftColW && laneIdx >= 0 && _owner._fightMode && _owner._onLaneClick != null) ? Cursors.Hand : Cursors.Arrow;

			if (hit != null && hitLane != null)
			{
				Point overlayPos = e.GetPosition(_owner.TooltipOverlay);
				_owner.ShowTooltip(hitLane, hit, overlayPos);
			}
			else
			{
				_owner._tooltipEvent = null;
				_owner.HoverTooltip.Visibility = Visibility.Collapsed;
			}

			if (changed)
			{
				// Only redraw the ultra-lightweight hover overlay — NEVER re-render all swimlanes on mouse move!
				_owner._hoverOverlay.InvalidateVisual();
			}
		}

		protected override void OnMouseLeave(MouseEventArgs e)
		{
			base.OnMouseLeave(e);
			if (!_panning)
			{
				_owner.HideTooltip();
				_owner._hoverOverlay.InvalidateVisual();
			}
		}
	}

	// =========================================================================
	// Inner Canvas 1b: Lightweight Hover Overlay (Crosshair, HP Dot & Hovered Icon)
	// =========================================================================
	private sealed class HoverOverlayElement : FrameworkElement
	{
		private readonly ActorTimelineControl _owner;

		public HoverOverlayElement(ActorTimelineControl owner)
		{
			_owner = owner;
			SnapsToDevicePixels = true;
			IsHitTestVisible = false;
		}

		protected override void OnRender(DrawingContext dc)
		{
			double w = ActualWidth;
			double h = ActualHeight;
			if (w <= 4.0 || h <= 4.0)
			{
				return;
			}
			List<TargetLane> lanes = _owner.VisibleLanes();
			if (lanes.Count == 0)
			{
				return;
			}
			double leftColW = _owner._curLeftColWidth;
			double laneH = _owner._curLaneHeight;

			if (_owner._hoveredLaneIndex >= 0 && _owner._hoveredLaneIndex < lanes.Count)
			{
				double hy0 = _owner._hoveredLaneIndex * laneH;
				dc.DrawRectangle(LaneHoverFill, null, new Rect(0.0, hy0, w, laneH));
			}

			if (double.IsNaN(_owner._hoverX) || _owner._hoverX <= leftColW || _owner._hoverX >= w)
			{
				return;
			}

			double trackLeft = leftColW + TrackPadLeft;
			double trackRight = Math.Max(trackLeft + 20.0, w - TrackPadRight);
			double spanMs = Math.Max(1.0, _owner._viewEndMs - _owner._viewStartMs);
			double cxLine = Math.Round(_owner._hoverX) + 0.5;
			dc.DrawLine(CrosshairPen, new Point(cxLine, 0.0), new Point(cxLine, h));

			double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

			if (_owner._hoveredEvent != null && _owner._hoveredLaneIndex >= 0 && _owner._hoveredLaneIndex < lanes.Count)
			{
				LaneEvent ev = _owner._hoveredEvent;
				double ex = trackLeft + (ev.OffsetMs - _owner._viewStartMs) / spanMs * (trackRight - trackLeft);
				if (ex >= leftColW && ex <= w)
				{
					double yMid = _owner._hoveredLaneIndex * laneH + laneH * 0.5;
					double sz = ev.IsCast ? _owner._curCastIconSize : _owner._curIconSize;
					bool isCc = _owner._mode == MeterMode.Cc || _owner._mode == MeterMode.CcTaken;
					bool isHeal = _owner._mode == MeterMode.Healing;
					SwimlaneCanvas.DrawSkillIcon(_owner, dc, ev, ex, yMid, sz, isHovered: true, isCc, isHeal, dpi);
				}
			}

			if (_owner._showHpWave && _owner._hoveredLaneIndex >= 0 && _owner._hoveredLaneIndex < lanes.Count)
			{
				TargetLane hLane = lanes[_owner._hoveredLaneIndex];
				double hoverMs = _owner._viewStartMs + (_owner._hoverX - trackLeft) / Math.Max(1.0, trackRight - trackLeft) * spanMs;
				double? hpVal = SampleHpAt(hLane, hoverMs);
				if (hpVal.HasValue)
				{
					double hy0 = _owner._hoveredLaneIndex * laneH;
					double waveTop = hy0 + 3.0;
					double waveBot = hy0 + laneH - 1.5;
					double wy = waveBot - Math.Clamp(hpVal.Value, 0.0, 100.0) / 100.0 * Math.Max(4.0, waveBot - waveTop);
					Brush hpBrush = BrushForHpPct(hpVal.Value);
					dc.DrawEllipse(hpBrush, HpDotRingPen, new Point(cxLine, wy), 3.3, 3.3);

					if (_owner._hoveredEvent == null)
					{
						string hpText = hLane.HpWaveEstimated ? $"~{(int)Math.Round(hpVal.Value)}%" : $"{(int)Math.Round(hpVal.Value)}%";
						FormattedText hpFt = new FormattedText(hpText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiSemiBold, 9.5, hpBrush, dpi);
						double pw = hpFt.Width + 8.0;
						double ph = hpFt.Height + 3.0;
						double px = cxLine + 6.0;
						if (px + pw > w - 4.0)
						{
							px = cxLine - pw - 6.0;
						}
						double py = SafeClamp(wy - ph * 0.5, hy0 + 2.0, hy0 + laneH - ph - 2.0);
						dc.DrawRoundedRectangle(HpPillBg, HpPillEdgePen, new Rect(px, py, pw, ph), 3.0, 3.0);
						dc.DrawText(hpFt, new Point(px + 4.0, py + 1.5));
					}
				}
			}
		}
	}

	// =========================================================================
	// Inner Element 2: Time Tick Axis (aligned with swimlanes)
	// =========================================================================
	private sealed class TimeAxisElement : FrameworkElement
	{
		private readonly ActorTimelineControl _owner;

		public TimeAxisElement(ActorTimelineControl owner)
		{
			_owner = owner;
			SnapsToDevicePixels = true;
			IsHitTestVisible = false;
		}

		protected override void OnRender(DrawingContext dc)
		{
			double w = ActualWidth;
			double leftColW = _owner._curLeftColWidth;
			if (w <= leftColW + 40.0 || _owner._allEvents.Count == 0)
			{
				return;
			}
			double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
			double trackLeft = leftColW + TrackPadLeft;
			double trackRight = Math.Max(trackLeft + 20.0, w - TrackPadRight);
			double trackW = trackRight - trackLeft;
			double spanMs = Math.Max(1.0, _owner._viewEndMs - _owner._viewStartMs);
			double stepMs = ChooseTickStepMs(spanMs, trackW);
			double firstTick = Math.Ceiling(_owner._viewStartMs / stepMs) * stepMs;

			double lastLabelRight = leftColW;
			for (double t = firstTick; t <= _owner._viewEndMs + 0.5; t += stepMs)
			{
				double x = trackLeft + (t - _owner._viewStartMs) / spanMs * trackW;
				string label = FormatTick(t, stepMs);
				FormattedText ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, _owner._curTickFont, FgFaintBrush, dpi);
				double lx = x - ft.Width * 0.5;
				if (lx > lastLabelRight + 6.0 && lx + ft.Width < w - 2.0)
				{
					dc.DrawText(ft, new Point(lx, 2.0));
					lastLabelRight = lx + ft.Width;
				}
			}
		}
	}

	// =========================================================================
	// Inner Element 3: Bottom Activity Sparkline & Range Scrubber
	// =========================================================================
	private sealed class MinimapElement : FrameworkElement
	{
		private enum DragKind
		{
			None,
			Move,
			ResizeLeft,
			ResizeRight,
			SelectNew
		}

		private readonly ActorTimelineControl _owner;
		private DragKind _drag = DragKind.None;
		private double _dragAnchorX;
		private double _dragOrigStart;
		private double _dragOrigEnd;
		private int[] _cachedCounts = Array.Empty<int>();
		private int _cachedMaxCount = 1;
		private int _cachedDataVersion = -1;
		private double _cachedWidth = -1.0;

		public MinimapElement(ActorTimelineControl owner)
		{
			_owner = owner;
			SnapsToDevicePixels = true;
		}

		private double MsToX(double ms)
		{
			double total = Math.Max(1.0, _owner._maxMs - _owner._minMs);
			return 4.0 + (ms - _owner._minMs) / total * Math.Max(1.0, ActualWidth - 8.0);
		}

		private double XToMs(double x)
		{
			double total = Math.Max(1.0, _owner._maxMs - _owner._minMs);
			double frac = Math.Clamp((x - 4.0) / Math.Max(1.0, ActualWidth - 8.0), 0.0, 1.0);
			return _owner._minMs + frac * total;
		}

		protected override void OnRender(DrawingContext dc)
		{
			double w = ActualWidth;
			double h = ActualHeight;
			if (w <= 12.0 || h <= 6.0 || _owner._allEvents.Count == 0)
			{
				return;
			}

			// Rounded dark track
			dc.DrawRoundedRectangle(ScrubberBg, ScrubberBorderPen, new Rect(0.5, 0.5, w - 1.0, h - 1.0), 4.0, 4.0);

			// Build density buckets from visible lanes only when data/filters/width changed (never on zoom/pan!)
			int buckets = Math.Clamp((int)((w - 8.0) / 3.0), 24, 240);
			if (_cachedDataVersion != _owner._dataVersion || _cachedCounts.Length != buckets || Math.Abs(_cachedWidth - w) > 1.0)
			{
				if (_cachedCounts.Length != buckets)
				{
					_cachedCounts = new int[buckets];
				}
				else
				{
					Array.Clear(_cachedCounts, 0, buckets);
				}
				double totalSpan = Math.Max(1.0, _owner._maxMs - _owner._minMs);
				int maxCount = 1;
				bool filterAll = _owner._outcomeFilter == OutcomeFilter.All;

				foreach (TargetLane lane in _owner._lanes)
				{
					if (!lane.Visible)
					{
						continue;
					}
					List<LaneEvent> evs = lane.Events;
					for (int i = 0; i < evs.Count; i++)
					{
						if (!filterAll && !_owner.MatchesOutcomeFilter(evs[i]))
						{
							continue;
						}
						int b = (int)Math.Floor((evs[i].OffsetMs - _owner._minMs) / totalSpan * buckets);
						b = Math.Clamp(b, 0, buckets - 1);
						int c = ++_cachedCounts[b];
						if (c > maxCount)
						{
							maxCount = c;
						}
					}
				}
				_cachedMaxCount = maxCount;
				_cachedDataVersion = _owner._dataVersion;
				_cachedWidth = w;
			}

			double selL = MsToX(_owner._viewStartMs);
			double selR = MsToX(_owner._viewEndMs);
			double innerW = Math.Max(1.0, w - 8.0);
			double barW = Math.Max(1.5, innerW / buckets - 0.8);
			double maxBarH = h - 7.0;

			StreamGeometry offGeo = new StreamGeometry();
			StreamGeometry onGeo = new StreamGeometry();
			bool hasOff = false;
			bool hasOn = false;
			using (StreamGeometryContext offCtx = offGeo.Open())
			using (StreamGeometryContext onCtx = onGeo.Open())
			{
				for (int b = 0; b < buckets; b++)
				{
					int c = _cachedCounts[b];
					if (c <= 0)
					{
						continue;
					}
					double bx = 4.0 + (double)b / buckets * innerW;
					double bh = Math.Max(2.0, (double)c / _cachedMaxCount * maxBarH);
					double by = h - 3.0 - bh;
					bool isOn = bx >= selL - 1.0 && bx <= selR + 1.0;
					StreamGeometryContext ctx = isOn ? onCtx : offCtx;
					if (isOn) hasOn = true; else hasOff = true;
					ctx.BeginFigure(new Point(bx, by), isFilled: true, isClosed: true);
					ctx.LineTo(new Point(bx + barW, by), isStroked: false, isSmoothJoin: false);
					ctx.LineTo(new Point(bx + barW, by + bh), isStroked: false, isSmoothJoin: false);
					ctx.LineTo(new Point(bx, by + bh), isStroked: false, isSmoothJoin: false);
				}
			}
			if (hasOff)
			{
				offGeo.Freeze();
				dc.DrawGeometry(SparkOffBrush, null, offGeo);
			}
			if (hasOn)
			{
				onGeo.Freeze();
				dc.DrawGeometry(SparkOnBrush, null, onGeo);
			}

			// Active viewport selection box + crisp left/right resize handles
			double boxL = SafeClamp(selL, 1.0, w - 6.0);
			double boxR = SafeClamp(selR, boxL + 5.0, w - 1.0);
			Rect selRect = new Rect(boxL, 1.0, boxR - boxL, h - 2.0);
			dc.DrawRectangle(SelWindowFill, SelEdgePen, selRect);
			dc.DrawRectangle(SelHandleBrush, null, new Rect(boxL, 1.0, 2.5, h - 2.0));
			dc.DrawRectangle(SelHandleBrush, null, new Rect(boxR - 2.5, 1.0, 2.5, h - 2.0));
		}

		protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
		{
			base.OnMouseLeftButtonDown(e);
			if (e.ClickCount == 2)
			{
				_owner.ResetZoom();
				return;
			}
			Point p = e.GetPosition(this);
			double selL = MsToX(_owner._viewStartMs);
			double selR = MsToX(_owner._viewEndMs);
			_dragAnchorX = p.X;
			_dragOrigStart = _owner._viewStartMs;
			_dragOrigEnd = _owner._viewEndMs;

			if (Math.Abs(p.X - selL) <= 6.0)
			{
				_drag = DragKind.ResizeLeft;
			}
			else if (Math.Abs(p.X - selR) <= 6.0)
			{
				_drag = DragKind.ResizeRight;
			}
			else if (p.X > selL && p.X < selR)
			{
				_drag = DragKind.Move;
			}
			else
			{
				// Jump window centered at click, or drag to select a new span
				_drag = DragKind.SelectNew;
				double clickMs = XToMs(p.X);
				double curSpan = _owner._viewEndMs - _owner._viewStartMs;
				if (!_owner._isZoomed)
				{
					curSpan = Math.Max(MinZoomSpanMs, (_owner._maxMs - _owner._minMs) * 0.25);
				}
				_owner.SetViewWindow(clickMs - curSpan * 0.5, clickMs + curSpan * 0.5);
			}
			CaptureMouse();
		}

		protected override void OnMouseMove(MouseEventArgs e)
		{
			base.OnMouseMove(e);
			Point p = e.GetPosition(this);
			if (_drag == DragKind.None)
			{
				double selL = MsToX(_owner._viewStartMs);
				double selR = MsToX(_owner._viewEndMs);
				if (Math.Abs(p.X - selL) <= 6.0 || Math.Abs(p.X - selR) <= 6.0)
				{
					Cursor = Cursors.SizeWE;
				}
				else if (p.X > selL && p.X < selR)
				{
					Cursor = Cursors.Hand;
				}
				else
				{
					Cursor = Cursors.Cross;
				}
				return;
			}

			double curMs = XToMs(p.X);
			if (_drag == DragKind.ResizeLeft)
			{
				double newStart = Math.Min(curMs, _dragOrigEnd - MinZoomSpanMs);
				_owner.SetViewWindow(newStart, _dragOrigEnd);
			}
			else if (_drag == DragKind.ResizeRight)
			{
				double newEnd = Math.Max(curMs, _dragOrigStart + MinZoomSpanMs);
				_owner.SetViewWindow(_dragOrigStart, newEnd);
			}
			else if (_drag == DragKind.Move)
			{
				double anchorMs = XToMs(_dragAnchorX);
				double delta = curMs - anchorMs;
				_owner.SetViewWindow(_dragOrigStart + delta, _dragOrigEnd + delta);
			}
			else if (_drag == DragKind.SelectNew)
			{
				double anchorMs = XToMs(_dragAnchorX);
				if (Math.Abs(p.X - _dragAnchorX) >= 5.0)
				{
					double a = Math.Min(anchorMs, curMs);
					double b = Math.Max(anchorMs, curMs);
					_owner.SetViewWindow(a, Math.Max(a + MinZoomSpanMs, b));
				}
			}
		}

		protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
		{
			base.OnMouseLeftButtonUp(e);
			if (_drag != DragKind.None)
			{
				_drag = DragKind.None;
				ReleaseMouseCapture();
			}
		}
	}
}
