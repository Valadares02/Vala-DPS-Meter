using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class KillToastWindow : Window, IComponentConnector
{
	private const double ShowSeconds = 5.0;

	private const double FadeSeconds = 0.6;

	private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(180, 186, 196)));

	private readonly Window _anchor;

	private readonly UiSettings _s;

	private Run? _lastAp;

	private Border? _lastKillItem;

	private DateTime _lastAt;

	private bool _positioning;

	private static Brush Freeze(Brush b)
	{
		((Freezable)b).Freeze();
		return b;
	}

	public KillToastWindow(Window anchor, UiSettings s)
	{
		InitializeComponent();
		_anchor = anchor;
		_s = s;
		MouseLeftButtonDown += (object _, MouseButtonEventArgs _) =>
		{
			if (_positioning)
			{
				try
				{
					DragMove();
				}
				catch
				{
				}
			}
		};
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		Win32.SetExStyle(new WindowInteropHelper(this).Handle, 134217888, on: true);
	}

	public void ShowKill(string me, PlayerClass myClass, string victim, PlayerClass victimClass, int killNo)
	{
		Run run = (_lastAp = Note("", "Good"));
		_lastAt = DateTime.UtcNow;
		string text = ((killNo == 1) ? UiMessages.Format("KillCountOne", killNo) : UiMessages.Format("KillCountMany", killNo));
		_lastKillItem = BuildLine(me, myClass, UiMessages.Get("Killed"), victim, victimClass, "Good", false, "Good", run, Note(text, "FgDim"));
		Present(_lastKillItem);
	}

	public void ShowFeed(string killer, PlayerClass killerClass, string victim, PlayerClass victimClass, bool enemyDied)
	{
		string text = (enemyDied ? "Good" : "Salmon");
		Present(BuildLine(killer, killerClass, UiMessages.Get("Killed"), victim, victimClass, text, true, text));
	}

	public void ShowDuel(string me, PlayerClass myClass, string opponent, PlayerClass opponentClass, DuelOutcome outcome)
	{
		Present(outcome switch
		{
			DuelOutcome.Won => BuildLine(me, myClass, UiMessages.Get("Defeated"), opponent, opponentClass, "Good", false, "Good"), 
			DuelOutcome.Lost => BuildLine(opponent, opponentClass, UiMessages.Get("Defeated"), me, myClass, "Salmon", false, "Salmon"), 
			_ => BuildLine(me, myClass, UiMessages.Get("DrewWith"), opponent, opponentClass, "FgDim", false, null), 
		});
	}

	public void ShowAp(int ap)
	{
		if (_lastAp != null && (DateTime.UtcNow - _lastAt).TotalSeconds <= 3.0)
		{
			_lastAp.Text = UiMessages.Format("0N0Ap", ap);
			return;
		}
		TextBlock textBlock = new TextBlock();
		textBlock.FontSize = 14.0;
		textBlock.FontWeight = FontWeights.SemiBold;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.Text = UiMessages.Format("0N0Ap2", ap);
		textBlock.Foreground = (Brush)FindResource("Good");
		TextBlock child = textBlock;
		Present(new Border
		{
			Background = (Brush)FindResource("ChipFill"),
			BorderBrush = (Brush)FindResource("Good"),
			BorderThickness = new Thickness(3.0, 0.0, 0.0, 0.0),
			CornerRadius = (CornerRadius)FindResource("ControlRadius"),
			Padding = new Thickness(12.0, 8.0, 16.0, 9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			Child = child,
			Effect = new DropShadowEffect
			{
				BlurRadius = 10.0,
				ShadowDepth = 0.0,
				Opacity = 0.5
			}
		});
	}

	private Run Note(string text, string brush)
	{
		return new Run(text)
		{
			Foreground = (Brush)FindResource(brush),
			FontFamily = (FontFamily)FindResource("Mono"),
			FontSize = 11.0
		};
	}

	private void Present(Border item)
	{
		if (_positioning)
		{
			return;
		}
		Items.Children.Add(item);
		ApplyMessageLimit();
		if (!IsVisible)
		{
			Show();
		}
		Reposition();
		DoubleAnimation doubleAnimation = new DoubleAnimation(1.0, 0.0, TimeSpan.FromSeconds(0.6))
		{
			BeginTime = TimeSpan.FromSeconds(4.4)
		};
		doubleAnimation.Completed += (object? _, EventArgs _) =>
		{
			if (Items.Children.Contains(item))
			{
				RemoveMessage(item);
				if (Items.Children.Count == 0)
				{
					Hide();
				}
				else
				{
					Reposition();
				}
			}
		};
		item.BeginAnimation(UIElement.OpacityProperty, doubleAnimation);
	}

	public void ApplyMessageLimit()
	{
		if (!_positioning)
		{
			int num = Math.Clamp(_s.NotifyMaximumMessages, UiSettings.MinimumNotificationMessages, UiSettings.MaximumNotificationMessages);
			while (Items.Children.Count > num)
			{
				RemoveMessage((Border)Items.Children[0]);
			}
			if (IsVisible)
			{
				Reposition();
			}
		}
	}

	private void RemoveMessage(Border item)
	{
		item.BeginAnimation(UIElement.OpacityProperty, null);
		Items.Children.Remove(item);
		if (item == _lastKillItem)
		{
			_lastAp = null;
			_lastKillItem = null;
		}
	}

	private Border BuildLine(string left, PlayerClass leftClass, string verb, string right, PlayerClass rightClass, string edgeBrush, bool muted, string? verbBrush, params Run[] trailing)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		double opacity = (muted ? 0.8 : 1.0);
		AddIcon(stackPanel, leftClass, opacity);
		stackPanel.Children.Add(Text(NameRun(left, muted), 0.0, 0.0));
		stackPanel.Children.Add(Text(new Run(verb)
		{
			Foreground = (Brush)FindResource(verbBrush ?? "FgDim"),
			FontWeight = ((verbBrush != null) ? FontWeights.SemiBold : FontWeights.Normal)
		}, 5.0, 5.0));
		AddIcon(stackPanel, rightClass, opacity);
		TextBlock textBlock = Text(NameRun(right, muted), 0.0, 0.0);
		foreach (Run item in trailing)
		{
			textBlock.Inlines.Add(item);
		}
		stackPanel.Children.Add(textBlock);
		return new Border
		{
			Background = (Brush)FindResource("ChipFill"),
			BorderBrush = (Brush)FindResource(edgeBrush),
			BorderThickness = new Thickness(3.0, 0.0, 0.0, 0.0),
			CornerRadius = (CornerRadius)FindResource("ControlRadius"),
			Padding = new Thickness(12.0, 8.0, 16.0, 9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0),
			Child = stackPanel,
			Effect = new DropShadowEffect
			{
				BlurRadius = 10.0,
				ShadowDepth = 0.0,
				Opacity = 0.5
			}
		};
	}

	private static Run NameRun(string text, bool muted)
	{
		Run run = new Run(text)
		{
			FontWeight = FontWeights.SemiBold
		};
		if (muted)
		{
			run.Foreground = Muted;
		}
		return run;
	}

	private static TextBlock Text(Run run, double left, double right)
	{
		return new TextBlock
		{
			FontSize = 14.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(left, 0.0, right, 0.0),
			Inlines = { (Inline)run }
		};
	}

	private static void AddIcon(Panel row, PlayerClass cls, double opacity)
	{
		ImageSource imageSource = ActorRowVm.IconFor(cls);
		if (imageSource != null)
		{
			Image image = new Image
			{
				Source = imageSource,
				Width = 20.0,
				Height = 20.0,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				Opacity = opacity
			};
			RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
			row.Children.Add(image);
		}
	}

	private (double l, double t, double w, double h) Monitor()
	{
		double item = 0.0;
		double item2 = 0.0;
		double item3 = SystemParameters.PrimaryScreenWidth;
		double item4 = SystemParameters.PrimaryScreenHeight;
		try
		{
			nint num = Win32.MonitorFromWindow(new WindowInteropHelper(_anchor).Handle, 2u);
			Win32.MONITORINFO lpmi = new Win32.MONITORINFO
			{
				cbSize = Marshal.SizeOf<Win32.MONITORINFO>()
			};
			if (num != IntPtr.Zero && Win32.GetMonitorInfoW(num, ref lpmi))
			{
				DpiScale dpi = VisualTreeHelper.GetDpi(_anchor);
				item = (double)lpmi.rcMonitor.Left / dpi.DpiScaleX;
				item2 = (double)lpmi.rcMonitor.Top / dpi.DpiScaleY;
				item3 = (double)(lpmi.rcMonitor.Right - lpmi.rcMonitor.Left) / dpi.DpiScaleX;
				item4 = (double)(lpmi.rcMonitor.Bottom - lpmi.rcMonitor.Top) / dpi.DpiScaleY;
			}
		}
		catch
		{
		}
		return (l: item, t: item2, w: item3, h: item4);
	}

	private void PlaceForCurrent()
	{
		(double l, double t, double w, double h) tuple = Monitor();
		double item = tuple.l;
		double item2 = tuple.t;
		double item3 = tuple.w;
		double item4 = tuple.h;
		double num = (double.IsNaN(_s.NotifyPosX) ? 0.42 : _s.NotifyPosX);
		double num2 = (double.IsNaN(_s.NotifyPosY) ? 0.66 : _s.NotifyPosY);
		Left = item + item3 * num - ActualWidth / 2.0;
		Top = item2 + item4 * num2 - ActualHeight / 2.0;
	}

	private void Reposition()
	{
		if (!_positioning)
		{
			UpdateLayout();
			PlaceForCurrent();
		}
	}

	public void EnterPositioning()
	{
		_positioning = true;
		_lastAp = null;
		_lastKillItem = null;
		Items.Children.Clear();
		Items.Children.Add(BuildLine(MeterMeasure.Text("You"), PlayerClass.Gladiator, UiMessages.Get("Killed"), UiMessages.Get("Someone"), PlayerClass.Sorcerer, "Good", false, "Good", Note(UiMessages.Format("0N0Ap", 1157), "Good"), Note(UiMessages.Format("KillCountMany", 3), "FgDim")));
		TextBlock element = new TextBlock
		{
			Text = UiMessages.Get("DragMeWhereYouWantKillNotifications"),
			FontSize = 11.5,
			Foreground = (Brush)FindResource("Fg"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		Button button = PosButton(UiMessages.Get("SaveHere"), "Accent");
		button.Click += (object _, RoutedEventArgs _) =>
		{
			SavePosition();
		};
		Button button2 = PosButton(UiMessages.Get("Default"), "ChipEdge");
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			UseDefault();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(button2);
		Items.Children.Add(new Border
		{
			Background = (Brush)FindResource("ChipFill"),
			BorderBrush = (Brush)FindResource("Accent"),
			BorderThickness = new Thickness(3.0, 0.0, 0.0, 0.0),
			CornerRadius = (CornerRadius)FindResource("ControlRadius"),
			Padding = new Thickness(10.0, 6.0, 12.0, 7.0),
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			Child = stackPanel,
			Effect = new DropShadowEffect
			{
				BlurRadius = 10.0,
				ShadowDepth = 0.0,
				Opacity = 0.5
			}
		});
		IsHitTestVisible = true;
		if (!IsVisible)
		{
			Show();
		}
		Win32.SetExStyle(new WindowInteropHelper(this).Handle, 134217760, on: false);
		UpdateLayout();
		PlaceForCurrent();
		Activate();
	}

	private Button PosButton(string text, string edge)
	{
		return new Button
		{
			Content = text,
			FontSize = 11.0,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
			Background = (Brush)FindResource("ChipFill"),
			BorderBrush = (Brush)FindResource(edge),
			Foreground = (Brush)FindResource("Fg"),
			Cursor = Cursors.Hand
		};
	}

	private void SavePosition()
	{
		var (num, num2, num3, num4) = Monitor();
		_s.NotifyPosX = Math.Clamp((Left + ActualWidth / 2.0 - num) / num3, 0.05, 0.95);
		_s.NotifyPosY = Math.Clamp((Top + ActualHeight / 2.0 - num2) / num4, 0.05, 0.95);
		_s.Save();
		ExitPositioning();
	}

	private void UseDefault()
	{
		_s.NotifyPosX = double.NaN;
		_s.NotifyPosY = double.NaN;
		_s.Save();
		ExitPositioning();
	}

	private void ExitPositioning()
	{
		_positioning = false;
		Items.Children.Clear();
		Win32.SetExStyle(new WindowInteropHelper(this).Handle, 134217760, on: true);
		IsHitTestVisible = false;
		Hide();
	}
}
