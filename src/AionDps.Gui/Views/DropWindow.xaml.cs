using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class DropWindow : Window, IComponentConnector
{
	private readonly UiSettings _s;

	private readonly double _scale;

	private readonly Action _reset;

	private DateTime _resetAt = DateTime.MinValue;

	private bool _itemsOpen = true;

	private bool _gridView;

	private bool _sortByCount;

	private long _lootVersion = -1L;

	private uint? _selected;

	private IReadOnlyList<LootRow> _loot = Array.Empty<LootRow>();

	private readonly List<(Button Chip, int Value)> _scopeChips = new List<(Button, int)>();

	private readonly List<(CheckBox Check, int Bit)> _gradeChecks = new List<(CheckBox, int)>();

	private readonly ImageSource _unknownClassIcon = new BitmapImage(UiAssets.At("Assets/Classes/unknownclass.png"));

	private static readonly (int Bit, string Label, string Brush)[] Grades = new (int, string, string)[6]
	{
		(2, UiMessages.Get("CommonMobs"), "GradeCommon"),
		(4, UiMessages.Get("Superior"), "GradeSuperior"),
		(8, UiMessages.Get("Heroic"), "GradeHeroic"),
		(16, UiMessages.Get("Fabled"), "GradeFabled"),
		(32, UiMessages.Get("Eternal"), "GradeEternal"),
		(64, UiMessages.Get("Mythic"), "GradeMythic")
	};

	private static readonly (int Value, string Label, string Tip)[] Scopes = new (int, string, string)[4]
	{
		(0, UiMessages.Get("Everyone"), UiMessages.Get("EveryPickupTheMeterSaw")),
		(1, UiMessages.Get("Me"), UiMessages.Get("OnlyWhatIPickedUp")),
		(2, UiMessages.Get("Party"), UiMessages.Get("MyPartySPickupsMineIncluded")),
		(3, UiMessages.Get("Alliance"), UiMessages.Get("MyAllianceSPickupsMineIncluded"))
	};

	private const int RollsInView = 3;

	public DropWindow(UiSettings settings, Brush panelBrush, double scale, Action reset)
	{
		InitializeComponent();
		_s = settings;
		_scale = scale;
		_reset = reset;
		Root.Background = panelBrush;
		Width = 440.0 * scale;
		if (Math.Abs(scale - 1.0) > 0.001)
		{
			FrameworkElement[] array = new FrameworkElement[3] { Root, GradesBody, DetailBody };
			for (int i = 0; i < array.Length; i++)
			{
				array[i].LayoutTransform = new ScaleTransform(scale, scale);
			}
			TextOptions.SetTextFormattingMode((DependencyObject)(object)Root, (TextFormattingMode)0);
		}
		BuildScopes();
		BuildGrades();
		PaintGrades();
		PaintView();
		RebuildItems();
		Paint(0L, 0L, 0L, 0L, 0L, DateTime.UtcNow);
		GradesPopup.Opened += (object? _, EventArgs _) =>
		{
			RaiseHwnd(GradesBody);
		};
		DetailPopup.Opened += (object? _, EventArgs _) =>
		{
			RaiseHwnd(DetailBody);
		};
		DetailPopup.Closed += (object? _, EventArgs _) =>
		{
			_selected = null;
			PaintSelection();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			KeepOnScreen();
		};
		Closed += (object? _, EventArgs _) =>
		{
			GradesPopup.IsOpen = false;
			DetailPopup.IsOpen = false;
		};
		PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0008: Invalid comparison between Unknown and I4
			if ((int)e.Key == 13)
			{
				if (GradesPopup.IsOpen)
				{
					GradesPopup.IsOpen = false;
					GradeButton.Focus();
				}
				else if (DetailPopup.IsOpen)
				{
					DetailPopup.IsOpen = false;
				}
				else
				{
					Close();
				}
				e.Handled = true;
			}
		};
	}

	public void Refresh(MeterSnapshot snapshot)
	{
		if (!(snapshot.DropSinceUtc < _resetAt))
		{
			Paint(snapshot.DropKinah, snapshot.DropExp, snapshot.DropAp, snapshot.DropApLost, snapshot.DropMobs, snapshot.DropSinceUtc);
			CharacterText.Text = snapshot.SelfName;
			if (snapshot.LootVersion != _lootVersion)
			{
				_lootVersion = snapshot.LootVersion;
				_loot = snapshot.Loot;
				RebuildItems();
			}
		}
	}

	private void Paint(long kinah, long xp, long ap, long apLost, long mobs, DateTime sinceUtc)
	{
		TimeSpan elapsed = DateTime.UtcNow - sinceUtc;
		if (elapsed < TimeSpan.Zero)
		{
			elapsed = TimeSpan.Zero;
		}
		KinahText.Text = Num.Exact(kinah);
		KinahRate.Text = Rate(kinah);
		XpText.Text = Num.Exact(xp);
		XpRate.Text = Rate(xp);
		ApText.Text = Num.Exact(ap);
		ApRate.Text = Rate(ap);
		MobsText.Text = Num.Exact(mobs);
		MobsRate.Text = Rate(mobs);
		ApLostText.Text = ((apLost > 0) ? UiMessages.Format("LootApLost", Num.Exact(apLost)) : "");
		ApLostText.Visibility = ((apLost <= 0) ? Visibility.Collapsed : Visibility.Visible);
		SinceText.Text = UiMessages.Format("LootSince", sinceUtc.ToLocalTime());
		ElapsedText.Text = UiMessages.Format("LootElapsed", (long)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);
		string Rate(long value)
		{
			if (value <= 0 || !(elapsed.TotalMinutes >= 1.0))
			{
				return UiMessages.Get("MetricUnavailable");
			}
			return Num.Exact(Math.Round((double)value / elapsed.TotalHours));
		}
	}

	private void BuildScopes()
	{
		(int, string, string)[] scopes = Scopes;
		for (int i = 0; i < scopes.Length; i++)
		{
			(int, string, string) tuple = scopes[i];
			int value = tuple.Item1;
			string item = tuple.Item2;
			string item2 = tuple.Item3;
			Button button = new Button
			{
				Content = item,
				Style = (Style)FindResource("Chrome"),
				FontSize = 12.5,
				Height = 31.0,
				Padding = new Thickness(0.0, 0.0, 0.0, 5.0),
				Margin = new Thickness(0.0, 0.0, 18.0, 0.0),
				ToolTip = item2
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_s.DropScope = value;
				_s.Save();
				PaintScope();
				RebuildItems();
			};
			AutomationProperties.SetName((DependencyObject)(object)button, item);
			_scopeChips.Add((button, value));
			ScopeRow.Children.Add(button);
		}
		PaintScope();
	}

	private void PaintScope()
	{
		foreach (var (button, num) in _scopeChips)
		{
			button.SetResourceReference(Control.ForegroundProperty, (_s.DropScope == num) ? "Accent" : "FgFaint");
		}
		ScopeSummary.Text = Scopes.FirstOrDefault(((int Value, string Label, string Tip) x) => x.Value == _s.DropScope, Scopes[0]).Label;
	}

	private void BuildGrades()
	{
		(int, string, string)[] grades = Grades;
		for (int i = 0; i < grades.Length; i++)
		{
			(int, string, string) tuple = grades[i];
			int bit = tuple.Item1;
			string item = tuple.Item2;
			string item2 = tuple.Item3;
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new Border
			{
				Width = 7.0,
				Height = 7.0,
				Background = (Brush)FindResource(item2),
				Margin = new Thickness(0.0, 0.0, 9.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			});
			stackPanel.Children.Add(Label(item, 13.0));
			CheckBox check = new CheckBox
			{
				Content = stackPanel,
				Style = (Style)FindResource("LootCheck"),
				IsChecked = ((_s.DropGrades & bit) != 0)
			};
			AutomationProperties.SetName((DependencyObject)(object)check, item);
			check.Click += (object _, RoutedEventArgs _) =>
			{
				_s.DropGrades = ((check.IsChecked == true) ? (_s.DropGrades | bit) : (_s.DropGrades & ~bit));
				_s.Save();
				PaintGrades();
				RebuildItems();
			};
			_gradeChecks.Add((check, bit));
			GradeOptions.Children.Add(check);
		}
	}

	private void PaintGrades()
	{
		foreach (var gradeCheck in _gradeChecks)
		{
			CheckBox item = gradeCheck.Check;
			int item2 = gradeCheck.Bit;
			item.IsChecked = (_s.DropGrades & item2) != 0;
		}
		int num = Grades.Count(((int Bit, string Label, string Brush) x) => (_s.DropGrades & x.Bit) != 0);
		Button gradeButton = GradeButton;
		string content;
		if (num == Grades.Length)
		{
			content = UiMessages.Get("LootAllGrades");
		}
		else
		{
			content = ((num == 0) ? UiMessages.Get("LootNoGrades") : UiMessages.Format("LootSelectedGrades", num, Grades.Length));
		}
		gradeButton.Content = content;
	}

	private void Grades_Click(object sender, RoutedEventArgs e)
	{
		GradesPopup.IsOpen = !GradesPopup.IsOpen;
	}

	private void GradesAll_Click(object sender, RoutedEventArgs e)
	{
		SetGrades(Grades.Aggregate(0, (int mask, (int Bit, string Label, string Brush) grade) => mask | grade.Bit));
	}

	private void GradesNone_Click(object sender, RoutedEventArgs e)
	{
		SetGrades(0);
	}

	private void GradesDone_Click(object sender, RoutedEventArgs e)
	{
		GradesPopup.IsOpen = false;
		GradeButton.Focus();
	}

	private void SetGrades(int mask)
	{
		_s.DropGrades = mask;
		_s.Save();
		PaintGrades();
		RebuildItems();
	}

	private static int FilterBit(byte quality)
	{
		bool flag;
		switch (quality)
		{
		case 4:
		case 8:
		case 16:
		case 32:
		case 64:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return 2;
		}
		return quality;
	}

	private Brush GradeBrush(byte quality)
	{
		return (Brush)FindResource((quality == 1) ? "GradeJunk" : Grades.Single(((int Bit, string Label, string Brush) x) => x.Bit == FilterBit(quality)).Brush);
	}

	private bool InScope(LootScope scope)
	{
		return _s.DropScope switch
		{
			1 => scope == LootScope.Me, 
			2 => scope - 1 <= LootScope.Me, 
			3 => scope - 1 <= LootScope.Party, 
			_ => true, 
		};
	}

	private (List<LootLooter> Looters, long Count) Scoped(LootRow row)
	{
		List<LootLooter> list = row.Looters.Where((LootLooter x) => InScope(x.Scope)).ToList();
		return (Looters: list, Count: list.Sum((LootLooter x) => x.Count));
	}

	private void Search_Changed(object sender, TextChangedEventArgs e)
	{
		if (_s != null)
		{
			RebuildItems();
		}
	}

	private void Sort_Click(object sender, RoutedEventArgs e)
	{
		ContextMenu contextMenu = new ContextMenu
		{
			PlacementTarget = SortButton
		};
		(bool, string)[] array = new (bool, string)[2]
		{
			(false, UiMessages.Get("LootSortName")),
			(true, UiMessages.Get("LootSortQuantity"))
		};
		for (int i = 0; i < array.Length; i++)
		{
			(bool, string) tuple = array[i];
			bool byCount = tuple.Item1;
			string item = tuple.Item2;
			MenuItem menuItem = new MenuItem
			{
				Header = item,
				IsCheckable = true,
				IsChecked = (_sortByCount == byCount)
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				_sortByCount = byCount;
				PaintView();
				RebuildItems();
			};
			contextMenu.Items.Add(menuItem);
		}
		SortButton.ContextMenu = contextMenu;
		contextMenu.IsOpen = true;
	}

	private void ListView_Click(object sender, RoutedEventArgs e)
	{
		_gridView = false;
		PaintView();
		RebuildItems();
	}

	private void GridView_Click(object sender, RoutedEventArgs e)
	{
		_gridView = true;
		PaintView();
		RebuildItems();
	}

	private void PaintView()
	{
		ItemList.Visibility = (_gridView ? Visibility.Collapsed : Visibility.Visible);
		ItemGrid.Visibility = ((!_gridView) ? Visibility.Collapsed : Visibility.Visible);
		ListViewButton.SetResourceReference(Control.ForegroundProperty, _gridView ? "FgFaint" : "Accent");
		GridViewButton.SetResourceReference(Control.ForegroundProperty, _gridView ? "Accent" : "FgFaint");
		AutomationProperties.SetItemStatus((DependencyObject)(object)ListViewButton, _gridView ? UiMessages.Get("LootViewInactive") : UiMessages.Get("LootViewActive"));
		AutomationProperties.SetItemStatus((DependencyObject)(object)GridViewButton, _gridView ? UiMessages.Get("LootViewActive") : UiMessages.Get("LootViewInactive"));
		SortButton.Content = (_sortByCount ? UiMessages.Get("LootSortQuantity") : UiMessages.Get("LootSortName"));
		ItemsBtn.Content = (_itemsOpen ? UiMessages.Get("LootHideItems") : UiMessages.Get("LootShowItems"));
	}

	private void RebuildItems()
	{
		IEnumerable<(LootRow, (List<LootLooter>, long))> source = from row in _loot
			select (Row: row, Scoped: Scoped(row)) into x
			where x.Scoped.Count > 0 && (_s.DropGrades & FilterBit(x.Row.Quality)) != 0 && x.Row.Name.Contains(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase)
			select x;
		(LootRow, (List<LootLooter>, long))[] array = (_sortByCount ? source.OrderByDescending(((LootRow Row, (List<LootLooter> Looters, long Count) Scoped) x) => x.Scoped.Count).ThenBy(((LootRow Row, (List<LootLooter> Looters, long Count) Scoped) x) => x.Row.Name, StringComparer.OrdinalIgnoreCase) : source.OrderBy(((LootRow Row, (List<LootLooter> Looters, long Count) Scoped) x) => x.Row.Name, StringComparer.OrdinalIgnoreCase)).ThenBy(((LootRow Row, (List<LootLooter> Looters, long Count) Scoped) x) => x.Row.TemplateId).ToArray();
		double verticalOffset = ItemScroll.VerticalOffset;
		ItemList.Children.Clear();
		ItemGrid.Children.Clear();
		(LootRow, (List<LootLooter>, long))[] array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			(LootRow, (List<LootLooter>, long)) tuple = array2[num];
			Button element = ItemButton(tuple.Item1, tuple.Item2.Item2);
			if (_gridView)
			{
				ItemGrid.Children.Add(element);
			}
			else
			{
				ItemList.Children.Add(element);
			}
		}
		EmptyText.Visibility = ((array.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
		EmptyText.Text = ((_loot.Count == 0) ? UiMessages.Get("NoLootYet") : UiMessages.Get("LootNoMatching"));
		TypeCount.Text = ((array.Length == 1) ? UiMessages.Get("LootOneType") : UiMessages.Format("LootTypes", array.Length));
		long num2 = array.Sum(((LootRow Row, (List<LootLooter> Looters, long Count) Scoped) x) => x.Scoped.Count);
		ItemsNote.Text = ((num2 == 1) ? UiMessages.Get("LootOneItem") : UiMessages.Format("LootItems", Num.Exact(num2)));
		uint? selected = _selected;
		if (selected.HasValue)
		{
			uint id = selected.GetValueOrDefault();
			(LootRow, (List<LootLooter>, long)) tuple2 = array.FirstOrDefault(((LootRow Row, (List<LootLooter> Looters, long Count) Scoped) x) => x.Row.TemplateId == id);
			if (tuple2.Item1 == null)
			{
				_selected = null;
				DetailPopup.IsOpen = false;
			}
			else
			{
				RenderDetails(tuple2.Item1, tuple2.Item2.Item1, tuple2.Item2.Item2);
			}
		}
		PaintSelection();
		ItemScroll.ScrollToVerticalOffset(verticalOffset);
	}

	private Button ItemButton(LootRow row, long count)
	{
		Brush foreground = GradeBrush(row.Quality);
		Grid grid = new Grid();
		if (!_gridView)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(44.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(16.0)
			});
		}
		Border element = ItemImage(row, _gridView ? 46 : 34);
		grid.Children.Add(element);
		TextBlock textBlock = Label(Num.Exact(count), _gridView ? 13 : 16, "FgDim", number: true);
		textBlock.HorizontalAlignment = HorizontalAlignment.Right;
		if (_gridView)
		{
			textBlock.Background = (Brush)FindResource("MenuBg");
			textBlock.Padding = new Thickness(2.0, 0.0, 2.0, 0.0);
			textBlock.VerticalAlignment = VerticalAlignment.Bottom;
			textBlock.Margin = new Thickness(0.0, 0.0, 2.0, 2.0);
		}
		else
		{
			TextBlock textBlock2 = Label(row.Name, 13.5);
			textBlock2.Foreground = foreground;
			textBlock2.TextTrimming = TextTrimming.CharacterEllipsis;
			textBlock2.Margin = new Thickness(10.0, 0.0, 5.0, 0.0);
			Grid.SetColumn(textBlock2, 1);
			grid.Children.Add(textBlock2);
			Grid.SetColumn(textBlock, 2);
			TextBlock textBlock3 = Label(UiMessages.Get("LootDetailsArrow"), 14.0, "FgFaint");
			textBlock3.HorizontalAlignment = HorizontalAlignment.Right;
			Grid.SetColumn(textBlock3, 3);
			grid.Children.Add(textBlock3);
		}
		grid.Children.Add(textBlock);
		Button button = new Button
		{
			Content = grid,
			Tag = row.TemplateId,
			Style = (Style)FindResource("Chrome"),
			Height = (_gridView ? 50 : 48),
			Padding = new Thickness(_gridView ? 2 : 8, 0.0, _gridView ? 2 : 8, 0.0),
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			ToolTip = row.Name
		};
		if (_gridView)
		{
			button.Width = 50.0;
			button.Margin = new Thickness(3.0);
		}
		AutomationProperties.SetName((DependencyObject)(object)button, UiMessages.Format("0X1", row.Name, count));
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_selected = row.TemplateId;
			LootRow lootRow = _loot.FirstOrDefault((LootRow x) => x.TemplateId == row.TemplateId);
			if (lootRow != null)
			{
				(List<LootLooter>, long) tuple = Scoped(lootRow);
				RenderDetails(lootRow, tuple.Item1, tuple.Item2);
				DetailPopup.IsOpen = true;
				PaintSelection();
			}
		};
		return button;
	}

	private Border ItemImage(LootRow row, double size)
	{
		ImageSource imageSource = ItemIcons.Get(row.Icon);
		return new Border
		{
			Width = size,
			Height = size,
			BorderThickness = new Thickness(1.0),
			BorderBrush = GradeBrush(row.Quality),
			Padding = new Thickness(1.0),
			Child = ((imageSource != null) ? ((FrameworkElement)new Image
			{
				Source = imageSource,
				Stretch = Stretch.Uniform
			}) : ((FrameworkElement)Label(Initials(row.Name), 13.0)))
		};
	}

	private TextBlock Label(string text, double size, string brush = "Fg", bool number = false)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = size,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (number)
		{
			textBlock.Style = (Style)FindResource("NumberText");
		}
		textBlock.SetResourceReference(TextBlock.ForegroundProperty, brush);
		return textBlock;
	}

	private void PaintSelection()
	{
		foreach (Button item in ItemList.Children.OfType<Button>().Concat(ItemGrid.Children.OfType<Button>()))
		{
			item.Background = (object.Equals(item.Tag, _selected) ? ((Brush)FindResource("MenuHi")) : Brushes.Transparent);
		}
	}

	private void RenderDetails(LootRow row, List<LootLooter> looters, long count)
	{
		double verticalOffset = DetailScroll.VerticalOffset;
		DetailContent.Children.Clear();
		DockPanel dockPanel = new DockPanel();
		Border border = ItemImage(row, 40.0);
		border.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		dockPanel.Children.Add(border);
		StackPanel stackPanel = new StackPanel();
		TextBlock textBlock = Label(row.Name, 14.0);
		textBlock.Foreground = GradeBrush(row.Quality);
		textBlock.FontWeight = FontWeights.SemiBold;
		textBlock.TextWrapping = TextWrapping.Wrap;
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(Label(Grades.Single(((int Bit, string Label, string Brush) x) => x.Bit == FilterBit(row.Quality)).Label, 12.0, "FgFaint"));
		dockPanel.Children.Add(stackPanel);
		DetailContent.Children.Add(dockPanel);
		TextBlock textBlock2 = Label(UiMessages.Get("LootCollectedBy"), 11.5, "FgFaint");
		textBlock2.Margin = new Thickness(0.0, 15.0, 0.0, 7.0);
		DetailContent.Children.Add(textBlock2);
		foreach (LootLooter looter in looters)
		{
			DockPanel dockPanel2 = new DockPanel
			{
				Margin = new Thickness(0.0, 5.0, 0.0, 5.0)
			};
			TextBlock element = Label(Num.Exact(looter.Count), 14.0, "FgDim", number: true);
			DockPanel.SetDock(element, Dock.Right);
			dockPanel2.Children.Add(element);
			Image image = new Image
			{
				Source = (ActorRowVm.IconFor(looter.Class) ?? _unknownClassIcon),
				Width = 16.0,
				Height = 16.0,
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = ((looter.Class == PlayerClass.Unknown) ? UiMessages.Get("LootClassUnknown") : PlayerClasses.Name(looter.Class))
			};
			RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
			AutomationProperties.SetName((DependencyObject)(object)image, image.ToolTip.ToString());
			dockPanel2.Children.Add(image);
			dockPanel2.Children.Add(Label(looter.Name, 13.0));
			DetailContent.Children.Add(dockPanel2);
		}
		Border border2 = new Border
		{
			Name = "LootCollectorsDivider",
			Height = 1.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 10.0)
		};
		border2.SetResourceReference(Border.BackgroundProperty, "HeaderLine");
		DetailContent.Children.Add(border2);
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		TextBlock element2 = Label(Num.Exact(count), 16.0, "Fg", number: true);
		DockPanel.SetDock(element2, Dock.Right);
		dockPanel3.Children.Add(element2);
		dockPanel3.Children.Add(Label(UiMessages.Get("LootTotalCollected"), 12.0, "FgFaint"));
		DetailContent.Children.Add(dockPanel3);
		TextBlock textBlock3 = Label(UiMessages.Get("LootRollResults"), 11.5, "FgFaint");
		textBlock3.Margin = new Thickness(0.0, 8.0, 0.0, 8.0);
		DetailContent.Children.Add(textBlock3);
		if (row.Rolls.Count > 0)
		{
			DetailContent.Children.Add(RollsView(row, out ScrollViewer _, out List<FrameworkElement> _));
		}
		else
		{
			DetailContent.Children.Add(Label(UiMessages.Get("LootNoRoll"), 12.0, "FgFaint"));
		}
		DetailScroll.ScrollToVerticalOffset(verticalOffset);
	}

	private void Items_Click(object sender, RoutedEventArgs e)
	{
		_itemsOpen = !_itemsOpen;
		ItemsPanel.Visibility = ((!_itemsOpen) ? Visibility.Collapsed : Visibility.Visible);
		if (!_itemsOpen)
		{
			DetailPopup.IsOpen = false;
			GradesPopup.IsOpen = false;
		}
		PaintView();
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(KeepOnScreen), (DispatcherPriority)6, Array.Empty<object>());
	}

	private void DetailClose_Click(object sender, RoutedEventArgs e)
	{
		DetailPopup.IsOpen = false;
	}

	private void Reset_Click(object sender, RoutedEventArgs e)
	{
		if (ConfirmReset())
		{
			_resetAt = DateTime.UtcNow;
			_reset();
			Paint(0L, 0L, 0L, 0L, 0L, _resetAt);
			_loot = Array.Empty<LootRow>();
			_lootVersion = -1L;
			_selected = null;
			DetailPopup.IsOpen = false;
			RebuildItems();
		}
	}

	private bool ConfirmReset()
	{
		Window dialog = new Window
		{
			Title = UiMessages.Get("LootResetTitle"),
			Owner = this,
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ShowInTaskbar = false,
			Topmost = true,
			SizeToContent = SizeToContent.Height,
			Width = 360.0 * _scale,
			ResizeMode = ResizeMode.NoResize,
			WindowStartupLocation = WindowStartupLocation.CenterOwner
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(18.0)
		};
		if (Math.Abs(_scale - 1.0) > 0.001)
		{
			stackPanel.LayoutTransform = new ScaleTransform(_scale, _scale);
		}
		stackPanel.Children.Add(Label(UiMessages.Get("LootResetTitle"), 16.0, "Parchment"));
		TextBlock textBlock = Label(UiMessages.Get("LootResetCopy"), 13.0, "FgDim");
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 12.0, 0.0, 20.0);
		stackPanel.Children.Add(textBlock);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		Button cancel = new Button
		{
			Content = UiMessages.Get("CancelAction"),
			IsCancel = true,
			IsDefault = true,
			Style = (Style)FindResource("Chrome"),
			FontSize = 12.5,
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0)
		};
		Button button = new Button
		{
			Content = UiMessages.Get("LootResetCounters"),
			Style = (Style)FindResource("ChipBtn"),
			FontSize = 12.5,
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0)
		};
		cancel.Click += (object _, RoutedEventArgs _) =>
		{
			dialog.DialogResult = false;
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			dialog.DialogResult = true;
		};
		stackPanel2.Children.Add(cancel);
		stackPanel2.Children.Add(button);
		stackPanel.Children.Add(stackPanel2);
		Border border = new Border
		{
			Child = stackPanel,
			Background = (Brush)FindResource("MenuBg"),
			BorderBrush = (Brush)FindResource("MenuEdge"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(4.0)
		};
		TextElement.SetFontFamily((DependencyObject)(object)border, (FontFamily)FindResource("UiFont"));
		dialog.Content = border;
		dialog.Loaded += (object _, RoutedEventArgs _) =>
		{
			cancel.Focus();
		};
		return dialog.ShowDialog() == true;
	}

	public void ReassertTopmost()
	{
		nint handle = new WindowInteropHelper(this).Handle;
		bool captureActive = Win32.IsScreenCaptureActive();
		if (handle != IntPtr.Zero && IsVisible)
		{
			Win32.SetWindowPos(handle, captureActive ? Win32.HWND_NOTOPMOST : Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
		}
		if (captureActive)
		{
			return;
		}
		if (GradesPopup.IsOpen)
		{
			RaiseHwnd(GradesBody);
		}
		if (DetailPopup.IsOpen)
		{
			RaiseHwnd(DetailBody);
		}
	}

	private static void RaiseHwnd(Visual visual)
	{
		if (PresentationSource.FromVisual(visual) is HwndSource hwndSource && hwndSource.Handle != IntPtr.Zero)
		{
			Win32.SetWindowPos(hwndSource.Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
		}
	}

	private void KeepOnScreen()
	{
		nint handle = new WindowInteropHelper(this).Handle;
		if (handle == IntPtr.Zero)
		{
			return;
		}
		nint num = Win32.MonitorFromWindow(handle, 2u);
		Win32.MONITORINFO lpmi = new Win32.MONITORINFO
		{
			cbSize = Marshal.SizeOf<Win32.MONITORINFO>()
		};
		if (num != IntPtr.Zero && Win32.GetMonitorInfoW(num, ref lpmi))
		{
			DpiScale dpi = VisualTreeHelper.GetDpi(this);
			double val = (double)lpmi.rcWork.Left / dpi.DpiScaleX;
			double num2 = (double)lpmi.rcWork.Top / dpi.DpiScaleY;
			double num3 = (double)lpmi.rcWork.Right / dpi.DpiScaleX;
			double num4 = (double)lpmi.rcWork.Bottom / dpi.DpiScaleY;
			WindowScroll.MaxHeight = Math.Max(100.0, (num4 - num2) / _scale - 2.0);
			DetailScroll.MaxHeight = Math.Min(420.0, Math.Max(100.0, (num4 - num2) / _scale - 42.0));
			UpdateLayout();
			double num5 = ((ActualWidth > 0.0) ? ActualWidth : Width);
			double actualHeight = ActualHeight;
			if (Left + num5 > num3)
			{
				Left = Math.Max(val, num3 - num5);
			}
			if (Top + actualHeight > num4)
			{
				Top = Math.Max(num2, num4 - actualHeight);
			}
		}
	}

	private FrameworkElement RollsView(LootRow row, out ScrollViewer scroll, out List<FrameworkElement> blocks)
	{
		FontFamily fontFamily = (FontFamily)FindResource("NumberFont");
		Brush brush = (Brush)FindResource("Fg");
		Brush brush2 = (Brush)FindResource("Good");
		Brush foreground = (Brush)FindResource("FgDim");
		Brush brush3 = (Brush)FindResource("FgFaint");
		StackPanel stackPanel = new StackPanel
		{
			MinWidth = 170.0
		};
		StackPanel stackPanel2 = new StackPanel();
		blocks = new List<FrameworkElement>(row.Rolls.Count);
		bool flag = true;
		foreach (LootRollRow roll in row.Rolls)
		{
			StackPanel stackPanel3 = new StackPanel();
			if (!flag)
			{
				stackPanel3.Children.Add(new Border
				{
					Height = 1.0,
					Background = (Brush)FindResource("HeaderLine"),
					Margin = new Thickness(0.0, 5.0, 0.0, 5.0)
				});
			}
			flag = false;
			stackPanel3.Children.Add(new TextBlock
			{
				Text = ((roll.Mob.Length > 0) ? UiMessages.Format("Roll01", roll.Mob, roll.Time) : UiMessages.Format("Roll02", roll.Time)),
				FontSize = 12.5,
				Foreground = foreground,
				Margin = new Thickness(0.0, 0.0, 0.0, 3.0),
				TextWrapping = TextWrapping.Wrap
			});
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(36.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			int num = 0;
			foreach (LootRollEntry entry in roll.Entries)
			{
				grid.RowDefinitions.Add(new RowDefinition
				{
					Height = GridLength.Auto
				});
				Brush foreground2;
				if (entry.IsWinner)
				{
					foreground2 = brush2;
				}
				else
				{
					foreground2 = (entry.Passed ? brush3 : brush);
				}
				TextBlock element = new TextBlock
				{
					Text = (entry.Passed ? UiMessages.Get("RollPassed") : entry.Value.ToString(CultureInfo.InvariantCulture)),
					FontFamily = fontFamily,
					FontSize = 13.0,
					Foreground = foreground2,
					TextAlignment = TextAlignment.Right,
					Margin = new Thickness(0.0, 1.0, 8.0, 1.0)
				};
				TextBlock element2 = new TextBlock
				{
					Text = entry.Name,
					FontSize = 13.5,
					Foreground = foreground2,
					TextTrimming = TextTrimming.CharacterEllipsis,
					FontWeight = ((entry.IsMe || entry.IsWinner) ? FontWeights.SemiBold : FontWeights.Normal),
					Margin = new Thickness(0.0, 1.0, 6.0, 1.0)
				};
				TextBlock textBlock = new TextBlock
				{
					FontSize = 12.5,
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(0.0, 1.0, 0.0, 1.0)
				};
				if (entry.IsWinner)
				{
					textBlock.Text = UiMessages.Get("LootWinnerSymbol");
					textBlock.FontFamily = new FontFamily("Segoe UI Symbol");
					textBlock.Foreground = brush2;
				}
				else if (entry.IsMe)
				{
					textBlock.Text = UiMessages.Get("You");
					textBlock.Foreground = foreground;
				}
				Grid.SetRow(element, num);
				Grid.SetRow(element2, num);
				Grid.SetColumn(element2, 1);
				Grid.SetRow(textBlock, num);
				Grid.SetColumn(textBlock, 2);
				grid.Children.Add(element);
				grid.Children.Add(element2);
				grid.Children.Add(textBlock);
				num++;
			}
			stackPanel3.Children.Add(grid);
			if (roll.AllPassed)
			{
				stackPanel3.Children.Add(new TextBlock
				{
					Text = UiMessages.Get("EveryonePassed"),
					FontSize = 12.5,
					Foreground = foreground,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
				});
			}
			else if (!roll.Done)
			{
				stackPanel3.Children.Add(new TextBlock
				{
					Text = UiMessages.Get("Rolling"),
					FontSize = 12.5,
					Foreground = foreground,
					Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
				});
			}
			stackPanel2.Children.Add(stackPanel3);
			blocks.Add(stackPanel3);
		}
		scroll = new ScrollViewer
		{
			Style = (Style)FindResource("MeterScrollViewer"),
			Content = stackPanel2,
			Focusable = false,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		if (row.Rolls.Count > 3)
		{
			stackPanel2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
			double num2 = 0.0;
			for (int i = 0; i < 3; i++)
			{
				LootRollRow lootRollRow = row.Rolls[i];
				num2 += (double)(((i > 0) ? 11 : 0) + 20 + 20 * lootRollRow.Entries.Count + ((lootRollRow.AllPassed || !lootRollRow.Done) ? 19 : 0));
			}
			scroll.MaxHeight = num2;
		}
		stackPanel.Children.Add(scroll);
		return stackPanel;
	}

	private static string Initials(string name)
	{
		string[] array = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return "?";
		}
		string obj = ((array[0].Length > 0) ? array[0].Substring(0, 1) : "");
		string text;
		if (array.Length > 1 && array[^1].Length > 0)
		{
			text = array[^1].Substring(0, 1);
		}
		else
		{
			text = ((array[0].Length > 1) ? array[0].Substring(1, 1) : "");
		}
		return (obj + text).ToUpperInvariant();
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
}
