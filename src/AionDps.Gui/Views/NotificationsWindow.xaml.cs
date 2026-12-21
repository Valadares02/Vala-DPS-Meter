using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;

namespace AionDps.Gui.Views;

public partial class NotificationsWindow : Window, IComponentConnector
{
	private readonly UiSettings _s;

	private readonly Action _moveToast;

	private readonly Action? _messageLimitChanged;

	public NotificationsWindow(UiSettings s, Brush panelBrush, double scale, Action previewKill, Action previewFeed, Action moveToast, Action? messageLimitChanged = null)
	{
		InitializeComponent();
		_s = s;
		_moveToast = moveToast;
		_messageLimitChanged = messageLimitChanged;
		Root.Background = panelBrush;
		if (Math.Abs(scale - 1.0) > 0.001)
		{
			Root.LayoutTransform = new ScaleTransform(scale, scale);
			TextOptions.SetTextFormattingMode((DependencyObject)(object)Root, (TextFormattingMode)0);
			Width *= scale;
		}
		AddToggle(KillRows, UiMessages.Get("KillScreenNotification"), () => _s.NotifyKillText, (bool v) =>
		{
			_s.NotifyKillText = v;
		}, previewKill);
		AddToggle(KillRows, UiMessages.Get("ShowOtherKills"), () => _s.NotifyKillFeed, (bool v) =>
		{
			_s.NotifyKillFeed = v;
		}, previewFeed);
		MessageLimitButton.Content = _s.NotifyMaximumMessages.ToString(CultureInfo.InvariantCulture);
	}

	private void MessageLimit_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = MessageLimitButton,
			Placement = PlacementMode.Bottom
		};
		for (int i = UiSettings.MinimumNotificationMessages; i <= UiSettings.MaximumNotificationMessages; i++)
		{
			int selected = i;
			MenuItem menuItem = new MenuItem
			{
				Header = i.ToString(CultureInfo.InvariantCulture),
				Tag = i,
				IsCheckable = true,
				IsChecked = (i == _s.NotifyMaximumMessages)
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				_s.NotifyMaximumMessages = selected;
				_s.Save();
				MessageLimitButton.Content = selected.ToString(CultureInfo.InvariantCulture);
				_messageLimitChanged?.Invoke();
			};
			contextMenu.Items.Add(menuItem);
		}
		MessageLimitButton.ContextMenu = contextMenu;
		contextMenu.IsOpen = true;
	}

	private void AddToggle(Panel host, string label, Func<bool> get, Action<bool> set, Action preview)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		ToggleButton btn = new ToggleButton
		{
			Style = (Style)FindResource("FollowFightChip"),
			Height = 32.0,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			Content = label,
			IsChecked = get()
		};
		btn.Click += (object _, RoutedEventArgs _) =>
		{
			set(btn.IsChecked == true);
			_s.Save();
		};
		AutomationProperties.SetName((DependencyObject)(object)btn, label);
		Grid.SetColumn(btn, 0);
		grid.Children.Add(btn);
		Button button = new Button
		{
			Style = (Style)FindResource("ChipBtn"),
			Height = 32.0,
			Width = 32.0,
			Padding = new Thickness(0.0),
			ToolTip = UiMessages.Get("Preview"),
			Content = new TextBlock
			{
				Text = "\ue768",
				FontFamily = new FontFamily("Segoe MDL2 Assets"),
				FontSize = 9.0
			}
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			preview();
		};
		AutomationProperties.SetName((DependencyObject)(object)button, UiMessages.Format("Preview0", label));
		Grid.SetColumn(button, 1);
		grid.Children.Add(button);
		host.Children.Add(grid);
	}

	private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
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

	private void Move_Click(object sender, RoutedEventArgs e)
	{
		Close();
		_moveToast();
	}
}
