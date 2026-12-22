using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

internal sealed class SettingsWindow : Window
{
	private readonly List<Action> _refreshValues = new List<Action>();

	public SettingsWindow(UiSettings settings, OverlayViewModel overlay, double scale, SettingsActions actions
#if !PUBLIC_RELEASE
		, Action<bool>? onDebugPacketLog = null
#endif
	)
	{
		SettingsWindow settingsWindow = this;
		Brush panel = overlay.PanelBrush;
		Title = UiMessages.Get("Settings");
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ShowInTaskbar = false;
		Topmost = true;
		Width = 340.0 * scale;
		Height = 520.0 * scale;
		MinWidth = 300.0 * scale;
		MinHeight = 300.0 * scale;
		WindowStartupLocation = WindowStartupLocation.Manual;
		UseLayoutRounding = true;
		Border shell = new Border
		{
			Background = panel,
			BorderThickness = new Thickness(1.0),
			CornerRadius = (CornerRadius)FindResource("PanelRadius")
		};
		shell.SetResourceReference(Border.BorderBrushProperty, "PanelEdge");
		shell.SetResourceReference(TextElement.ForegroundProperty, "Fg");
		shell.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
		if (Math.Abs(scale - 1.0) > 0.001)
		{
			shell.LayoutTransform = new ScaleTransform(scale, scale);
			TextOptions.SetTextFormattingMode((DependencyObject)(object)shell, (TextFormattingMode)0);
		}
		double appliedScale = scale;
		_refreshValues.Add(() =>
		{
			//IL_005e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0063: Unknown result type (might be due to invalid IL or missing references)
			double appScale = settings.AppScale;
			if (!(Math.Abs(appScale - appliedScale) < 0.001))
			{
				settingsWindow.Width = settingsWindow.Width * appScale / appliedScale;
				SettingsWindow settingsWindow2 = settingsWindow;
				Rect workArea = SystemParameters.WorkArea;
				settingsWindow2.Height = Math.Min(workArea.Height, settingsWindow.Height * appScale / appliedScale);
				settingsWindow.MinWidth = settingsWindow.MinWidth * appScale / appliedScale;
				settingsWindow.MinHeight = settingsWindow.MinHeight * appScale / appliedScale;
				shell.LayoutTransform = ((appScale == 1.0) ? Transform.Identity : new ScaleTransform(appScale, appScale));
				TextOptions.SetTextFormattingMode(shell, (appScale == 1.0) ? TextFormattingMode.Display : TextFormattingMode.Ideal);
				appliedScale = appScale;
			}
		});
		Content = shell;
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition()
			}
		};
		shell.Child = grid;
		DockPanel dockPanel = new DockPanel
		{
			Height = 46.0,
			Margin = new Thickness(16.0, 0.0, 8.0, 0.0),
			Background = Brushes.Transparent
		};
		dockPanel.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					settingsWindow.DragMove();
				}
				catch (InvalidOperationException)
				{
				}
			}
		};
		Button button = new Button
		{
			Content = UiMessages.Get("Symbol98"),
			Style = (Style)FindResource("Chrome"),
			Width = 28.0,
			Height = 28.0,
			Padding = new Thickness(0.0),
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalContentAlignment = HorizontalAlignment.Center
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			settingsWindow.Close();
		};
		button.ToolTip = UiMessages.Get("Close");
		AutomationProperties.SetName((DependencyObject)(object)button, UiMessages.Get("Close"));
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		TextBlock textBlock = new TextBlock
		{
			Text = Title,
			FontSize = 16.0,
			FontWeight = FontWeights.SemiBold,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "Parchment");
		dockPanel.Children.Add(textBlock);
		grid.Children.Add(dockPanel);
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(16.0, 0.0, 16.0, 16.0)
		};
		ScrollViewer element = new ScrollViewer
		{
			Style = (Style)FindResource("MeterScrollViewer"),
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(element, 1);
		grid.Children.Add(element);
		TextBlock textBlock2 = new TextBlock
		{
			Text = UiMessages.Get("SettingsHint"),
			Style = (Style)FindResource("SmallText"),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock2.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
		stackPanel.Children.Add(textBlock2);
		StackPanel parent = stackPanel;
		stackPanel = Section(parent, "SessionSection", UiMessages.Get("SessionSectionIcon"));
		Toggle(stackPanel, "AutoNewSessionOnMapChange", () => settings.AutoNewSessionOnMapChange, actions.AutoNewSessionOnMapChange);
		Toggle(stackPanel, "IgnoreDamageItems", () => settings.IgnoreDamageItems, actions.IgnoreDamageItems);
		Toggle(stackPanel, "PvpSessionsOnly", () => settings.PvpSessionsOnly, actions.PvpSessionsOnly);
		Toggle(stackPanel, "SaveInstanceSessionsOnly", () => settings.SaveInstanceSessionsOnly, actions.SaveInstanceSessionsOnly);
		ApMultiplierChoice(stackPanel, () => settings.ApMultiplier, actions.ApMultiplier);
		stackPanel = Section(parent, "AppearanceSection", UiMessages.Get("AppearanceSectionIcon"));
		Toggle(stackPanel, "FitHeightToRows", () => settings.FitHeightToRows, actions.FitHeight);
		Choice(stackPanel, "MaximumVisibleRows", () => settings.MaximumVisibleRows.ToString(CultureInfo.InvariantCulture), () => new int[5] { 4, 6, 8, 12, 24 }.Select((int v) => OptionText(v.ToString(CultureInfo.InvariantCulture), () =>
		{
			actions.VisibleRows(v);
		})));
		Choice(stackPanel, "RowSize", () => UiMessages.Get(settings.RowSize switch
		{
			0 => "Small", 
			2 => "Large", 
			_ => "Normal", 
		}), () => new (string, Action)[3]
		{
			Option("Small", () =>
			{
				actions.RowSize(0);
			}),
			Option("Normal", () =>
			{
				actions.RowSize(1);
			}),
			Option("Large", () =>
			{
				actions.RowSize(2);
			})
		});
		Choice(stackPanel, "AppSize", () => Percent(settings.AppScale * 100.0), () => new double[6] { 0.8, 0.9, 1.0, 1.1, 1.25, 1.5 }.Select((double v) => OptionText(Percent(v * 100.0), () =>
		{
			actions.Scale(v);
		})));
		Choice(stackPanel, "Opacity", () => Percent((double)settings.PanelAlpha * 100.0 / 255.0), () => from i in Enumerable.Range(3, 8)
			select OptionText(Percent(i * 10), () =>
			{
				actions.Opacity((int)Math.Round(255.0 * (double)i / 10.0));
			}));
		Choice(stackPanel, "Numbers", () => UiMessages.Get(settings.CompactNumbers ? "Compact184M" : "Exact1842551"), () => new (string, Action)[2]
		{
			Option("Compact184M", () =>
			{
				actions.Numbers(obj: true);
			}),
			Option("Exact1842551", () =>
			{
				actions.Numbers(obj: false);
			})
		});
		Choice(stackPanel, "Skin", () => Skins.Normalize(settings.Skin), () => Skins.Names.Select((string v) => OptionText(v, () =>
		{
			actions.Skin(v);
		})));
		ColorChoice(stackPanel, "FriendlyTeamColor", () => settings.FriendlyColor, TeamColors.DefaultFriendly, actions.FriendlyColor);
		ColorChoice(stackPanel, "EnemyTeamColor", () => settings.EnemyColor, TeamColors.DefaultEnemy, actions.EnemyColor);
		stackPanel = Section(parent, "WindowSection", UiMessages.Get("WindowSectionIcon"));
		Toggle(stackPanel, "LockPosition", () => settings.LockPosition, actions.Lock);
		Toggle(stackPanel, "ClickThrough", () => settings.ClickThrough, actions.ClickThrough);
		stackPanel.Children.Add(Button("ResetWindowPosition", actions.ResetPosition));
		Toggle(stackPanel, "ShowKillApPopups", () => settings.ShowKillApPopups, actions.ShowKillApPopups);
		Toggle(stackPanel, "ShowInstanceEnemiesPopup", () => settings.ShowInstanceEnemiesPopup, actions.ShowInstanceEnemiesPopup);
		stackPanel.Children.Add(Button("Notifications", actions.Notifications));
		TextBlock measurements = new TextBlock
		{
			FontSize = 11.0,
			TextWrapping = TextWrapping.Wrap,
			Visibility = Visibility.Collapsed,
			Margin = new Thickness(0.0, 6.0, 0.0, 8.0)
		};
		measurements.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
		measurements.SetBinding(TextBlock.TextProperty, new Binding("QualityTooltip")
		{
			Source = overlay
		});
		stackPanel.Children.Add(Button("MeasurementDetails", () =>
		{
			measurements.Visibility = ((measurements.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
		}));
		stackPanel.Children.Add(measurements);
		stackPanel = Section(parent, "CopySection", UiMessages.Get("CopySectionIcon"));
		Choice(stackPanel, "PlayersInCopy", () => (settings.CopyTopN != 0) ? UiMessages.Format("Top0", settings.CopyTopN) : UiMessages.Get("Everyone"), () => new int[5] { 0, 3, 6, 12, 24 }.Select((int v) => OptionText((v == 0) ? UiMessages.Get("Everyone") : UiMessages.Format("Top0", v), () =>
		{
			settings.CopyTopN = v;
			settings.Save();
		})));
		Toggle(stackPanel, "ExcludeMobsFromCopy", () => settings.PlayersOnlyInCopy, (bool v) =>
		{
			settings.PlayersOnlyInCopy = v;
			settings.Save();
		});
		stackPanel = Section(parent, "IntegrationSection", UiMessages.Get("IntegrationSectionIcon"));
		Action setup = actions.Setup;
		if (setup != null)
		{
			stackPanel.Children.Add(Button("GameFolderPatch", setup));
		}
		stackPanel.Children.Add(Button("About", actions.About));
#if !PUBLIC_RELEASE
		if (onDebugPacketLog != null)
		{
			ToggleLiteral(stackPanel, "Debug packet log (.vpkt)", () => settings.DebugPacketLog, onDebugPacketLog);
		}
#endif
		Activated += (object? _, EventArgs _) =>
		{
			settingsWindow.RefreshValues();
		};
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				settingsWindow.Close();
				e.Handled = true;
			}
		};
		RefreshValues();
	}

	internal void RefreshValues()
	{
		foreach (Action refreshValue in _refreshValues)
		{
			refreshValue();
		}
	}

	private static string Percent(double value)
	{
		return UiMessages.Format("Symbol76", (int)Math.Round(value));
	}

	private static (string Text, Action Run) Option(string key, Action action)
	{
		return (Text: UiMessages.Get(key), Run: action);
	}

	private static (string Text, Action Run) OptionText(string text, Action action)
	{
		return (Text: text, Run: action);
	}

	private StackPanel Section(Panel parent, string key, string icon)
	{
		TextBlock textBlock = new TextBlock
		{
			Style = (Style)FindResource("SectionLabel"),
			Margin = new Thickness(0.0)
		};
		Run run = new Run(icon)
		{
			FontFamily = (FontFamily)FindResource("SettingsIconFont"),
			FontSize = 15.0,
			FontWeight = FontWeights.Normal
		};
		run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
		textBlock.Inlines.Add(run);
		textBlock.Inlines.Add(new Run(" "));
		textBlock.Inlines.Add(new Run(UiMessages.Get(key)));
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
		};
		Expander expander = new Expander();
		expander.Header = textBlock;
		expander.Content = stackPanel;
		expander.Style = (Style)FindResource("SettingsSectionExpander");
		Expander expander2 = expander;
		bool isExpanded = ((key == "SessionSection" || key == "CopySection") ? true : false);
		expander2.IsExpanded = isExpanded;
		expander.HorizontalContentAlignment = HorizontalAlignment.Stretch;
		expander.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		Expander expander3 = expander;
		expander3.SetResourceReference(Control.ForegroundProperty, "FgSoft");
		AutomationProperties.SetName((DependencyObject)(object)expander3, UiMessages.Get(key));
		parent.Children.Add(expander3);
		return stackPanel;
	}

	private Button Button(string key, Action action)
	{
		Button button = new Button();
		button.Content = UiMessages.Get(key);
		button.Style = (Style)FindResource("Chrome");
		button.MinHeight = 30.0;
		button.HorizontalContentAlignment = HorizontalAlignment.Left;
		button.Padding = new Thickness(0.0);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			action();
			RefreshValues();
		};
		return button;
	}

	private Grid Row(Panel parent, string key, FrameworkElement control)
	{
		Grid grid = new Grid
		{
			MinHeight = 34.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBlock textBlock = new TextBlock
		{
			Text = UiMessages.Get(key),
			FontSize = 11.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 4.0, 8.0, 4.0),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
		grid.Children.Add(textBlock);
		Grid.SetColumn(control, 1);
		grid.Children.Add(control);
		parent.Children.Add(grid);
		AutomationProperties.SetName((DependencyObject)(object)control, UiMessages.Get(key));
		return grid;
	}

	private void Choice(Panel parent, string key, Func<string> value, Func<IEnumerable<(string Text, Action Run)>> options)
	{
		Button button = new Button
		{
			Style = (Style)FindResource("Chip"),
			Height = 28.0,
			MinWidth = 104.0,
			MaxWidth = 170.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_refreshValues.Add(() =>
		{
			button.Content = value();
		});
		Row(parent, key, button);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			ContextMenu contextMenu = new ContextMenu
			{
				PlacementTarget = button,
				Placement = PlacementMode.Bottom
			};
			foreach (var option in options())
			{
				MenuItem menuItem = new MenuItem
				{
					Header = option.Item1,
					IsCheckable = true,
					IsChecked = (option.Item1 == value())
				};
				menuItem.Click += (object obj, RoutedEventArgs e) =>
				{
					option.Item2();
					RefreshValues();
				};
				contextMenu.Items.Add(menuItem);
			}
			button.ContextMenu = contextMenu;
			contextMenu.IsOpen = true;
		};
	}

	private void ApMultiplierChoice(Panel parent, Func<double> value, Action<double> change)
	{
		const string tooltip = "AP event multiplier used for Win/Lose in Dredgion & Arenas (no GP).\nKamar, EOB, Idgel Dome & IWW use GP automatically.";
		StackPanel panel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = tooltip
		};
		TextBox box = new TextBox
		{
			Width = 54.0,
			Height = 26.0,
			Padding = new Thickness(5.0, 2.0, 5.0, 2.0),
			VerticalContentAlignment = VerticalAlignment.Center,
			HorizontalContentAlignment = HorizontalAlignment.Right,
			BorderThickness = new Thickness(1.0),
			FontSize = 11.5,
			ToolTip = tooltip
		};
		box.SetResourceReference(Control.BackgroundProperty, "ChipFill");
		box.SetResourceReference(Control.ForegroundProperty, "Fg");
		box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Fg");
		box.SetResourceReference(Control.BorderBrushProperty, "ChipEdge");
		TextBlock xLabel = new TextBlock
		{
			Text = "x",
			FontSize = 11.5,
			Margin = new Thickness(3.0, 0.0, 5.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		xLabel.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
		Button presetBtn = new Button
		{
			Style = (Style)FindResource("Chip"),
			Height = 26.0,
			MinWidth = 26.0,
			Padding = new Thickness(6.0, 0.0, 6.0, 0.0),
			Content = "▾",
			ToolTip = "Quick AP multiplier presets"
		};
		panel.Children.Add(box);
		panel.Children.Add(xLabel);
		panel.Children.Add(presetBtn);

		void SyncText()
		{
			double v = AionDps.Core.Model.PvpOutcomeDetector.ClampMultiplier(value());
			box.Text = v.ToString("0.##", CultureInfo.InvariantCulture);
		}
		void CommitText()
		{
			string raw = (box.Text ?? "").Trim().TrimEnd('x', 'X').Replace(',', '.');
			if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && parsed >= 0.1 && parsed <= 20.0)
			{
				change(Math.Round(parsed, 2));
				RefreshValues();
			}
			else
			{
				SyncText();
			}
		}
		_refreshValues.Add(SyncText);
		box.LostFocus += (object _, RoutedEventArgs _) => CommitText();
		box.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				CommitText();
				e.Handled = true;
			}
		};
		presetBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ContextMenu cm = new ContextMenu
			{
				PlacementTarget = presetBtn,
				Placement = PlacementMode.Bottom
			};
			double cur = AionDps.Core.Model.PvpOutcomeDetector.ClampMultiplier(value());
			double[] presets = new double[6] { 1.0, 1.25, 1.5, 2.0, 2.5, 3.0 };
			foreach (double p in presets)
			{
				double mult = p;
				string lbl = (mult == 1.0) ? "1.0x (Normal)" : $"{mult.ToString("0.##", CultureInfo.InvariantCulture)}x";
				MenuItem mi = new MenuItem
				{
					Header = lbl,
					IsCheckable = true,
					IsChecked = Math.Abs(cur - mult) < 0.005
				};
				mi.Click += (object _, RoutedEventArgs _) =>
				{
					change(mult);
					RefreshValues();
				};
				cm.Items.Add(mi);
			}
			presetBtn.ContextMenu = cm;
			cm.IsOpen = true;
		};

		Grid grid = new Grid
		{
			MinHeight = 34.0,
			ToolTip = tooltip
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		TextBlock textBlock = new TextBlock
		{
			Text = "AP multiplier (Win/Lose)",
			FontSize = 11.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 4.0, 8.0, 4.0),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
		grid.Children.Add(textBlock);
		Grid.SetColumn(panel, 1);
		grid.Children.Add(panel);
		parent.Children.Add(grid);
	}

	private void Toggle(Panel parent, string key, Func<bool> value, Action<bool> change)
	{
		ToggleButton toggle = new ToggleButton
		{
			Style = (Style)FindResource("FollowFightChip"),
			MinWidth = 72.0,
			Height = 26.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_refreshValues.Add(() =>
		{
			toggle.IsChecked = value();
			toggle.Content = UiMessages.Get(value() ? "SettingOn" : "SettingOff");
		});
		Row(parent, key, toggle);
		toggle.Click += (object _, RoutedEventArgs _) =>
		{
			change(toggle.IsChecked == true);
			RefreshValues();
		};
	}

#if !PUBLIC_RELEASE
	private void ToggleLiteral(Panel parent, string label, Func<bool> value, Action<bool> change)
	{
		ToggleButton toggle = new ToggleButton
		{
			Style = (Style)FindResource("FollowFightChip"),
			MinWidth = 72.0,
			Height = 26.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		_refreshValues.Add(() =>
		{
			toggle.IsChecked = value();
			toggle.Content = UiMessages.Get(value() ? "SettingOn" : "SettingOff");
		});
		Grid grid = new Grid { MinHeight = 34.0 };
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			FontSize = 11.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 4.0, 8.0, 4.0),
			TextWrapping = TextWrapping.Wrap
		};
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, "FgSoft");
		grid.Children.Add(textBlock);
		Grid.SetColumn(toggle, 1);
		grid.Children.Add(toggle);
		parent.Children.Add(grid);
		toggle.Click += (object _, RoutedEventArgs _) =>
		{
			change(toggle.IsChecked == true);
			RefreshValues();
		};
	}
#endif

	private void ColorChoice(Panel parent, string key, Func<string> value, string fallback, Action<string> change)
	{
		Border swatch = new Border
		{
			Width = 12.0,
			Height = 12.0,
			CornerRadius = new CornerRadius(2.0),
			Margin = new Thickness(0.0, 0.0, 7.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock label = new TextBlock
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		StackPanel content = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		content.Children.Add(swatch);
		content.Children.Add(label);
		Button button = new Button
		{
			Style = (Style)FindResource("ChipBtn"),
			Height = 26.0,
			Padding = new Thickness(8.0, 0.0, 8.0, 0.0),
			MinWidth = 96.0,
			Content = content,
			VerticalAlignment = VerticalAlignment.Center
		};
		_refreshValues.Add(() =>
		{
			string hex = TeamColors.Normalize(value(), fallback);
			swatch.Background = TeamColors.MakeBrush(hex);
			label.Text = TeamColors.LabelFor(hex, fallback);
		});
		Row(parent, key, button);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			ContextMenu menu = new ContextMenu
			{
				PlacementTarget = button,
				Placement = PlacementMode.Bottom
			};
			string current = TeamColors.Normalize(value(), fallback);
			foreach (var (name, hex) in TeamColors.Presets)
			{
				string chosen = hex;
				StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
				sp.Children.Add(new Border
				{
					Width = 12.0,
					Height = 12.0,
					CornerRadius = new CornerRadius(2.0),
					Background = TeamColors.MakeBrush(chosen),
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				});
				sp.Children.Add(new TextBlock
				{
					Text = $"{name} ({chosen})",
					VerticalAlignment = VerticalAlignment.Center
				});
				MenuItem mi = new MenuItem
				{
					Header = sp,
					IsCheckable = true,
					IsChecked = chosen.Equals(current, StringComparison.OrdinalIgnoreCase)
				};
				mi.Click += (object _, RoutedEventArgs _) =>
				{
					change(chosen);
					RefreshValues();
				};
				menu.Items.Add(mi);
			}
			menu.Items.Add(new Separator());
			StackPanel customPanel = new StackPanel { Width = 175.0 };
			customPanel.Children.Add(new TextBlock
			{
				Text = UiMessages.Get("CustomHexColor"),
				FontSize = 11.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
			DockPanel inputRow = new DockPanel();
			TextBox hexBox = new TextBox
			{
				Text = current,
				Height = 24.0,
				Padding = new Thickness(6.0, 2.0, 6.0, 2.0),
				VerticalContentAlignment = VerticalAlignment.Center
			};
			hexBox.SetResourceReference(Control.BackgroundProperty, "ChipFill");
			hexBox.SetResourceReference(Control.ForegroundProperty, "Fg");
			hexBox.SetResourceReference(Control.BorderBrushProperty, "ChipEdge");
			Button applyBtn = new Button
			{
				Content = UiMessages.Get("ApplyColor"),
				Style = (Style)FindResource("ChipBtn"),
				Height = 24.0,
				Padding = new Thickness(8.0, 0.0, 8.0, 0.0),
				Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
			};
			applyBtn.Click += (object _, RoutedEventArgs _) =>
			{
				string norm = TeamColors.Normalize(hexBox.Text, current);
				change(norm);
				RefreshValues();
				menu.IsOpen = false;
			};
			DockPanel.SetDock(applyBtn, Dock.Right);
			inputRow.Children.Add(applyBtn);
			inputRow.Children.Add(hexBox);
			customPanel.Children.Add(inputRow);
			menu.Items.Add(new MenuItem
			{
				Header = customPanel,
				StaysOpenOnClick = true,
				Style = (Style)FindResource("MenuInput")
			});
			menu.IsOpen = true;
		};
	}

	internal static bool ConfirmReset(Window owner, Brush panel)
	{
		Window dialog = new Window
		{
			Owner = owner,
			Title = UiMessages.Get("ResetConfirmTitle"),
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			Width = 320.0,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			ShowInTaskbar = false,
			Topmost = true
		};
		Border border = new Border
		{
			Background = panel,
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(18.0),
			CornerRadius = (CornerRadius)owner.FindResource("PanelRadius")
		};
		border.SetResourceReference(Border.BorderBrushProperty, "PanelEdge");
		border.SetResourceReference(TextElement.ForegroundProperty, "Fg");
		StackPanel stackPanel = (StackPanel)(border.Child = new StackPanel());
		dialog.Content = border;
		stackPanel.Children.Add(new TextBlock
		{
			Text = UiMessages.Get("ResetConfirmTitle"),
			FontSize = 17.0,
			FontWeight = FontWeights.SemiBold
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = UiMessages.Get("ResetConfirmBody"),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 11.0,
			Margin = new Thickness(0.0, 12.0, 0.0, 18.0)
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button cancel = new Button
		{
			Content = UiMessages.Get("CancelAction"),
			IsCancel = true,
			Style = (Style)owner.FindResource("ChipBtn"),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Button button = new Button
		{
			Content = UiMessages.Get("ConfirmResetAction"),
			Style = (Style)owner.FindResource("ChipBtn"),
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			dialog.DialogResult = true;
		};
		cancel.Click += (object _, RoutedEventArgs _) =>
		{
			dialog.DialogResult = false;
		};
		stackPanel2.Children.Add(cancel);
		stackPanel2.Children.Add(button);
		stackPanel.Children.Add(stackPanel2);
		dialog.Loaded += (object _, RoutedEventArgs _) =>
		{
			cancel.Focus();
		};
		return dialog.ShowDialog() == true;
	}
}
