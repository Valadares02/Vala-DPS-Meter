using System;
using System.Text.RegularExpressions;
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
	private static readonly Regex InlineMarkdownRegex = new Regex(
		@"(\*\*|__)(?<bold>.+?)\1|`(?<code>[^`]+)`|\[(?<link>[^\]]+)\]\([^)]+\)|\*(?<italic>[^*\r\n]+)\*",
		RegexOptions.Compiled);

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
		Width = 380.0 * scale;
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
		StackPanel notesPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		};
		ScrollViewer notesScroll = new ScrollViewer
		{
			Style = (Style)FindResource("MeterScrollViewer"),
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			MaxHeight = 180.0,
			Content = notesPanel
		};
		Border notesBox = new Border
		{
			BorderThickness = new Thickness(1.0),
			CornerRadius = (CornerRadius)FindResource("ControlRadius"),
			Padding = new Thickness(10.0, 8.0, 6.0, 8.0),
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
		string? lastRenderedNotes = null;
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
				if (notes != lastRenderedNotes)
				{
					PopulateMarkdown(notesPanel, notes);
					lastRenderedNotes = notes;
				}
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

	private static void PopulateMarkdown(StackPanel panel, string markdown)
	{
		panel.Children.Clear();
		string[] lines = markdown.Split(["\r\n", "\n"], StringSplitOptions.None);
		foreach (string rawLine in lines)
		{
			string line = rawLine.Trim();
			if (line.Length == 0)
			{
				continue;
			}
			if (line is "---" or "***" or "___")
			{
				Border sep = new Border
				{
					Height = 1.0,
					Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
				};
				sep.SetResourceReference(Border.BackgroundProperty, "HeaderLine");
				panel.Children.Add(sep);
				continue;
			}
			if (line.StartsWith('#'))
			{
				int level = 0;
				while (level < line.Length && line[level] == '#')
				{
					level++;
				}
				if (level < line.Length && line[level] == ' ')
				{
					string headingText = line.Substring(level).Trim();
					TextBlock heading = new TextBlock
					{
						FontSize = (level <= 2) ? 12.5 : 12.0,
						FontWeight = FontWeights.SemiBold,
						TextWrapping = TextWrapping.Wrap,
						Margin = new Thickness(0.0, (panel.Children.Count > 0) ? 6.0 : 0.0, 0.0, 4.0)
					};
					heading.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
					AddMarkdownInlines(heading.Inlines, headingText);
					panel.Children.Add(heading);
					continue;
				}
			}
			if (line.StartsWith("- ", StringComparison.Ordinal) ||
				line.StartsWith("* ", StringComparison.Ordinal) ||
				line.StartsWith("• ", StringComparison.Ordinal))
			{
				string itemText = line.Substring(2).Trim();
				Grid row = new Grid
				{
					Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
				};
				row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12.0) });
				row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
				TextBlock dot = new TextBlock
				{
					Text = "•",
					FontSize = 11.5,
					LineHeight = 16.5,
					VerticalAlignment = VerticalAlignment.Top
				};
				dot.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
				TextBlock body = new TextBlock
				{
					FontSize = 11.5,
					LineHeight = 16.5,
					TextWrapping = TextWrapping.Wrap
				};
				body.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
				AddMarkdownInlines(body.Inlines, itemText);
				Grid.SetColumn(dot, 0);
				Grid.SetColumn(body, 1);
				row.Children.Add(dot);
				row.Children.Add(body);
				panel.Children.Add(row);
				continue;
			}
			TextBlock para = new TextBlock
			{
				FontSize = 11.5,
				LineHeight = 16.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			};
			para.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
			AddMarkdownInlines(para.Inlines, line);
			panel.Children.Add(para);
		}
	}

	private static void AddMarkdownInlines(InlineCollection inlines, string text)
	{
		int last = 0;
		foreach (Match m in InlineMarkdownRegex.Matches(text))
		{
			if (m.Index > last)
			{
				inlines.Add(new Run(text.Substring(last, m.Index - last)));
			}
			if (m.Groups["bold"].Success)
			{
				Run r = new Run(m.Groups["bold"].Value)
				{
					FontWeight = FontWeights.SemiBold
				};
				r.SetResourceReference(TextElement.ForegroundProperty, "Fg");
				inlines.Add(r);
			}
			else if (m.Groups["code"].Success)
			{
				Run r = new Run(m.Groups["code"].Value);
				r.SetResourceReference(TextElement.ForegroundProperty, "Accent");
				inlines.Add(r);
			}
			else if (m.Groups["link"].Success)
			{
				inlines.Add(new Run(m.Groups["link"].Value));
			}
			else if (m.Groups["italic"].Success)
			{
				inlines.Add(new Run(m.Groups["italic"].Value)
				{
					FontStyle = FontStyles.Italic
				});
			}
			last = m.Index + m.Length;
		}
		if (last < text.Length)
		{
			inlines.Add(new Run(text.Substring(last)));
		}
	}
}
