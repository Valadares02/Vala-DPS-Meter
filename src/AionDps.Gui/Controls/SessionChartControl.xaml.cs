using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Core.Storage;

namespace AionDps.Gui.Controls;

public partial class SessionChartControl : UserControl
{
	private static readonly Dictionary<PlayerClass, Color> ClassColors = new Dictionary<PlayerClass, Color>
	{
		// Plates (2 tones of blue)
		[PlayerClass.Gladiator] = Color.FromRgb(43, 140, 230),
		[PlayerClass.Templar] = Color.FromRgb(29, 86, 184),
		// Scouts (2 tones of green)
		[PlayerClass.Ranger] = Color.FromRgb(61, 196, 122),
		[PlayerClass.Assassin] = Color.FromRgb(34, 124, 71),
		// Mages (2 tones of purple)
		[PlayerClass.Sorcerer] = Color.FromRgb(156, 86, 201),
		[PlayerClass.Spiritmaster] = Color.FromRgb(110, 53, 155),
		// Priests (2 tones of yellow / brown)
		[PlayerClass.Cleric] = Color.FromRgb(212, 180, 74),
		[PlayerClass.Chanter] = Color.FromRgb(154, 116, 64),
		// Technists & Muses
		[PlayerClass.Gunner] = Color.FromRgb(212, 96, 26),
		[PlayerClass.Aethertech] = Color.FromRgb(158, 74, 22),
		[PlayerClass.Bard] = Color.FromRgb(182, 92, 176),
		[PlayerClass.Artist] = Color.FromRgb(146, 56, 140),
		// Base classes
		[PlayerClass.Warrior] = Color.FromRgb(36, 114, 206),
		[PlayerClass.Scout] = Color.FromRgb(47, 160, 96),
		[PlayerClass.Mage] = Color.FromRgb(133, 69, 178),
		[PlayerClass.Priest] = Color.FromRgb(181, 148, 69),
		[PlayerClass.Engineer] = Color.FromRgb(184, 85, 24),
	};

	private static readonly Color[] FallbackPalette = new Color[]
	{
		Color.FromRgb(167, 139, 250),
		Color.FromRgb(251, 146, 60),
		Color.FromRgb(250, 204, 21),
		Color.FromRgb(96, 165, 250),
		Color.FromRgb(74, 222, 128),
		Color.FromRgb(244, 114, 182),
		Color.FromRgb(45, 212, 191),
		Color.FromRgb(248, 113, 113),
		Color.FromRgb(192, 132, 252),
		Color.FromRgb(251, 191, 36),
	};

	private static readonly int[] SmoothOptions = new int[] { 0, 1, 3, 5, 10 }; // 0 = Auto

	private int _smoothOptionIndex;

	private bool _collapsed;

	private bool _showTotalArea = true;

	private bool _showFriendlyTotal = true;

	private bool _showEnemyTotal = true;

	private bool _showBossHp = true;

	private bool _showDeaths = true;

	private bool _showFriendlyDeaths = true;

	private bool _showEnemyDeaths = true;

	private bool _showResurrections = true;

	private bool _showFriendlyRes = true;

	private bool _showEnemyRes = true;

	private bool _isPvp;

	private readonly HashSet<uint> _hiddenActors = new HashSet<uint>();

	private uint? _highlightedActorId;

	private SavedChartData? _rawChart;

	private List<ActorRow> _orderedActors = new List<ActorRow>();

	private List<ActorRow> _scopedActors = new List<ActorRow>();

	private MeterMode _mode = MeterMode.Damage;

	private bool _isLegacy;

	private bool _isLegacyTruncated;

	private ChartRenderModel? _renderModel;

	private int? _zoomStartBucket;

	private int? _zoomEndBucket;

	public SessionChartControl()
	{
		InitializeComponent();
		PlotSurface.HoverChanged += PlotSurface_HoverChanged;
		PlotSurface.ZoomRequested += PlotSurface_ZoomRequested;
		PlotSurface.ZoomResetRequested += PlotSurface_ZoomResetRequested;
		SizeChanged += (_, _) => UpdateTooltipPosition();
		HoverPopup.Opened += (_, _) => MakePopupClickThrough();
		Unloaded += (_, _) => HoverPopup.IsOpen = false;
		IsVisibleChanged += (_, _) =>
		{
			if (!IsVisible)
			{
				HoverPopup.IsOpen = false;
			}
		};
	}

	private const int GwlExStyle = -20;
	private const int WsExTransparent = 0x00000020;
	private const int WsExNoActivate = 0x08000000;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

	private void MakePopupClickThrough()
	{
		if (HoverPopup.Child != null && PresentationSource.FromVisual(HoverPopup.Child) is HwndSource src && src.Handle != IntPtr.Zero)
		{
			int ex = GetWindowLong(src.Handle, GwlExStyle);
			SetWindowLong(src.Handle, GwlExStyle, ex | WsExTransparent | WsExNoActivate);
		}
	}

	public void SetCollapsed(bool collapsed)
	{
		_collapsed = collapsed;
		PlotContainer.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
		LegendPanel.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
		CollapseIcon.Data = Geometry.Parse(collapsed ? "M1,1 L5,5 L9,1" : "M1,5 L5,1 L9,5");
		if (collapsed)
		{
			HoverPopup.IsOpen = false;
		}
	}

	public void SetHighlightedActor(uint? actorId)
	{
		if (_highlightedActorId == actorId)
		{
			return;
		}
		_highlightedActorId = actorId;
		PlotSurface.SetHighlight(actorId);
	}

	public void UpdateChart(SavedChartData? chart, IReadOnlyList<ActorRow> filteredActors, MeterMode mode, bool isLegacy, bool isLegacyTruncated, IReadOnlyList<ActorRow>? scopedActors = null, bool isPvp = false)
	{
		bool modeChanged = _mode != mode;
		bool chartChanged = !ReferenceEquals(_rawChart, chart);
		_rawChart = chart;
		_orderedActors = filteredActors.ToList();
		_scopedActors = (scopedActors != null) ? scopedActors.ToList() : _orderedActors;
		_mode = mode;
		_isLegacy = isLegacy;
		_isLegacyTruncated = isLegacyTruncated;
		_isPvp = isPvp;

		if (chartChanged)
		{
			_zoomStartBucket = null;
			_zoomEndBucket = null;
		}

		if (chartChanged || modeChanged)
		{
			_hiddenActors.Clear();
			_highlightedActorId = null;
			_showTotalArea = mode == MeterMode.Damage;
			_showFriendlyTotal = isPvp || mode == MeterMode.Damage;
			_showEnemyTotal = isPvp || mode == MeterMode.Damage;
			_showBossHp = mode == MeterMode.Damage;
			_showDeaths = !isPvp;
			_showFriendlyDeaths = !isPvp;
			_showEnemyDeaths = !isPvp;
			_showResurrections = !isPvp;
			_showFriendlyRes = !isPvp;
			_showEnemyRes = !isPvp;
		}

		ChartTitleText.Text = mode switch
		{
			MeterMode.Healing => "Healing (HPS) over time",
			MeterMode.DamageTaken => "Damage Taken / s over time",
			MeterMode.Cc => "CC Applied over time",
			MeterMode.CcTaken => "CC Taken over time",
			_ => "Damage (DPS) over time",
		};

		if (isLegacy && chart != null)
		{
			LegacyBadge.Visibility = Visibility.Visible;
			LegacyBadgeText.Text = isLegacyTruncated ? "Legacy (partial)" : "Legacy log";
		}
		else
		{
			LegacyBadge.Visibility = Visibility.Collapsed;
		}

		RebuildModel();
	}

	private void SmoothBtn_Click(object sender, RoutedEventArgs e)
	{
		_smoothOptionIndex = (_smoothOptionIndex + 1) % SmoothOptions.Length;
		int val = SmoothOptions[_smoothOptionIndex];
		SmoothBtnText.Text = val switch
		{
			0 => "Smooth: Auto",
			1 => "Smooth: Raw",
			_ => $"Smooth: {val}s",
		};
		RebuildModel();
	}

	private void CollapseBtn_Click(object sender, RoutedEventArgs e)
	{
		SetCollapsed(!_collapsed);
	}

	private void ResetZoom_Click(object sender, MouseButtonEventArgs e)
	{
		e.Handled = true;
		PlotSurface_ZoomResetRequested();
	}

	private void PlotSurface_ZoomRequested(int startBucket, int endBucket)
	{
		if (_renderModel == null || _renderModel.BucketCount < 2)
		{
			return;
		}
		int maxB = _renderModel.BucketCount - 1;
		int lo = Math.Clamp(Math.Min(startBucket, endBucket), 0, maxB);
		int hi = Math.Clamp(Math.Max(startBucket, endBucket), 0, maxB);
		if (hi - lo < 2)
		{
			return;
		}
		if (lo == 0 && hi == maxB)
		{
			_zoomStartBucket = null;
			_zoomEndBucket = null;
		}
		else
		{
			_zoomStartBucket = lo;
			_zoomEndBucket = hi;
		}
		RebuildModel();
	}

	private void PlotSurface_ZoomResetRequested()
	{
		if (!_zoomStartBucket.HasValue && !_zoomEndBucket.HasValue)
		{
			return;
		}
		_zoomStartBucket = null;
		_zoomEndBucket = null;
		RebuildModel();
	}

	private void RebuildModel()
	{
		HoverPopup.IsOpen = false;
		LegendPanel.Children.Clear();

		if (_rawChart == null || !_rawChart.HasAnySeries || _orderedActors.Count == 0)
		{
			_renderModel = null;
			ZoomBadge.Visibility = Visibility.Collapsed;
			PlotSurface.SetModel(null);
			EmptyChartText.Visibility = Visibility.Visible;
			return;
		}

		int stepMs = Math.Max(250, _rawChart.StepMs);
		double stepSec = stepMs / 1000.0;
		long durMs = Math.Max(stepMs, _rawChart.DurationMs);
		int bucketCount = Math.Clamp((int)(durMs / stepMs) + 1, 2, 720);

		Dictionary<uint, ChartActorSeries> byId = new Dictionary<uint, ChartActorSeries>(_rawChart.Series.Count);
		foreach (ChartActorSeries s in _rawChart.Series)
		{
			byId[s.ActorId] = s;
		}

		// Build raw per-bucket arrays across all filtered actors
		double[] totalRaw = new double[bucketCount];
		double[] friendlyRaw = new double[bucketCount];
		double[] enemyRaw = new double[bucketCount];
		double[] partyDamageRaw = new double[bucketCount];
		bool anyData = false;
		bool anyFriendlyData = false;
		bool anyEnemyData = false;
		bool hasAnyPartyDamage = false;

		List<(ActorRow Actor, Color Color, double[] Raw)> rawCandidates = new List<(ActorRow, Color, double[])>();
		Dictionary<PlayerClass, int> classCounts = new Dictionary<PlayerClass, int>();
		int maxLegendPlayers = 12;

		// Track party damage across scoped actors so Healing/CC tabs also know when active combat is happening
		if (_mode != MeterMode.Damage)
		{
			foreach (ActorRow sa in _scopedActors)
			{
				if (!byId.TryGetValue(sa.Id, out ChartActorSeries? s) || s.Damage == null || s.Damage.Length == 0)
				{
					continue;
				}
				int len = Math.Min(s.Damage.Length, bucketCount);
				for (int b = 0; b < len; b++)
				{
					if (s.Damage[b] > 0)
					{
						partyDamageRaw[b] += s.Damage[b] / stepSec;
						hasAnyPartyDamage = true;
					}
				}
			}
		}

		for (int idx = 0; idx < _orderedActors.Count; idx++)
		{
			ActorRow actor = _orderedActors[idx];
			if (!byId.TryGetValue(actor.Id, out ChartActorSeries? rawSeries))
			{
				continue;
			}
			int[] metric = rawSeries.GetMetricArray(_mode);
			if (metric == null || metric.Length == 0)
			{
				continue;
			}

			double[] rate = new double[bucketCount];
			bool actorHasVal = false;
			bool isFriendlyActor = actor.IsSelf || actor.InParty || actor.InAlliance;
			bool isCountableTeamActor = actor.Id != MeterEngine.ProcsActorId && actor.Kind != "Npc";
			int len = Math.Min(metric.Length, bucketCount);
			for (int b = 0; b < len; b++)
			{
				int v = metric[b];
				if (v > 0)
				{
					double perSec = (_mode == MeterMode.Cc || _mode == MeterMode.CcTaken)
						? (v / 1000.0) / stepSec
						: v / stepSec;
					rate[b] = perSec;
					totalRaw[b] += perSec;
					if (_isPvp && isCountableTeamActor)
					{
						if (isFriendlyActor)
						{
							friendlyRaw[b] += perSec;
							anyFriendlyData = true;
						}
						else
						{
							enemyRaw[b] += perSec;
							anyEnemyData = true;
						}
					}
					actorHasVal = true;
					anyData = true;
				}
			}
			if (!actorHasVal)
			{
				continue;
			}

			if (rawCandidates.Count < maxLegendPlayers)
			{
				int sameClassIdx = classCounts.GetValueOrDefault(actor.Class);
				classCounts[actor.Class] = sameClassIdx + 1;
				Color col = PickColor(actor.Class, sameClassIdx, rawCandidates.Count);
				rawCandidates.Add((actor, col, rate));
			}
		}

		if (!anyData)
		{
			_renderModel = null;
			ZoomBadge.Visibility = Visibility.Collapsed;
			PlotSurface.SetModel(null);
			EmptyChartText.Visibility = Visibility.Visible;
			return;
		}

		EmptyChartText.Visibility = Visibility.Collapsed;

		// Compact timeline: strip all leading/trailing 0-DPS periods and any interior 0-DPS downtime > 2s
		bool[] activeBucket = new bool[bucketCount];
		for (int b = 0; b < bucketCount; b++)
		{
			bool metricActive = totalRaw[b] > 0.0;
			bool combatActive = (_mode == MeterMode.Damage)
				? metricActive
				: (metricActive || (hasAnyPartyDamage && partyDamageRaw[b] > 0.0));
			activeBucket[b] = combatActive;
		}

		// Identify impossible phantom death+res pairs up front (old saves where a status packet emitted 0% HP
		// for a living player: <1.5s always impossible, and <2.5s with no killer & no resurrector impossible).
		HashSet<uint> scopedIds = new HashSet<uint>(_scopedActors.Select((ActorRow a) => a.Id));
		HashSet<int> phantomDeathIdx = new HashSet<int>();
		HashSet<int> phantomResIdx = new HashSet<int>();
		if (_rawChart.Deaths.Count > 0 && _rawChart.Resurrections.Count > 0)
		{
			for (int di = 0; di < _rawChart.Deaths.Count; di++)
			{
				ChartDeathEvent d = _rawChart.Deaths[di];
				if (!string.IsNullOrWhiteSpace(d.KillerName))
				{
					continue;
				}
				for (int ri = 0; ri < _rawChart.Resurrections.Count; ri++)
				{
					if (phantomResIdx.Contains(ri))
					{
						continue;
					}
					ChartResEvent r = _rawChart.Resurrections[ri];
					bool sameActor = (d.ActorId != 0 && d.ActorId == r.ActorId)
						|| string.Equals(d.ActorName, r.ActorName, StringComparison.OrdinalIgnoreCase);
					int delta = r.OffsetMs - d.OffsetMs;
					bool impossible = delta >= 0 && (delta < 1500 || (string.IsNullOrWhiteSpace(r.ResurrectorName) && delta < 2500));
					if (sameActor && impossible)
					{
						phantomDeathIdx.Add(di);
						phantomResIdx.Add(ri);
						break;
					}
				}
			}
		}

		int firstActive = -1;
		int lastActive = -1;
		for (int b = 0; b < bucketCount; b++)
		{
			if (activeBucket[b])
			{
				if (firstActive < 0) firstActive = b;
				lastActive = b;
			}
		}
		if (firstActive < 0 || lastActive < firstActive)
		{
			firstActive = 0;
			lastActive = bucketCount - 1;
		}
		else if (_rawChart.Resurrections.Count > 0)
		{
			// Keep up to +20s after the final hit if a real post-boss resurrection happened right after the kill,
			// so the resurrection doesn't get clamped backwards onto the exact same timestamp as the death!
			int maxTailB = Math.Min(bucketCount - 1, lastActive + Math.Max(1, (int)Math.Ceiling(20000.0 / stepMs)));
			int newLast = lastActive;
			for (int ri = 0; ri < _rawChart.Resurrections.Count; ri++)
			{
				if (phantomResIdx.Contains(ri))
				{
					continue;
				}
				ChartResEvent r = _rawChart.Resurrections[ri];
				if (r.ActorId != 0 && scopedIds.Count > 0 && !scopedIds.Contains(r.ActorId))
				{
					continue;
				}
				int rb = Math.Clamp(r.OffsetMs / stepMs, 0, bucketCount - 1);
				if (rb > newLast && rb <= maxTailB)
				{
					newLast = rb;
				}
			}
			if (newLast > lastActive)
			{
				for (int b = lastActive + 1; b <= newLast; b++)
				{
					activeBucket[b] = true;
				}
				lastActive = newLast;
			}
		}

		// Allow at most a tiny <= 2s zero bridge inside active combat; strip longer dead stretches completely
		int maxZeroBridge = Math.Max(1, (int)Math.Floor(2000.0 / stepMs));
		List<int> keptOrigBuckets = new List<int>(lastActive - firstActive + 1);
		HashSet<int> segmentBreaks = new HashSet<int>();
		int[] origToCompact = new int[bucketCount];
		Array.Fill(origToCompact, -1);

		int bi = firstActive;
		while (bi <= lastActive)
		{
			if (activeBucket[bi])
			{
				origToCompact[bi] = keptOrigBuckets.Count;
				keptOrigBuckets.Add(bi);
				bi++;
			}
			else
			{
				int runStart = bi;
				while (bi <= lastActive && !activeBucket[bi])
				{
					bi++;
				}
				int runLen = bi - runStart;
				if (runLen <= maxZeroBridge)
				{
					for (int k = runStart; k < bi; k++)
					{
						origToCompact[k] = keptOrigBuckets.Count;
						keptOrigBuckets.Add(k);
					}
				}
				else
				{
					// Downtime gap skipped: mark splice boundary & map skipped indices to the boundary
					int boundary = keptOrigBuckets.Count;
					if (boundary > 0)
					{
						segmentBreaks.Add(boundary);
					}
					for (int k = runStart; k < bi; k++)
					{
						origToCompact[k] = Math.Max(0, boundary - 1);
					}
				}
			}
		}

		// Map leading/trailing dropped buckets to first/last kept index for death/HP clamping
		for (int b = 0; b < firstActive; b++)
		{
			origToCompact[b] = 0;
		}
		int lastKeptIdx = Math.Max(0, keptOrigBuckets.Count - 1);
		for (int b = lastActive + 1; b < bucketCount; b++)
		{
			origToCompact[b] = lastKeptIdx;
		}

		int compactCount = keptOrigBuckets.Count;
		if (compactCount < 2)
		{
			// Pad to at least 2 points so line geometry can render cleanly
			keptOrigBuckets.Add(lastActive);
			compactCount = keptOrigBuckets.Count;
		}

		long compactDurMs = Math.Max(stepMs, (long)(compactCount - 1) * stepMs);

		// Determine smoothing window on compacted active duration
		int smoothSetting = SmoothOptions[_smoothOptionIndex];
		int windowSec = smoothSetting switch
		{
			1 => 1,
			> 1 => smoothSetting,
			_ => ChooseAutoSmoothSec(compactDurMs, _mode),
		};
		int windowBuckets = Math.Max(1, (int)Math.Round(windowSec / stepSec));

		bool splitTeamTotals = _isPvp && anyFriendlyData && anyEnemyData;
		double[] totalCompactRaw = CompactArray(totalRaw, keptOrigBuckets);
		double[] totalSmoothed = ApplySegmentedRollingAverage(totalCompactRaw, windowBuckets, segmentBreaks);
		double[] friendlySmoothed = splitTeamTotals
			? ApplySegmentedRollingAverage(CompactArray(friendlyRaw, keptOrigBuckets), windowBuckets, segmentBreaks)
			: Array.Empty<double>();
		double[] enemySmoothed = splitTeamTotals
			? ApplySegmentedRollingAverage(CompactArray(enemyRaw, keptOrigBuckets), windowBuckets, segmentBreaks)
			: Array.Empty<double>();

		int defaultVisiblePlayers = splitTeamTotals ? 0 : 6;
		List<ChartPlayerLine> candidateLines = new List<ChartPlayerLine>(rawCandidates.Count);
		for (int ci = 0; ci < rawCandidates.Count; ci++)
		{
			var (actor, col, rawArr) = rawCandidates[ci];
			bool hidden = _hiddenActors.Contains(actor.Id)
				|| (ci >= defaultVisiblePlayers && !_hiddenActors.Contains(actor.Id ^ 0x80000000u));
			double[] compactArr = CompactArray(rawArr, keptOrigBuckets);
			double[] smoothed = ApplySegmentedRollingAverage(compactArr, windowBuckets, segmentBreaks);
			candidateLines.Add(new ChartPlayerLine
			{
				ActorId = actor.Id,
				Name = actor.Name,
				Class = actor.Class,
				Color = col,
				Values = smoothed,
				Visible = !hidden
			});
		}

		// Clamp active zoom range to [0 .. compactCount - 1]
		int viewStart = 0;
		int viewEnd = compactCount - 1;
		if (_zoomStartBucket.HasValue && _zoomEndBucket.HasValue)
		{
			int zs = Math.Clamp(_zoomStartBucket.Value, 0, compactCount - 1);
			int ze = Math.Clamp(_zoomEndBucket.Value, 0, compactCount - 1);
			if (ze - zs >= 2)
			{
				viewStart = zs;
				viewEnd = ze;
			}
			else
			{
				_zoomStartBucket = null;
				_zoomEndBucket = null;
			}
		}
		bool isZoomed = viewStart > 0 || viewEnd < compactCount - 1;
		if (isZoomed)
		{
			ZoomRangeText.Text = $"{FormatTime((long)viewStart * stepMs)} – {FormatTime((long)viewEnd * stepMs)} · Reset";
			ZoomBadge.Visibility = Visibility.Visible;
		}
		else
		{
			ZoomBadge.Visibility = Visibility.Collapsed;
		}

		// Compute Y max from visible series within the active zoom window!
		double rawMax = 0.0;
		if (splitTeamTotals)
		{
			if (_showFriendlyTotal)
			{
				int hi = Math.Min(viewEnd, friendlySmoothed.Length - 1);
				for (int b = viewStart; b <= hi; b++)
				{
					if (friendlySmoothed[b] > rawMax) rawMax = friendlySmoothed[b];
				}
			}
			if (_showEnemyTotal)
			{
				int hi = Math.Min(viewEnd, enemySmoothed.Length - 1);
				for (int b = viewStart; b <= hi; b++)
				{
					if (enemySmoothed[b] > rawMax) rawMax = enemySmoothed[b];
				}
			}
		}
		else if (_showTotalArea)
		{
			int hi = Math.Min(viewEnd, totalSmoothed.Length - 1);
			for (int b = viewStart; b <= hi; b++)
			{
				if (totalSmoothed[b] > rawMax)
				{
					rawMax = totalSmoothed[b];
				}
			}
		}
		foreach (ChartPlayerLine line in candidateLines)
		{
			if (!line.Visible)
			{
				continue;
			}
			int hi = Math.Min(viewEnd, line.Values.Length - 1);
			for (int b = viewStart; b <= hi; b++)
			{
				if (line.Values[b] > rawMax)
				{
					rawMax = line.Values[b];
				}
			}
		}
		if (rawMax <= 0.0)
		{
			double[] fallbackArr = splitTeamTotals ? friendlySmoothed : totalSmoothed;
			int hi = Math.Min(viewEnd, fallbackArr.Length - 1);
			for (int b = viewStart; b <= hi; b++)
			{
				if (fallbackArr[b] > rawMax)
				{
					rawMax = fallbackArr[b];
				}
			}
			if (splitTeamTotals)
			{
				int hiE = Math.Min(viewEnd, enemySmoothed.Length - 1);
				for (int b = viewStart; b <= hiE; b++)
				{
					if (enemySmoothed[b] > rawMax)
					{
						rawMax = enemySmoothed[b];
					}
				}
			}
		}
		double niceMaxY = ComputeNiceMax(rawMax, _mode == MeterMode.Cc || _mode == MeterMode.CcTaken);

		// Remap Boss HP samples onto compacted active timeline
		List<ChartHpSample> remappedHp = new List<ChartHpSample>(_rawChart.BossHp.Count);
		if (_rawChart.BossHp.Count >= 2)
		{
			int prevOff = -1;
			foreach (ChartHpSample s in _rawChart.BossHp)
			{
				int origB = Math.Clamp(s.OffsetMs / stepMs, 0, bucketCount - 1);
				int compB = Math.Clamp(origToCompact[origB], 0, compactCount - 1);
				int compOff = compB * stepMs;
				if (compOff == prevOff && remappedHp.Count > 0)
				{
					remappedHp[remappedHp.Count - 1] = new ChartHpSample { OffsetMs = compOff, HpPct = s.HpPct };
				}
				else
				{
					remappedHp.Add(new ChartHpSample { OffsetMs = compOff, HpPct = s.HpPct });
					prevOff = compOff;
				}
			}
		}

		// Map deaths & resurrections onto compacted active timeline while preserving sub-bucket precision
		// (so a death and res within the same 3s bucket on a 20m fight never collapse onto the same second).
		int MapMarkerOffset(int rawOffsetMs)
		{
			int origB = Math.Clamp(rawOffsetMs / stepMs, 0, bucketCount - 1);
			int compB = Math.Clamp(origToCompact[origB], 0, compactCount - 1);
			int remMs = (origB >= firstActive && origB <= lastActive && activeBucket[origB])
				? Math.Clamp(rawOffsetMs - origB * stepMs, 0, stepMs - 1)
				: 0;
			return Math.Clamp(compB * stepMs + remMs, 0, (int)Math.Min(int.MaxValue, compactDurMs));
		}

		Dictionary<uint, bool> friendlyById = new Dictionary<uint, bool>(_scopedActors.Count);
		Dictionary<string, bool> friendlyByName = new Dictionary<string, bool>(_scopedActors.Count, StringComparer.OrdinalIgnoreCase);
		foreach (ActorRow sa in _scopedActors)
		{
			bool isFr = sa.IsSelf || sa.InParty || sa.InAlliance;
			if (sa.Id != 0)
			{
				friendlyById[sa.Id] = isFr;
			}
			if (!string.IsNullOrWhiteSpace(sa.Name))
			{
				friendlyByName[sa.Name] = isFr;
			}
		}

		List<ChartDeathEvent> deaths = new List<ChartDeathEvent>();
		int friendlyDeathCount = 0;
		int enemyDeathCount = 0;
		if (_rawChart.Deaths.Count > 0)
		{
			for (int di = 0; di < _rawChart.Deaths.Count; di++)
			{
				if (phantomDeathIdx.Contains(di))
				{
					continue;
				}
				ChartDeathEvent d = _rawChart.Deaths[di];
				if (d.ActorId == 0 || scopedIds.Contains(d.ActorId) || scopedIds.Count == 0)
				{
					bool isFr = (d.ActorId != 0 && friendlyById.TryGetValue(d.ActorId, out bool byIdFr))
						? byIdFr
						: ((!string.IsNullOrWhiteSpace(d.ActorName) && friendlyByName.TryGetValue(d.ActorName, out bool byNameFr))
							? byNameFr
							: d.IsFriendly);
					if (isFr)
					{
						friendlyDeathCount++;
					}
					else
					{
						enemyDeathCount++;
					}
					deaths.Add(new ChartDeathEvent
					{
						OffsetMs = MapMarkerOffset(d.OffsetMs),
						ActorId = d.ActorId,
						ActorName = d.ActorName,
						ActorClass = d.ActorClass,
						KillerName = d.KillerName,
						IsFriendly = isFr
					});
				}
			}
			deaths.Sort((ChartDeathEvent a, ChartDeathEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		}

		bool splitTeamDeaths = _isPvp && deaths.Count > 0;
		List<ChartDeathEvent> visibleDeaths;
		if (splitTeamDeaths)
		{
			visibleDeaths = new List<ChartDeathEvent>(deaths.Count);
			for (int di = 0; di < deaths.Count; di++)
			{
				ChartDeathEvent d = deaths[di];
				if ((d.IsFriendly && _showFriendlyDeaths) || (!d.IsFriendly && _showEnemyDeaths))
				{
					visibleDeaths.Add(d);
				}
			}
		}
		else
		{
			visibleDeaths = _showDeaths ? deaths : new List<ChartDeathEvent>();
		}

		List<ChartResEvent> resurrections = new List<ChartResEvent>();
		int friendlyResCount = 0;
		int enemyResCount = 0;
		if (_rawChart.Resurrections.Count > 0)
		{
			for (int ri = 0; ri < _rawChart.Resurrections.Count; ri++)
			{
				if (phantomResIdx.Contains(ri))
				{
					continue;
				}
				ChartResEvent r = _rawChart.Resurrections[ri];
				if (r.ActorId == 0 || scopedIds.Contains(r.ActorId) || scopedIds.Count == 0)
				{
					bool isFr = (r.ActorId != 0 && friendlyById.TryGetValue(r.ActorId, out bool byIdFr))
						? byIdFr
						: ((!string.IsNullOrWhiteSpace(r.ActorName) && friendlyByName.TryGetValue(r.ActorName, out bool byNameFr))
							? byNameFr
							: r.IsFriendly);
					if (isFr)
					{
						friendlyResCount++;
					}
					else
					{
						enemyResCount++;
					}
					resurrections.Add(new ChartResEvent
					{
						OffsetMs = MapMarkerOffset(r.OffsetMs),
						ActorId = r.ActorId,
						ActorName = r.ActorName,
						ActorClass = r.ActorClass,
						ResurrectorName = r.ResurrectorName,
						IsFriendly = isFr
					});
				}
			}
			resurrections.Sort((ChartResEvent a, ChartResEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		}

		bool splitTeamRes = _isPvp && resurrections.Count > 0;
		List<ChartResEvent> visibleRes;
		if (splitTeamRes)
		{
			visibleRes = new List<ChartResEvent>(resurrections.Count);
			for (int ri = 0; ri < resurrections.Count; ri++)
			{
				ChartResEvent r = resurrections[ri];
				if ((r.IsFriendly && _showFriendlyRes) || (!r.IsFriendly && _showEnemyRes))
				{
					visibleRes.Add(r);
				}
			}
		}
		else
		{
			visibleRes = _showResurrections ? resurrections : new List<ChartResEvent>();
		}

		bool hasBossHp = remappedHp.Count >= 2;
		string metricUnit = _mode switch
		{
			MeterMode.Healing => "HPS",
			MeterMode.DamageTaken => "DTPS",
			MeterMode.Cc => "CC",
			MeterMode.CcTaken => "CC Taken",
			_ => "DPS",
		};
		string totalLabel = _mode switch
		{
			MeterMode.Healing => "Total HPS",
			MeterMode.DamageTaken => "Total DTPS",
			MeterMode.Cc => "Total CC",
			MeterMode.CcTaken => "Total CC Taken",
			_ => "Party DPS",
		};
		Color friendlyColor = (Infrastructure.TeamColors.FriendlyBrush is SolidColorBrush fb) ? fb.Color : Color.FromRgb(46, 204, 113);
		Color enemyColor = (Infrastructure.TeamColors.EnemyBrush is SolidColorBrush eb) ? eb.Color : Color.FromRgb(59, 158, 255);

		_renderModel = new ChartRenderModel
		{
			Mode = _mode,
			StepMs = stepMs,
			DurationMs = compactDurMs,
			BucketCount = compactCount,
			ViewStartBucket = viewStart,
			ViewEndBucket = viewEnd,
			MaxY = niceMaxY,
			TotalLabel = totalLabel,
			TotalValues = totalSmoothed,
			ShowTotalArea = !splitTeamTotals && _showTotalArea,
			SplitTeamTotals = splitTeamTotals,
			FriendlyTotalLabel = $"Allies {metricUnit}",
			EnemyTotalLabel = $"Enemies {metricUnit}",
			FriendlyTotalColor = friendlyColor,
			EnemyTotalColor = enemyColor,
			FriendlyTotalValues = friendlySmoothed,
			EnemyTotalValues = enemySmoothed,
			ShowFriendlyTotal = splitTeamTotals && _showFriendlyTotal,
			ShowEnemyTotal = splitTeamTotals && _showEnemyTotal,
			Lines = candidateLines,
			DefaultVisiblePlayers = defaultVisiblePlayers,
			BossName = string.IsNullOrWhiteSpace(_rawChart.BossName) ? "Boss" : _rawChart.BossName,
			BossHp = remappedHp,
			HasBossHp = hasBossHp,
			ShowBossHp = hasBossHp && _showBossHp,
			Deaths = visibleDeaths,
			ShowDeaths = visibleDeaths.Count > 0,
			SplitTeamDeaths = splitTeamDeaths,
			TotalDeathCount = deaths.Count,
			FriendlyDeathCount = friendlyDeathCount,
			EnemyDeathCount = enemyDeathCount,
			Resurrections = visibleRes,
			ShowResurrections = visibleRes.Count > 0,
			SplitTeamRes = splitTeamRes,
			TotalResCount = resurrections.Count,
			FriendlyResCount = friendlyResCount,
			EnemyResCount = enemyResCount,
			SegmentBreaks = segmentBreaks,
			IsCcMode = _mode == MeterMode.Cc || _mode == MeterMode.CcTaken
		};

		PlotSurface.SetModel(_renderModel);
		PlotSurface.SetHighlight(_highlightedActorId);
		BuildLegend(_renderModel);
	}

	private void BuildLegend(ChartRenderModel model)
	{
		LegendPanel.Children.Clear();

		// 1. Total / Team area toggle(s)
		if (model.SplitTeamTotals)
		{
			LegendPanel.Children.Add(MakeLegendChip(
				label: model.FriendlyTotalLabel,
				color: model.FriendlyTotalColor,
				active: _showFriendlyTotal,
				isDashed: true,
				isSkull: false,
				tooltip: "Click to show/hide Allies team total",
				onClick: () =>
				{
					_showFriendlyTotal = !_showFriendlyTotal;
					RebuildModel();
				},
				onRightClick: null,
				onHover: null));

			LegendPanel.Children.Add(MakeLegendChip(
				label: model.EnemyTotalLabel,
				color: model.EnemyTotalColor,
				active: _showEnemyTotal,
				isDashed: true,
				isSkull: false,
				tooltip: "Click to show/hide Enemies team total",
				onClick: () =>
				{
					_showEnemyTotal = !_showEnemyTotal;
					RebuildModel();
				},
				onRightClick: null,
				onHover: null));
		}
		else
		{
			LegendPanel.Children.Add(MakeLegendChip(
				label: model.TotalLabel,
				color: Color.FromRgb(148, 163, 184),
				active: _showTotalArea,
				isDashed: true,
				isSkull: false,
				tooltip: "Click to show/hide total shaded area",
				onClick: () =>
				{
					_showTotalArea = !_showTotalArea;
					RebuildModel();
				},
				onRightClick: null,
				onHover: null));
		}

		// 2. Player lines
		for (int i = 0; i < model.Lines.Count; i++)
		{
			ChartPlayerLine line = model.Lines[i];
			uint aid = line.ActorId;
			bool wasVisible = line.Visible;
			int lineIndex = i;
			LegendPanel.Children.Add(MakeLegendChip(
				label: line.Name,
				color: line.Color,
				active: line.Visible,
				isDashed: false,
				isSkull: false,
				tooltip: "Click to toggle · Right-click to solo/unsolo",
				onClick: () =>
				{
					if (wasVisible)
					{
						_hiddenActors.Add(aid);
						_hiddenActors.Remove(aid ^ 0x80000000u);
					}
					else
					{
						_hiddenActors.Remove(aid);
						if (lineIndex >= model.DefaultVisiblePlayers)
						{
							_hiddenActors.Add(aid ^ 0x80000000u);
						}
					}
					RebuildModel();
				},
				onRightClick: () =>
				{
					// Solo / unsolo this player
					bool isAlreadySolo = model.Lines.Count((ChartPlayerLine l) => l.Visible) == 1 && wasVisible;
					_hiddenActors.Clear();
					if (!isAlreadySolo)
					{
						foreach (ChartPlayerLine other in model.Lines)
						{
							if (other.ActorId != aid)
							{
								_hiddenActors.Add(other.ActorId);
							}
							else if (lineIndex >= model.DefaultVisiblePlayers)
							{
								_hiddenActors.Add(aid ^ 0x80000000u);
							}
						}
					}
					RebuildModel();
				},
				onHover: (bool enter) =>
				{
					_highlightedActorId = enter ? aid : null;
					PlotSurface.SetHighlight(_highlightedActorId);
				}));
		}

		// 3. Boss HP toggle
		if (model.HasBossHp)
		{
			LegendPanel.Children.Add(MakeLegendChip(
				label: $"{model.BossName}'s HP",
				color: Color.FromRgb(229, 72, 77),
				active: _showBossHp,
				isDashed: true,
				isSkull: false,
				tooltip: "Click to show/hide Boss HP % curve",
				onClick: () =>
				{
					_showBossHp = !_showBossHp;
					RebuildModel();
				},
				onRightClick: null,
				onHover: null));
		}

		// 4. Deaths toggle(s)
		if (model.SplitTeamDeaths)
		{
			if (model.FriendlyDeathCount > 0)
			{
				LegendPanel.Children.Add(MakeLegendChip(
					label: $"Allies Deaths ({model.FriendlyDeathCount})",
					color: Color.FromRgb(239, 68, 68),
					active: _showFriendlyDeaths,
					isDashed: false,
					isSkull: true,
					tooltip: "Click to show/hide Allies death markers",
					onClick: () =>
					{
						_showFriendlyDeaths = !_showFriendlyDeaths;
						RebuildModel();
					},
					onRightClick: null,
					onHover: null));
			}
			if (model.EnemyDeathCount > 0)
			{
				LegendPanel.Children.Add(MakeLegendChip(
					label: $"Enemies Deaths ({model.EnemyDeathCount})",
					color: Color.FromRgb(236, 72, 153),
					active: _showEnemyDeaths,
					isDashed: false,
					isSkull: true,
					tooltip: "Click to show/hide Enemies death markers",
					onClick: () =>
					{
						_showEnemyDeaths = !_showEnemyDeaths;
						RebuildModel();
					},
					onRightClick: null,
					onHover: null));
			}
		}
		else if (model.TotalDeathCount > 0)
		{
			LegendPanel.Children.Add(MakeLegendChip(
				label: $"Deaths ({model.TotalDeathCount})",
				color: Color.FromRgb(239, 68, 68),
				active: _showDeaths,
				isDashed: false,
				isSkull: true,
				tooltip: "Click to show/hide player death markers",
				onClick: () =>
				{
					_showDeaths = !_showDeaths;
					RebuildModel();
				},
				onRightClick: null,
				onHover: null));
		}

		// 5. Resurrections toggle(s)
		if (model.SplitTeamRes)
		{
			if (model.FriendlyResCount > 0)
			{
				LegendPanel.Children.Add(MakeLegendChip(
					label: $"Allies Res ({model.FriendlyResCount})",
					color: Color.FromRgb(74, 222, 128),
					active: _showFriendlyRes,
					isDashed: false,
					isSkull: true,
					tooltip: "Click to show/hide Allies resurrection markers",
					onClick: () =>
					{
						_showFriendlyRes = !_showFriendlyRes;
						RebuildModel();
					},
					onRightClick: null,
					onHover: null));
			}
			if (model.EnemyResCount > 0)
			{
				LegendPanel.Children.Add(MakeLegendChip(
					label: $"Enemies Res ({model.EnemyResCount})",
					color: Color.FromRgb(45, 212, 191),
					active: _showEnemyRes,
					isDashed: false,
					isSkull: true,
					tooltip: "Click to show/hide Enemies resurrection markers",
					onClick: () =>
					{
						_showEnemyRes = !_showEnemyRes;
						RebuildModel();
					},
					onRightClick: null,
					onHover: null));
			}
		}
		else if (model.TotalResCount > 0)
		{
			LegendPanel.Children.Add(MakeLegendChip(
				label: $"Res ({model.TotalResCount})",
				color: Color.FromRgb(74, 222, 128),
				active: _showResurrections,
				isDashed: false,
				isSkull: true,
				tooltip: "Click to show/hide player resurrection markers",
				onClick: () =>
				{
					_showResurrections = !_showResurrections;
					RebuildModel();
				},
				onRightClick: null,
				onHover: null));
		}
	}

	private UIElement MakeLegendChip(
		string label,
		Color color,
		bool active,
		bool isDashed,
		bool isSkull,
		string tooltip,
		Action onClick,
		Action? onRightClick,
		Action<bool>? onHover)
	{
		StackPanel sp = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};

		SolidColorBrush brush = new SolidColorBrush(color);
		brush.Freeze();

		if (isSkull)
		{
			Ellipse dot = new Ellipse
			{
				Width = 7,
				Height = 7,
				Fill = brush,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0, 0, 5, 0)
			};
			sp.Children.Add(dot);
		}
		else
		{
			Line dash = new Line
			{
				X1 = 0,
				Y1 = 4,
				X2 = 12,
				Y2 = 4,
				Stroke = brush,
				StrokeThickness = isDashed ? 1.5 : 2.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0, 0, 5, 0)
			};
			if (isDashed)
			{
				dash.StrokeDashArray = new DoubleCollection { 2.0, 2.0 };
			}
			sp.Children.Add(dash);
		}

		TextBlock tb = new TextBlock
		{
			Text = label,
			FontSize = 11.0,
			Foreground = active ? (Brush)FindResource("FgSoft") : (Brush)FindResource("FgFaint"),
			TextDecorations = active ? null : TextDecorations.Strikethrough,
			VerticalAlignment = VerticalAlignment.Center
		};
		sp.Children.Add(tb);

		Border chip = new Border
		{
			Child = sp,
			Padding = new Thickness(5, 2, 6, 2),
			Margin = new Thickness(0, 1, 6, 1),
			CornerRadius = new CornerRadius(3),
			Background = Brushes.Transparent,
			Opacity = active ? 1.0 : 0.48,
			Cursor = Cursors.Hand,
			ToolTip = tooltip
		};

		chip.MouseEnter += (_, _) =>
		{
			chip.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
			onHover?.Invoke(true);
		};
		chip.MouseLeave += (_, _) =>
		{
			chip.Background = Brushes.Transparent;
			onHover?.Invoke(false);
		};
		chip.MouseLeftButtonUp += (_, e) =>
		{
			e.Handled = true;
			onClick();
		};
		if (onRightClick != null)
		{
			chip.MouseRightButtonUp += (_, e) =>
			{
				e.Handled = true;
				onRightClick();
			};
		}
		return chip;
	}

	private ChartHoverInfo? _lastHover;

	private void PlotSurface_HoverChanged(ChartHoverInfo? info)
	{
		_lastHover = info;
		if (info == null || _renderModel == null || _collapsed || !IsVisible)
		{
			HoverPopup.IsOpen = false;
			return;
		}

		TooltipContent.Children.Clear();

		// Header: Timestamp + Boss HP
		DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
		if (info.BossHpPct.HasValue)
		{
			TextBlock hpText = new TextBlock
			{
				Text = $"HP {info.BossHpPct.Value}%",
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113)),
				Margin = new Thickness(10, 0, 0, 0),
				VerticalAlignment = VerticalAlignment.Center
			};
			DockPanel.SetDock(hpText, Dock.Right);
			header.Children.Add(hpText);
		}
		header.Children.Add(new TextBlock
		{
			Text = FormatTime(info.TimeMs),
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = (Brush)FindResource("Parchment")
		});
		TooltipContent.Children.Add(header);

		// Total / Team rows
		if (_renderModel.SplitTeamTotals)
		{
			if (_renderModel.ShowFriendlyTotal)
			{
				TooltipContent.Children.Add(MakeTooltipRow(
					_renderModel.FriendlyTotalColor,
					_renderModel.FriendlyTotalLabel,
					FormatRate(info.FriendlyTotalValue, _renderModel.IsCcMode),
					bold: true));
			}
			if (_renderModel.ShowEnemyTotal)
			{
				TooltipContent.Children.Add(MakeTooltipRow(
					_renderModel.EnemyTotalColor,
					_renderModel.EnemyTotalLabel,
					FormatRate(info.EnemyTotalValue, _renderModel.IsCcMode),
					bold: true));
			}
		}
		else if (_renderModel.ShowTotalArea)
		{
			TooltipContent.Children.Add(MakeTooltipRow(
				Color.FromRgb(148, 163, 184),
				_renderModel.TotalLabel,
				FormatRate(info.TotalValue, _renderModel.IsCcMode),
				bold: true));
		}

		// Active player rows sorted descending
		int shown = 0;
		foreach (var item in info.PlayerValues)
		{
			if (shown >= 8)
			{
				break;
			}
			TooltipContent.Children.Add(MakeTooltipRow(
				item.Color,
				item.Name,
				FormatRate(item.Value, _renderModel.IsCcMode),
				bold: false));
			shown++;
		}

		// Nearby deaths
		if (info.NearbyDeaths.Count > 0)
		{
			TooltipContent.Children.Add(new Border
			{
				Height = 1,
				Margin = new Thickness(0, 4, 0, 4),
				Background = new SolidColorBrush(Color.FromArgb(60, 239, 68, 68))
			});
			foreach (ChartDeathEvent d in info.NearbyDeaths.Take(4))
			{
				string detail = string.IsNullOrWhiteSpace(d.KillerName)
					? $"{d.ActorName} died ({FormatTime(d.OffsetMs)})"
					: $"{d.ActorName} killed by {d.KillerName} ({FormatTime(d.OffsetMs)})";
				bool enemyDeathColor = _renderModel.SplitTeamDeaths && !d.IsFriendly;
				Color deathTextColor = enemyDeathColor ? Color.FromRgb(249, 168, 212) : Color.FromRgb(252, 165, 165);
				TooltipContent.Children.Add(new TextBlock
				{
					Text = "☠ " + detail,
					FontSize = 10.5,
					Foreground = new SolidColorBrush(deathTextColor),
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0, 1, 0, 0)
				});
			}
		}

		// Nearby resurrections
		if (info.NearbyResurrections.Count > 0)
		{
			TooltipContent.Children.Add(new Border
			{
				Height = 1,
				Margin = new Thickness(0, 4, 0, 4),
				Background = new SolidColorBrush(Color.FromArgb(60, 74, 222, 128))
			});
			foreach (ChartResEvent r in info.NearbyResurrections.Take(4))
			{
				string resDetail = string.IsNullOrWhiteSpace(r.ResurrectorName)
					? $"{r.ActorName} resurrected ({FormatTime(r.OffsetMs)})"
					: $"{r.ActorName} ressed by {r.ResurrectorName} ({FormatTime(r.OffsetMs)})";
				bool enemyResColor = _renderModel.SplitTeamRes && !r.IsFriendly;
				Color resTextColor = enemyResColor ? Color.FromRgb(94, 234, 212) : Color.FromRgb(134, 239, 172);
				TooltipContent.Children.Add(new TextBlock
				{
					Text = "✚ " + resDetail,
					FontSize = 10.5,
					Foreground = new SolidColorBrush(resTextColor),
					TextWrapping = TextWrapping.Wrap,
					Margin = new Thickness(0, 1, 0, 0)
				});
			}
		}

		HoverTooltip.Measure(new Size(276, 520));
		UpdateTooltipPosition();
		if (!HoverPopup.IsOpen)
		{
			HoverPopup.IsOpen = true;
		}
	}

	private void UpdateTooltipPosition()
	{
		if (_lastHover == null)
		{
			return;
		}
		double w = PlotContainer.ActualWidth;
		double tw = Math.Max(100.0, HoverTooltip.DesiredSize.Width - 16.0);
		double th = HoverTooltip.DesiredSize.Height - 16.0;

		double x = _lastHover.CursorX + 16.0;
		if (x + tw > w - 4.0)
		{
			x = Math.Max(4.0, _lastHover.CursorX - tw - 16.0);
		}
		double y = Math.Max(2.0, _lastHover.CursorY - th * 0.25);
		double targetH = Math.Round(x - 8.0);
		double targetV = Math.Round(y - 8.0);
		if (Math.Abs(HoverPopup.HorizontalOffset - targetH) >= 0.5)
		{
			HoverPopup.HorizontalOffset = targetH;
		}
		if (Math.Abs(HoverPopup.VerticalOffset - targetV) >= 0.5)
		{
			HoverPopup.VerticalOffset = targetV;
		}
	}

	private UIElement MakeTooltipRow(Color dotColor, string name, string valText, bool bold)
	{
		DockPanel dp = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
		TextBlock val = new TextBlock
		{
			Text = valText,
			FontSize = 11.0,
			FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
			Foreground = (Brush)FindResource("Fg"),
			Margin = new Thickness(12, 0, 0, 0),
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Documents.Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
		DockPanel.SetDock(val, Dock.Right);
		dp.Children.Add(val);

		StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
		SolidColorBrush b = new SolidColorBrush(dotColor);
		b.Freeze();
		left.Children.Add(new Ellipse
		{
			Width = 6,
			Height = 6,
			Fill = b,
			Margin = new Thickness(0, 0, 6, 0),
			VerticalAlignment = VerticalAlignment.Center
		});
		left.Children.Add(new TextBlock
		{
			Text = name,
			FontSize = 11.0,
			FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
			Foreground = (Brush)FindResource("FgSoft"),
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxWidth = 135
		});
		dp.Children.Add(left);
		return dp;
	}

	private static int ChooseAutoSmoothSec(long durMs, MeterMode mode)
	{
		if (mode == MeterMode.Cc || mode == MeterMode.CcTaken)
		{
			return (durMs <= 120000L) ? 3 : 5;
		}
		if (durMs <= 45000L)
		{
			return 3;
		}
		if (durMs <= 240000L)
		{
			return 5;
		}
		if (durMs <= 600000L)
		{
			return 7;
		}
		return 10;
	}

	private static double[] CompactArray(double[] src, List<int> keptIndices)
	{
		double[] dst = new double[keptIndices.Count];
		for (int i = 0; i < keptIndices.Count; i++)
		{
			int orig = keptIndices[i];
			if (orig >= 0 && orig < src.Length)
			{
				dst[i] = src[orig];
			}
		}
		return dst;
	}

	private static double[] ApplySegmentedRollingAverage(double[] raw, int window, HashSet<int> segmentBreaks)
	{
		int n = raw.Length;
		if (window <= 1 || n <= 2)
		{
			return raw;
		}
		double[] result = new double[n];
		int half = window / 2;
		int segStart = 0;
		for (int i = 0; i <= n; i++)
		{
			if (i < n && !segmentBreaks.Contains(i))
			{
				continue;
			}
			int segEnd = i - 1;
			if (segEnd >= segStart)
			{
				for (int k = segStart; k <= segEnd; k++)
				{
					int lo = Math.Max(segStart, k - half);
					int hi = Math.Min(segEnd, k + half);
					double sum = 0.0;
					for (int j = lo; j <= hi; j++)
					{
						sum += raw[j];
					}
					result[k] = sum / (hi - lo + 1);
				}
			}
			segStart = i;
		}
		return result;
	}

	private static double ComputeNiceMax(double rawMax, bool isCc)
	{
		if (rawMax <= 0.0)
		{
			return isCc ? 1.0 : 1000.0;
		}
		double padded = rawMax * 1.06;
		double exp = Math.Pow(10.0, Math.Floor(Math.Log10(padded)));
		double norm = padded / exp;
		double step = (norm <= 2.0) ? 0.1 : ((norm <= 5.0) ? 0.2 : 0.4);
		double nice = Math.Ceiling(norm / step - 1e-9) * step;
		if (nice > 10.0)
		{
			nice = 10.0;
		}
		return nice * exp;
	}

	private static Color PickColor(PlayerClass cls, int sameClassIndex, int fallbackIndex)
	{
		Color baseCol = ClassColors.TryGetValue(cls, out Color c)
			? c
			: FallbackPalette[fallbackIndex % FallbackPalette.Length];
		if (sameClassIndex <= 0)
		{
			return baseCol;
		}
		// Distinct lightness/hue tweak for duplicate classes in the same fight
		double shift = (sameClassIndex % 2 == 1) ? 0.24 : -0.20;
		int rot = (sameClassIndex * 37) % 360;
		return ShiftColor(baseCol, rot, shift);
	}

	private static Color ShiftColor(Color c, double hueDeg, double lightDelta)
	{
		double r = c.R / 255.0;
		double g = c.G / 255.0;
		double b = c.B / 255.0;
		double max = Math.Max(r, Math.Max(g, b));
		double min = Math.Min(r, Math.Min(g, b));
		double h = 0.0;
		double s = 0.0;
		double l = (max + min) * 0.5;
		if (Math.Abs(max - min) > 1e-6)
		{
			double d = max - min;
			s = (l > 0.5) ? (d / (2.0 - max - min)) : (d / (max + min));
			if (max == r) h = (g - b) / d + ((g < b) ? 6.0 : 0.0);
			else if (max == g) h = (b - r) / d + 2.0;
			else h = (r - g) / d + 4.0;
			h *= 60.0;
		}
		h = (h + hueDeg) % 360.0;
		l = Math.Clamp(l + lightDelta, 0.38, 0.80);
		s = Math.Clamp(s, 0.45, 0.90);

		double c2 = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
		double x = c2 * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
		double m = l - c2 * 0.5;
		double rr, gg, bb;
		if (h < 60) { rr = c2; gg = x; bb = 0; }
		else if (h < 120) { rr = x; gg = c2; bb = 0; }
		else if (h < 180) { rr = 0; gg = c2; bb = x; }
		else if (h < 240) { rr = 0; gg = x; bb = c2; }
		else if (h < 300) { rr = x; gg = 0; bb = c2; }
		else { rr = c2; gg = 0; bb = x; }
		return Color.FromRgb(
			(byte)Math.Clamp((int)Math.Round((rr + m) * 255.0), 0, 255),
			(byte)Math.Clamp((int)Math.Round((gg + m) * 255.0), 0, 255),
			(byte)Math.Clamp((int)Math.Round((bb + m) * 255.0), 0, 255));
	}

	internal static string FormatAxisValue(double v, bool isCc)
	{
		if (isCc)
		{
			if (v <= 0.001) return "0s";
			return (v >= 10.0) ? $"{v:0}s" : $"{v:0.0}s";
		}
		if (v >= 1000000.0)
		{
			return $"{v / 1000000.0:0.#}M";
		}
		if (v >= 1000.0)
		{
			return (v >= 100000.0) ? $"{v / 1000.0:0}K" : $"{v / 1000.0:0.#}K";
		}
		return $"{Math.Round(v):0}";
	}

	internal static string FormatRate(double v, bool isCc)
	{
		if (isCc)
		{
			return $"{v:0.0}s/s";
		}
		if (v >= 1000000.0)
		{
			return $"{v / 1000000.0:0.00}M/s";
		}
		if (v >= 1000.0)
		{
			return $"{v / 1000.0:0.0}K/s";
		}
		return $"{Math.Round(v):0}/s";
	}

	internal static string FormatTime(long ms)
	{
		if (ms < 0L) ms = 0L;
		long totalSec = ms / 1000L;
		long min = totalSec / 60L;
		long sec = totalSec % 60L;
		return $"{min}:{sec:00}";
	}
}

internal sealed class ChartPlayerLine
{
	public uint ActorId { get; init; }
	public string Name { get; init; } = "";
	public PlayerClass Class { get; init; }
	public Color Color { get; init; }
	public double[] Values { get; init; } = Array.Empty<double>();
	public bool Visible { get; init; } = true;
}

internal sealed class ChartRenderModel
{
	public MeterMode Mode { get; init; }
	public int StepMs { get; init; }
	public long DurationMs { get; init; }
	public int BucketCount { get; init; }
	public int ViewStartBucket { get; init; }
	public int ViewEndBucket { get; init; }
	public double MaxY { get; init; }
	public string TotalLabel { get; init; } = "Party DPS";
	public double[] TotalValues { get; init; } = Array.Empty<double>();
	public bool ShowTotalArea { get; init; }
	public bool SplitTeamTotals { get; init; }
	public string FriendlyTotalLabel { get; init; } = "Allies DPS";
	public string EnemyTotalLabel { get; init; } = "Enemies DPS";
	public Color FriendlyTotalColor { get; init; } = Color.FromRgb(46, 204, 113);
	public Color EnemyTotalColor { get; init; } = Color.FromRgb(59, 158, 255);
	public double[] FriendlyTotalValues { get; init; } = Array.Empty<double>();
	public double[] EnemyTotalValues { get; init; } = Array.Empty<double>();
	public bool ShowFriendlyTotal { get; init; }
	public bool ShowEnemyTotal { get; init; }
	public List<ChartPlayerLine> Lines { get; init; } = new List<ChartPlayerLine>();
	public int DefaultVisiblePlayers { get; init; } = 6;
	public string BossName { get; init; } = "Boss";
	public List<ChartHpSample> BossHp { get; init; } = new List<ChartHpSample>();
	public bool HasBossHp { get; init; }
	public bool ShowBossHp { get; init; }
	public List<ChartDeathEvent> Deaths { get; init; } = new List<ChartDeathEvent>();
	public bool ShowDeaths { get; init; }
	public bool SplitTeamDeaths { get; init; }
	public int TotalDeathCount { get; init; }
	public int FriendlyDeathCount { get; init; }
	public int EnemyDeathCount { get; init; }
	public List<ChartResEvent> Resurrections { get; init; } = new List<ChartResEvent>();
	public bool ShowResurrections { get; init; }
	public bool SplitTeamRes { get; init; }
	public int TotalResCount { get; init; }
	public int FriendlyResCount { get; init; }
	public int EnemyResCount { get; init; }
	public HashSet<int> SegmentBreaks { get; init; } = new HashSet<int>();
	public bool IsCcMode { get; init; }
}

internal sealed class ChartHoverInfo
{
	public long TimeMs { get; init; }
	public int BucketIndex { get; init; }
	public double CursorX { get; init; }
	public double CursorY { get; init; }
	public double TotalValue { get; init; }
	public double FriendlyTotalValue { get; init; }
	public double EnemyTotalValue { get; init; }
	public byte? BossHpPct { get; init; }
	public List<(string Name, Color Color, double Value)> PlayerValues { get; init; } = new List<(string, Color, double)>();
	public List<ChartDeathEvent> NearbyDeaths { get; init; } = new List<ChartDeathEvent>();
	public List<ChartResEvent> NearbyResurrections { get; init; } = new List<ChartResEvent>();
}

/// <summary>
/// High-performance vector chart canvas using WPF DrawingContext.OnRender.
/// Renders smooth multi-series lines, shaded total area, Boss HP % dotted curve,
/// red death lines with vector skull badges, and interactive hover crosshair.
/// </summary>
public sealed class ChartPlotSurface : FrameworkElement
{
	private static readonly Brush AxisTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(138, 150, 168)));
	private static readonly Pen GridPen = FreezePen(Color.FromArgb(26, 255, 255, 255), 1.0);
	private static readonly Pen BaselinePen = FreezePen(Color.FromArgb(56, 255, 255, 255), 1.0);
	private static readonly Brush TotalAreaFill = Freeze(new SolidColorBrush(Color.FromArgb(30, 148, 163, 184)));
	private static readonly Pen TotalAreaPen = FreezePen(Color.FromArgb(110, 148, 163, 184), 1.1, new DashStyle(new double[] { 3.0, 3.0 }, 0.0));
	private static readonly Pen BossHpPen = FreezePen(Color.FromArgb(220, 229, 72, 77), 1.5, new DashStyle(new double[] { 2.0, 3.0 }, 0.0));
	private static readonly Pen GapBreakPen = FreezePen(Color.FromArgb(44, 148, 163, 184), 1.0, new DashStyle(new double[] { 2.0, 4.0 }, 0.0));
	private static readonly Pen DeathLinePen = FreezePen(Color.FromArgb(145, 239, 68, 68), 1.1);
	private static readonly Pen DeathLineHiPen = FreezePen(Color.FromArgb(235, 248, 113, 113), 1.7);
	private static readonly Pen EnemyDeathLinePen = FreezePen(Color.FromArgb(145, 236, 72, 153), 1.1);
	private static readonly Pen EnemyDeathLineHiPen = FreezePen(Color.FromArgb(235, 244, 114, 182), 1.7);
	private static readonly Pen DeathCirclePen = FreezePen(Color.FromRgb(248, 113, 113), 1.3);
	private static readonly Pen EnemyDeathCirclePen = FreezePen(Color.FromRgb(244, 114, 182), 1.3);
	private static readonly Brush DeathCircleFill = Freeze(new SolidColorBrush(Color.FromRgb(36, 14, 18)));
	private static readonly Brush EnemyDeathCircleFill = Freeze(new SolidColorBrush(Color.FromRgb(43, 15, 30)));
	private static readonly Brush DeathSkullBrush = Freeze(new SolidColorBrush(Color.FromRgb(254, 202, 202)));
	private static readonly Brush EnemyDeathSkullBrush = Freeze(new SolidColorBrush(Color.FromRgb(251, 207, 232)));
	private static readonly Brush DeathDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(239, 68, 68)));
	private static readonly Brush EnemyDeathDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(236, 72, 153)));
	private static readonly Pen ResLinePen = FreezePen(Color.FromArgb(135, 74, 222, 128), 1.1);
	private static readonly Pen ResLineHiPen = FreezePen(Color.FromArgb(235, 134, 239, 172), 1.7);
	private static readonly Pen EnemyResLinePen = FreezePen(Color.FromArgb(135, 20, 184, 166), 1.1);
	private static readonly Pen EnemyResLineHiPen = FreezePen(Color.FromArgb(235, 94, 234, 212), 1.7);
	private static readonly Pen ResCirclePen = FreezePen(Color.FromRgb(74, 222, 128), 1.3);
	private static readonly Pen EnemyResCirclePen = FreezePen(Color.FromRgb(45, 212, 191), 1.3);
	private static readonly Brush ResCircleFill = Freeze(new SolidColorBrush(Color.FromRgb(12, 34, 22)));
	private static readonly Brush EnemyResCircleFill = Freeze(new SolidColorBrush(Color.FromRgb(10, 36, 36)));
	private static readonly Brush ResCrossBrush = Freeze(new SolidColorBrush(Color.FromRgb(134, 239, 172)));
	private static readonly Brush EnemyResCrossBrush = Freeze(new SolidColorBrush(Color.FromRgb(153, 246, 228)));
	private static readonly Brush ResDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 222, 128)));
	private static readonly Brush EnemyResDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(45, 212, 191)));
	private static readonly Pen CrosshairPen = FreezePen(Color.FromArgb(120, 226, 232, 240), 1.0, new DashStyle(new double[] { 3.0, 3.0 }, 0.0));
	private static readonly Brush ZoomSelectFill = Freeze(new SolidColorBrush(Color.FromArgb(46, 56, 189, 248)));
	private static readonly Pen ZoomSelectEdgePen = FreezePen(Color.FromArgb(220, 56, 189, 248), 1.3);
	private static readonly Brush ZoomLabelBg = Freeze(new SolidColorBrush(Color.FromArgb(230, 12, 22, 36)));
	private static readonly Brush ZoomLabelFg = Freeze(new SolidColorBrush(Color.FromRgb(186, 230, 253)));
	private static readonly Brush DotOutlineBrush = Freeze(new SolidColorBrush(Color.FromRgb(11, 15, 21)));
	private static readonly Typeface AxisTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

	private ChartRenderModel? _model;
	private uint? _highlightActorId;
	private int? _hoverBucket;
	private Point _hoverPoint;

	private bool _isDraggingZoom;
	private double _dragStartX;
	private double _dragCurrentX;

	private bool _isPanning;
	private double _panStartX;
	private int _panOrigStart;
	private int _panOrigEnd;

	public Brush Background { get; set; } = Brushes.Transparent;

	internal event Action<ChartHoverInfo?>? HoverChanged;
	internal event Action<int, int>? ZoomRequested;
	internal event Action? ZoomResetRequested;

	public ChartPlotSurface()
	{
		MouseMove += OnMouseMove;
		MouseLeave += OnMouseLeave;
		MouseLeftButtonDown += OnMouseLeftButtonDown;
		MouseLeftButtonUp += OnMouseLeftButtonUp;
		MouseRightButtonDown += OnMouseRightButtonDown;
		MouseRightButtonUp += OnMouseRightButtonUp;
		MouseWheel += OnMouseWheel;
		Cursor = Cursors.Cross;
	}

	internal void SetModel(ChartRenderModel? model)
	{
		_model = model;
		_hoverBucket = null;
		InvalidateVisual();
	}

	internal void SetHighlight(uint? actorId)
	{
		_highlightActorId = actorId;
		InvalidateVisual();
	}

	private Rect GetPlotRect()
	{
		double left = 46.0;
		double right = (_model != null && _model.ShowBossHp) ? 38.0 : 12.0;
		double top = 16.0;
		double bottom = 22.0;
		double w = Math.Max(10.0, ActualWidth - left - right);
		double h = Math.Max(10.0, ActualHeight - top - bottom);
		return new Rect(left, top, w, h);
	}

	private int XToBucket(double x, Rect plot)
	{
		if (_model == null || _model.BucketCount < 2)
		{
			return 0;
		}
		int vStart = _model.ViewStartBucket;
		int vEnd = Math.Max(vStart + 1, _model.ViewEndBucket);
		double frac = Math.Clamp((x - plot.Left) / Math.Max(1.0, plot.Width), 0.0, 1.0);
		return Math.Clamp(vStart + (int)Math.Round(frac * (vEnd - vStart)), vStart, vEnd);
	}

	private double BucketToX(double bucket, Rect plot)
	{
		if (_model == null || _model.BucketCount < 2)
		{
			return plot.Left;
		}
		int vStart = _model.ViewStartBucket;
		int vEnd = Math.Max(vStart + 1, _model.ViewEndBucket);
		double span = Math.Max(1.0, vEnd - vStart);
		return plot.Left + ((bucket - vStart) / span) * plot.Width;
	}

	private double MsToX(long offsetMs, Rect plot)
	{
		if (_model == null || _model.StepMs <= 0)
		{
			return plot.Left;
		}
		return BucketToX((double)offsetMs / _model.StepMs, plot);
	}

	private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (_model == null || _model.BucketCount < 2)
		{
			return;
		}
		if (e.ClickCount >= 2)
		{
			e.Handled = true;
			_isDraggingZoom = false;
			ReleaseMouseCapture();
			ZoomResetRequested?.Invoke();
			return;
		}
		Point pt = e.GetPosition(this);
		Rect plot = GetPlotRect();
		if (pt.X < plot.Left - 4 || pt.X > plot.Right + 4 || pt.Y < plot.Top - 12 || pt.Y > plot.Bottom + 6)
		{
			return;
		}
		_isDraggingZoom = true;
		_dragStartX = Math.Clamp(pt.X, plot.Left, plot.Right);
		_dragCurrentX = _dragStartX;
		ClearHover();
		CaptureMouse();
		InvalidateVisual();
		e.Handled = true;
	}

	private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (!_isDraggingZoom)
		{
			return;
		}
		_isDraggingZoom = false;
		ReleaseMouseCapture();
		Rect plot = GetPlotRect();
		double x1 = Math.Min(_dragStartX, _dragCurrentX);
		double x2 = Math.Max(_dragStartX, _dragCurrentX);
		InvalidateVisual();
		if (x2 - x1 >= 10.0 && _model != null)
		{
			int b1 = XToBucket(x1, plot);
			int b2 = XToBucket(x2, plot);
			if (b2 - b1 >= 2)
			{
				ZoomRequested?.Invoke(b1, b2);
			}
		}
		e.Handled = true;
	}

	private void OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (_model == null || _model.BucketCount < 2)
		{
			return;
		}
		if (_model.ViewStartBucket == 0 && _model.ViewEndBucket >= _model.BucketCount - 1)
		{
			return;
		}
		Point pt = e.GetPosition(this);
		Rect plot = GetPlotRect();
		if (pt.X < plot.Left || pt.X > plot.Right || pt.Y < plot.Top || pt.Y > plot.Bottom)
		{
			return;
		}
		_isPanning = true;
		_panStartX = pt.X;
		_panOrigStart = _model.ViewStartBucket;
		_panOrigEnd = _model.ViewEndBucket;
		ClearHover();
		CaptureMouse();
		e.Handled = true;
	}

	private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
	{
		if (!_isPanning)
		{
			return;
		}
		_isPanning = false;
		ReleaseMouseCapture();
		e.Handled = true;
	}

	private void OnMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if (_model == null || _model.BucketCount < 4)
		{
			return;
		}
		Rect plot = GetPlotRect();
		Point pt = e.GetPosition(this);
		double anchorFrac = Math.Clamp((pt.X - plot.Left) / Math.Max(1.0, plot.Width), 0.0, 1.0);
		int vStart = _model.ViewStartBucket;
		int vEnd = Math.Max(vStart + 1, _model.ViewEndBucket);
		int curSpan = vEnd - vStart;
		double anchorBucket = vStart + anchorFrac * curSpan;

		int newSpan = (e.Delta > 0)
			? Math.Max(4, (int)Math.Floor(curSpan * 0.72))
			: Math.Min(_model.BucketCount - 1, (int)Math.Ceiling(curSpan * 1.38));

		if (newSpan == curSpan)
		{
			newSpan = (e.Delta > 0) ? Math.Max(3, curSpan - 2) : Math.Min(_model.BucketCount - 1, curSpan + 2);
		}
		if (newSpan >= _model.BucketCount - 1)
		{
			ZoomResetRequested?.Invoke();
			e.Handled = true;
			return;
		}

		int newStart = (int)Math.Round(anchorBucket - anchorFrac * newSpan);
		int newEnd = newStart + newSpan;
		if (newStart < 0)
		{
			newStart = 0;
			newEnd = newSpan;
		}
		if (newEnd > _model.BucketCount - 1)
		{
			newEnd = _model.BucketCount - 1;
			newStart = Math.Max(0, newEnd - newSpan);
		}
		ZoomRequested?.Invoke(newStart, newEnd);
		e.Handled = true;
	}

	private void OnMouseMove(object sender, MouseEventArgs e)
	{
		if (_model == null || _model.BucketCount < 2)
		{
			return;
		}
		Point pt = e.GetPosition(this);
		Rect plot = GetPlotRect();

		if (_isDraggingZoom)
		{
			_dragCurrentX = Math.Clamp(pt.X, plot.Left, plot.Right);
			InvalidateVisual();
			return;
		}

		if (_isPanning)
		{
			int span = _panOrigEnd - _panOrigStart;
			double dxBuckets = ((_panStartX - pt.X) / Math.Max(1.0, plot.Width)) * span;
			int shift = (int)Math.Round(dxBuckets);
			int newStart = Math.Clamp(_panOrigStart + shift, 0, Math.Max(0, _model.BucketCount - 1 - span));
			int newEnd = Math.Min(_model.BucketCount - 1, newStart + span);
			if (newStart != _model.ViewStartBucket || newEnd != _model.ViewEndBucket)
			{
				ZoomRequested?.Invoke(newStart, newEnd);
			}
			return;
		}

		if (pt.X < plot.Left - 6 || pt.X > plot.Right + 6 || pt.Y < plot.Top - 14 || pt.Y > plot.Bottom + 4)
		{
			ClearHover();
			return;
		}

		int bucket = XToBucket(pt.X, plot);
		_hoverBucket = bucket;
		_hoverPoint = pt;
		InvalidateVisual();

		long timeMs = (long)bucket * _model.StepMs;
		double totalVal = (bucket < _model.TotalValues.Length) ? _model.TotalValues[bucket] : 0.0;
		double friendlyVal = (bucket < _model.FriendlyTotalValues.Length) ? _model.FriendlyTotalValues[bucket] : 0.0;
		double enemyVal = (bucket < _model.EnemyTotalValues.Length) ? _model.EnemyTotalValues[bucket] : 0.0;

		List<(string Name, Color Color, double Value)> players = new List<(string, Color, double)>();
		foreach (ChartPlayerLine line in _model.Lines)
		{
			if (!line.Visible)
			{
				continue;
			}
			double val = (bucket < line.Values.Length) ? line.Values[bucket] : 0.0;
			if (val > 0.01)
			{
				players.Add((line.Name, line.Color, val));
			}
		}
		players.Sort((a, b) => b.Value.CompareTo(a.Value));

		byte? bossHp = null;
		if (_model.ShowBossHp && _model.BossHp.Count > 0)
		{
			bossHp = SampleBossHpAt(_model.BossHp, (int)timeMs);
		}

		long viewSpanMs = Math.Max(1000L, (long)Math.Max(1, _model.ViewEndBucket - _model.ViewStartBucket) * _model.StepMs);
		List<ChartDeathEvent> nearDeaths = new List<ChartDeathEvent>();
		double pxToleranceMs = Math.Max(1000.0, (viewSpanMs / Math.Max(1.0, plot.Width)) * 12.0);
		if (_model.ShowDeaths && _model.Deaths.Count > 0)
		{
			foreach (ChartDeathEvent d in _model.Deaths)
			{
				if (Math.Abs(d.OffsetMs - timeMs) <= pxToleranceMs)
				{
					nearDeaths.Add(d);
				}
			}
		}

		List<ChartResEvent> nearRes = new List<ChartResEvent>();
		if (_model.ShowResurrections && _model.Resurrections.Count > 0)
		{
			foreach (ChartResEvent r in _model.Resurrections)
			{
				if (Math.Abs(r.OffsetMs - timeMs) <= pxToleranceMs)
				{
					nearRes.Add(r);
				}
			}
		}

		HoverChanged?.Invoke(new ChartHoverInfo
		{
			TimeMs = timeMs,
			BucketIndex = bucket,
			CursorX = BucketToX(bucket, plot),
			CursorY = pt.Y,
			TotalValue = totalVal,
			FriendlyTotalValue = friendlyVal,
			EnemyTotalValue = enemyVal,
			BossHpPct = bossHp,
			PlayerValues = players,
			NearbyDeaths = nearDeaths,
			NearbyResurrections = nearRes
		});
	}

	private void OnMouseLeave(object sender, MouseEventArgs e)
	{
		ClearHover();
	}

	private void ClearHover()
	{
		if (_hoverBucket.HasValue)
		{
			_hoverBucket = null;
			InvalidateVisual();
		}
		HoverChanged?.Invoke(null);
	}

	protected override void OnRender(DrawingContext dc)
	{
		base.OnRender(dc);
		dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
		if (_model == null || _model.BucketCount < 2 || ActualWidth < 80 || ActualHeight < 50)
		{
			return;
		}

		double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
		Rect plot = GetPlotRect();
		ChartRenderModel m = _model;

		// 1. Horizontal Gridlines & Left Y-Axis Labels (4 steps)
		const int ySteps = 4;
		for (int i = 0; i <= ySteps; i++)
		{
			double frac = (double)i / ySteps;
			double y = Math.Round(plot.Bottom - frac * plot.Height) + 0.5;
			dc.DrawLine(i == 0 ? BaselinePen : GridPen, new Point(plot.Left, y), new Point(plot.Right, y));

			if (i > 0)
			{
				string label = SessionChartControl.FormatAxisValue(m.MaxY * frac, m.IsCcMode);
				FormattedText ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 10.0, AxisTextBrush, dpi);
				dc.DrawText(ft, new Point(plot.Left - ft.Width - 6.0, y - ft.Height * 0.5));
			}

			if (m.ShowBossHp && i > 0)
			{
				string pctLabel = $"{(int)Math.Round(frac * 100.0)}%";
				FormattedText ft = new FormattedText(pctLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 10.0, AxisTextBrush, dpi);
				dc.DrawText(ft, new Point(plot.Right + 6.0, y - ft.Height * 0.5));
			}
		}

		// 2. X-Axis Time Labels (respecting active zoom window)
		int vStart = m.ViewStartBucket;
		int vEnd = Math.Max(vStart + 1, m.ViewEndBucket);
		long viewStartMs = (long)vStart * m.StepMs;
		long viewEndMs = (long)vEnd * m.StepMs;
		long viewSpanMs = Math.Max(1000L, viewEndMs - viewStartMs);
		long tickStepMs = ChooseTimeTickMs(viewSpanMs, plot.Width);
		long firstTick = (viewStartMs % tickStepMs == 0) ? viewStartMs : ((viewStartMs / tickStepMs + 1) * tickStepMs);
		if (firstTick - viewStartMs > tickStepMs / 3)
		{
			FormattedText ft0 = new FormattedText(SessionChartControl.FormatTime(viewStartMs), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 10.0, AxisTextBrush, dpi);
			dc.DrawText(ft0, new Point(plot.Left, plot.Bottom + 5.0));
		}
		for (long t = firstTick; t <= viewEndMs; t += tickStepMs)
		{
			double x = MsToX(t, plot);
			if (x > plot.Right - 14.0 && t > viewStartMs)
			{
				break;
			}
			string label = SessionChartControl.FormatTime(t);
			FormattedText ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 10.0, AxisTextBrush, dpi);
			double tx = (t == viewStartMs) ? plot.Left : Math.Clamp(x - ft.Width * 0.5, plot.Left, plot.Right - ft.Width);
			dc.DrawText(ft, new Point(tx, plot.Bottom + 5.0));
		}

		// Clip curves / area / HP inside plot rect cleanly
		dc.PushClip(new RectangleGeometry(new Rect(plot.Left, plot.Top - 1.0, plot.Width, plot.Height + 2.0)));

		// 3. Total / Team Shaded Area(s) (behind lines)
		if (m.SplitTeamTotals)
		{
			if (m.ShowEnemyTotal && m.EnemyTotalValues.Length >= 2)
			{
				Color ec = m.EnemyTotalColor;
				Brush eFill = Freeze(new SolidColorBrush(Color.FromArgb(26, ec.R, ec.G, ec.B)));
				Pen ePen = FreezePen(Color.FromArgb(195, ec.R, ec.G, ec.B), 1.45, new DashStyle(new double[] { 4.0, 3.0 }, 0.0));
				dc.DrawGeometry(eFill, null, BuildLineGeometry(m.EnemyTotalValues, vStart, vEnd, m.MaxY, plot, closedArea: true));
				dc.DrawGeometry(null, ePen, BuildLineGeometry(m.EnemyTotalValues, vStart, vEnd, m.MaxY, plot, closedArea: false));
			}
			if (m.ShowFriendlyTotal && m.FriendlyTotalValues.Length >= 2)
			{
				Color fc = m.FriendlyTotalColor;
				Brush fFill = Freeze(new SolidColorBrush(Color.FromArgb(28, fc.R, fc.G, fc.B)));
				Pen fPen = FreezePen(Color.FromArgb(205, fc.R, fc.G, fc.B), 1.45, new DashStyle(new double[] { 4.0, 3.0 }, 0.0));
				dc.DrawGeometry(fFill, null, BuildLineGeometry(m.FriendlyTotalValues, vStart, vEnd, m.MaxY, plot, closedArea: true));
				dc.DrawGeometry(null, fPen, BuildLineGeometry(m.FriendlyTotalValues, vStart, vEnd, m.MaxY, plot, closedArea: false));
			}
		}
		else if (m.ShowTotalArea && m.TotalValues.Length >= 2)
		{
			StreamGeometry areaGeo = BuildLineGeometry(m.TotalValues, vStart, vEnd, m.MaxY, plot, closedArea: true);
			StreamGeometry strokeGeo = BuildLineGeometry(m.TotalValues, vStart, vEnd, m.MaxY, plot, closedArea: false);
			dc.DrawGeometry(TotalAreaFill, null, areaGeo);
			dc.DrawGeometry(null, TotalAreaPen, strokeGeo);
		}

		// 3b. Subtle vertical break lines where downtime (0 DPS) was cut between fights
		if (m.SegmentBreaks.Count > 0 && m.BucketCount > 1)
		{
			foreach (int brk in m.SegmentBreaks)
			{
				if (brk <= vStart || brk >= vEnd)
				{
					continue;
				}
				double bx = Math.Round(BucketToX(brk, plot)) + 0.5;
				dc.DrawLine(GapBreakPen, new Point(bx, plot.Top), new Point(bx, plot.Bottom));
			}
		}

		// 4. Death Vertical Lines (behind curves, skull badges drawn on top)
		List<(double X, int Count, bool AnyFriendly, bool Hovered)> deathClusters = new List<(double, int, bool, bool)>();
		double hoverPx = _hoverBucket.HasValue ? BucketToX(_hoverBucket.Value, plot) : -999.0;
		if (m.ShowDeaths && m.Deaths.Count > 0)
		{
			foreach (ChartDeathEvent d in m.Deaths)
			{
				if (d.OffsetMs < viewStartMs || d.OffsetMs > viewEndMs)
				{
					continue;
				}
				double x = Math.Round(MsToX(d.OffsetMs, plot)) + 0.5;
				bool isHov = Math.Abs(x - hoverPx) <= 14.0;
				int mergedIdx = -1;
				for (int ci = deathClusters.Count - 1; ci >= 0 && x - deathClusters[ci].X < 14.0; ci--)
				{
					if (!m.SplitTeamDeaths || deathClusters[ci].AnyFriendly == d.IsFriendly)
					{
						mergedIdx = ci;
						break;
					}
				}
				if (mergedIdx >= 0)
				{
					var last = deathClusters[mergedIdx];
					deathClusters[mergedIdx] = (last.X, last.Count + 1, last.AnyFriendly || d.IsFriendly, last.Hovered || isHov);
				}
				else
				{
					deathClusters.Add((x, 1, d.IsFriendly, isHov));
				}
			}
			foreach (var (dx, _, anyFriendly, isHov) in deathClusters)
			{
				bool useEnemyShade = m.SplitTeamDeaths && !anyFriendly;
				Pen dPen = useEnemyShade
					? (isHov ? EnemyDeathLineHiPen : EnemyDeathLinePen)
					: (isHov ? DeathLineHiPen : DeathLinePen);
				Brush dDot = useEnemyShade ? EnemyDeathDotBrush : DeathDotBrush;
				dc.DrawLine(dPen, new Point(dx, plot.Top - 2.0), new Point(dx, plot.Bottom));
				dc.DrawEllipse(dDot, null, new Point(dx, plot.Bottom), 2.1, 2.1);
			}
		}

		// 4b. Resurrection Vertical Lines (green lines, cross badges drawn on top)
		List<(double X, int Count, bool AnyFriendly, bool Hovered)> resClusters = new List<(double, int, bool, bool)>();
		if (m.ShowResurrections && m.Resurrections.Count > 0)
		{
			foreach (ChartResEvent r in m.Resurrections)
			{
				if (r.OffsetMs < viewStartMs || r.OffsetMs > viewEndMs)
				{
					continue;
				}
				double x = Math.Round(MsToX(r.OffsetMs, plot)) + 0.5;
				bool isHov = Math.Abs(x - hoverPx) <= 14.0;
				int mergedIdx = -1;
				for (int ci = resClusters.Count - 1; ci >= 0 && x - resClusters[ci].X < 14.0; ci--)
				{
					if (!m.SplitTeamRes || resClusters[ci].AnyFriendly == r.IsFriendly)
					{
						mergedIdx = ci;
						break;
					}
				}
				if (mergedIdx >= 0)
				{
					var last = resClusters[mergedIdx];
					resClusters[mergedIdx] = (last.X, last.Count + 1, last.AnyFriendly || r.IsFriendly, last.Hovered || isHov);
				}
				else
				{
					resClusters.Add((x, 1, r.IsFriendly, isHov));
				}
			}
			foreach (var (rx, _, anyFriendly, isHov) in resClusters)
			{
				bool useEnemyShade = m.SplitTeamRes && !anyFriendly;
				Pen rPen = useEnemyShade
					? (isHov ? EnemyResLineHiPen : EnemyResLinePen)
					: (isHov ? ResLineHiPen : ResLinePen);
				Brush rDot = useEnemyShade ? EnemyResDotBrush : ResDotBrush;
				dc.DrawLine(rPen, new Point(rx, plot.Top - 2.0), new Point(rx, plot.Bottom));
				dc.DrawEllipse(rDot, null, new Point(rx, plot.Bottom), 2.1, 2.1);
			}
		}

		// 5. Boss HP % Red Dotted Line
		if (m.ShowBossHp && m.BossHp.Count >= 2)
		{
			StreamGeometry hpGeo = new StreamGeometry();
			using (StreamGeometryContext ctx = hpGeo.Open())
			{
				for (int i = 0; i < m.BossHp.Count; i++)
				{
					ChartHpSample s = m.BossHp[i];
					double x = MsToX(s.OffsetMs, plot);
					double y = plot.Bottom - Math.Clamp(s.HpPct / 100.0, 0.0, 1.0) * plot.Height;
					if (i == 0)
					{
						ctx.BeginFigure(new Point(x, y), isFilled: false, isClosed: false);
					}
					else
					{
						ctx.LineTo(new Point(x, y), isStroked: true, isSmoothJoin: true);
					}
				}
			}
			hpGeo.Freeze();
			dc.DrawGeometry(null, BossHpPen, hpGeo);
		}

		// 6. Player Curves (draw highlighted player last so it sits cleanly on top)
		bool anyHighlight = _highlightActorId.HasValue && m.Lines.Any((ChartPlayerLine l) => l.Visible && l.ActorId == _highlightActorId.Value);
		for (int pass = 0; pass < 2; pass++)
		{
			for (int i = m.Lines.Count - 1; i >= 0; i--)
			{
				ChartPlayerLine line = m.Lines[i];
				if (!line.Visible || line.Values.Length < 2)
				{
					continue;
				}
				bool isHi = anyHighlight && line.ActorId == _highlightActorId!.Value;
				if ((pass == 0 && isHi) || (pass == 1 && !isHi))
				{
					continue;
				}
				byte alpha = anyHighlight ? (isHi ? (byte)255 : (byte)55) : (byte)230;
				double thickness = isHi ? 2.4 : 1.55;
				Pen pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, line.Color.R, line.Color.G, line.Color.B)), thickness)
				{
					LineJoin = PenLineJoin.Round,
					StartLineCap = PenLineCap.Round,
					EndLineCap = PenLineCap.Round
				};
				pen.Freeze();
				StreamGeometry lineGeo = BuildLineGeometry(line.Values, vStart, vEnd, m.MaxY, plot, closedArea: false);
				dc.DrawGeometry(null, pen, lineGeo);
			}
		}

		// 6b. Drag-to-Zoom Selection Overlay (blue translucent box with crisp vertical edges)
		if (_isDraggingZoom && Math.Abs(_dragCurrentX - _dragStartX) >= 2.0)
		{
			double sx1 = Math.Round(Math.Min(_dragStartX, _dragCurrentX)) + 0.5;
			double sx2 = Math.Round(Math.Max(_dragStartX, _dragCurrentX)) + 0.5;
			dc.DrawRectangle(ZoomSelectFill, null, new Rect(sx1, plot.Top, sx2 - sx1, plot.Height));
			dc.DrawLine(ZoomSelectEdgePen, new Point(sx1, plot.Top), new Point(sx1, plot.Bottom));
			dc.DrawLine(ZoomSelectEdgePen, new Point(sx2, plot.Top), new Point(sx2, plot.Bottom));

			long t1 = (long)XToBucket(sx1, plot) * m.StepMs;
			long t2 = (long)XToBucket(sx2, plot) * m.StepMs;
			string zLabel = $"{SessionChartControl.FormatTime(t1)} – {SessionChartControl.FormatTime(t2)}";
			FormattedText zft = new FormattedText(zLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 10.0, ZoomLabelFg, dpi);
			double lx = Math.Clamp((sx1 + sx2 - zft.Width) * 0.5, plot.Left + 4.0, plot.Right - zft.Width - 4.0);
			double ly = plot.Top + 6.0;
			dc.DrawRoundedRectangle(ZoomLabelBg, ZoomSelectEdgePen, new Rect(lx - 5.0, ly - 2.0, zft.Width + 10.0, zft.Height + 4.0), 3.0, 3.0);
			dc.DrawText(zft, new Point(lx, ly));
		}

		dc.Pop(); // End plot clip so top skull/res badges can sit cleanly above plot.Top

		// 7. Death Skull Badges & Resurrection Cross Badges at top
		List<(double X, double Y)> placedBadges = new List<(double, double)>(deathClusters.Count + resClusters.Count);
		double PickBadgeY(double x)
		{
			double y = plot.Top - 5.5;
			for (int row = 0; row < 4; row++)
			{
				bool collides = false;
				for (int i = 0; i < placedBadges.Count; i++)
				{
					if (Math.Abs(placedBadges[i].X - x) < 13.5 && Math.Abs(placedBadges[i].Y - y) < 12.0)
					{
						collides = true;
						break;
					}
				}
				if (!collides)
				{
					break;
				}
				y += 13.0;
			}
			placedBadges.Add((x, y));
			return y;
		}
		foreach (var (dx, count, anyFriendly, isHov) in deathClusters)
		{
			DrawSkullBadge(dc, dx, PickBadgeY(dx), count, useEnemyShade: m.SplitTeamDeaths && !anyFriendly, isHov, dpi);
		}
		foreach (var (rx, count, anyFriendly, isHov) in resClusters)
		{
			DrawResBadge(dc, rx, PickBadgeY(rx), count, useEnemyShade: m.SplitTeamRes && !anyFriendly, isHov, dpi);
		}

		// 8. Hover Crosshair + Value Dots
		if (!_isDraggingZoom && _hoverBucket.HasValue && _hoverBucket.Value >= vStart && _hoverBucket.Value <= vEnd)
		{
			int b = _hoverBucket.Value;
			double hx = Math.Round(BucketToX(b, plot)) + 0.5;
			dc.DrawLine(CrosshairPen, new Point(hx, plot.Top), new Point(hx, plot.Bottom));

			if (m.SplitTeamTotals)
			{
				if (m.ShowEnemyTotal && b < m.EnemyTotalValues.Length && m.EnemyTotalValues[b] > 0.001)
				{
					double hy = plot.Bottom - Math.Clamp(m.EnemyTotalValues[b] / m.MaxY, 0.0, 1.0) * plot.Height;
					dc.DrawEllipse(Freeze(new SolidColorBrush(m.EnemyTotalColor)), FreezePen(Color.FromRgb(11, 15, 21), 1.4), new Point(hx, hy), 3.6, 3.6);
				}
				if (m.ShowFriendlyTotal && b < m.FriendlyTotalValues.Length && m.FriendlyTotalValues[b] > 0.001)
				{
					double hy = plot.Bottom - Math.Clamp(m.FriendlyTotalValues[b] / m.MaxY, 0.0, 1.0) * plot.Height;
					dc.DrawEllipse(Freeze(new SolidColorBrush(m.FriendlyTotalColor)), FreezePen(Color.FromRgb(11, 15, 21), 1.4), new Point(hx, hy), 3.6, 3.6);
				}
			}

			for (int i = m.Lines.Count - 1; i >= 0; i--)
			{
				ChartPlayerLine line = m.Lines[i];
				if (!line.Visible || b >= line.Values.Length)
				{
					continue;
				}
				double v = line.Values[b];
				if (v <= 0.001)
				{
					continue;
				}
				double hy = plot.Bottom - Math.Clamp(v / m.MaxY, 0.0, 1.0) * plot.Height;
				SolidColorBrush fill = new SolidColorBrush(line.Color);
				fill.Freeze();
				Pen ring = new Pen(DotOutlineBrush, 1.5);
				ring.Freeze();
				dc.DrawEllipse(fill, ring, new Point(hx, hy), 3.6, 3.6);
			}
		}
	}

	private static void DrawSkullBadge(DrawingContext dc, double cx, double cy, int count, bool useEnemyShade, bool hovered, double dpi)
	{
		double r = hovered ? 7.8 : 6.8;
		Pen ringPen = useEnemyShade
			? (hovered ? EnemyDeathLineHiPen : EnemyDeathCirclePen)
			: (hovered ? DeathLineHiPen : DeathCirclePen);
		Brush circleFill = useEnemyShade ? EnemyDeathCircleFill : DeathCircleFill;
		Brush skullBrush = useEnemyShade ? EnemyDeathSkullBrush : DeathSkullBrush;
		dc.DrawEllipse(circleFill, ringPen, new Point(cx, cy), r, r);
		// Crisp minimalist skull icon: cranium + two eye sockets + jaw
		dc.DrawEllipse(skullBrush, null, new Point(cx, cy - 0.9), 3.3, 2.7);
		dc.DrawRectangle(skullBrush, null, new Rect(cx - 1.9, cy + 0.9, 3.8, 2.3));
		dc.DrawEllipse(circleFill, null, new Point(cx - 1.2, cy - 0.8), 0.85, 0.85);
		dc.DrawEllipse(circleFill, null, new Point(cx + 1.2, cy - 0.8), 0.85, 0.85);

		if (count > 1)
		{
			FormattedText ft = new FormattedText($"×{count}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 8.5, skullBrush, dpi);
			dc.DrawText(ft, new Point(cx + r + 1.5, cy - ft.Height * 0.5));
		}
	}

	private static void DrawResBadge(DrawingContext dc, double cx, double cy, int count, bool useEnemyShade, bool hovered, double dpi)
	{
		double r = hovered ? 7.8 : 6.8;
		Pen ringPen = useEnemyShade
			? (hovered ? EnemyResLineHiPen : EnemyResCirclePen)
			: (hovered ? ResLineHiPen : ResCirclePen);
		Brush circleFill = useEnemyShade ? EnemyResCircleFill : ResCircleFill;
		Brush crossBrush = useEnemyShade ? EnemyResCrossBrush : ResCrossBrush;
		dc.DrawEllipse(circleFill, ringPen, new Point(cx, cy), r, r);
		// Crisp vector '+' (resurrection cross)
		dc.DrawRectangle(crossBrush, null, new Rect(cx - 1.15, cy - 3.6, 2.3, 7.2));
		dc.DrawRectangle(crossBrush, null, new Rect(cx - 3.6, cy - 1.15, 7.2, 2.3));

		if (count > 1)
		{
			FormattedText ft = new FormattedText($"×{count}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, AxisTypeface, 8.5, crossBrush, dpi);
			dc.DrawText(ft, new Point(cx + r + 1.5, cy - ft.Height * 0.5));
		}
	}

	private static StreamGeometry BuildLineGeometry(double[] values, int vStart, int vEnd, double maxY, Rect plot, bool closedArea)
	{
		StreamGeometry geo = new StreamGeometry();
		int lo = Math.Clamp(vStart, 0, Math.Max(0, values.Length - 1));
		int hi = Math.Clamp(vEnd, lo, Math.Max(0, values.Length - 1));
		int count = hi - lo + 1;
		if (count < 2)
		{
			geo.Freeze();
			return geo;
		}
		double invSpan = 1.0 / Math.Max(1, vEnd - vStart);
		double invMax = (maxY > 0.0) ? (1.0 / maxY) : 0.0;

		Point Pt(int idx)
		{
			double x = plot.Left + (idx - vStart) * invSpan * plot.Width;
			double y = plot.Bottom - Math.Clamp(values[idx] * invMax, 0.0, 1.0) * plot.Height;
			return new Point(x, y);
		}

		using (StreamGeometryContext ctx = geo.Open())
		{
			Point p0 = Pt(lo);
			if (closedArea)
			{
				ctx.BeginFigure(new Point(p0.X, plot.Bottom), isFilled: true, isClosed: true);
				ctx.LineTo(p0, isStroked: false, isSmoothJoin: false);
			}
			else
			{
				ctx.BeginFigure(p0, isFilled: false, isClosed: false);
			}

			for (int i = lo + 1; i < hi; i++)
			{
				Point curr = Pt(i);
				Point next = Pt(i + 1);
				Point mid = new Point((curr.X + next.X) * 0.5, (curr.Y + next.Y) * 0.5);
				ctx.QuadraticBezierTo(curr, mid, isStroked: true, isSmoothJoin: true);
			}
			Point last = Pt(hi);
			ctx.LineTo(last, isStroked: true, isSmoothJoin: true);

			if (closedArea)
			{
				ctx.LineTo(new Point(last.X, plot.Bottom), isStroked: false, isSmoothJoin: false);
			}
		}
		geo.Freeze();
		return geo;
	}

	private static long ChooseTimeTickMs(long durMs, double widthPx)
	{
		long[] candidates = new long[] { 1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 180000, 300000, 600000, 900000 };
		int maxTicks = Math.Max(2, (int)(widthPx / 72.0));
		foreach (long step in candidates)
		{
			if (durMs / step <= maxTicks)
			{
				return step;
			}
		}
		return 1800000L;
	}

	private static byte SampleBossHpAt(List<ChartHpSample> samples, int timeMs)
	{
		byte hp = samples[0].HpPct;
		for (int i = 0; i < samples.Count; i++)
		{
			if (samples[i].OffsetMs <= timeMs)
			{
				hp = samples[i].HpPct;
			}
			else
			{
				break;
			}
		}
		return hp;
	}

	private static Brush Freeze(SolidColorBrush b)
	{
		b.Freeze();
		return b;
	}

	private static Pen FreezePen(Color c, double thickness, DashStyle? dash = null)
	{
		SolidColorBrush b = new SolidColorBrush(c);
		b.Freeze();
		Pen p = new Pen(b, thickness);
		if (dash != null)
		{
			p.DashStyle = dash;
		}
		p.Freeze();
		return p;
	}
}
