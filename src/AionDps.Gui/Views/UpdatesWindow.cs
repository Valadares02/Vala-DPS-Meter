using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;

namespace AionDps.Gui.Views;

internal sealed class UpdatesWindow : Window
{
	internal UpdatesWindow(UpdateController updates, Brush panelBrush, double scale, Action restart)
	{
		UpdatesWindow updatesWindow = this;
		Title = UiMessages.Get("UpdatesTitle");
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		Topmost = true;
		ResizeMode = ResizeMode.NoResize;
		Width = 340.0 * scale;
		SizeToContent = SizeToContent.Height;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0)
		};
		Border border = new Border
		{
			Background = panelBrush,
			BorderThickness = new Thickness(1.0),
			Child = stackPanel,
			CornerRadius = (CornerRadius)FindResource("PanelRadius")
		};
		border.SetResourceReference(Border.BorderBrushProperty, "PanelEdge");
		border.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
		border.SetResourceReference(TextElement.ForegroundProperty, "Fg");
		if (scale != 1.0)
		{
			border.LayoutTransform = new ScaleTransform(scale, scale);
		}
		Content = border;
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		Button button = new Button
		{
			Content = UiMessages.Get("Symbol98"),
			Style = (Style)FindResource("Chrome"),
			Width = 24.0,
			Height = 24.0,
			ToolTip = UiMessages.Get("Close")
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(new TextBlock
		{
			Text = Title,
			FontSize = 15.0,
			VerticalAlignment = VerticalAlignment.Center
		});
		stackPanel.Children.Add(dockPanel);
		stackPanel.Children.Add(new TextBlock
		{
			Text = UiMessages.Format("ApplicationVersion", AppVersion.Current),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			FontSize = 12.0
		});
		TextBlock status = new TextBlock
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 10.0),
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap
		};
		status.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
		stackPanel.Children.Add(status);
		TextBlock notesText = new TextBlock
		{
			FontSize = 11.5,
			TextWrapping = TextWrapping.Wrap
		};
		notesText.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
		ScrollViewer notesScroll = new ScrollViewer
		{
			Style = (Style)FindResource("MeterScrollViewer"),
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			MaxHeight = 140.0,
			Content = notesText
		};
		Border notesBox = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = (CornerRadius)FindResource("ControlRadius"),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
			Visibility = Visibility.Collapsed,
			Child = notesScroll
		};
		notesBox.SetResourceReference(Border.BackgroundProperty, "Surface");
		notesBox.SetResourceReference(Border.BorderBrushProperty, "PanelEdge");
		stackPanel.Children.Add(notesBox);
		ProgressBar progress = new ProgressBar
		{
			Height = 3.0,
			Maximum = 1.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
		};
		stackPanel.Children.Add(progress);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button check = new Button
		{
			Content = UiMessages.Get("UpdateCheck"),
			Style = (Style)FindResource("ChipBtn"),
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0)
		};
		Button install = new Button
		{
			Content = UiMessages.Get("UpdateDownloadRestart"),
			Style = (Style)FindResource("ChipBtn"),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0)
		};
		install.SetResourceReference(Control.BackgroundProperty, "UpdateAlertFill");
		install.SetResourceReference(Control.ForegroundProperty, "UpdateAlertText");
		install.SetResourceReference(Control.BorderBrushProperty, "UpdateAlertEdge");
		stackPanel2.Children.Add(check);
		stackPanel2.Children.Add(install);
		stackPanel.Children.Add(stackPanel2);
		check.Click += async (object _, RoutedEventArgs _) =>
		{
			await updates.CheckAsync();
		};
		install.Click += async (object _, RoutedEventArgs _) =>
		{
			await updates.InstallAsync(restart);
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			updatesWindow.Close();
		};
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Escape)
			{
				updatesWindow.Close();
			}
		};
		updates.Changed += Refresh;
		Closed += (object? _, EventArgs _) =>
		{
			updates.Changed -= Refresh;
			updates.Cancel();
		};
		Refresh();
		void Refresh()
		{
			status.Text = updates.Status;
			string notes = updates.Available?.Payload.Notes ?? "";
			if (updates.Available != null && !string.IsNullOrWhiteSpace(notes))
			{
				notesText.Text = notes;
				notesBox.Visibility = Visibility.Visible;
			}
			else
			{
				notesBox.Visibility = Visibility.Collapsed;
			}
			check.IsEnabled = !updates.Busy;
			install.Visibility = ((updates.Available == null) ? Visibility.Collapsed : Visibility.Visible);
			install.IsEnabled = !updates.Busy;
			progress.Visibility = ((!updates.Busy) ? Visibility.Collapsed : Visibility.Visible);
			progress.IsIndeterminate = updates.Progress == 0.0;
			progress.Value = updates.Progress;
		}
	}
}
