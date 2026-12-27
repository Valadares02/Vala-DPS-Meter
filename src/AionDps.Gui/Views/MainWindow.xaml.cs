using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using AionDps.Core.Configuration;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Core.Storage;
using AionDps.Core.Transport;
using AionDps.Core.Updates;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class MainWindow : Window, IComponentConnector, IStyleConnector
{
	private readonly MeterEngine _engine;

	private readonly UiSettings _s;

	private readonly OverlayViewModel _vm = new OverlayViewModel();

	private readonly DispatcherTimer _refresh = new DispatcherTimer();

	private readonly DispatcherTimer _topmost = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1L)
	};

	private readonly DispatcherTimer _saveDebounce = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(500L, 0L)
	};

	private readonly DispatcherTimer _toast = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(3L)
	};

	private HwndSource? _src;

	private nint _hwnd;

	private TrayIcon? _tray;

	private const double GripDip = 6.0;

	private readonly DispatcherTimer _ctPoll = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(40L, 0L)
	};

	private bool _passthrough;

	private List<GameClient> _clients = new List<GameClient>();

	private readonly Dictionary<uint, string> _clientNames = new Dictionary<uint, string>();

	private readonly HashSet<uint> _peeking = new HashSet<uint>();

	private readonly Dictionary<uint, DateTime> _peekTried = new Dictionary<uint, DateTime>();

	private DropWindow? _dropWin;

	private NotificationsWindow? _notify;

	private KillToastWindow? _killToast;

	private InstanceEnemiesWindow? _enemiesWin;


	private bool _enemiesDismissed;

	private DetailsWindow? _details;

	private uint _detailsId;

	private SettingsWindow? _settingsWindow;

	private SessionsWindow? _sessionsWindow;

	private readonly SessionArchive _archive;

#if !PUBLIC_RELEASE
	private readonly AionDps.Core.Transport.SessionPacketRecorder _packetRecorder;
#endif

	private Window? _about;

	private UpdateController? _updates;

	private UpdatesWindow? _updatesWindow;

	private double _scaleApplied = 1.0;

	private bool _minimumHeightQueued;

	private bool _collapsed;

	private Rect _expandedRect;

	public bool AllowClientSetup { get; init; } = true;

	public MainWindow(MeterEngine engine, UiSettings settings, SessionArchive? archive = null)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Expected Obj, but got Unknown
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Expected Obj, but got Unknown
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Expected Obj, but got Unknown
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Expected Obj, but got Unknown
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0086: Expected Obj, but got Unknown
		_engine = engine;
		_s = settings;
		_archive = archive ?? new SessionArchive(System.IO.Path.Combine(MeterDataDirectory.Resolve(), "sessions"));
#if !PUBLIC_RELEASE
		_packetRecorder = new AionDps.Core.Transport.SessionPacketRecorder(System.IO.Path.Combine(_archive.DirectoryPath, "packets"))
		{
			Enabled = _s.DebugPacketLog
		};
		_engine.AttachPacketRecorder(_packetRecorder);
#endif
		Skins.Apply(_s.Skin, _vm);
		InitializeComponent();
		DataContext = _vm;
		LockBtn.IsChecked = _s.LockPosition;
		HudLockBtn.IsChecked = _s.LockPosition;
		TransparentModeBtn.IsChecked = _s.TransparentMode;
		_vm.PanelAlpha = _s.PanelAlpha;
		_vm.SetRowSize(_s.RowSize);
		_vm.CompactNumbers = _s.CompactNumbers;
		_vm.Mode = _s.GetMeterMode();
		_vm.MaximumVisibleRows = _s.MaximumVisibleRows;
		_vm.FitHeightToRows = _s.FitHeightToRows;
		_vm.ShowShare = _s.ShowShare;
		_vm.ShowElyos = _s.ShowFightsElyos;
		_vm.ShowAsmodian = _s.ShowFightsAsmodian;
		_vm.ShowCommon = _s.ShowFightsCommon;
		_vm.ShowElite = _s.ShowFightsElite;
		_vm.ShowBoss = _s.ShowFightsBoss;
		_vm.RefilterEncounters();
		RestoreRect();
		ApplyScale(_s.AppScale, resize: false);
		ApplyTransparentMode(_s.TransparentMode);
		UpdateHudModeText();
		ApplyHeightFit();
		_refresh.Interval = TimeSpan.FromMilliseconds(_s.RefreshMs, 0L);
		_refresh.Tick += (object? _, EventArgs _) =>
		{
			MeterSnapshot snap = _engine.Snapshot;
			_vm.Update(snap);
			_dropWin?.Refresh(snap);
			int count = _vm.Actors.Count;
			int num = ((count > 300) ? Math.Max(_s.RefreshMs, 400) : ((count > 150) ? Math.Max(_s.RefreshMs, 250) : _s.RefreshMs));
			if (_refresh.Interval.TotalMilliseconds != (double)num)
			{
				_refresh.Interval = TimeSpan.FromMilliseconds(num, 0L);
			}
			uint cur = _engine.CurrentClientPid;
			if (cur != 0 && snap.SelfAuthoritative && snap.SelfName.Length > 0 && snap.SelfName != MeterMeasure.Text("You"))
			{
				foreach (uint item in (from kv in _clientNames
					where kv.Key != cur && kv.Value == snap.SelfName
					select kv.Key).ToList())
				{
					_clientNames.Remove(item);
				}
				_clientNames[cur] = snap.SelfName;
			}
		};
		_topmost.Tick += (object? _, EventArgs _) =>
		{
			ForceTopmost();
			_dropWin?.ReassertTopmost();
			_enemiesWin?.ReassertTopmost();
			App.ReassertOpenPopupsTopmost();
			UpdateClients();
		};
		_saveDebounce.Tick += (object? _, EventArgs _) =>
		{
			_saveDebounce.Stop();
			PersistRect();
		};
		_toast.Tick += (object? _, EventArgs _) =>
		{
			_toast.Stop();
			_vm.ClearToast();
		};
		SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			if (!_collapsed)
			{
				_vm.SetWidth(ActualWidth / _scaleApplied);
			}
			QueueSave();
		};
		AuxiliaryActions.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			QueueMinimumHeight();
		};
		StatusMessage.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			QueueMinimumHeight();
		};
		ToastMessage.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			QueueMinimumHeight();
		};
		StateChanged += (object? _, EventArgs _) =>
		{
			if (WindowState == WindowState.Maximized)
			{
				WindowState = WindowState.Normal;
			}
			else if (WindowState == WindowState.Normal)
			{
				ForceTopmost();
			}
		};
		LocationChanged += (object? _, EventArgs _) =>
		{
			QueueSave();
		};
		PreviewMouseWheel += OnPreviewMouseWheel;
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0010: Invalid comparison between Unknown and I4
			if ((int)e.Key == 49 && (int)Keyboard.Modifiers == 2)
			{
				OpenSessionsHistory();
				e.Handled = true;
			}
		};
		_vm.SetWidth(Width / _scaleApplied);
		PickFight(-1L);
		_vm.Update(_engine.Snapshot);
		UpdateClients();
		_engine.Notified += (Notification n) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnNotified(n);
			}), Array.Empty<object>());
		};
		_engine.InstanceEnemiesChanged += (string mapName, IReadOnlyList<InstanceEnemy> enemies) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnInstanceEnemiesChanged(mapName, enemies);
			}), Array.Empty<object>());
		};
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_hwnd = new WindowInteropHelper(this).Handle;
		_src = HwndSource.FromHwnd(_hwnd);
		_src?.AddHook(WndProc);
		Win32.NoSnapMaximize(_hwnd);
		_ctPoll.Tick += (object? _, EventArgs _) =>
		{
			CtPollTick();
		};
		ApplyClickThrough(_s.ClickThrough);
		ForceTopmost();
		_topmost.Start();
		_refresh.Start();
		_tray = new TrayIcon(_hwnd, UiMessages.Get("AppName"));
		if (_s.ClickThrough)
		{
			Toast(UiMessages.Get("ClickThroughOn"));
		}
	}

	private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		switch (msg)
		{
		case 132:
			if (!_s.LockPosition && !_collapsed)
			{
				long num2 = ((IntPtr)lParam).ToInt64();
				int num3 = (short)(num2 & 0xFFFF);
				int num4 = (short)((num2 >> 16) & 0xFFFF);
				Point val;
				try
				{
					val = PointFromScreen(new Point((double)num3, (double)num4));
				}
				catch
				{
					break;
				}
				bool flag = val.X <= 6.0;
				bool flag2 = val.X >= ActualWidth - 6.0;
				bool flag3 = val.Y <= 6.0;
				bool flag4 = val.Y >= ActualHeight - 6.0;
				int num5;
				if (flag3 & flag)
				{
					num5 = 13;
				}
				else if (flag3 & flag2)
				{
					num5 = 14;
				}
				else if (flag4 & flag)
				{
					num5 = 16;
				}
				else if (flag4 & flag2)
				{
					num5 = 17;
				}
				else if (flag)
				{
					num5 = 10;
				}
				else if (flag2)
				{
					num5 = 11;
				}
				else
				{
					num5 = (flag3 ? 12 : (flag4 ? 15 : 0));
				}
				if (num5 != 0)
				{
					handled = true;
					return new IntPtr(num5);
				}
			}
			break;
		case 532:
			if ((int)wParam >= 3 && (int)wParam <= 8)
			{
				BeginManualHeightResize();
			}
			break;
		case 562:
			if (_s.FitHeightToRows && !_collapsed)
			{
				((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(ApplyHeightFit), Array.Empty<object>());
			}
			QueueSave();
			break;
		case 1057:
		{
			int num = (int)(((IntPtr)lParam).ToInt64() & 0xFFFF);
			if ((uint)(num - 514) <= 1u)
			{
				ToggleVisible();
				handled = true;
			}
			else if (num == 517)
			{
				TrayMenu();
				handled = true;
			}
			break;
		}
		}
		return IntPtr.Zero;
	}

	private void ForceTopmost()
	{
		if (_hwnd == IntPtr.Zero || !IsVisible || WindowState == WindowState.Minimized)
		{
			return;
		}
		if (Win32.IsScreenCaptureActive())
		{
			Win32.SetWindowPos(_hwnd, Win32.HWND_NOTOPMOST, 0, 0, 0, 0, 19u);
		}
		else
		{
			Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
			App.ReassertOpenPopupsTopmost();
		}
	}

	private void ApplyClickThrough(bool on)
	{
		_s.ClickThrough = on;
		((DependencyObject)ClickThroughBtn).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)on);
		((DependencyObject)HudClickThroughBtn).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)on);
		_settingsWindow?.RefreshValues();
		if (on)
		{
			SetPassthrough(on: true);
			_ctPoll.Start();
		}
		else
		{
			_ctPoll.Stop();
			SetPassthrough(on: false);
		}
	}

	private void SetPassthrough(bool on)
	{
		if (_passthrough != on && _hwnd != IntPtr.Zero)
		{
			_passthrough = on;
			Win32.SetExStyle(_hwnd, 32, on);
		}
	}

	private void CtPollTick()
	{
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0067: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		if (!_s.ClickThrough)
		{
			_ctPoll.Stop();
			return;
		}
		bool flag = false;
		FrameworkElement frameworkElement = (_collapsed ? ((ButtonBase)ExpandBtn) : (_s.TransparentMode ? ((ButtonBase)HudClickThroughBtn) : ((ButtonBase)ClickThroughBtn)));
		if (Win32.GetCursorPos(out var lpPoint) && frameworkElement != null && frameworkElement.IsVisible)
		{
			try
			{
				Point val = frameworkElement.PointToScreen(new Point(0.0, 0.0));
				Point val2 = frameworkElement.PointToScreen(new Point(frameworkElement.ActualWidth, frameworkElement.ActualHeight));
				flag = (double)lpPoint.X >= val.X && (double)lpPoint.X < val2.X && (double)lpPoint.Y >= val.Y && (double)lpPoint.Y < val2.Y;
			}
			catch
			{
				flag = false;
			}
		}
		SetPassthrough(!flag);
	}

	private void ClickThrough_Click(object sender, RoutedEventArgs e)
	{
		ApplyClickThrough(ClickThroughBtn.IsChecked == true);
		_s.Save();
	}

	private void ToggleVisible()
	{
		if (!IsVisible)
		{
			Show();
		}
		if (WindowState == WindowState.Minimized)
		{
			WindowState = WindowState.Normal;
			Activate();
			ForceTopmost();
			return;
		}
		WindowState = WindowState.Minimized;
	}

	private void RestoreRect()
	{
		Width = Math.Max(MinWidth, _s.Width);
		Height = Math.Max(MinHeight, _s.Height);
		bool flag = !double.IsNaN(_s.Left) && !double.IsNaN(_s.Top);
		if (flag)
		{
			double virtualScreenLeft = SystemParameters.VirtualScreenLeft;
			double virtualScreenTop = SystemParameters.VirtualScreenTop;
			double val = virtualScreenLeft + SystemParameters.VirtualScreenWidth;
			double val2 = virtualScreenTop + SystemParameters.VirtualScreenHeight;
			double num = Math.Min(_s.Left + Width, val) - Math.Max(_s.Left, virtualScreenLeft);
			double num2 = Math.Min(_s.Top + Height, val2) - Math.Max(_s.Top, virtualScreenTop);
			flag = num >= 80.0 && num2 >= 40.0;
		}
		if (flag)
		{
			Left = _s.Left;
			Top = _s.Top;
		}
		else
		{
			CenterOnPrimary();
		}
	}

	private void CenterOnPrimary()
	{
		Left = Math.Max(0.0, (SystemParameters.PrimaryScreenWidth - Width) / 2.0);
		Top = Math.Max(0.0, (SystemParameters.PrimaryScreenHeight - Height) / 4.0);
	}

	private void QueueSave()
	{
		_saveDebounce.Stop();
		_saveDebounce.Start();
	}

	private void PersistRect()
	{
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		if (WindowState == WindowState.Normal)
		{
			Rect val = (Rect)(_collapsed ? _expandedRect : new Rect(Left, Top, ActualWidth, ActualHeight));
			_s.Left = val.X;
			_s.Top = val.Y;
			if (_s.TransparentMode)
			{
				_s.TransparentWidth = Math.Max(240.0, val.Width / Math.Max(0.5, _scaleApplied));
				_s.TransparentHeight = Math.Max(90.0, val.Height / Math.Max(0.5, _scaleApplied));
			}
			else
			{
				_s.Width = val.Width;
				if (!_s.FitHeightToRows)
				{
					_s.Height = val.Height;
				}
			}
			_s.PanelAlpha = _vm.PanelAlpha;
			_s.Save();
		}
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (_s.LockPosition || e.ButtonState != MouseButtonState.Pressed)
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

	private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			_vm.PanelAlpha += ((e.Delta > 0) ? 12 : (-12));
			Toast(UiMessages.Format("PanelOpacity0", (int)Math.Round(100.0 * (double)_vm.PanelAlpha / 255.0)));
			QueueSave();
			e.Handled = true;
		}
	}

	private void KdHeader_Click(object sender, MouseButtonEventArgs e)
	{
		_vm.ToggleKdSort();
		e.Handled = true;
	}

	private void DamageMode_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.Damage);
	}

	private void HealMode_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.Healing);
	}

	private void TakenMode_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.DamageTaken);
	}

	private void CcMode_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.Cc);
	}

	private void CcTakenMode_Click(object sender, RoutedEventArgs e)
	{
		SetMode(MeterMode.CcTaken);
	}

	private void SetMode(MeterMode mode)
	{
		_s.SetMeterMode(mode);
		_vm.Mode = mode;
		UpdateHudModeText();
		((DependencyObject)DamageModeButton).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)(mode == MeterMode.Damage));
		((DependencyObject)HealModeButton).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)(mode == MeterMode.Healing));
		((DependencyObject)TakenModeButton).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)(mode == MeterMode.DamageTaken));
		((DependencyObject)CcModeButton).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)(mode == MeterMode.Cc));
		((DependencyObject)CcTakenModeButton).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)(mode == MeterMode.CcTaken));
		_s.Save();
	}

	private void Row_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: ActorRowVm dataContext })
		{
			ShowDetails(dataContext);
			_vm.Update(_engine.Snapshot);
		}
	}

	private static MenuItem Mi(string header, Action click, bool? check = null, bool enabled = true)
	{
		MenuItem menuItem = new MenuItem
		{
			Header = header,
			IsEnabled = enabled
		};
		if (check.HasValue)
		{
			menuItem.IsCheckable = true;
			menuItem.IsChecked = check.Value;
		}
		menuItem.Click += (object _, RoutedEventArgs _) =>
		{
			click();
		};
		return menuItem;
	}

	private void Open(ContextMenu cm, UIElement target)
	{
		if (_s.TransparentMode)
		{
			cm.Style = (Style)FindResource("HudContextMenu");
			cm.VerticalOffset = 3.0;
		}
		cm.PlacementTarget = target;
		cm.Placement = PlacementMode.Bottom;
		cm.StaysOpen = false;
		cm.IsOpen = true;
	}

	private void PickFight(long key)
	{
		if (key >= 1000000)
		{
			_engine.SelectSession((int)(key - 1000000));
			_vm.SelectEncounter(-1);
		}
		else
		{
			_engine.SelectFight((int)key);
			_vm.SelectEncounter((int)key);
		}
	}

	private void EncounterButton_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu menu = new ContextMenu
		{
			MaxHeight = SystemParameters.WorkArea.Height * 0.8
		};
		BuildEncounterMenu(menu);
		((FrameworkElement)sender).ContextMenu = menu;
		Open(menu, (UIElement)sender);
	}

	private void BuildEncounterMenu(ContextMenu menu)
	{
		menu.Items.Clear();
		string currentSessionLabel = string.IsNullOrWhiteSpace(_vm.Last.MapName)
			? UiMessages.Get("AllSession")
			: $"{UiMessages.Get("AllSession")} : {_vm.Last.MapName}";
		menu.Items.Add(Mi(currentSessionLabel, () =>
		{
			SessionTotals_Click(this, new RoutedEventArgs());
		}, _vm.Last.Selection == -1));
		menu.Items.Add(Mi(UiMessages.Get("SavedSessionsButton"), OpenSessionsHistory));
		menu.Items.Add(new Separator());
		MenuItem menuItem = new MenuItem
		{
			Header = UiMessages.Get("SessionTotals")
		};
		foreach (ChoiceVm choice2 in _vm.EncounterChoices.Where((ChoiceVm c) => c.Key < 0 && c.Key != -1))
		{
			menuItem.Items.Add(Mi(choice2.Label, () =>
			{
				PickFight(choice2.Key);
			}, choice2.IsCurrent));
		}
		menu.Items.Add(menuItem);
		MenuItem menuItem2 = new MenuItem
		{
			Header = UiMessages.Get("PastSessions")
		};
		foreach (ChoiceVm choice3 in _vm.EncounterChoices.Where((ChoiceVm c) => c.Key >= 1000000))
		{
			menuItem2.Items.Add(Mi(choice3.Label, () =>
			{
				PickFight(choice3.Key);
			}, choice3.IsCurrent));
		}
		if (menuItem2.Items.Count > 0)
		{
			menu.Items.Add(menuItem2);
		}
	}

	private void FollowFight_Click(object sender, RoutedEventArgs e)
	{
		bool follow = (sender is ToggleButton tb) ? (tb.IsChecked == true) : (FollowFightButton.IsChecked == true);
		if (follow)
		{
			_engine.SelectSession(0);
			PickFight(0L);
		}
		else
		{
			SessionTotals_Click(this, e);
		}
	}

	private void SessionTotals_Click(object sender, RoutedEventArgs e)
	{
		_engine.SelectSession(0);
		PickFight(-1L);
	}

	private void TargetCategories_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu();
		contextMenu.Items.Add(Mi(UiMessages.Get("AllTargets"), () =>
		{
			SetTargetCategories(players: true, monsters: true);
		}));
		MenuItem menuItem = new MenuItem
		{
			Header = UiMessages.Get("Players")
		};
		menuItem.Items.Add(Mi(UiMessages.Get("Players"), () =>
		{
			SetTargetCategories(players: true, monsters: false);
		}));
		menuItem.Items.Add(new Separator());
		menuItem.Items.Add(FilterItem("Elyos", () => _vm.ShowElyos, (bool v) =>
		{
			_s.ShowFightsElyos = (_vm.ShowElyos = v);
		}));
		menuItem.Items.Add(FilterItem("Asmodian", () => _vm.ShowAsmodian, (bool v) =>
		{
			_s.ShowFightsAsmodian = (_vm.ShowAsmodian = v);
		}));
		contextMenu.Items.Add(menuItem);
		MenuItem menuItem2 = new MenuItem
		{
			Header = UiMessages.Get("Monsters")
		};
		menuItem2.Items.Add(Mi(UiMessages.Get("Monsters"), () =>
		{
			SetTargetCategories(players: false, monsters: true);
		}));
		menuItem2.Items.Add(new Separator());
		menuItem2.Items.Add(FilterItem("CommonMobs", () => _vm.ShowCommon, (bool v) =>
		{
			_s.ShowFightsCommon = (_vm.ShowCommon = v);
		}));
		menuItem2.Items.Add(FilterItem("EliteMobs", () => _vm.ShowElite, (bool v) =>
		{
			_s.ShowFightsElite = (_vm.ShowElite = v);
		}));
		menuItem2.Items.Add(FilterItem("Bosses", () => _vm.ShowBoss, (bool v) =>
		{
			_s.ShowFightsBoss = (_vm.ShowBoss = v);
		}));
		contextMenu.Items.Add(menuItem2);
		((FrameworkElement)sender).ContextMenu = contextMenu;
		Open(contextMenu, (UIElement)sender);
	}

	private void SetTargetCategories(bool players, bool monsters)
	{
		_s.ShowFightsElyos = (_vm.ShowElyos = players);
		_s.ShowFightsAsmodian = (_vm.ShowAsmodian = players);
		_s.ShowFightsCommon = (_vm.ShowCommon = monsters);
		_s.ShowFightsElite = (_vm.ShowElite = monsters);
		_s.ShowFightsBoss = (_vm.ShowBoss = monsters);
		_s.Save();
		_vm.RefilterEncounters();
	}

	private MenuItem FilterItem(string key, Func<bool> get, Action<bool> set)
	{
		MenuItem item = new MenuItem
		{
			Header = UiMessages.Get(key),
			IsCheckable = true,
			IsChecked = get(),
			StaysOpenOnClick = true
		};
		item.Click += (object _, RoutedEventArgs _) =>
		{
			set(item.IsChecked);
			_s.Save();
			_vm.RefilterEncounters();
		};
		return item;
	}

	private void TeamKills_Click(object sender, MouseButtonEventArgs e)
	{
		TeamKillsWindow win = TeamKillsWindow.FromLive(_vm.Last, _vm.PanelBrush, _s.AppScale);
		win.Owner = this;
		PlaceBeside(win, win.Width, 300.0);
		win.Show();
	}

	private void BattleFilter_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu();
		int curBattle = _vm.Last.SelectedBattle;
		int curBoss = _vm.Last.SelectedBossEncounter;
		contextMenu.Items.Add(Mi("All fights", () =>
		{
			_engine.SelectBattle(0);
		}, curBattle == 0 && curBoss == 0));
		IReadOnlyList<BossFightSummary> bosses = _vm.Last.BossFights;
		if (bosses.Count > 0)
		{
			contextMenu.Items.Add(new Separator());
			contextMenu.Items.Add(new MenuItem
			{
				Header = "PvE Bosses",
				IsEnabled = false
			});
			foreach (BossFightSummary bf in bosses)
			{
				int encIdx = bf.EncounterIndex;
				string attemptTag = (bf.Attempt > 0) ? $" #{bf.Attempt}" : "";
				string liveTag = bf.IsLive ? " · Live" : "";
				string label = $"★ {bf.Name}{attemptTag} · {Num.Dur(bf.DurationMs)} · {Num.Abbrev(bf.TotalDamage)}{liveTag}";
				contextMenu.Items.Add(Mi(label, () =>
				{
					_engine.SelectBossEncounter(encIdx);
				}, curBoss == encIdx));
			}
		}
		IReadOnlyList<BattleSummary> battles = _vm.Last.Battles;
		if (battles.Count > 0)
		{
			contextMenu.Items.Add(new Separator());
			foreach (BattleSummary b in battles)
			{
				int idx = b.Index;
				string liveTag = b.IsLive ? " · Live" : "";
				string bossTag = (!b.IsPvp && !string.IsNullOrWhiteSpace(b.BossName)) ? $" ({b.BossName})" : "";
				string label = $"Fight {b.Index}{bossTag} · {Num.Dur(b.DurationMs)} · {Num.Abbrev(b.TotalDamage)}{liveTag}";
				contextMenu.Items.Add(Mi(label, () =>
				{
					_engine.SelectBattle(idx);
				}, curBattle == idx && curBoss == 0));
			}
		}
		Open(contextMenu, (UIElement)sender);
	}

	private void ScopeButton_Click(object sender, RoutedEventArgs e)
	{
		MeterSnapshot snapshot = _engine.Snapshot;
		ContextMenu contextMenu = new ContextMenu();
		contextMenu.Items.Add(Mi(UiMessages.Get("Everyone"), () =>
		{
			SetScope(0, UiMessages.Get("Everyone"));
		}, snapshot.MemberScope == 0));
		contextMenu.Items.Add(Mi(UiMessages.Get("Alliance"), () =>
		{
			SetScope(1, UiMessages.Get("Alliance"));
		}, snapshot.MemberScope == 1));
		contextMenu.Items.Add(Mi(UiMessages.Get("Party"), () =>
		{
			SetScope(2, UiMessages.Get("Party"));
		}, snapshot.MemberScope == 2));
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(Mi(UiMessages.Get("Elyos"), () =>
		{
			SetScope(3, UiMessages.Get("Elyos"));
		}, snapshot.MemberScope == 3));
		contextMenu.Items.Add(Mi(UiMessages.Get("Asmodian"), () =>
		{
			SetScope(4, UiMessages.Get("Asmodian"));
		}, snapshot.MemberScope == 4));
		Open(contextMenu, (UIElement)sender);
	}

	private void ClassFilter_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu();
		PlayerClass? classFilter = _engine.Snapshot.ClassFilter;
		contextMenu.Items.Add(Mi(UiMessages.Get("AllClasses"), () =>
		{
			SetClassFilter(null);
		}, !classFilter.HasValue));
		contextMenu.Items.Add(new Separator());
		PlayerClass[] ascended = PlayerClasses.Ascended;
		foreach (PlayerClass c in ascended)
		{
			MenuItem menuItem = Mi(UiMessages.ClassName(c), () =>
			{
				SetClassFilter(c);
			}, classFilter == c);
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new Image
			{
				Source = ActorRowVm.IconFor(c),
				Width = 16.0,
				Height = 16.0,
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0)
			});
			stackPanel.Children.Add(new TextBlock
			{
				Text = UiMessages.ClassName(c),
				VerticalAlignment = VerticalAlignment.Center
			});
			menuItem.Header = stackPanel;
			menuItem.Tag = c;
			AutomationProperties.SetName((DependencyObject)(object)menuItem, UiMessages.ClassName(c));
			contextMenu.Items.Add(menuItem);
		}
		Open(contextMenu, (UIElement)sender);
	}

	private void SetClassFilter(PlayerClass? playerClass)
	{
		_engine.SetClassFilter(playerClass);
		_vm.Update(_engine.Snapshot);
	}

	private void SetScope(int scope, string label)
	{
		_engine.SetMemberScope(scope);
		_vm.ScopeLabel = label;
		_vm.Update(_engine.Snapshot);
	}

	private string LabelFor(in GameClient c)
	{
		if (!_clientNames.TryGetValue(c.Pid, out string value) || string.IsNullOrWhiteSpace(value))
		{
			return UiMessages.Format("Symbol77", c.Label, c.Pid);
		}
		return value;
	}

	private void UpdateClients()
	{
		_clients = ClientDiscovery.Find();
		PeekClientNames();
		_vm.ClientHint = ((_clients.Count > 0 && _clients.All((GameClient gameClient) => !gameClient.HasRing)) ? UiMessages.Get("AionIsRunningButThisClientIsNotPatched") : "");
		if (_clients.Count >= 2)
		{
			GameClient c = _clients.FirstOrDefault((GameClient gameClient) => gameClient.Pid == _engine.CurrentClientPid);
			_vm.ClientLabel = ((c.Pid != 0) ? LabelFor(in c) : UiMessages.Get("PickClient"));
			_vm.ShowClientPicker = true;
			return;
		}
		_vm.ShowClientPicker = false;
		GameClient c2 = _clients.FirstOrDefault((GameClient gameClient) => gameClient.HasRing);
		if (c2.Pid != 0)
		{
			if (_engine.CurrentClientPid != c2.Pid)
			{
				_engine.SelectClient(c2.Pid);
			}
			_vm.ClientLabel = LabelFor(in c2);
		}
	}

	private void PeekClientNames()
	{
		foreach (GameClient client in _clients)
		{
			if (!client.HasRing || client.Pid == _engine.CurrentClientPid || _clientNames.ContainsKey(client.Pid) || _peeking.Contains(client.Pid) || (_peekTried.TryGetValue(client.Pid, out var value) && (DateTime.UtcNow - value).TotalSeconds < 15.0))
			{
				continue;
			}
			uint pid = client.Pid;
			_peeking.Add(pid);
			_peekTried[pid] = DateTime.UtcNow;
			Task.Run(() => ClientPeek.CharacterName(pid, Payload.VerifyClientModule)).ContinueWith((Task<string> t) => ((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				_peeking.Remove(pid);
				if (t.Status == TaskStatus.RanToCompletion)
				{
					string result = t.Result;
					if (result != null && result.Length > 0)
					{
						_clientNames[pid] = result;
						UpdateClients();
					}
				}
			}), Array.Empty<object>()));
		}
	}

	private void ClientButton_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu();
		if (sender == HudClientBtn)
		{
			contextMenu.Style = (Style)FindResource("HudContextMenu");
			contextMenu.VerticalOffset = 3.0;
		}
		foreach (GameClient client2 in _clients)
		{
			GameClient client = client2;
			contextMenu.Items.Add(Mi(LabelFor(in client), () =>
			{
				_engine.SelectClient(client.Pid);
				_vm.ClientLabel = LabelFor(in client);
			}, client.Pid == _engine.CurrentClientPid));
		}
		Open(contextMenu, (UIElement)sender);
	}

	private void ShowDetails(ActorRowVm row)
	{
		if (row.Id == 4294901761u)
		{
			return;
		}
		if (_details != null && _detailsId == row.Id)
		{
			_details.Activate();
			return;
		}
		_details?.Close();
		DetailsWindow w = new DetailsWindow(row, _vm.PanelBrush, _s.AppScale)
		{
			Owner = (IsVisible ? this : null)
		};
		_details = w;
		_detailsId = row.Id;
		_engine.SetSkillFocus(row.Id);
		w.Closed += (object? _, EventArgs _) =>
		{
			if (_details == w)
			{
				_details = null;
				_detailsId = 0u;
				_engine.SetSkillFocus(0u);
			}
		};
		PlaceBeside(w, w.Width, w.MinHeight);
		w.Show();
		w.UpdateLayout();
		PlaceBeside(w, w.ActualWidth, w.ActualHeight);
	}

	private void Drop_Click(object sender, RoutedEventArgs e)
	{
		if (_dropWin != null)
		{
			_dropWin.Activate();
			return;
		}
		DropWindow w = new DropWindow(_s, _vm.PanelBrush, _s.AppScale, () =>
		{
			_engine.ResetDrop();
		})
		{
			Owner = (IsVisible ? this : null)
		};
		_dropWin = w;
		w.Closed += (object? _, EventArgs _) =>
		{
			if (_dropWin == w)
			{
				_dropWin = null;
			}
		};
		w.Refresh(_engine.Snapshot);
		PlaceBeside(w, w.Width, 150.0 * _s.AppScale);
		w.Show();
		w.UpdateLayout();
		PlaceBeside(w, w.ActualWidth, w.ActualHeight);
	}


	private void Notify_Click(object sender, RoutedEventArgs e)
	{
		if (_notify != null)
		{
			_notify.Activate();
			return;
		}
		NotificationsWindow notificationsWindow = new NotificationsWindow(_s, _vm.PanelBrush, _s.AppScale, PreviewKill, PreviewFeed, MoveToast, () =>
		{
			_killToast?.ApplyMessageLimit();
		});
		SettingsWindow settingsWindow = _settingsWindow;
		NotificationsWindow notificationsWindow2 = notificationsWindow;
		Window owner;
		if (settingsWindow != null && settingsWindow.IsVisible)
		{
			owner = _settingsWindow;
		}
		else
		{
			owner = (IsVisible ? this : null);
		}
		notificationsWindow2.Owner = owner;
		NotificationsWindow w = notificationsWindow;
		_notify = w;
		w.Closed += (object? _, EventArgs _) =>
		{
			if (_notify == w)
			{
				_notify = null;
			}
		};
		PlaceBeside(w, w.Width, 300.0 * _s.AppScale);
		w.Show();
		w.UpdateLayout();
		PlaceBeside(w, w.ActualWidth, w.ActualHeight);
	}

	private void PlaceBeside(Window w, double width, double height)
	{
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		double num = 0.0;
		double val = 0.0;
		Rect workArea = SystemParameters.WorkArea;
		double num2 = workArea.Right;
		workArea = SystemParameters.WorkArea;
		double num3 = workArea.Bottom;
		try
		{
			nint num4 = Win32.MonitorFromWindow(_hwnd, 2u);
			Win32.MONITORINFO lpmi = new Win32.MONITORINFO
			{
				cbSize = Marshal.SizeOf<Win32.MONITORINFO>()
			};
			if (num4 != IntPtr.Zero && Win32.GetMonitorInfoW(num4, ref lpmi))
			{
				DpiScale dpi = VisualTreeHelper.GetDpi(this);
				num = (double)lpmi.rcWork.Left / dpi.DpiScaleX;
				val = (double)lpmi.rcWork.Top / dpi.DpiScaleY;
				num2 = (double)lpmi.rcWork.Right / dpi.DpiScaleX;
				num3 = (double)lpmi.rcWork.Bottom / dpi.DpiScaleY;
			}
		}
		catch
		{
		}
		double num5 = Left + Width + 8.0;
		if (num5 + width > num2)
		{
			num5 = Left - width - 8.0;
		}
		if (num5 < num)
		{
			num5 = Math.Max(num, num2 - width);
		}
		w.Left = num5;
		w.Top = Math.Max(val, Math.Min(Top, num3 - height));
	}

	private void MoveToast()
	{
		KillToast().EnterPositioning();
	}

	private KillToastWindow KillToast()
	{
		if (_killToast == null)
		{
			_killToast = new KillToastWindow(this, _s);
			_killToast.Closed += (object? _, EventArgs _) =>
			{
				_killToast = null;
			};
		}
		return _killToast;
	}

	private void PreviewKill()
	{
		var (me, myClass) = SelfLine();
		KillToast().ShowKill(me, myClass, UiMessages.Get("Someone"), PlayerClass.Sorcerer, 3);
		KillToast().ShowAp(1157);
	}

	private (string Name, PlayerClass Class) SelfLine()
	{
		MeterSnapshot snapshot = _engine.Snapshot;
		return (Name: (snapshot.SelfName.Length > 0) ? snapshot.SelfName : MeterMeasure.Text("You"), Class: snapshot.SelfClass);
	}

	private void PreviewFeed()
	{
		KillToast().ShowFeed(UiMessages.Get("Somebody"), PlayerClass.Gladiator, UiMessages.Get("Someone"), PlayerClass.Ranger, enemyDied: true);
	}

	private void OnInstanceEnemiesChanged(string mapName, IReadOnlyList<InstanceEnemy> enemies)
	{
		if (enemies.Count == 0)
		{
			_enemiesDismissed = false;
			if (_enemiesWin != null)
			{
				_enemiesWin.Close();
				_enemiesWin = null;
			}
			return;
		}
		if (!_s.ShowInstanceEnemiesPopup || _enemiesDismissed)
		{
			return;
		}
		if (_enemiesWin == null)
		{
			_enemiesWin = new InstanceEnemiesWindow(_vm.PanelBrush, _s.AppScale)
			{
				Owner = this
			};
			_enemiesWin.DismissedByUser += () =>
			{
				_enemiesDismissed = true;
			};
			_enemiesWin.Closed += (object? _, EventArgs _) =>
			{
				_enemiesWin = null;
			};
			PlaceBeside(_enemiesWin, _enemiesWin.Width, 240.0);
			_enemiesWin.UpdateEnemies(mapName, enemies);
			_enemiesWin.Show();
			_enemiesWin.ReassertTopmost();
		}
		else
		{
			_enemiesWin.UpdatePanel(_vm.PanelBrush);
			_enemiesWin.UpdateEnemies(mapName, enemies);
		}
	}

	private void OnNotified(Notification n)
	{
		if (!_s.ShowKillApPopups)
		{
			return;
		}
		switch (n.Kind)
		{
		case NotificationKind.Kill:
			if (_s.NotifyKillText)
			{
				KillToast().ShowKill((n.Other.Length > 0) ? n.Other : MeterMeasure.Text("You"), n.OtherClass, n.Name, n.Class, n.Value);
			}
			break;
		case NotificationKind.Duel:
		{
			DuelOutcome outcome = (DuelOutcome)n.Value;
			if (_s.NotifyKillText)
			{
				KillToast().ShowDuel((n.Other.Length > 0) ? n.Other : MeterMeasure.Text("You"), n.OtherClass, n.Name, n.Class, outcome);
			}
			break;
		}
		case NotificationKind.KillFeed:
			if (_s.NotifyKillFeed)
			{
				KillToast().ShowFeed(n.Other, n.OtherClass, n.Name, n.Class, n.Value == 1);
			}
			break;
		case NotificationKind.ApGain:
			if (_s.NotifyKillText)
			{
				KillToast().ShowAp(n.Value);
			}
			break;
		case NotificationKind.Death:
		case NotificationKind.ApLoss:
		case NotificationKind.Proc:
			break;
		}
	}

	private void CopyMenu_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu();
		ChatStyle[] values = Enum.GetValues<ChatStyle>();
		foreach (ChatStyle chatStyle in values)
		{
			if (!_vm.DamageMode && chatStyle == ChatStyle.Kills)
			{
				continue;
			}
			ChatStyle v = chatStyle;
			if (v == ChatStyle.Kills)
			{
				MenuItem menuItem = new MenuItem
				{
					Header = Describe(v)
				};
				AddKdChoices(menuItem, _vm.BuildExportFight(Options()));
				contextMenu.Items.Add(menuItem);
			}
			else
			{
				contextMenu.Items.Add(Mi(Describe(v), () =>
				{
					CopyAsync(v);
				}, CurrentStyle() == v));
			}
		}
		Open(contextMenu, (UIElement)sender);
	}

	private void AddKdChoices(ItemsControl host, ExportFight fight)
	{
		host.Items.Add(Mi(UiMessages.Format("All0", Board(null)), () =>
		{
			CopyAsync(ChatStyle.Kills);
		}));
		host.Items.Add(new Separator());
		host.Items.Add(Mi(UiMessages.Format("Asmodian0", Board((byte)1)), () =>
		{
			MainWindow mainWindow = this;
			byte? race = (byte)1;
			mainWindow.CopyAsync(ChatStyle.Kills, null, race);
		}));
		host.Items.Add(Mi(UiMessages.Format("Elyos0", Board(0)), () =>
		{
			MainWindow mainWindow = this;
			byte? race = 0;
			mainWindow.CopyAsync(ChatStyle.Kills, null, race);
		}));
		int Board(byte? race)
		{
			return Enumerable.Count(fight.Actors, (ExportActor a) => (a.Kills > 0 || a.Deaths > 0) && (!race.HasValue || a.Race == race));
		}
	}

	private void Settings_Click(object sender, RoutedEventArgs e)
	{
		if (_settingsWindow != null)
		{
			_settingsWindow.Activate();
			return;
		}
		_settingsWindow = new SettingsWindow(_s, _vm, _s.AppScale, new SettingsActions(SetRowSize, SetAppScale, (int alpha) =>
		{
			_s.PanelAlpha = alpha;
			_vm.PanelAlpha = alpha;
			_s.Save();
		}, SetNumbers, SetSkin, SetPositionLock, (bool value) =>
		{
			ApplyClickThrough(value);
			_s.Save();
		}, ResetPosition, NewFight, () =>
		{
			NewSession_Click(this, new RoutedEventArgs());
		}, ResetMeter, AllowClientSetup ? new Action(OpenSetup) : null, ShowAbout, SetHeightFit, SetVisibleRows, () =>
		{
			Notify_Click(this, new RoutedEventArgs());
		}, (bool on) =>
		{
			_s.ShowKillApPopups = on;
			if (!on && _killToast != null)
			{
				_killToast.Close();
				_killToast = null;
			}
			_s.Save();
		}, (bool on) =>
		{
			_s.ShowInstanceEnemiesPopup = on;
			if (!on && _enemiesWin != null)
			{
				_enemiesWin.Close();
				_enemiesWin = null;
			}
			_s.Save();
		}, (bool on) =>
		{
			_s.AutoNewSessionOnMapChange = on;
			_engine.SetAutoNewSessionOnMapChange(on);
			_s.Save();
		}, (bool on) =>
		{
			_s.IgnoreDamageItems = on;
			_engine.SetIgnoreDamageItems(on);
			_s.Save();
		}, (bool on) =>
		{
			_s.PvpSessionsOnly = on;
			_engine.SetPvpSessionsOnly(on);
			_s.Save();
		}, (bool on) =>
		{
			_s.SaveInstanceSessionsOnly = on;
			_engine.SetSaveInstanceSessionsOnly(on);
			_s.Save();
		}, (double mult) =>
		{
			double clamped = PvpOutcomeDetector.ClampMultiplier(mult);
			_s.ApMultiplier = clamped;
			_engine.SetApMultiplier(clamped);
			if (_archive != null)
			{
				_archive.FallbackApMultiplier = clamped;
			}
			_s.Save();
		}, OpenSessionsHistory, (string hex) =>
		{
			_s.FriendlyColor = TeamColors.Normalize(hex, TeamColors.DefaultFriendly);
			TeamColors.Apply(_s.FriendlyColor, _s.EnemyColor);
			_s.Save();
		}, (string hex) =>
		{
			_s.EnemyColor = TeamColors.Normalize(hex, TeamColors.DefaultEnemy);
			TeamColors.Apply(_s.FriendlyColor, _s.EnemyColor);
			_s.Save();
		})
#if !PUBLIC_RELEASE
		, (bool on) =>
		{
			_s.DebugPacketLog = on;
			_packetRecorder.Enabled = on;
			_s.Save();
		}
#endif
		)
		{
			Owner = this
		};
		_settingsWindow.Closed += (object? _, EventArgs _) =>
		{
			_settingsWindow = null;
		};
		PlaceBeside(_settingsWindow, _settingsWindow.Width, _settingsWindow.Height);
		_settingsWindow.Show();
	}

	private void SessionsHistory_Click(object sender, RoutedEventArgs e)
	{
		OpenSessionsHistory();
	}

	private void OpenSessionsHistory()
	{
		if (_sessionsWindow != null)
		{
			if (_sessionsWindow.WindowState == WindowState.Minimized)
			{
				_sessionsWindow.WindowState = WindowState.Normal;
			}
			_sessionsWindow.Activate();
			return;
		}
		_sessionsWindow = new SessionsWindow(_archive, _s, _vm.PanelBrush)
		{
			Owner = this
		};
		_sessionsWindow.Closed += (object? _, EventArgs _) =>
		{
			_sessionsWindow = null;
		};
		_sessionsWindow.Show();
	}

	private void Lock_Click(object sender, RoutedEventArgs e)
	{
		SetPositionLock(LockBtn.IsChecked == true);
	}

	private void SetPositionLock(bool value)
	{
		_s.LockPosition = value;
		LockBtn.IsChecked = value;
		HudLockBtn.IsChecked = value;
		_settingsWindow?.RefreshValues();
		_s.Save();
	}

	private int _lastDummySeconds = 60;

	private void StartDummyParse(int seconds)
	{
		_lastDummySeconds = seconds;
		SetMode(MeterMode.Damage);
		_vm.ResetDummySaveActions();
		_engine.StartTrainingDummy(seconds);
		int mins = Math.Max(1, seconds / 60);
		Toast($"Training Dummy armed ({mins}m) — hit the dummy to start!");
	}

	private void TrainingDummy_Click(object sender, RoutedEventArgs e)
	{
		ToggleButton anchor = (sender as ToggleButton) ?? TrainingDummyBtn;
		// Keep toggle state synced to actual engine state while opening the duration menu
		((DependencyObject)anchor).SetCurrentValue(ToggleButton.IsCheckedProperty, (object)_vm.IsDummyMode);
		ContextMenu cm = new ContextMenu
		{
			PlacementTarget = anchor,
			Placement = (anchor == HudTrainingDummyBtn) ? PlacementMode.Bottom : PlacementMode.Top
		};
		if (anchor == HudTrainingDummyBtn)
		{
			cm.Style = (Style)FindResource("HudContextMenu");
			cm.VerticalOffset = 3.0;
		}
		AddDuration("Training Dummy — 1 min", 60);
		AddDuration("Training Dummy — 3 min", 180);
		AddDuration("Training Dummy — 5 min", 300);
		if (_vm.IsDummyMode)
		{
			cm.Items.Add(new Separator());
			MenuItem restartMi = new MenuItem { Header = $"Restart ({Math.Max(1, _lastDummySeconds / 60)} min)" };
			restartMi.Click += (object _, RoutedEventArgs _) => StartDummyParse(_lastDummySeconds);
			cm.Items.Add(restartMi);

			MenuItem stopMi = new MenuItem { Header = "Exit Training Dummy" };
			stopMi.Click += (object _, RoutedEventArgs _) =>
			{
				_engine.StopTrainingDummy();
				Toast("Training Dummy mode exited.");
			};
			cm.Items.Add(stopMi);
		}
		cm.IsOpen = true;

		void AddDuration(string label, int sec)
		{
			MenuItem mi = new MenuItem
			{
				Header = label,
				IsCheckable = true,
				IsChecked = (_vm.IsDummyMode && _vm.Last.DummyTargetMs == sec * 1000L)
			};
			mi.Click += (object _, RoutedEventArgs _) => StartDummyParse(sec);
			cm.Items.Add(mi);
		}
	}

	private void DummySave_Click(object sender, RoutedEventArgs e)
	{
		SavedSessionRecord? dummyRec = _engine.LastDummySessionRecord;
		if (dummyRec != null)
		{
			_archive.Save(dummyRec);
			_vm.DismissDummySaveActions();
			Toast("Training Dummy session saved!");
		}
		else
		{
			_vm.DismissDummySaveActions();
		}
	}

	private void DummyDiscard_Click(object sender, RoutedEventArgs e)
	{
		_vm.DismissDummySaveActions();
		Toast("Training Dummy session discarded.");
	}

	private void DummyRestart_Click(object sender, RoutedEventArgs e)
	{
		StartDummyParse(_lastDummySeconds);
	}

	private void DummyStop_Click(object sender, RoutedEventArgs e)
	{
		_engine.StopTrainingDummy();
		Toast("Training Dummy mode exited.");
	}

	private void TransparentMode_Click(object sender, RoutedEventArgs e)
	{
		SetTransparentMode(TransparentModeBtn.IsChecked == true);
	}

	private void HudTransparent_Click(object sender, RoutedEventArgs e)
	{
		SetTransparentMode(false);
	}

	private void HudLock_Click(object sender, RoutedEventArgs e)
	{
		SetPositionLock(HudLockBtn.IsChecked == true);
	}

	private void HudClickThrough_Click(object sender, RoutedEventArgs e)
	{
		ApplyClickThrough(HudClickThroughBtn.IsChecked == true);
		_s.Save();
	}

	private void HudMode_Click(object sender, RoutedEventArgs e)
	{
		MeterMode next = _vm.Mode switch
		{
			MeterMode.Damage => MeterMode.Healing,
			MeterMode.Healing => MeterMode.DamageTaken,
			MeterMode.DamageTaken => MeterMode.Cc,
			MeterMode.Cc => MeterMode.CcTaken,
			_ => MeterMode.Damage,
		};
		SetMode(next);
	}

	private void UpdateHudModeText()
	{
		HudModeText.Text = _vm.Mode switch
		{
			MeterMode.Healing => "HEAL",
			MeterMode.DamageTaken => "TAKEN",
			MeterMode.Cc => "CC",
			MeterMode.CcTaken => "CC T",
			_ => "DMG",
		};
	}

	private Rect GetCurrentMonitorWorkArea()
	{
		Rect work = SystemParameters.WorkArea;
		try
		{
			if (_hwnd != IntPtr.Zero)
			{
				nint mon = Win32.MonitorFromWindow(_hwnd, 2u);
				Win32.MONITORINFO lpmi = new Win32.MONITORINFO
				{
					cbSize = Marshal.SizeOf<Win32.MONITORINFO>()
				};
				if (mon != IntPtr.Zero && Win32.GetMonitorInfoW(mon, ref lpmi))
				{
					DpiScale dpi = VisualTreeHelper.GetDpi(this);
					double left = (double)lpmi.rcWork.Left / dpi.DpiScaleX;
					double top = (double)lpmi.rcWork.Top / dpi.DpiScaleY;
					double right = (double)lpmi.rcWork.Right / dpi.DpiScaleX;
					double bottom = (double)lpmi.rcWork.Bottom / dpi.DpiScaleY;
					return new Rect(left, top, Math.Max(1.0, right - left), Math.Max(1.0, bottom - top));
				}
			}
		}
		catch
		{
		}
		return work;
	}

	private void SetTransparentMode(bool on)
	{
		if (on && !_s.TransparentMode && WindowState == WindowState.Normal && !_collapsed && ActualWidth > 100.0)
		{
			_s.Width = ActualWidth;
			if (!_s.FitHeightToRows && ActualHeight > 100.0)
			{
				_s.Height = ActualHeight;
			}
		}
		else if (!on && _s.TransparentMode && WindowState == WindowState.Normal && !_collapsed && ActualWidth > 100.0)
		{
			_s.TransparentWidth = Math.Max(240.0, ActualWidth / Math.Max(0.5, _scaleApplied));
			if (ActualHeight > 80.0)
			{
				_s.TransparentHeight = Math.Max(90.0, ActualHeight / Math.Max(0.5, _scaleApplied));
			}
		}
		bool canClamp = IsLoaded && WindowState == WindowState.Normal;
		double oldLeft = Left;
		double oldW = (ActualWidth > 0.0) ? ActualWidth : Width;
		Rect work = canClamp ? GetCurrentMonitorWorkArea() : Rect.Empty;
		bool anchorRight = canClamp && !double.IsNaN(oldW) && (work.Right - (oldLeft + oldW)) < (oldLeft - work.Left);
		_s.TransparentMode = on;
		ApplyTransparentMode(on);
		if (canClamp)
		{
			double newW = (!double.IsNaN(Width) && Width > 0.0) ? Width : ActualWidth;
			double newH = (!double.IsNaN(Height) && Height > 0.0) ? Height : (ActualHeight > 0.0 ? ActualHeight : MinHeight);
			double targetLeft = anchorRight ? (oldLeft + oldW - newW) : oldLeft;
			Left = Math.Max(work.Left, Math.Min(targetLeft, Math.Max(work.Left, work.Right - newW)));
			Top = Math.Max(work.Top, Math.Min(Top, Math.Max(work.Top, work.Bottom - newH)));
			_s.Left = Left;
			_s.Top = Top;
		}
		_s.Save();
	}

	private void ApplyTransparentMode(bool on)
	{
		_vm.SetTransparentMode(on);
		TransparentModeBtn.IsChecked = on;
		HudTransparentBtn.IsChecked = on;
		HudLockBtn.IsChecked = _s.LockPosition;
		HudClickThroughBtn.IsChecked = _s.ClickThrough;

		Visibility normalVis = on ? Visibility.Collapsed : Visibility.Visible;
		Visibility hudVis = on ? Visibility.Visible : Visibility.Collapsed;

		HeaderBar.Visibility = normalVis;
		TitleBar.Visibility = normalVis;
		TabsBar.Visibility = normalVis;
		ColumnHeadersBar.Visibility = normalVis;
		ActorViewport.Visibility = normalVis;
		SummaryBar.Visibility = normalVis;
		FooterActions.Visibility = normalVis;

		HudHeader.Visibility = hudVis;
		HudActorViewport.Visibility = hudVis;

		if (on)
		{
			Root.Background = Brushes.Transparent;
			Root.BorderThickness = new Thickness(0.0);
			EmptyOverlayPanel.Visibility = Visibility.Collapsed;
			MinWidth = 240.0 * _scaleApplied;
			MinHeight = 90.0 * _scaleApplied;
			double hudW = (_s.TransparentWidth >= 220.0 ? _s.TransparentWidth : 320.0) * _scaleApplied;
			double hudH = (_s.TransparentHeight >= 90.0 ? _s.TransparentHeight : 232.0) * _scaleApplied;
			Width = Math.Max(MinWidth, hudW);
			MaxHeight = double.PositiveInfinity;
			SizeToContent = SizeToContent.Manual;
			Height = Math.Max(MinHeight, hudH);
		}
		else
		{
			Root.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("PanelBrush"));
			Root.BorderThickness = new Thickness(1.0);
			EmptyOverlayPanel.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsEmpty")
			{
				Converter = (System.Windows.Data.IValueConverter)FindResource("BoolHide")
			});
			MinWidth = OverlayLayout.MinimumWidth * _scaleApplied;
			MinHeight = ExpandedMinimumHeight(_scaleApplied);
			Width = Math.Max(MinWidth, _s.Width);
		}
		UpdateHudModeText();
		if (!on)
		{
			ApplyHeightFit();
		}
	}

	private void SetSkin(string name)
	{
		_s.Skin = Skins.Normalize(name);
		_s.Save();
		Skins.Apply(_s.Skin, _vm);
	}

	internal void EnableUpdates()
	{
		Task.Run(() =>
		{
			UpdateFiles.CleanupCompleted(UpdateHandoff.CacheRoot);
		});
		AttachUpdates(new UpdateController());
		_updates.StartAutomaticChecks();
	}

	internal void AttachUpdates(UpdateController updates)
	{
		_updates = updates;
		updates.Changed += UpdateIndicator;
		UpdateIndicator();
	}

	private void UpdateIndicator()
	{
		bool hasUpdate = _updates?.Available != null;
		UpdateAvailableButton.Visibility = hasUpdate ? Visibility.Visible : Visibility.Collapsed;
		if (hasUpdate)
		{
			UpdateAvailableButton.ToolTip = UiMessages.Format("UpdateAvailableVersion", _updates!.Available!.Payload.Version);
		}
	}

	private void Updates_Click(object sender, RoutedEventArgs e)
	{
		ShowUpdates();
	}

	private void ShowUpdates()
	{
		if (_updates == null)
		{
			return;
		}
		if (_updatesWindow != null)
		{
			_updatesWindow.Activate();
			return;
		}
		_updatesWindow = new UpdatesWindow(_updates, _vm.PanelBrush, _s.AppScale, Close)
		{
			Owner = this
		};
		_updatesWindow.Closed += (object? _, EventArgs _) =>
		{
			_updatesWindow = null;
		};
		_updatesWindow.Show();
	}

	private void ShowAbout()
	{
		if (_about != null)
		{
			_about.Activate();
			return;
		}
		TextBlock textBlock = new TextBlock
		{
			Text = UiMessages.Get("AppName"),
			FontSize = 30.0,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.FontFamilyProperty, "TitleFont");
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
		TextBlock textBlock2 = new TextBlock
		{
			Text = UiMessages.Get("AboutDescription"),
			FontSize = 11.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
		Border border = new Border
		{
			Height = 1.0,
			Margin = new Thickness(20.0, 12.0, 20.0, 12.0)
		};
		border.SetResourceReference(Border.BackgroundProperty, "HeaderLine");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0, 18.0, 24.0, 16.0)
		};
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		stackPanel.Children.Add(border);
		TextBlock textBlock3 = new TextBlock();
		textBlock3.Text = UiMessages.Format("ApplicationVersion", AppVersion.Current);
		textBlock3.FontSize = 12.0;
		textBlock3.HorizontalAlignment = HorizontalAlignment.Center;
		textBlock3.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		textBlock3.Style = (Style)FindResource("NumberText");
		TextBlock textBlock4 = textBlock3;
		textBlock4.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
		stackPanel.Children.Add(textBlock4);
		Button button = new Button
		{
			Content = UiMessages.Get("UpdateCheck"),
			Style = (Style)FindResource("ChipBtn"),
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0),
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0),
			IsEnabled = (_updates != null)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			ShowUpdates();
		};
		stackPanel.Children.Add(button);
		Border border2 = new Border
		{
			CornerRadius = (CornerRadius)FindResource("PanelRadius"),
			BorderThickness = new Thickness(1.0),
			Background = _vm.PanelBrush,
			Child = stackPanel
		};
		border2.SetResourceReference(Border.BorderBrushProperty, "PanelEdge");
		border2.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
		double appScale = _s.AppScale;
		if (Math.Abs(appScale - 1.0) > 0.001)
		{
			border2.LayoutTransform = new ScaleTransform(appScale, appScale);
			TextOptions.SetTextFormattingMode((DependencyObject)(object)border2, (TextFormattingMode)0);
		}
		Window w = new Window
		{
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			Topmost = true,
			ResizeMode = ResizeMode.NoResize,
			SizeToContent = SizeToContent.WidthAndHeight,
			Title = UiMessages.Get("AboutTitle"),
			Owner = (IsVisible ? this : null),
			WindowStartupLocation = ((Owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner),
			Content = border2
		};
		_about = w;
		bool closing = false;
		w.Closed += (object? _, EventArgs _) =>
		{
			if (_about == w)
			{
				_about = null;
			}
		};
		w.MouseLeftButtonDown += (object _, MouseButtonEventArgs _) =>
		{
			CloseOnce();
		};
		w.KeyDown += (object _, KeyEventArgs ke) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)ke.Key == 13)
			{
				CloseOnce();
			}
		};
		w.Deactivated += (object? _, EventArgs _) =>
		{
			CloseOnce();
		};
		w.Show();
		void CloseOnce()
		{
			if (!closing)
			{
				closing = true;
				w.Close();
			}
		}
	}

	private static string Describe(ChatStyle s)
	{
		return s switch
		{
			ChatStyle.Compact => UiMessages.Get("Compact"), 
			ChatStyle.Detailed => UiMessages.Get("Detailed"), 
			ChatStyle.Kills => UiMessages.Get("KD"), 
			_ => UiMessages.Get("Discord"), 
		};
	}

	private void TrayMenu()
	{
		switch (_tray?.ShowMenu(IsVisible, _s.ClickThrough, _s.LockPosition, AllowClientSetup) ?? 0)
		{
		case 1:
			ToggleVisible();
			break;
		case 4:
			ApplyClickThrough(!_s.ClickThrough);
			_s.Save();
			break;
		case 5:
			SetPositionLock(!_s.LockPosition);
			break;
		case 2:
			ResetPosition();
			break;
		case 3:
			ResetMeter_Click(this, new RoutedEventArgs());
			break;
		case 6:
			OpenSetup();
			break;
		case 7:
			ShowUpdates();
			break;
		case 9:
			ExitApp();
			break;
		case 8:
			break;
		}
	}

	private void OpenSetup()
	{
		if (!AllowClientSetup)
		{
			return;
		}
		_topmost.Stop();
		Topmost = false;
		try
		{
			Setup.Run(_s, IsVisible ? this : null, forcePick: true);
		}
		finally
		{
			Topmost = true;
			ForceTopmost();
			_topmost.Start();
		}
	}

	private void ApplyHeightFit()
	{
		if (!_collapsed)
		{
			if (_s.TransparentMode)
			{
				_vm.FitHeightToRows = false;
				MaxHeight = double.PositiveInfinity;
				SizeToContent = SizeToContent.Manual;
				double hudH = (_s.TransparentHeight >= 90.0 ? _s.TransparentHeight : 232.0) * _scaleApplied;
				Height = Math.Max(MinHeight, hudH);
				return;
			}
			_vm.FitHeightToRows = _s.FitHeightToRows;
			MaxHeight = _s.FitHeightToRows ? SystemParameters.WorkArea.Height : double.PositiveInfinity;
			SizeToContent = (_s.FitHeightToRows ? SizeToContent.Height : SizeToContent.Manual);
			if (!_s.FitHeightToRows)
			{
				Height = Math.Max(_s.Height, MinHeight);
			}
		}
	}

	private void SetHeightFit(bool value)
	{
		_s.FitHeightToRows = value;
		ApplyHeightFit();
		_s.Save();
	}

	private void BeginManualHeightResize()
	{
		if (_s.FitHeightToRows && !_collapsed && !_s.LockPosition)
		{
			_s.Height = ActualHeight;
			_s.FitHeightToRows = false;
			_vm.FitHeightToRows = false;
			MaxHeight = double.PositiveInfinity;
			SizeToContent = SizeToContent.Manual;
			_settingsWindow?.RefreshValues();
		}
	}

	private void SetVisibleRows(int value)
	{
		_s.MaximumVisibleRows = value;
		_vm.MaximumVisibleRows = value;
		_s.Save();
	}

	private void SetRowSize(int size)
	{
		_s.RowSize = size;
		_vm.SetRowSize(size);
		_s.Save();
	}

	private double ExpandedMinimumHeight(double scale)
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		double minimumHeight = OverlayLayout.MinimumHeight;
		Size desiredSize = AuxiliaryActions.DesiredSize;
		double num = minimumHeight + desiredSize.Height;
		desiredSize = StatusMessage.DesiredSize;
		double num2 = num + desiredSize.Height;
		desiredSize = ToastMessage.DesiredSize;
		return scale * (num2 + desiredSize.Height);
	}

	private void QueueMinimumHeight()
	{
		if (!_minimumHeightQueued)
		{
			_minimumHeightQueued = true;
			((DispatcherObject)this).Dispatcher.BeginInvoke((DispatcherPriority)6, (Delegate)(Action)(() =>
			{
				_minimumHeightQueued = false;
				FooterActions.InvalidateMeasure();
				UpdateMinimumHeight();
			}));
		}
	}

	private void UpdateMinimumHeight()
	{
		if (!_collapsed)
		{
			MinHeight = ExpandedMinimumHeight(_scaleApplied);
			Height = Math.Max(Height, MinHeight);
		}
	}

	private void ApplyScale(double scale, bool resize)
	{
		double scaleApplied = _scaleApplied;
		Shell.LayoutTransform = ((scale == 1.0) ? Transform.Identity : new ScaleTransform(scale, scale));
		TextOptions.SetTextFormattingMode(Shell, (scale == 1.0) ? TextFormattingMode.Display : TextFormattingMode.Ideal);
		if (!_collapsed)
		{
			MinWidth = (_s.TransparentMode ? 240.0 : OverlayLayout.MinimumWidth) * scale;
			MinHeight = ExpandedMinimumHeight(scale);
			if (resize && Math.Abs(scale - scaleApplied) > 0.001)
			{
				Width = Width * scale / scaleApplied;
				if (_s.FitHeightToRows)
				{
					_s.Height = _s.Height * scale / scaleApplied;
				}
				else
				{
					Height = Height * scale / scaleApplied;
				}
			}
		}
		if (!_collapsed)
		{
			Width = Math.Max(Width, MinWidth);
			Height = Math.Max(Height, MinHeight);
		}
		_scaleApplied = scale;
		_vm.SetWidth(ActualWidth / scale);
	}

	private void SetAppScale(double scale)
	{
		_s.AppScale = scale;
		ApplyScale(scale, resize: true);
		_s.Save();
		PersistRect();
	}

	private void SetNumbers(bool compact)
	{
		_s.CompactNumbers = compact;
		_vm.CompactNumbers = compact;
		_s.Save();
	}

	private void ResetPosition()
	{
		if (!IsVisible)
		{
			Show();
		}
		SetCollapsed(on: false);
		Width = Math.Max(OverlayLayout.MinimumWidth, MeterDefaults.Number("ui.Width")) * _s.AppScale;
		Height = MeterDefaults.Number("ui.Height") * _s.AppScale;
		CenterOnPrimary();
		SetPositionLock(value: false);
		ApplyClickThrough(on: false);
		PersistRect();
		ForceTopmost();
	}

	private void NewSession_Click(object sender, RoutedEventArgs e)
	{
		_engine.NewSession();
		PickFight(-1L);
		Toast(UiMessages.Get("NewSession"));
	}

	private void NewFight()
	{
		_engine.SplitEncounter();
		_vm.SelectEncounter(0);
		Toast(UiMessages.Get("NewFight"));
	}

	private void ResetMeter()
	{
		_engine.Reset();
		PickFight(-1L);
		Toast(UiMessages.Get("MeterReset"));
	}

	private void ResetMeter_Click(object sender, RoutedEventArgs e)
	{
		long keepSelection = (_vm.Last.Selection == -2) ? (-2L) : (-1L);
		_engine.NewSession();
		_engine.SelectSession(0);
		PickFight(keepSelection);
		Toast(UiMessages.Get("NewSession"));
	}

	private void ExitApp()
	{
		Close();
	}

	private void Exit_Click(object sender, RoutedEventArgs e)
	{
		ExitApp();
	}

	private void Collapse_Click(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void Expand_Click(object sender, RoutedEventArgs e)
	{
		SetCollapsed(on: false);
	}

	private void SetCollapsed(bool on)
	{
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		if (_collapsed == on)
		{
			return;
		}
		double scaleApplied = _scaleApplied;
		if (on)
		{
			Point val;
			try
			{
				FrameworkElement anchor = _s.TransparentMode ? HudCollapseBtn : CollapseBtn;
				val = anchor.TranslatePoint(new Point(0.0, 0.0), this);
			}
			catch
			{
				val = new Point(Width - 29.0 * scaleApplied, 5.0 * scaleApplied);
			}
			_expandedRect = new Rect(Left, Top, ActualWidth, ActualHeight);
			SizeToContent = SizeToContent.Manual;
			_collapsed = true;
			Root.Visibility = Visibility.Collapsed;
			ExpandBtn.Visibility = Visibility.Visible;
			ResizeMode = ResizeMode.NoResize;
			MinWidth = 0.0;
			MinHeight = 0.0;
			Width = 24.0 * scaleApplied;
			Height = 24.0 * scaleApplied;
			Left = _expandedRect.X + val.X;
			Top = _expandedRect.Y + val.Y;
		}
		else
		{
			_collapsed = false;
			ExpandBtn.Visibility = Visibility.Collapsed;
			Root.Visibility = Visibility.Visible;
			Width = _expandedRect.Width;
			Height = _expandedRect.Height;
			MinWidth = (_s.TransparentMode ? 240.0 : OverlayLayout.MinimumWidth) * scaleApplied;
			MinHeight = ExpandedMinimumHeight(scaleApplied);
			ResizeMode = ResizeMode.CanResize;
			Left = _expandedRect.X;
			Top = _expandedRect.Y;
			_vm.SetWidth(Width / scaleApplied);
			ApplyHeightFit();
		}
	}

	private ChatStyle CurrentStyle()
	{
		if (!Enum.TryParse<ChatStyle>(_s.CopyStyle, ignoreCase: true, out var result) || (!_vm.DamageMode && result == ChatStyle.Kills))
		{
			return ChatStyle.Compact;
		}
		return result;
	}

	private ExportOptions Options(PlayerClass? cls = null, byte? race = null)
	{
		return new ExportOptions
		{
			PlayersOnly = _s.PlayersOnlyInCopy,
			MaxActors = _s.CopyTopN,
			ClassFilter = cls,
			Race = race
		};
	}

	private void Copy_Click(object sender, RoutedEventArgs e)
	{
		if (CurrentStyle() == ChatStyle.Kills)
		{
			ExportFight exportFight = _vm.BuildExportFight(Options());
			ContextMenu contextMenu = new ContextMenu();
			AddKdChoices(contextMenu, exportFight);
			Open(contextMenu, (UIElement)sender);
			return;
		}
		if (_vm.IsDummyMode)
		{
			CopyAsync(CurrentStyle());
			return;
		}
		IReadOnlyList<BossFightSummary> bosses = _vm.Last.BossFights;
		IReadOnlyList<BattleSummary> battles = _vm.Last.Battles;
		if (bosses.Count == 0 && battles.Count <= 1)
		{
			CopyAsync(CurrentStyle());
			return;
		}
		int curBattle = _vm.Last.SelectedBattle;
		int curBoss = _vm.Last.SelectedBossEncounter;
		ContextMenu contextMenu2 = new ContextMenu();
		contextMenu2.Items.Add(Mi("All fights", () =>
		{
			CopyForFilterAsync(CurrentStyle(), 0, 0);
		}, curBattle == 0 && curBoss == 0));
		if (bosses.Count > 0)
		{
			contextMenu2.Items.Add(new Separator());
			contextMenu2.Items.Add(new MenuItem
			{
				Header = "PvE Bosses",
				IsEnabled = false
			});
			foreach (BossFightSummary bf in bosses)
			{
				int encIdx = bf.EncounterIndex;
				string attemptTag = (bf.Attempt > 0) ? $" #{bf.Attempt}" : "";
				string liveTag = bf.IsLive ? " · Live" : "";
				string label = $"★ {bf.Name}{attemptTag} · {Num.Dur(bf.DurationMs)} · {Num.Abbrev(bf.TotalDamage)}{liveTag}";
				contextMenu2.Items.Add(Mi(label, () =>
				{
					CopyForFilterAsync(CurrentStyle(), 0, encIdx);
				}, curBoss == encIdx));
			}
		}
		if (battles.Count > 0)
		{
			contextMenu2.Items.Add(new Separator());
			foreach (BattleSummary b in battles)
			{
				int idx = b.Index;
				string liveTag = b.IsLive ? " · Live" : "";
				string bossTag = (!b.IsPvp && !string.IsNullOrWhiteSpace(b.BossName)) ? $" ({b.BossName})" : "";
				string label = $"Fight {b.Index}{bossTag} · {Num.Dur(b.DurationMs)} · {Num.Abbrev(b.TotalDamage)}{liveTag}";
				contextMenu2.Items.Add(Mi(label, () =>
				{
					CopyForFilterAsync(CurrentStyle(), idx, 0);
				}, curBattle == idx && curBoss == 0));
			}
		}
		Open(contextMenu2, (UIElement)sender);
	}

	private async Task CopyForFilterAsync(ChatStyle style, int battleIndex, int bossEncounterIndex)
	{
		Task<MeterSnapshot> snapTask = _engine.CaptureSnapshotForCopyAsync(battleIndex, bossEncounterIndex);
		Task done = await Task.WhenAny(snapTask, Task.Delay(1000));
		MeterSnapshot snap = (done == snapTask) ? await snapTask : _vm.Last;
		await CopyAsync(style, snapshot: snap);
	}

	private async Task CopyAsync(ChatStyle style, PlayerClass? cls = null, byte? race = null, MeterSnapshot? snapshot = null)
	{
		if (style.ToString() != _s.CopyStyle)
		{
			_s.CopyStyle = style.ToString();
			_s.Save();
		}
		ExportOptions opt = Options(cls, race);
		ExportFight exportFight = _vm.BuildExportFight(opt, snapshot);
		if (exportFight.Actors.Count == 0)
		{
			Toast(UiMessages.Get("NothingToCopy"));
			return;
		}
		string text = ChatFormatter.Render(exportFight, style, opt, out var listed);
		PlayerClass? playerClass = cls ?? (snapshot ?? _vm.Last).ClassFilter;
		object obj;
		if (!playerClass.HasValue)
		{
			if (race == 1)
			{
				obj = UiMessages.Get("Asmodian") + " ";
			}
			else
			{
				obj = ((race == 0) ? (UiMessages.Get("Elyos") + " ") : "");
			}
		}
		else
		{
			PlayerClass valueOrDefault = playerClass.GetValueOrDefault();
			obj = PlayerClasses.Short(valueOrDefault) + " ";
		}
		string text2 = (string)obj;
		string note = UiMessages.Format((listed == 1) ? "CopiedPlayerOne" : "CopiedPlayerMany", listed, text2);
		CopyResult copyResult = await ClipboardService.CopyAsync(text);
		Toast(copyResult.Ok ? note : copyResult.Message);
	}

	internal void DemoExpandTop()
	{
		_vm.Update(_engine.Snapshot);
		if (_vm.Actors.Count > 0)
		{
			_vm.Actors[0].IsExpanded = true;
			_vm.Update(_engine.Snapshot);
		}
	}

	internal async Task<string> DemoCopyAsync(ChatStyle style)
	{
		await CopyAsync(style);
		return _vm.ToastText;
	}

	internal void Toast(string text)
	{
		_vm.ShowToast(text);
		_toast.Stop();
		_toast.Start();
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		base.OnClosing(e);
		PersistRect();
		_refresh.Stop();
		_topmost.Stop();
		_saveDebounce.Stop();
		_toast.Stop();
		_ctPoll.Stop();
		_src?.RemoveHook(WndProc);
		_killToast?.Close();
		_notify?.Close();
		_sessionsWindow?.Close();
		_tray?.Dispose();
		_tray = null;
		_updatesWindow?.Close();
		_engine.Dispose();
		if (_updates != null)
		{
			_updates.Changed -= UpdateIndicator;
			_updates.Dispose();
		}
		Application.Current?.Shutdown();
	}
}
