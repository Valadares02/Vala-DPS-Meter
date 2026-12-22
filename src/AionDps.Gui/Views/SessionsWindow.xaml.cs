using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Core.Storage;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class SessionsWindow : Window
{
	private static readonly SolidColorBrush WinBgBrush = MakeFrozenBrush(Color.FromArgb(45, 34, 197, 94));
	private static readonly SolidColorBrush WinBorderBrush = MakeFrozenBrush(Color.FromArgb(140, 34, 197, 94));
	private static readonly SolidColorBrush WinFgBrush = MakeFrozenBrush(Color.FromRgb(74, 222, 128));
	private static readonly SolidColorBrush LoseBgBrush = MakeFrozenBrush(Color.FromArgb(45, 239, 68, 68));
	private static readonly SolidColorBrush LoseBorderBrush = MakeFrozenBrush(Color.FromArgb(140, 239, 68, 68));
	private static readonly SolidColorBrush LoseFgBrush = MakeFrozenBrush(Color.FromRgb(248, 113, 113));
	private static readonly SolidColorBrush NeutralOutcomeBg = MakeFrozenBrush(Color.FromArgb(24, 148, 163, 184));
	private static readonly SolidColorBrush NeutralOutcomeBorder = MakeFrozenBrush(Color.FromArgb(70, 148, 163, 184));
	private static readonly SolidColorBrush NeutralOutcomeFg = MakeFrozenBrush(Color.FromRgb(148, 163, 184));

	private static SolidColorBrush MakeFrozenBrush(Color c)
	{
		SolidColorBrush b = new SolidColorBrush(c);
		b.Freeze();
		return b;
	}

	private sealed class SessionListItem
	{
		public SavedSessionSummary Summary { get; init; } = null!;

		public string MapLabel => string.IsNullOrWhiteSpace(Summary.MapName) ? UiMessages.Get("UnknownMap") : Summary.MapName;

		public string DateText => Summary.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

		public bool HasOutcome => Summary.Outcome != SessionOutcome.Unknown;

		public string OutcomeText => Summary.Outcome switch
		{
			SessionOutcome.Win => "WIN",
			SessionOutcome.Lose => "LOSE",
			_ => ""
		};

		public Brush OutcomeBackground => (Summary.Outcome == SessionOutcome.Win) ? WinBgBrush : LoseBgBrush;

		public Brush OutcomeBorder => (Summary.Outcome == SessionOutcome.Win) ? WinBorderBrush : LoseBorderBrush;

		public Brush OutcomeForeground => (Summary.Outcome == SessionOutcome.Win) ? WinFgBrush : LoseFgBrush;

		public string MetaLine
		{
			get
			{
				string who = string.IsNullOrWhiteSpace(Summary.SelfName) ? "" : (Summary.SelfName + " · ");
				string fightsTag;
				if (Summary.IsDuel)
				{
					string score = $"{Summary.DuelWins}-{Summary.DuelLosses}" + (Summary.DuelDraws > 0 ? $"-{Summary.DuelDraws}" : "");
					fightsTag = $"{Summary.FightCount}f · Duel ({score})";
				}
				else if (Summary.PvpFightCount > 0 && Summary.PveFightCount > 0)
				{
					fightsTag = $"{Summary.FightCount}f ({Summary.PvpFightCount} PvP / {Summary.PveFightCount} PvE)";
				}
				else if (Summary.PvpFightCount > 0 || Summary.Kills > 0)
				{
					fightsTag = $"{Summary.FightCount}f · PvP";
				}
				else
				{
					fightsTag = $"{Summary.FightCount}f · PvE";
				}
				return $"{who}{Num.Dur(Summary.DurationMs)} · {fightsTag} · {Summary.PlayerCount}p";
			}
		}

		public string MetricsLine => $"DMG {Num.Abbrev(Summary.TotalDamage)} · HEAL {Num.Abbrev(Summary.TotalHealing)} · TAKEN {Num.Abbrev(Summary.TotalDamageTaken)}";
	}

	private readonly SessionArchive _archive;

	private readonly UiSettings _settings;

	private readonly Brush _panelBrush;

	private readonly ObservableCollection<SessionListItem> _items = new ObservableCollection<SessionListItem>();

	private readonly ObservableCollection<ActorRowVm> _actors = new ObservableCollection<ActorRowVm>();

	private SavedSessionRecord? _selectedRecord;

	private int? _selectedFightIndex;

	private int? _selectedBattleIndex;

	private SessionContentFilter? _fightContentOverride;

	private sealed class LootRowVm
	{
		public string Name { get; init; } = "";

		public string CountText { get; init; } = "";

		public string LootersText { get; init; } = "";

		public ImageSource? Icon { get; init; }

		public Brush QualityBrush { get; init; } = Brushes.White;
	}

	private readonly ObservableCollection<LootRowVm> _lootRows = new ObservableCollection<LootRowVm>();

	private bool _lootTab;

	private bool _allTimelineTab;

	private bool _fightTimelineMode;

	private MeterMode _mode = MeterMode.Damage;

	private SessionContentFilter _contentFilter = SessionContentFilter.All;

	private int _instanceFilterMode;

	private string? _instanceFilterMap;

	private int _outcomeFilterMode;

	private int _memberScope;

	private PlayerClass? _classFilter;

	private bool _suppressFilter;

	public SessionsWindow(SessionArchive archive, UiSettings settings, Brush panelBrush)
	{
		_archive = archive;
		_settings = settings;
		_panelBrush = panelBrush;
		InitializeComponent();
		Root.Background = panelBrush;
		SessionList.ItemsSource = _items;
		DetailActorList.ItemsSource = _actors;
		LootList.ItemsSource = _lootRows;
		_archive.Changed += OnArchiveChanged;
		TeamColors.Changed += OnTeamColorsChanged;
		StateChanged += (object? _, EventArgs _) => FightTimeline.SetMaximized(WindowState == WindowState.Maximized);
		RefreshList();
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		nint handle = new WindowInteropHelper(this).Handle;
		HwndSource.FromHwnd(handle)?.AddHook(WndProc);
	}

	protected override void OnClosed(EventArgs e)
	{
		_archive.Changed -= OnArchiveChanged;
		TeamColors.Changed -= OnTeamColorsChanged;
		base.OnClosed(e);
	}

	private void OnTeamColorsChanged()
	{
		Dispatcher.BeginInvoke(new Action(RenderSelected));
	}

	private void OnArchiveChanged()
	{
		Dispatcher.BeginInvoke(new Action(() =>
		{
			string? selectedId = _selectedRecord?.Id;
			RefreshList(selectedId);
		}));
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg == Win32.WM_NCHITTEST && WindowState == WindowState.Normal)
		{
			long lp = ((IntPtr)lParam).ToInt64();
			int sx = (short)(lp & 0xFFFF);
			int sy = (short)((lp >> 16) & 0xFFFF);
			Point pt;
			try
			{
				pt = PointFromScreen(new Point(sx, sy));
			}
			catch
			{
				return IntPtr.Zero;
			}
			const double edge = 7.0;
			bool left = pt.X <= edge;
			bool right = pt.X >= ActualWidth - edge;
			bool top = pt.Y <= edge;
			bool bottom = pt.Y >= ActualHeight - edge;
			int hit = 0;
			if (top && left) hit = Win32.HTTOPLEFT;
			else if (top && right) hit = Win32.HTTOPRIGHT;
			else if (bottom && left) hit = Win32.HTBOTTOMLEFT;
			else if (bottom && right) hit = Win32.HTBOTTOMRIGHT;
			else if (left) hit = Win32.HTLEFT;
			else if (right) hit = Win32.HTRIGHT;
			else if (top) hit = Win32.HTTOP;
			else if (bottom) hit = Win32.HTBOTTOM;
			if (hit != 0)
			{
				handled = true;
				return new IntPtr(hit);
			}
		}
		return IntPtr.Zero;
	}

	private void ToggleMaximize()
	{
		if (WindowState == WindowState.Maximized)
		{
			WindowState = WindowState.Normal;
		}
		else
		{
			MaxHeight = SystemParameters.WorkArea.Height + 12.0;
			MaxWidth = SystemParameters.WorkArea.Width + 12.0;
			WindowState = WindowState.Maximized;
		}
	}

	private void Maximize_Click(object sender, RoutedEventArgs e)
	{
		ToggleMaximize();
	}

	private void Minimize_Click(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ClickCount == 2)
		{
			ToggleMaximize();
			return;
		}
		if (e.ButtonState != MouseButtonState.Pressed)
		{
			return;
		}
		try
		{
			DragMove();
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void OpenFolder_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Directory.CreateDirectory(_archive.DirectoryPath);
			Process.Start(new ProcessStartInfo
			{
				FileName = _archive.DirectoryPath,
				UseShellExecute = true
			});
		}
		catch
		{
		}
	}

	private void Filter_Changed(object sender, TextChangedEventArgs e)
	{
		SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
		if (_suppressFilter)
		{
			return;
		}
		if (sender == FromDateBox || sender == ToDateBox)
		{
			SetPresetChecked(null);
		}
		RefreshList(_selectedRecord?.Id);
	}

	private void ClearFilters_Click(object sender, RoutedEventArgs e)
	{
		_suppressFilter = true;
		SearchBox.Text = "";
		FromDateBox.Text = "";
		ToDateBox.Text = "";
		SetPresetChecked(PresetAll);
		SetContentFilter(SessionContentFilter.All, refresh: false);
		_instanceFilterMode = 0;
		_instanceFilterMap = null;
		InstanceFilterText.Text = "All maps";
		_outcomeFilterMode = 0;
		OutcomeFilterText.Text = "All W/L";
		_suppressFilter = false;
		RefreshList(_selectedRecord?.Id);
	}

	private static bool IsInstanceMap(SavedSessionSummary s)
	{
		return s.MapId >= 300000000u && s.MapId < 400000000u;
	}

	private void OutcomeFilter_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = OutcomeFilterBtn,
			Placement = PlacementMode.Bottom
		};
		AddOutcomeMode(0, "All W/L", "All results");
		AddOutcomeMode(1, "Wins", "Wins only");
		AddOutcomeMode(2, "Losses", "Losses only");
		cm.IsOpen = true;
		void AddOutcomeMode(int mode, string chipLabel, string menuHeader)
		{
			MenuItem mi = new MenuItem
			{
				Header = menuHeader,
				IsCheckable = true,
				IsChecked = (_outcomeFilterMode == mode)
			};
			mi.Click += (object _, RoutedEventArgs _) =>
			{
				_outcomeFilterMode = mode;
				OutcomeFilterText.Text = chipLabel;
				RefreshList(_selectedRecord?.Id);
			};
			cm.Items.Add(mi);
		}
	}

	private void InstanceFilter_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = InstanceFilterBtn,
			Placement = PlacementMode.Bottom,
			MaxHeight = 400.0
		};
		AddMode(0, "All maps");
		AddMode(1, "Instances only");
		AddMode(2, "Open world only");
		List<string> maps = _archive.Search("", null, null, SessionContentFilter.All)
			.Select((SavedSessionSummary s) => string.IsNullOrWhiteSpace(s.MapName) ? UiMessages.Get("UnknownMap") : s.MapName)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (maps.Count > 0)
		{
			cm.Items.Add(new Separator());
			foreach (string mapName in maps)
			{
				string m = mapName;
				MenuItem mi = new MenuItem
				{
					Header = m,
					IsCheckable = true,
					IsChecked = (_instanceFilterMode == 3 && string.Equals(_instanceFilterMap, m, StringComparison.OrdinalIgnoreCase))
				};
				mi.Click += (object _, RoutedEventArgs _) =>
				{
					_instanceFilterMode = 3;
					_instanceFilterMap = m;
					InstanceFilterText.Text = m;
					RefreshList(_selectedRecord?.Id);
				};
				cm.Items.Add(mi);
			}
		}
		cm.IsOpen = true;
		void AddMode(int mode, string label)
		{
			MenuItem mi = new MenuItem
			{
				Header = label,
				IsCheckable = true,
				IsChecked = (_instanceFilterMode == mode)
			};
			mi.Click += (object _, RoutedEventArgs _) =>
			{
				_instanceFilterMode = mode;
				_instanceFilterMap = null;
				InstanceFilterText.Text = label;
				RefreshList(_selectedRecord?.Id);
			};
			cm.Items.Add(mi);
		}
	}

	private void ContentAll_Click(object sender, RoutedEventArgs e)
	{
		SetContentFilter(SessionContentFilter.All, refresh: true);
	}

	private void ContentPvp_Click(object sender, RoutedEventArgs e)
	{
		SetContentFilter(SessionContentFilter.Pvp, refresh: true);
	}

	private void ContentPve_Click(object sender, RoutedEventArgs e)
	{
		SetContentFilter(SessionContentFilter.Pve, refresh: true);
	}

	private void ContentDuel_Click(object sender, RoutedEventArgs e)
	{
		SetContentFilter(SessionContentFilter.Duel, refresh: true);
	}

	private void SetContentFilter(SessionContentFilter filter, bool refresh)
	{
		_contentFilter = filter;
		_fightContentOverride = null;
		_selectedFightIndex = null;
		_selectedBattleIndex = null;
		ContentAll.IsChecked = filter == SessionContentFilter.All;
		ContentPvp.IsChecked = filter == SessionContentFilter.Pvp;
		ContentPve.IsChecked = filter == SessionContentFilter.Pve;
		ContentDuel.IsChecked = filter == SessionContentFilter.Duel;
		if (refresh)
		{
			RefreshList(_selectedRecord?.Id);
		}
	}

	private SessionContentFilter EffectiveContentFilter()
	{
		return _fightContentOverride ?? _contentFilter;
	}

	private MeterSnapshot CurrentSnapshot()
	{
		if (_selectedBattleIndex.HasValue)
		{
			return _selectedRecord!.ToBattleSnapshot(_selectedBattleIndex.Value, EffectiveContentFilter());
		}
		return _selectedRecord!.ToSnapshot(_selectedFightIndex, EffectiveContentFilter());
	}

	private void PresetAll_Click(object sender, RoutedEventArgs e)
	{
		ApplyDatePreset(PresetAll, null, null);
	}

	private void PresetToday_Click(object sender, RoutedEventArgs e)
	{
		DateTime today = DateTime.Today;
		ApplyDatePreset(PresetToday, today, today);
	}

	private void Preset7d_Click(object sender, RoutedEventArgs e)
	{
		DateTime today = DateTime.Today;
		ApplyDatePreset(Preset7d, today.AddDays(-6), today);
	}

	private void Preset30d_Click(object sender, RoutedEventArgs e)
	{
		DateTime today = DateTime.Today;
		ApplyDatePreset(Preset30d, today.AddDays(-29), today);
	}

	private void ApplyDatePreset(ToggleButton active, DateTime? from, DateTime? to)
	{
		_suppressFilter = true;
		SetPresetChecked(active);
		FromDateBox.Text = from.HasValue ? from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
		ToDateBox.Text = to.HasValue ? to.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
		_suppressFilter = false;
		RefreshList(_selectedRecord?.Id);
	}

	private void SetPresetChecked(ToggleButton? active)
	{
		PresetAll.IsChecked = active == PresetAll;
		PresetToday.IsChecked = active == PresetToday;
		Preset7d.IsChecked = active == Preset7d;
		Preset30d.IsChecked = active == Preset30d;
	}

	private static DateTime? ParseDate(string text)
	{
		string trimmed = text.Trim();
		if (trimmed.Length == 0)
		{
			return null;
		}
		string[] formats = new string[4] { "yyyy-MM-dd", "dd/MM/yyyy", "dd-MM-yyyy", "yyyy/MM/dd" };
		if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
		{
			return parsed.Date;
		}
		return null;
	}

	private void RefreshList(string? reselectId = null)
	{
		DateTime? from = ParseDate(FromDateBox.Text);
		DateTime? to = ParseDate(ToDateBox.Text);
		IReadOnlyList<SavedSessionSummary> matches = _archive.Search(SearchBox.Text, from, to, _contentFilter);
		_items.Clear();
		SessionListItem? toSelect = null;
		int wins = 0;
		int losses = 0;
		foreach (SavedSessionSummary s in matches)
		{
			if (_instanceFilterMode == 1 && !IsInstanceMap(s))
			{
				continue;
			}
			if (_instanceFilterMode == 2 && IsInstanceMap(s))
			{
				continue;
			}
			if (_instanceFilterMode == 3 && !string.IsNullOrWhiteSpace(_instanceFilterMap))
			{
				string mapLabel = string.IsNullOrWhiteSpace(s.MapName) ? UiMessages.Get("UnknownMap") : s.MapName;
				if (!string.Equals(mapLabel, _instanceFilterMap, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
			}
			if (_outcomeFilterMode == 1 && s.Outcome != SessionOutcome.Win)
			{
				continue;
			}
			if (_outcomeFilterMode == 2 && s.Outcome != SessionOutcome.Lose)
			{
				continue;
			}
			if (s.Outcome == SessionOutcome.Win)
			{
				wins++;
			}
			else if (s.Outcome == SessionOutcome.Lose)
			{
				losses++;
			}
			SessionListItem item = new SessionListItem { Summary = s };
			_items.Add(item);
			if (reselectId != null && s.Id == reselectId)
			{
				toSelect = item;
			}
		}
		CountBadge.Text = UiMessages.Format("SavedSessionsCount", _items.Count);
		int decided = wins + losses;
		if (decided > 0)
		{
			int pct = (int)Math.Round((double)wins * 100.0 / (double)decided);
			WinCountText.Text = $"{wins}W";
			LoseCountText.Text = $"{losses}L";
			WinRatePctText.Text = $"· {pct}%";
			WinRateBadge.Visibility = Visibility.Visible;
		}
		else
		{
			WinRateBadge.Visibility = Visibility.Collapsed;
		}
		EmptySessionsText.Visibility = (_items.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
		if (toSelect != null)
		{
			SessionList.SelectedItem = toSelect;
		}
		else if (_items.Count > 0 && SessionList.SelectedItem == null)
		{
			SessionList.SelectedIndex = 0;
		}
		else if (_items.Count == 0)
		{
			_selectedRecord = null;
			RenderSelected();
		}
	}

	private void SessionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (SessionList.SelectedItem is SessionListItem item)
		{
			_selectedRecord = _archive.Load(item.Summary.Id);
			_selectedFightIndex = null;
			_selectedBattleIndex = null;
			_fightContentOverride = null;
		}
		else
		{
			_selectedRecord = null;
			_selectedFightIndex = null;
			_selectedBattleIndex = null;
			_fightContentOverride = null;
		}
		RenderSelected();
	}

	private void TabAll_Click(object sender, RoutedEventArgs e)
	{
		_lootTab = false;
		_allTimelineTab = true;
		_fightTimelineMode = true;
		FightTimelineToggle.IsChecked = true;
		TabAll.IsChecked = true;
		TabDamage.IsChecked = false;
		TabHealing.IsChecked = false;
		TabTaken.IsChecked = false;
		TabCc.IsChecked = false;
		TabCcTaken.IsChecked = false;
		TabLoot.IsChecked = false;
		RenderSelected();
	}

	private void TabDamage_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.Damage);
	}

	private void TabHealing_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.Healing);
	}

	private void TabTaken_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.DamageTaken);
	}

	private void TabCc_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.Cc);
	}

	private void TabCcTaken_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.CcTaken);
	}

	private void TabLoot_Click(object sender, RoutedEventArgs e)
	{
		_lootTab = true;
		_allTimelineTab = false;
		_fightTimelineMode = false;
		FightTimelineToggle.IsChecked = false;
		TabAll.IsChecked = false;
		TabDamage.IsChecked = false;
		TabHealing.IsChecked = false;
		TabTaken.IsChecked = false;
		TabCc.IsChecked = false;
		TabCcTaken.IsChecked = false;
		TabLoot.IsChecked = true;
		RenderSelected();
	}

	private void FightTimelineToggle_Click(object sender, RoutedEventArgs e)
	{
		_fightTimelineMode = FightTimelineToggle.IsChecked == true;
		if (!_fightTimelineMode && _allTimelineTab)
		{
			_allTimelineTab = false;
			TabAll.IsChecked = false;
			TabDamage.IsChecked = _mode == MeterMode.Damage;
			TabHealing.IsChecked = _mode == MeterMode.Healing;
			TabTaken.IsChecked = _mode == MeterMode.DamageTaken;
			TabCc.IsChecked = _mode == MeterMode.Cc;
			TabCcTaken.IsChecked = _mode == MeterMode.CcTaken;
		}
		if (_fightTimelineMode && _lootTab)
		{
			_lootTab = false;
			TabLoot.IsChecked = false;
			TabAll.IsChecked = false;
			TabDamage.IsChecked = _mode == MeterMode.Damage;
			TabHealing.IsChecked = _mode == MeterMode.Healing;
			TabTaken.IsChecked = _mode == MeterMode.DamageTaken;
			TabCc.IsChecked = _mode == MeterMode.Cc;
			TabCcTaken.IsChecked = _mode == MeterMode.CcTaken;
		}
		RenderSelected();
	}

	private void SetMode(MeterMode mode)
	{
		_lootTab = false;
		_allTimelineTab = false;
		_mode = mode;
		TabAll.IsChecked = false;
		TabDamage.IsChecked = mode == MeterMode.Damage;
		TabHealing.IsChecked = mode == MeterMode.Healing;
		TabTaken.IsChecked = mode == MeterMode.DamageTaken;
		TabCc.IsChecked = mode == MeterMode.Cc;
		TabCcTaken.IsChecked = mode == MeterMode.CcTaken;
		TabLoot.IsChecked = false;
		RenderSelected();
	}

	private static Brush GradeBrush(byte quality)
	{
		return quality switch
		{
			5 => new SolidColorBrush(Color.FromRgb(176, 102, 255)), // Mythic
			4 => new SolidColorBrush(Color.FromRgb(255, 153, 51)),  // Eternal
			3 => new SolidColorBrush(Color.FromRgb(255, 209, 71)),  // Fabled
			2 => new SolidColorBrush(Color.FromRgb(77, 166, 255)),  // Heroic
			1 => new SolidColorBrush(Color.FromRgb(82, 209, 122)),  // Superior
			_ => new SolidColorBrush(Color.FromRgb(230, 234, 240)), // Common
		};
	}

	private void ScopeButton_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = ScopeBtn,
			Placement = PlacementMode.Bottom
		};
		AddScope(0, "Everyone");
		AddScope(1, "Alliance");
		AddScope(2, "Party");
		cm.Items.Add(new Separator());
		AddScope(3, "Elyos");
		AddScope(4, "Asmodian");
		cm.IsOpen = true;
		void AddScope(int scope, string key)
		{
			MenuItem mi = new MenuItem
			{
				Header = UiMessages.Get(key),
				IsCheckable = true,
				IsChecked = (_memberScope == scope)
			};
			mi.Click += (object _, RoutedEventArgs _) =>
			{
				_memberScope = scope;
				ScopeLabelText.Text = UiMessages.Get(key);
				RenderSelected();
			};
			cm.Items.Add(mi);
		}
	}

	private void ClassFilter_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = ClassFilterBtn,
			Placement = PlacementMode.Bottom
		};
		MenuItem allMi = new MenuItem
		{
			Header = UiMessages.Get("AllClasses"),
			IsCheckable = true,
			IsChecked = !_classFilter.HasValue
		};
		allMi.Click += (object _, RoutedEventArgs _) =>
		{
			_classFilter = null;
			ClassFilterLabelText.Text = UiMessages.Get("AllClasses");
			ClassFilterIconImg.Source = null;
			ClassFilterIconImg.Visibility = Visibility.Collapsed;
			RenderSelected();
		};
		cm.Items.Add(allMi);
		cm.Items.Add(new Separator());
		foreach (PlayerClass c in PlayerClasses.Ascended)
		{
			PlayerClass cls = c;
			StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
			sp.Children.Add(new Image { Source = ActorRowVm.IconFor(cls), Width = 16.0, Height = 16.0, Margin = new Thickness(0.0, 0.0, 7.0, 0.0) });
			sp.Children.Add(new TextBlock { Text = UiMessages.ClassName(cls), VerticalAlignment = VerticalAlignment.Center });
			MenuItem mi = new MenuItem
			{
				Header = sp,
				IsCheckable = true,
				IsChecked = (_classFilter == cls)
			};
			mi.Click += (object _, RoutedEventArgs _) =>
			{
				_classFilter = cls;
				ClassFilterLabelText.Text = UiMessages.ClassName(cls);
				ImageSource? icon = ActorRowVm.IconFor(cls);
				ClassFilterIconImg.Source = icon;
				ClassFilterIconImg.Visibility = (icon != null) ? Visibility.Visible : Visibility.Collapsed;
				RenderSelected();
			};
			cm.Items.Add(mi);
		}
		cm.IsOpen = true;
	}

	private bool MatchesActorFilters(ActorRow r)
	{
		if (r.Id == 4294901761u)
		{
			return false;
		}
		if (_classFilter.HasValue && r.Class != _classFilter.Value)
		{
			return false;
		}
		return _memberScope switch
		{
			1 => r.IsSelf || r.InAlliance || r.InParty,
			2 => r.IsSelf || r.InParty,
			3 => r.Race == 0,
			4 => r.Race == 1,
			_ => true,
		};
	}

	private void FightPicker_Click(object sender, RoutedEventArgs e)
	{
		if (_selectedRecord == null)
		{
			return;
		}
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = FightPickerBtn,
			Placement = PlacementMode.Bottom,
			MaxHeight = 420.0
		};
		SessionContentFilter effective = EffectiveContentFilter();
		int pvpCount = _selectedRecord.Fights.Count((SavedFight f) => f.IsPvp);
		int pveCount = _selectedRecord.Fights.Count((SavedFight f) => !f.IsPvp);
		int pvpLabelCount = Math.Max(pvpCount, _selectedRecord.PvpFightCount);
		int pveLabelCount = Math.Max(pveCount, _selectedRecord.PveFightCount);

		MenuItem allItem = new MenuItem
		{
			Header = UiMessages.Format("AllFightsInSessionCount", _selectedRecord.FightCount),
			IsCheckable = true,
			IsChecked = !_selectedFightIndex.HasValue && effective == SessionContentFilter.All
		};
		allItem.Click += (object _, RoutedEventArgs _) =>
		{
			_selectedFightIndex = null;
			_selectedBattleIndex = null;
			_fightContentOverride = SessionContentFilter.All;
			RenderSelected();
		};
		cm.Items.Add(allItem);

		if (pvpLabelCount > 0)
		{
			MenuItem pvpItem = new MenuItem
			{
				Header = UiMessages.Format("PvpFightsInSessionCount", pvpLabelCount),
				IsCheckable = true,
				IsChecked = !_selectedFightIndex.HasValue && !_selectedBattleIndex.HasValue && effective == SessionContentFilter.Pvp
			};
			pvpItem.Click += (object _, RoutedEventArgs _) =>
			{
				_selectedFightIndex = null;
				_selectedBattleIndex = null;
				_fightContentOverride = SessionContentFilter.Pvp;
				RenderSelected();
			};
			cm.Items.Add(pvpItem);
		}
		if (pveLabelCount > 0)
		{
			MenuItem pveItem = new MenuItem
			{
				Header = UiMessages.Format("PveFightsInSessionCount", pveLabelCount),
				IsCheckable = true,
				IsChecked = !_selectedFightIndex.HasValue && !_selectedBattleIndex.HasValue && effective == SessionContentFilter.Pve
			};
			pveItem.Click += (object _, RoutedEventArgs _) =>
			{
				_selectedFightIndex = null;
				_selectedBattleIndex = null;
				_fightContentOverride = SessionContentFilter.Pve;
				RenderSelected();
			};
			cm.Items.Add(pveItem);
		}

		IEnumerable<SavedFight> fightsToList = effective switch
		{
			SessionContentFilter.Pvp => _selectedRecord.Fights.Where((SavedFight f) => f.IsPvp),
			SessionContentFilter.Pve => _selectedRecord.Fights.Where((SavedFight f) => !f.IsPvp),
			_ => _selectedRecord.Fights,
		};
		List<SavedFight> fightList = fightsToList.ToList();
		if (effective != SessionContentFilter.Pvp)
		{
			List<SavedFight> bossFights = fightList
				.Where((SavedFight f) => !f.IsPvp && f.IsBoss && f.TotalDamage > 0L)
				.OrderBy((SavedFight f) => f.Index)
				.ToList();
			if (bossFights.Count > 0)
			{
				cm.Items.Add(new Separator());
				cm.Items.Add(new MenuItem
				{
					Header = "PvE Bosses",
					IsEnabled = false
				});
				Dictionary<string, int> bossTotals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
				foreach (SavedFight bf in bossFights)
				{
					bossTotals[bf.Title] = bossTotals.GetValueOrDefault(bf.Title) + 1;
				}
				Dictionary<string, int> bossSeen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
				foreach (SavedFight bf in bossFights)
				{
					int idx = bf.Index;
					string attemptTag = "";
					if (bossTotals[bf.Title] > 1)
					{
						int att = bossSeen.GetValueOrDefault(bf.Title) + 1;
						bossSeen[bf.Title] = att;
						attemptTag = $" #{att}";
					}
					MenuItem mi = new MenuItem
					{
						Header = $"★ {bf.Title}{attemptTag} · {Num.Dur(bf.DurationMs)} · {Num.Abbrev(bf.TotalDamage)}",
						IsCheckable = true,
						IsChecked = (_selectedFightIndex == idx)
					};
					mi.Click += (object _, RoutedEventArgs _) =>
					{
						_selectedBattleIndex = null;
						_selectedFightIndex = idx;
						RenderSelected();
					};
					cm.Items.Add(mi);
				}
			}
		}
		bool hasBattles = fightList.Any((SavedFight f) => f.BattleIndex > 0);
		if (hasBattles && fightList.Count > 0)
		{
			cm.Items.Add(new Separator());
			foreach (IGrouping<int, SavedFight> grp in fightList.GroupBy((SavedFight f) => (f.BattleIndex > 0) ? f.BattleIndex : 1).OrderBy((IGrouping<int, SavedFight> g) => g.Key))
			{
				int bIdx = grp.Key;
				long bDmg = grp.Sum((SavedFight f) => f.TotalDamage);
				long bDur = Math.Max(1L, grp.Max((SavedFight f) => f.DurationMs));
				bool anyPvp = grp.Any((SavedFight f) => f.IsPvp);
				bool anyPve = grp.Any((SavedFight f) => !f.IsPvp);
				string tag = (anyPvp && !anyPve) ? " [PvP]" : ((!anyPvp && anyPve) ? " [PvE]" : "");
				SavedFight? topBoss = (!anyPvp) ? grp.Where((SavedFight f) => !f.IsPvp && f.IsBoss).OrderByDescending((SavedFight f) => f.TotalDamage).FirstOrDefault() : null;
				string bossTag = (topBoss != null) ? $" ({topBoss.Title})" : "";
				MenuItem mi = new MenuItem
				{
					Header = $"Fight {bIdx}{bossTag}{tag} · {Num.Dur(bDur)} · {Num.Abbrev(bDmg)}",
					IsCheckable = true,
					IsChecked = (_selectedBattleIndex == bIdx)
				};
				mi.Click += (object _, RoutedEventArgs _) =>
				{
					_selectedFightIndex = null;
					_selectedBattleIndex = bIdx;
					RenderSelected();
				};
				cm.Items.Add(mi);
			}
		}
		else if (fightList.Count > 0)
		{
			cm.Items.Add(new Separator());
			foreach (SavedFight fight in fightList)
			{
				int idx = fight.Index;
				string tag = fight.IsPvp ? " [PvP]" : " [PvE]";
				MenuItem mi = new MenuItem
				{
					Header = $"#{fight.Index} {fight.Title}{tag} · {Num.Dur(fight.DurationMs)} · {Num.Abbrev(fight.TotalDamage)}",
					IsCheckable = true,
					IsChecked = (_selectedFightIndex == idx)
				};
				mi.Click += (object _, RoutedEventArgs _) =>
				{
					_selectedBattleIndex = null;
					_selectedFightIndex = idx;
					RenderSelected();
				};
				cm.Items.Add(mi);
			}
		}
		cm.IsOpen = true;
	}

	private void RenderSelected()
	{
		_actors.Clear();
		_lootRows.Clear();
		if (_selectedRecord == null)
		{
			DetailHeader.Visibility = Visibility.Collapsed;
			DetailTabsBar.Visibility = Visibility.Collapsed;
			SessionChart.Visibility = Visibility.Collapsed;
			FightTimeline.Visibility = Visibility.Collapsed;
			DetailColumns.Visibility = Visibility.Collapsed;
			DetailViewport.Visibility = Visibility.Collapsed;
			LootViewport.Visibility = Visibility.Collapsed;
			SelectSessionHint.Visibility = Visibility.Visible;
			SelectSessionHint.Text = UiMessages.Get("SelectSessionHint");
			return;
		}
		DetailHeader.Visibility = Visibility.Visible;
		DetailTabsBar.Visibility = Visibility.Visible;
		bool showFightTimeline = _fightTimelineMode && !_lootTab;
		FightTimelineToggle.IsChecked = showFightTimeline;
		TabAll.Visibility = showFightTimeline ? Visibility.Visible : Visibility.Collapsed;
		if (!showFightTimeline && _allTimelineTab)
		{
			_allTimelineTab = false;
			TabAll.IsChecked = false;
		}
		SessionChart.Visibility = (_lootTab || showFightTimeline) ? Visibility.Collapsed : Visibility.Visible;
		FightTimeline.Visibility = showFightTimeline ? Visibility.Visible : Visibility.Collapsed;
		DetailColumns.Visibility = (_lootTab || showFightTimeline) ? Visibility.Collapsed : Visibility.Visible;
		DetailViewport.Visibility = (_lootTab || showFightTimeline) ? Visibility.Collapsed : Visibility.Visible;
		LootViewport.Visibility = _lootTab ? Visibility.Visible : Visibility.Collapsed;
		ScopeBtn.Visibility = _lootTab ? Visibility.Collapsed : Visibility.Visible;
		ClassFilterBtn.Visibility = _lootTab ? Visibility.Collapsed : Visibility.Visible;
		SessionContentFilter effective = EffectiveContentFilter();
		MeterSnapshot snap = CurrentSnapshot();
		string mapTitle = string.IsNullOrWhiteSpace(_selectedRecord.MapName) ? UiMessages.Get("UnknownMap") : _selectedRecord.MapName;
		if (_selectedBattleIndex.HasValue)
		{
			DetailTitle.Text = $"{mapTitle} — Fight {_selectedBattleIndex.Value}";
		}
		else if (_selectedFightIndex.HasValue)
		{
			DetailTitle.Text = $"{mapTitle} — {snap.EncounterTitle}";
		}
		else if (effective == SessionContentFilter.Pvp)
		{
			DetailTitle.Text = $"{mapTitle} — PvP";
		}
		else if (effective == SessionContentFilter.Pve)
		{
			DetailTitle.Text = $"{mapTitle} — PvE";
		}
		else if (effective == SessionContentFilter.Duel || _selectedRecord.IsDuel)
		{
			string score = $"{_selectedRecord.DuelWins}-{_selectedRecord.DuelLosses}" + (_selectedRecord.DuelDraws > 0 ? $"-{_selectedRecord.DuelDraws}" : "");
			DetailTitle.Text = $"{mapTitle} ({score})";
		}
		else
		{
			DetailTitle.Text = mapTitle;
		}
		string localStart = _selectedRecord.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
		string who = string.IsNullOrWhiteSpace(_selectedRecord.SelfName) ? "" : ($"{_selectedRecord.SelfName} · ");
		int pvpCount = Math.Max(_selectedRecord.PvpFightCount, _selectedRecord.Fights.Count((SavedFight f) => f.IsPvp));
		int pveCount = Math.Max(_selectedRecord.PveFightCount, _selectedRecord.Fights.Count((SavedFight f) => !f.IsPvp));
		string fightsSummary = effective switch
		{
			SessionContentFilter.Pvp when !_selectedFightIndex.HasValue => $"{pvpCount} PvP fights",
			SessionContentFilter.Pve when !_selectedFightIndex.HasValue => $"{pveCount} PvE fights",
			_ => $"{_selectedRecord.FightCount} fights",
		};
		DetailSubtitle.Text = $"{localStart} · {who}{Num.Dur(snap.DurationMs)} · {fightsSummary}";
		(int fk, int ek) = _selectedRecord.GetTeamKills();
		if (fk > 0 || ek > 0)
		{
			FriendlyKillsText.Text = fk.ToString(CultureInfo.InvariantCulture);
			FriendlyKillsText.Foreground = TeamColors.FriendlyBrush;
			EnemyKillsText.Text = ek.ToString(CultureInfo.InvariantCulture);
			EnemyKillsText.Foreground = TeamColors.EnemyBrush;
			TeamKillsBadge.Visibility = Visibility.Visible;
		}
		else
		{
			TeamKillsBadge.Visibility = Visibility.Collapsed;
		}
		SessionOutcome effOutcome = _selectedRecord.GetEffectiveOutcome(_settings.ApMultiplier);
		if (effOutcome == SessionOutcome.Win)
		{
			OutcomeBadgeText.Text = "WIN";
			OutcomeBadgeText.Foreground = WinFgBrush;
			OutcomeBadge.Background = WinBgBrush;
			OutcomeBadge.BorderBrush = WinBorderBrush;
			OutcomeBadge.Visibility = Visibility.Visible;
		}
		else if (effOutcome == SessionOutcome.Lose)
		{
			OutcomeBadgeText.Text = "LOSE";
			OutcomeBadgeText.Foreground = LoseFgBrush;
			OutcomeBadge.Background = LoseBgBrush;
			OutcomeBadge.BorderBrush = LoseBorderBrush;
			OutcomeBadge.Visibility = Visibility.Visible;
		}
		else if (PvpOutcomeDetector.IsPvpOutcomeMap(_selectedRecord.MapId) || fk > 0 || ek > 0)
		{
			OutcomeBadgeText.Text = "W / L";
			OutcomeBadgeText.Foreground = NeutralOutcomeFg;
			OutcomeBadge.Background = NeutralOutcomeBg;
			OutcomeBadge.BorderBrush = NeutralOutcomeBorder;
			OutcomeBadge.Visibility = Visibility.Visible;
		}
		else
		{
			OutcomeBadge.Visibility = Visibility.Collapsed;
		}
		if (_selectedBattleIndex.HasValue)
		{
			FightPickerText.Text = $"Fight {_selectedBattleIndex.Value}";
		}
		else if (_selectedFightIndex.HasValue)
		{
			SavedFight? selFight = _selectedRecord.Fights.FirstOrDefault((SavedFight f) => f.Index == _selectedFightIndex.Value);
			FightPickerText.Text = (selFight != null && selFight.IsBoss)
				? $"★ {snap.EncounterTitle}"
				: $"#{_selectedFightIndex.Value} {snap.EncounterTitle}";
		}
		else
		{
			FightPickerText.Text = effective switch
			{
				SessionContentFilter.Pvp => UiMessages.Format("PvpFightsInSessionCount", pvpCount),
				SessionContentFilter.Pve => UiMessages.Format("PveFightsInSessionCount", pveCount),
				_ => UiMessages.Format("AllFightsInSessionCount", _selectedRecord.FightCount),
			};
		}
		if (_lootTab)
		{
			SelectSessionHint.Visibility = Visibility.Collapsed;
			List<string> summaryParts = new List<string>();
			if (_selectedRecord.Kinah != 0)
			{
				summaryParts.Add($"Kinah: {Num.Exact(_selectedRecord.Kinah)}");
			}
			if (_selectedRecord.ApGained > 0)
			{
				summaryParts.Add($"AP: +{Num.Exact(_selectedRecord.ApGained)}");
			}
			if (_selectedRecord.GpGained > 0)
			{
				summaryParts.Add($"GP: +{Num.Exact(_selectedRecord.GpGained)}");
			}
			if (_selectedRecord.Loot.Count > 0)
			{
				summaryParts.Add($"{_selectedRecord.Loot.Count} items");
			}
			LootSummaryText.Text = string.Join(" · ", summaryParts);
			LootSummaryText.Visibility = (summaryParts.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
			foreach (SavedLootItem item in _selectedRecord.Loot)
			{
				string looters = string.Join(", ", item.Looters.Select((SavedLooter l) => (l.Count > 1) ? $"{l.Name} x{l.Count}" : l.Name));
				_lootRows.Add(new LootRowVm
				{
					Name = item.Name,
					CountText = $"x{item.Count}",
					LootersText = looters,
					Icon = ItemIcons.Get(item.Icon),
					QualityBrush = GradeBrush(item.Quality)
				});
			}
			LootEmptyText.Visibility = (_lootRows.Count == 0 && summaryParts.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
			DetailTotalsText.Text = LootSummaryText.Text;
			return;
		}
		bool isCcMode = _mode == MeterMode.Cc || _mode == MeterMode.CcTaken;
		ColAmount.Text = MeterMeasure.AmountLabel(_mode);
		ColRate.Text = MeterMeasure.RateLabel(_mode);
		ColCrit.Text = isCcMode ? "GS" : UiMessages.Get("Crit2");
		ColHits.Text = isCcMode ? "GS s" : UiMessages.Get("Hits2");
		Visibility combatVis = (_mode == MeterMode.Healing) ? Visibility.Collapsed : Visibility.Visible;
		ColHits.Visibility = combatVis;
		ColCrit.Visibility = combatVis;

		List<ActorRow> scopedActors = snap.Actors.Where(MatchesActorFilters).ToList();
		IEnumerable<ActorRow> query = scopedActors;
		List<ActorRow> rows;
		long total;
		if (showFightTimeline && _allTimelineTab)
		{
			rows = query.Where((ActorRow r) => (r.Kind != "Npc" || r.OwnerId != 0) && (r.Timeline.Count > 0 || r.HealTimeline.Count > 0 || r.CcTimeline.Count > 0 || r.Damage > 0 || r.Healing > 0))
				.OrderByDescending((ActorRow r) => r.Timeline.Count + r.HealTimeline.Count + r.CcTimeline.Count)
				.ThenByDescending((ActorRow r) => r.Damage + r.Healing)
				.ThenBy((ActorRow r) => r.Id).ToList();
			total = rows.Sum((ActorRow r) => r.Damage);
		}
		else if (_mode == MeterMode.Healing)
		{
			rows = query.Where((ActorRow r) => r.Healing > 0 && (r.Kind != "Npc" || r.OwnerId != 0))
				.OrderByDescending((ActorRow r) => r.Healing).ThenBy((ActorRow r) => r.Id).ToList();
			total = rows.Sum((ActorRow r) => r.Healing);
		}
		else if (_mode == MeterMode.DamageTaken)
		{
			rows = query.Where((ActorRow r) => r.DamageTaken > 0 && (r.Kind != "Npc" || r.OwnerId != 0))
				.OrderByDescending((ActorRow r) => r.DamageTaken).ThenBy((ActorRow r) => r.Id).ToList();
			total = rows.Sum((ActorRow r) => r.DamageTaken);
		}
		else if (_mode == MeterMode.Cc)
		{
			rows = query.Where((ActorRow r) => r.CcMs > 0 && (r.Kind != "Npc" || r.OwnerId != 0))
				.OrderByDescending((ActorRow r) => r.CcMs).ThenByDescending((ActorRow r) => r.CcCount).ThenBy((ActorRow r) => r.Id).ToList();
			total = rows.Sum((ActorRow r) => r.CcMs);
		}
		else if (_mode == MeterMode.CcTaken)
		{
			rows = query.Where((ActorRow r) => r.CcTakenMs > 0 && (r.Kind != "Npc" || r.OwnerId != 0))
				.OrderByDescending((ActorRow r) => r.CcTakenMs).ThenByDescending((ActorRow r) => r.CcTakenCount).ThenBy((ActorRow r) => r.Id).ToList();
			total = rows.Sum((ActorRow r) => r.CcTakenMs);
		}
		else
		{
			rows = query.Where((ActorRow r) => r.Damage > 0)
				.OrderByDescending((ActorRow r) => r.Damage).ThenBy((ActorRow r) => r.Id).ToList();
			total = rows.Sum((ActorRow r) => r.Damage);
		}
		bool compact = _settings.CompactNumbers;
		if (isCcMode)
		{
			int totalCcs = rows.Sum((ActorRow r) => (_mode == MeterMode.CcTaken) ? r.CcTakenCount : r.CcCount);
			int totalGs = rows.Sum((ActorRow r) => (_mode == MeterMode.CcTaken) ? r.GodstoneCcTakenProcs : r.GodstoneCcProcs);
			string gsPart = (totalGs > 0) ? $" · {totalGs} GS" : "";
			string tag = (_mode == MeterMode.CcTaken) ? "CC Taken" : "CC";
			DetailTotalsText.Text = $"{rows.Count}p · {CcRules.FormatSeconds(total)} {tag} · {totalCcs} CCs{gsPart}";
		}
		else
		{
			double rate = MeterMeasure.Rate(total, snap.DurationMs);
			string totFmt = compact ? Num.Abbrev(total) : Num.Exact(total);
			string rateFmt = compact ? Num.Abbrev(rate) : Num.Exact(rate);
			DetailTotalsText.Text = $"{rows.Count}p · {totFmt} total · {rateFmt} {MeterMeasure.RateLabel(_mode)}";
		}

		if (rows.Count == 0)
		{
			SessionChart.Visibility = Visibility.Collapsed;
			FightTimeline.Visibility = Visibility.Collapsed;
			SelectSessionHint.Visibility = Visibility.Visible;
			SelectSessionHint.Text = _mode switch
			{
				MeterMode.Cc => "No CC applied in this session.",
				MeterMode.CcTaken => "No CC taken in this session.",
				MeterMode.Healing => UiMessages.Get("NoHealingRecorded"),
				MeterMode.DamageTaken => UiMessages.Get("NoDamageTakenRecorded"),
				_ => UiMessages.Get("NoDamageRecorded"),
			};
			return;
		}
		SelectSessionHint.Visibility = Visibility.Collapsed;
		bool useTeamColors = _memberScope == 0 && IsCurrentSelectionPvp(effective);
		SavedChartData? chartData = _selectedRecord.ResolveChartData(_selectedFightIndex, _selectedBattleIndex, effective, snap, out bool isLegacyChart, out bool isLegacyTruncated);
		if (showFightTimeline)
		{
			SessionChart.Visibility = Visibility.Collapsed;
			FightTimeline.Visibility = Visibility.Visible;
			FightTimeline.SetMaximized(WindowState == WindowState.Maximized);
			FightTimeline.BindFight(rows, _allTimelineTab ? MeterMode.Damage : _mode, compact, useTeamColors, OpenActorDetailsById, snap.Actors, allSkillsMode: _allTimelineTab, chartData: chartData);
			return;
		}
		if (chartData != null && chartData.HasAnySeries)
		{
			SessionChart.Visibility = Visibility.Visible;
			SessionChart.UpdateChart(chartData, rows, _mode, isLegacyChart, isLegacyTruncated, scopedActors, isPvp: useTeamColors);
		}
		else
		{
			SessionChart.Visibility = Visibility.Collapsed;
		}
		long top = Math.Max(1L, _mode switch
		{
			MeterMode.Healing => rows[0].Healing,
			MeterMode.DamageTaken => rows[0].DamageTaken,
			MeterMode.Cc => rows[0].CcMs,
			MeterMode.CcTaken => rows[0].CcTakenMs,
			_ => rows[0].Damage,
		});
		for (int i = 0; i < rows.Count; i++)
		{
			ActorRowVm vm = new ActorRowVm();
			vm.Update(rows[i], i + 1, top, compact, targetFiltered: false, _mode, snap.DurationMs, total, useTeamColors);
			_actors.Add(vm);
		}
	}

	private bool IsCurrentSelectionPvp(SessionContentFilter effective)
	{
		if (_selectedRecord == null || effective == SessionContentFilter.Pve)
		{
			return false;
		}
		if (effective == SessionContentFilter.Pvp)
		{
			return true;
		}
		if (_selectedFightIndex.HasValue)
		{
			SavedFight? sf = _selectedRecord.Fights.FirstOrDefault((SavedFight f) => f.Index == _selectedFightIndex.Value);
			return sf != null && sf.IsPvp;
		}
		if (_selectedBattleIndex.HasValue)
		{
			return _selectedRecord.Fights.Any((SavedFight f) => ((f.BattleIndex > 0) ? f.BattleIndex : 1) == _selectedBattleIndex.Value && f.IsPvp);
		}
		return _selectedRecord.PvpFightCount > 0 || _selectedRecord.Kills > 0 || PvpOutcomeDetector.IsPvpOutcomeMap(_selectedRecord.MapId);
	}

	private void DetailActor_MouseEnter(object sender, MouseEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: ActorRowVm vm })
		{
			SessionChart.SetHighlightedActor(vm.Id);
		}
	}

	private void DetailActor_MouseLeave(object sender, MouseEventArgs e)
	{
		SessionChart.SetHighlightedActor(null);
	}

	private void DetailActor_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: ActorRowVm vm })
		{
			OpenActorDetailsById(vm.Id);
		}
	}

	private void OpenActorDetailsById(uint actorId)
	{
		if (_selectedRecord == null)
		{
			return;
		}
		MeterSnapshot snap = CurrentSnapshot();
		List<ActorRow> filtered = snap.Actors.Where(MatchesActorFilters).ToList();
		ActorRow? row = filtered.FirstOrDefault((ActorRow a) => a.Id == actorId) ?? snap.Actors.FirstOrDefault((ActorRow a) => a.Id == actorId);
		if (row == null)
		{
			return;
		}
		long total;
		long top;
		int rank = 1;
		if (_mode == MeterMode.Healing)
		{
			List<ActorRow> modeRows = filtered.Where((ActorRow r) => r.Healing > 0 && (r.Kind != "Npc" || r.OwnerId != 0)).OrderByDescending((ActorRow r) => r.Healing).ToList();
			total = modeRows.Sum((ActorRow r) => r.Healing);
			top = Math.Max(1L, modeRows.Count > 0 ? modeRows[0].Healing : row.Healing);
			rank = Math.Max(1, modeRows.FindIndex((ActorRow r) => r.Id == actorId) + 1);
		}
		else if (_mode == MeterMode.DamageTaken)
		{
			List<ActorRow> modeRows = filtered.Where((ActorRow r) => r.DamageTaken > 0 && (r.Kind != "Npc" || r.OwnerId != 0)).OrderByDescending((ActorRow r) => r.DamageTaken).ToList();
			total = modeRows.Sum((ActorRow r) => r.DamageTaken);
			top = Math.Max(1L, modeRows.Count > 0 ? modeRows[0].DamageTaken : row.DamageTaken);
			rank = Math.Max(1, modeRows.FindIndex((ActorRow r) => r.Id == actorId) + 1);
		}
		else if (_mode == MeterMode.Cc)
		{
			List<ActorRow> modeRows = filtered.Where((ActorRow r) => r.CcMs > 0 && (r.Kind != "Npc" || r.OwnerId != 0)).OrderByDescending((ActorRow r) => r.CcMs).ToList();
			total = modeRows.Sum((ActorRow r) => r.CcMs);
			top = Math.Max(1L, modeRows.Count > 0 ? modeRows[0].CcMs : row.CcMs);
			rank = Math.Max(1, modeRows.FindIndex((ActorRow r) => r.Id == actorId) + 1);
		}
		else if (_mode == MeterMode.CcTaken)
		{
			List<ActorRow> modeRows = filtered.Where((ActorRow r) => r.CcTakenMs > 0 && (r.Kind != "Npc" || r.OwnerId != 0)).OrderByDescending((ActorRow r) => r.CcTakenMs).ToList();
			total = modeRows.Sum((ActorRow r) => r.CcTakenMs);
			top = Math.Max(1L, modeRows.Count > 0 ? modeRows[0].CcTakenMs : row.CcTakenMs);
			rank = Math.Max(1, modeRows.FindIndex((ActorRow r) => r.Id == actorId) + 1);
		}
		else
		{
			List<ActorRow> modeRows = filtered.Where((ActorRow r) => r.Damage > 0).OrderByDescending((ActorRow r) => r.Damage).ToList();
			total = modeRows.Sum((ActorRow r) => r.Damage);
			top = Math.Max(1L, modeRows.Count > 0 ? modeRows[0].Damage : row.Damage);
			rank = Math.Max(1, modeRows.FindIndex((ActorRow r) => r.Id == actorId) + 1);
		}
		ActorRowVm detailVm = new ActorRowVm { DetailsOpen = true };
		SessionContentFilter effFilter = EffectiveContentFilter();
		bool detailTeamColors = _memberScope == 0 && IsCurrentSelectionPvp(effFilter);
		detailVm.Update(row, rank, top, _settings.CompactNumbers, targetFiltered: false, _mode, snap.DurationMs, total, detailTeamColors, snap.Actors);
		SavedChartData? detailChart = _selectedRecord.ResolveChartData(_selectedFightIndex, _selectedBattleIndex, effFilter, snap, out _, out _);
		DetailsWindow details = new DetailsWindow(detailVm, _panelBrush, _settings.AppScale, expandedSavedSession: true, chartData: detailChart, allSnapshotActors: snap.Actors)
		{
			Owner = this,
			WindowStartupLocation = WindowStartupLocation.CenterOwner
		};
		details.Show();
	}

	private void TeamKills_Click(object sender, MouseButtonEventArgs e)
	{
		if (_selectedRecord == null)
		{
			return;
		}
		TeamKillsWindow win = TeamKillsWindow.FromSaved(_selectedRecord, _panelBrush, _settings.AppScale);
		win.Owner = this;
		win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		win.Show();
	}

	private void OutcomeBadge_Click(object sender, MouseButtonEventArgs e)
	{
		if (_selectedRecord == null)
		{
			return;
		}
		SavedSessionRecord rec = _selectedRecord;
		SessionOutcome current = rec.GetEffectiveOutcome(_settings.ApMultiplier);
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = OutcomeBadge,
			Placement = PlacementMode.Bottom
		};
		AddChoice("Mark as Win", SessionOutcome.Win);
		AddChoice("Mark as Lose", SessionOutcome.Lose);
		cm.Items.Add(new Separator());
		AddChoice("Clear result", SessionOutcome.Unknown);
		cm.IsOpen = true;
		void AddChoice(string label, SessionOutcome target)
		{
			MenuItem mi = new MenuItem
			{
				Header = label,
				IsCheckable = true,
				IsChecked = (current == target)
			};
			mi.Click += (object _, RoutedEventArgs _) =>
			{
				rec.Outcome = target;
				rec.OutcomeManual = true;
				_archive.SetOutcome(rec.Id, target, manual: true);
				RenderSelected();
			};
			cm.Items.Add(mi);
		}
	}

	private void CopySession_Click(object sender, RoutedEventArgs e)
	{
		if (_selectedRecord == null)
		{
			return;
		}
		MeterSnapshot snap = CurrentSnapshot();
		snap.Actors = snap.Actors.Where(MatchesActorFilters).ToList();
		ExportOptions opt = new ExportOptions
		{
			Mode = _mode,
			PlayersOnly = _settings.PlayersOnlyInCopy,
			MaxActors = _settings.CopyTopN,
			ClassFilter = _classFilter
		};
		ExportFight fight = ChatExporter.FromLive(snap, opt);
		if (!Enum.TryParse<ChatStyle>(_settings.CopyStyle, ignoreCase: true, out ChatStyle style) || (_mode != MeterMode.Damage && style == ChatStyle.Kills))
		{
			style = ChatStyle.Compact;
		}
		string text = ChatFormatter.Render(fight, style, opt, out int listed);
		try
		{
			Clipboard.SetText(text);
			FooterStatus.Text = UiMessages.Format("CopiedSavedSession", listed, MeterMeasure.AmountLabel(_mode));
		}
		catch
		{
		}
	}

	private bool ConfirmDeleteDialog(string mapLabel, string dateText)
	{
		Window dialog = new Window
		{
			Owner = this,
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			SizeToContent = SizeToContent.Height,
			Width = 340.0,
			ResizeMode = ResizeMode.NoResize,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			UseLayoutRounding = true,
			SnapsToDevicePixels = true
		};
		StackPanel body = new StackPanel
		{
			Margin = new Thickness(18.0)
		};
		body.Children.Add(new TextBlock
		{
			Text = UiMessages.Get("DeleteSession"),
			FontSize = 14.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = (Brush)FindResource("Parchment")
		});
		body.Children.Add(new TextBlock
		{
			Text = UiMessages.Format("ConfirmDeleteSession", mapLabel, dateText),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			Foreground = (Brush)FindResource("FgDim"),
			Margin = new Thickness(0.0, 8.0, 0.0, 16.0)
		});
		StackPanel actions = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button cancelBtn = new Button
		{
			Style = (Style)FindResource("ChipBtn"),
			Height = 28.0,
			MinWidth = 74.0,
			Padding = new Thickness(12.0, 0.0, 12.0, 0.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Content = UiMessages.Get("Cancel"),
			IsCancel = true
		};
		cancelBtn.Click += (object _, RoutedEventArgs _) =>
		{
			dialog.DialogResult = false;
			dialog.Close();
		};
		Button deleteBtn = new Button
		{
			Style = (Style)FindResource("ChipBtn"),
			Height = 28.0,
			MinWidth = 74.0,
			Padding = new Thickness(12.0, 0.0, 12.0, 0.0),
			Foreground = (Brush)FindResource("Salmon"),
			BorderBrush = (Brush)FindResource("Salmon"),
			Content = UiMessages.Get("DeleteSession"),
			IsDefault = true
		};
		deleteBtn.Click += (object _, RoutedEventArgs _) =>
		{
			dialog.DialogResult = true;
			dialog.Close();
		};
		actions.Children.Add(cancelBtn);
		actions.Children.Add(deleteBtn);
		body.Children.Add(actions);

		Border root = new Border
		{
			Background = _panelBrush,
			BorderBrush = (Brush)FindResource("PanelEdge"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = (CornerRadius)FindResource("PanelRadius"),
			Child = body
		};
		System.Windows.Documents.TextElement.SetForeground(root, (Brush)FindResource("Fg"));
		System.Windows.Documents.TextElement.SetFontFamily(root, (FontFamily)FindResource("UiFont"));
		dialog.Content = root;
		return dialog.ShowDialog() == true;
	}

	private void DeleteCard_Click(object sender, RoutedEventArgs e)
	{
		e.Handled = true;
		if (sender is not FrameworkElement fe || fe.Tag is not SessionListItem item)
		{
			return;
		}
		if (ConfirmDeleteDialog(item.MapLabel, item.DateText))
		{
			string id = item.Summary.Id;
			if (_selectedRecord != null && _selectedRecord.Id == id)
			{
				_selectedRecord = null;
				_selectedFightIndex = null;
				_selectedBattleIndex = null;
			}
			_archive.Delete(id);
			FooterStatus.Text = UiMessages.Get("SessionDeleted");
		}
	}

	private void DeleteSession_Click(object sender, RoutedEventArgs e)
	{
		if (_selectedRecord == null)
		{
			return;
		}
		string mapLabel = string.IsNullOrWhiteSpace(_selectedRecord.MapName) ? UiMessages.Get("UnknownMap") : _selectedRecord.MapName;
		if (ConfirmDeleteDialog(mapLabel, _selectedRecord.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)))
		{
			string id = _selectedRecord.Id;
			_selectedRecord = null;
			_selectedFightIndex = null;
			_selectedBattleIndex = null;
			_archive.Delete(id);
			FooterStatus.Text = UiMessages.Get("SessionDeleted");
		}
	}
}
