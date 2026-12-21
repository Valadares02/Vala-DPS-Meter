using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AionDps.Core.Model;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class InstanceEnemiesWindow : Window
{
	private sealed class EnemyRowVm
	{
		public string Name { get; init; } = "";

		public string ClassName { get; init; } = "";

		public ImageSource? ClassIcon { get; init; }
	}

	private readonly ObservableCollection<EnemyRowVm> _rows = new ObservableCollection<EnemyRowVm>();

	public event Action? DismissedByUser;

	public InstanceEnemiesWindow(Brush panelBrush, double scale)
	{
		InitializeComponent();
		Root.Background = panelBrush;
		EnemyList.ItemsSource = _rows;
		if (Math.Abs(scale - 1.0) > 0.001)
		{
			Root.LayoutTransform = new ScaleTransform(scale, scale);
			TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
			Width *= scale;
		}
	}

	public void UpdatePanel(Brush panelBrush)
	{
		Root.Background = panelBrush;
	}

	public void UpdateEnemies(string mapName, IReadOnlyList<InstanceEnemy> enemies)
	{
		TitleText.Text = string.IsNullOrWhiteSpace(mapName) ? "Enemies" : mapName;
		CountText.Text = $"({enemies.Count})";
		_rows.Clear();
		foreach (InstanceEnemy e in enemies)
		{
			_rows.Add(new EnemyRowVm
			{
				Name = e.Name,
				ClassName = (e.Class == PlayerClass.Unknown) ? "" : PlayerClasses.Name(e.Class),
				ClassIcon = ActorRowVm.IconFor(e.Class)
			});
		}
	}

	public void ReassertTopmost()
	{
		nint handle = new WindowInteropHelper(this).Handle;
		if (handle != IntPtr.Zero && IsVisible)
		{
			bool captureActive = Win32.IsScreenCaptureActive();
			Win32.SetWindowPos(handle, captureActive ? Win32.HWND_NOTOPMOST : Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
		}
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
		DismissedByUser?.Invoke();
		Close();
	}
}
