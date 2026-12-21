using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AionDps.Core.Engine;
using AionDps.Core.Model;
using AionDps.Core.Storage;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui.Views;

public partial class TeamKillsWindow : Window
{
	private sealed class KillEntryVm
	{
		public string Name { get; init; } = "";

		public ImageSource? ClassIcon { get; init; }

		public string KillsText { get; init; } = "";

		public string DeathsText { get; init; } = "";

		public Brush KillBrush { get; init; } = Brushes.White;
	}

	public TeamKillsWindow(Brush panelBrush, double scale, IEnumerable<(string Name, PlayerClass Class, int Kills, int Deaths, bool IsFriendly)> players, int friendlyTotal, int enemyTotal)
	{
		InitializeComponent();
		Root.Background = panelBrush;
		if (Math.Abs(scale - 1.0) > 0.001)
		{
			Root.LayoutTransform = new ScaleTransform(scale, scale);
			TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
			Width *= scale;
		}
		Brush fBrush = TeamColors.FriendlyBrush;
		Brush eBrush = TeamColors.EnemyBrush;

		HeaderFriendly.Text = friendlyTotal.ToString(CultureInfo.InvariantCulture);
		HeaderFriendly.Foreground = fBrush;
		HeaderEnemy.Text = enemyTotal.ToString(CultureInfo.InvariantCulture);
		HeaderEnemy.Foreground = eBrush;

		FriendlyHeaderText.Foreground = fBrush;
		FriendlyTotalText.Text = $"{friendlyTotal} K";
		FriendlyTotalText.Foreground = fBrush;

		EnemyHeaderText.Foreground = eBrush;
		EnemyTotalText.Text = $"{enemyTotal} K";
		EnemyTotalText.Foreground = eBrush;

		List<KillEntryVm> friendly = players
			.Where(p => p.IsFriendly && (p.Kills > 0 || p.Deaths > 0))
			.OrderByDescending(p => p.Kills)
			.ThenBy(p => p.Deaths)
			.ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
			.Select(p => new KillEntryVm
			{
				Name = p.Name,
				ClassIcon = ActorRowVm.IconFor(p.Class),
				KillsText = p.Kills.ToString(CultureInfo.InvariantCulture),
				DeathsText = $" / {p.Deaths}",
				KillBrush = (p.Kills > 0) ? fBrush : (Brush)FindResource("FgDim")
			})
			.ToList();

		List<KillEntryVm> enemy = players
			.Where(p => !p.IsFriendly && (p.Kills > 0 || p.Deaths > 0))
			.OrderByDescending(p => p.Kills)
			.ThenBy(p => p.Deaths)
			.ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
			.Select(p => new KillEntryVm
			{
				Name = p.Name,
				ClassIcon = ActorRowVm.IconFor(p.Class),
				KillsText = p.Kills.ToString(CultureInfo.InvariantCulture),
				DeathsText = $" / {p.Deaths}",
				KillBrush = (p.Kills > 0) ? eBrush : (Brush)FindResource("FgDim")
			})
			.ToList();

		FriendlyList.ItemsSource = friendly;
		FriendlyEmpty.Visibility = (friendly.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
		EnemyList.ItemsSource = enemy;
		EnemyEmpty.Visibility = (enemy.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
	}

	public static TeamKillsWindow FromLive(MeterSnapshot snap, Brush panelBrush, double scale)
	{
		bool hasTeam = snap.GroupCount > 0 || snap.AllianceCount > 0;
		var list = snap.Actors
			.Where(a => a.Kind != "Npc" && a.Id != 4294901761u)
			.Select(a =>
			{
				bool isFriendly = a.IsSelf || a.InParty || a.InAlliance || (!hasTeam && snap.SelfRace <= 1 && a.Race == snap.SelfRace);
				string name = a.IsSelf ? $"{a.Name} (You)" : a.Name;
				return (name, a.Class, a.Kills, a.Deaths, isFriendly);
			})
			.ToList();
		return new TeamKillsWindow(panelBrush, scale, list, snap.FriendlyKills, snap.EnemyKills);
	}

	public static TeamKillsWindow FromSaved(SavedSessionRecord rec, Brush panelBrush, double scale)
	{
		(int fk, int ek) = rec.GetTeamKills();
		var list = rec.Actors
			.Where(a => a.Kind != "Npc" && a.Id != 4294901761u)
			.Select(a =>
			{
				bool isFriendly = rec.IsActorFriendly(a);
				string name = a.IsSelf ? $"{a.Name} (You)" : a.Name;
				return (name, a.Class, a.Kills, a.Deaths, isFriendly);
			})
			.ToList();
		return new TeamKillsWindow(panelBrush, scale, list, fk, ek);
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
