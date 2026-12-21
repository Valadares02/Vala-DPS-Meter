using System;
using System.Windows;
using System.Windows.Media;
using AionDps.Gui.Infrastructure;

namespace AionDps.Gui.ViewModels;

public sealed class CounterpartRowVm : Notifier
{
	private string _name = "";

	private string _amount = "";

	private string _share = "";

	private string _combatSummary = "";

	private ImageSource? _icon;

	private double _frac;

	private Brush _bar = Brushes.Transparent;

	public uint Id { get; set; }

	public string Name
	{
		get => _name;
		set => Set(ref _name, value, "Name");
	}

	public string AmountText
	{
		get => _amount;
		set => Set(ref _amount, value, "AmountText");
	}

	public string ShareText
	{
		get => _share;
		set => Set(ref _share, value, "ShareText");
	}

	public string CombatSummary
	{
		get => _combatSummary;
		set => Set(ref _combatSummary, value, "CombatSummary");
	}

	public ImageSource? Icon
	{
		get => _icon;
		set
		{
			if (Set(ref _icon, value, "Icon"))
			{
				Raise("HasIcon");
			}
		}
	}

	public bool HasIcon => _icon != null;

	public double BarFrac
	{
		get => _frac;
		set
		{
			if (Set(ref _frac, value, "BarFrac"))
			{
				Raise("BarStar");
				Raise("RestStar");
			}
		}
	}

	public GridLength BarStar => new GridLength(Math.Max(_frac, 0.0001), GridUnitType.Star);

	public GridLength RestStar => new GridLength(Math.Max(1.0 - _frac, 0.0001), GridUnitType.Star);

	public Brush BarBrush
	{
		get => _bar;
		set => Set(ref _bar, value, "BarBrush");
	}
}
