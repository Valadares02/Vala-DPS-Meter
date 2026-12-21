using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AionDps.Gui.Resources;

namespace AionDps.Gui.Views;

internal static class InstallPrompt
{
	public static bool Show(Window? owner, string message)
	{
		bool install = false;
		ResourceDictionary res = Application.Current.Resources;
		TextBlock element = new TextBlock
		{
			Text = message,
			TextWrapping = TextWrapping.Wrap,
			MaxWidth = 480.0,
			FontSize = 13.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0),
			Foreground = (Brush)res["Fg"]
		};
		Button button = Btn(UiMessages.Get("Install"), isDefault: true);
		Button button2 = Btn(UiMessages.Get("Cancel"), isDefault: false);
		button.SetResourceReference(Control.BackgroundProperty, "MenuHi");
		button.SetResourceReference(Control.ForegroundProperty, "Accent");
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(button2);
		StackPanel stackPanel2 = new StackPanel
		{
			Margin = new Thickness(20.0, 16.0, 20.0, 16.0)
		};
		stackPanel2.Children.Add(element);
		stackPanel2.Children.Add(stackPanel);
		Window win = new Window
		{
			Title = UiMessages.Get("AppName"),
			Content = new Border
			{
				Background = (Brush)res["MenuBg"],
				Child = stackPanel2,
				CornerRadius = (CornerRadius)res["PanelRadius"],
				BorderBrush = (Brush)res["PanelEdge"],
				BorderThickness = new Thickness(1.0)
			},
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			SizeToContent = SizeToContent.WidthAndHeight,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false,
			Topmost = true,
			Owner = owner,
			WindowStartupLocation = ((owner == null) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			install = true;
			win.Close();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			win.Close();
		};
		win.ShowDialog();
		return install;
		Button Btn(string label, bool isDefault)
		{
			return new Button
			{
				Content = label,
				Height = 34.0,
				MinWidth = 88.0,
				Padding = new Thickness(16.0, 0.0, 16.0, 0.0),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				IsDefault = isDefault,
				IsCancel = !isDefault,
				Style = (res["ChipBtn"] as Style)
			};
		}
	}
}
