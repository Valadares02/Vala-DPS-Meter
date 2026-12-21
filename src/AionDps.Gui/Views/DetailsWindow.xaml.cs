using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using AionDps.Core.Engine;
using AionDps.Core.Storage;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class DetailsWindow : Window, IComponentConnector
{
	private static readonly Geometry MaximizeGeo = Geometry.Parse("M2,2 L12,2 L12,12 L2,12 Z");
	private static readonly Geometry RestoreGeo = Geometry.Parse("M4,4 L12,4 L12,12 L4,12 Z M2,8 L2,2 L8,2");

	private readonly ActorRowVm _row;
	private readonly bool _expandedSaved;
	private readonly SavedChartData? _chartData;
	private readonly IReadOnlyList<ActorRow>? _allSnapshotActors;
	private int _activeTab;
	private bool _timelineLanesMode = true;
	private bool _isCustomMaximized;
	private Rect _restoreBounds;
	private SizeToContent _restoreSizeToContent;
	private CornerRadius _restoreCornerRadius;

	public DetailsWindow(ActorRowVm row, Brush panelBrush, double scale = 1.0, bool expandedSavedSession = false, SavedChartData? chartData = null, IReadOnlyList<ActorRow>? allSnapshotActors = null)
	{
		InitializeComponent();
		_row = row;
		_expandedSaved = expandedSavedSession;
		_chartData = chartData;
		_allSnapshotActors = allSnapshotActors;
		DataContext = row;
		Root.Background = panelBrush;
		Rect workArea = SystemParameters.WorkArea;
		MaxHeight = workArea.Height;
		if (expandedSavedSession)
		{
			SizeToContent = SizeToContent.Manual;
			Width = Math.Min(workArea.Width - 40.0, 980.0);
			Height = Math.Min(workArea.Height - 40.0, 524.0);
			MinWidth = 640.0;
			MinHeight = 380.0;
			SkillList.MaxHeight = double.PositiveInfinity;
			TimelineList.MaxHeight = double.PositiveInfinity;
			VisualTimeline.MinHeight = 0.0;
		}
		else
		{
			VisualTimeline.MinHeight = 260.0;
		}
		if (Math.Abs(scale - 1.0) > 0.001)
		{
			Root.LayoutTransform = new ScaleTransform(scale, scale);
			TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
			Width = Math.Min(workArea.Width - 20.0, Width * scale);
			if (expandedSavedSession)
			{
				Height = Math.Min(workArea.Height - 20.0, Height * scale);
			}
			MinWidth *= scale;
			MinHeight *= scale;
		}
		row.DetailsOpen = true;
		row.TimelineDataChanged += OnTimelineDataChanged;
		VisualTimeline.Bind(row, compact: true, chartData: _chartData, allSnapshotActors: _allSnapshotActors);
		Show(0);
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		Win32.NoSnapMaximize(new WindowInteropHelper(this).Handle);
		StateChanged += (object? _, EventArgs _) =>
		{
			if (WindowState != WindowState.Normal)
			{
				WindowState = WindowState.Normal;
			}
		};
	}

	protected override void OnClosed(EventArgs e)
	{
		_row.TimelineDataChanged -= OnTimelineDataChanged;
		_row.ClearSelectedCounterpart();
		_row.ResetTimelineWindow();
		_row.DetailsOpen = false;
		base.OnClosed(e);
	}

	private void OnTimelineDataChanged()
	{
		if (_activeTab == 1 && _timelineLanesMode)
		{
			VisualTimeline.Bind(_row, compact: true, chartData: _chartData, allSnapshotActors: _allSnapshotActors);
		}
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		if (e.ButtonState != MouseButtonState.Pressed)
		{
			return;
		}
		if (e.ClickCount == 2)
		{
			ToggleMaximize();
			return;
		}
		if (_isCustomMaximized)
		{
			Point cursor = e.GetPosition(this);
			double fracX = (ActualWidth > 1.0) ? Math.Clamp(cursor.X / ActualWidth, 0.1, 0.9) : 0.5;
			Point screen = PointToScreen(cursor);
			ToggleMaximize();
			Left = screen.X - Width * fracX;
			Top = Math.Max(SystemParameters.WorkArea.Top, screen.Y - 18.0);
		}
		try
		{
			DragMove();
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void Maximize_Click(object sender, RoutedEventArgs e)
	{
		ToggleMaximize();
	}

	private void ToggleMaximize()
	{
		if (!_isCustomMaximized)
		{
			_restoreBounds = new Rect(Left, Top, ActualWidth > 0.0 ? ActualWidth : Width, ActualHeight > 0.0 ? ActualHeight : Height);
			_restoreSizeToContent = SizeToContent;
			_restoreCornerRadius = Root.CornerRadius;
			Rect wa = SystemParameters.WorkArea;
			SizeToContent = SizeToContent.Manual;
			MaxHeight = wa.Height;
			Left = wa.Left;
			Top = wa.Top;
			Width = wa.Width;
			Height = wa.Height;
			Root.CornerRadius = new CornerRadius(0.0);
			SkillList.MaxHeight = double.PositiveInfinity;
			TimelineList.MaxHeight = double.PositiveInfinity;
			VisualTimeline.MinHeight = 0.0;
			MaximizeIcon.Data = RestoreGeo;
			MaximizeBtn.ToolTip = "Restore";
			_isCustomMaximized = true;
			VisualTimeline.SetMaximized(true);
		}
		else
		{
			_isCustomMaximized = false;
			VisualTimeline.SetMaximized(false);
			SizeToContent = _restoreSizeToContent;
			Left = _restoreBounds.Left;
			Top = _restoreBounds.Top;
			Width = _restoreBounds.Width;
			if (_restoreSizeToContent == SizeToContent.Manual)
			{
				Height = _restoreBounds.Height;
			}
			Root.CornerRadius = _restoreCornerRadius;
			if (!_expandedSaved)
			{
				SkillList.MaxHeight = OverlayLayout.DetailsListHeight;
				TimelineList.MaxHeight = OverlayLayout.DetailsListHeight;
				VisualTimeline.MinHeight = 260.0;
			}
			MaximizeIcon.Data = MaximizeGeo;
			MaximizeBtn.ToolTip = "Maximize";
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void ShowSkills_Click(object sender, RoutedEventArgs e)
	{
		if (TabSkills.IsChecked == false || _row.IsCounterpartSelected)
		{
			_row.ClearSelectedCounterpart();
		}
		Show(0);
	}

	private void ShowTimeline_Click(object sender, RoutedEventArgs e)
	{
		Show(1);
	}

	private void CritMetric_Click(object sender, MouseButtonEventArgs e)
	{
		_timelineLanesMode = true;
		Show(1);
		bool isCc = _row.CurrentMode == AionDps.Core.Export.MeterMode.Cc || _row.CurrentMode == AionDps.Core.Export.MeterMode.CcTaken;
		VisualTimeline.ToggleOutcomeFilter(isCc ? Controls.ActorTimelineControl.OutcomeFilter.Godstone : Controls.ActorTimelineControl.OutcomeFilter.Crit);
	}

	private void TimelineLanes_Click(object sender, RoutedEventArgs e)
	{
		_timelineLanesMode = true;
		Show(1);
	}

	private void TimelineList_Click(object sender, RoutedEventArgs e)
	{
		_timelineLanesMode = false;
		Show(1);
	}

	private void LoadTimelineUp_Click(object sender, RoutedEventArgs e)
	{
		int addedTop = _row.LoadTimelineUp();
		if (addedTop > 0)
		{
			TimelineList.UpdateLayout();
			TimelineList.ScrollToVerticalOffset(TimelineList.VerticalOffset + addedTop * 20.0);
		}
	}

	private void LoadTimelineDown_Click(object sender, RoutedEventArgs e)
	{
		int trimmedTop = _row.LoadTimelineDown();
		if (trimmedTop > 0)
		{
			TimelineList.UpdateLayout();
			TimelineList.ScrollToVerticalOffset(Math.Max(0.0, TimelineList.VerticalOffset - trimmedTop * 20.0));
		}
	}

	private void Counterpart_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: CounterpartRowVm cp })
		{
			_row.SelectCounterpart(cp.Id);
			SkillList.ScrollToTop();
		}
	}

	private void BackToCounterparts_Click(object sender, RoutedEventArgs e)
	{
		_row.ClearSelectedCounterpart();
		SkillList.ScrollToTop();
	}

	private void Show(int tab)
	{
		_activeTab = tab;
		bool isTimeline = tab == 1;
		bool showLanes = isTimeline && _timelineLanesMode;
		bool showList = isTimeline && !_timelineLanesMode;
		SkillHeader.Visibility = V(tab == 0);
		SkillList.Visibility = V(tab == 0);
		TimelineViewToggle.Visibility = V(isTimeline);
		TimelineLanesBtn.IsChecked = _timelineLanesMode;
		TimelineListBtn.IsChecked = !_timelineLanesMode;
		TimelineHeader.Visibility = V(showList);
		TimelineList.Visibility = V(showList);
		VisualTimeline.Visibility = V(showLanes);
		if (showLanes)
		{
			VisualTimeline.Bind(_row);
		}
		TabSkills.IsChecked = tab == 0;
		TabTimeline.IsChecked = isTimeline;
		static Visibility V(bool on)
		{
			return on ? Visibility.Visible : Visibility.Collapsed;
		}
	}
}
