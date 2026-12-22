using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AionDps.Gui.Infrastructure;

namespace AionDps.Gui.ViewModels;

public sealed class SkillRowVm : Notifier
{
	private string _name = "";

	private string _damage = "";

	private string _hits = "";

	private string _crit = "";

	private string _extra = "";

	private string _max = "";

	private string _pet = "";

	private string _miss = "";

	private string _missDetail = "";

	private string _share = "";

	private ImageSource? _icon;

	private double _frac;

	private Brush _bar = Brushes.Transparent;

	private string _combatSummary = "";

	public ushort Id { get; set; }

	public string Name
	{
		get
		{
			return _name;
		}
		set
		{
			Set(ref _name, value, "Name");
		}
	}

	public string Damage
	{
		get
		{
			return _damage;
		}
		set
		{
			Set(ref _damage, value, "Damage");
		}
	}

	public string ShareText
	{
		get
		{
			return _share;
		}
		set
		{
			Set(ref _share, value, "ShareText");
		}
	}

	public string Hits
	{
		get
		{
			return _hits;
		}
		set
		{
			Set(ref _hits, value, "Hits");
		}
	}

	public string Crit
	{
		get
		{
			return _crit;
		}
		set
		{
			Set(ref _crit, value, "Crit");
		}
	}

	public string Extra
	{
		get
		{
			return _extra;
		}
		set
		{
			Set(ref _extra, value, "Extra");
		}
	}

	public string CombatSummary
	{
		get
		{
			return _combatSummary;
		}
		set
		{
			Set(ref _combatSummary, value, "CombatSummary");
		}
	}

	public string Max
	{
		get
		{
			return _max;
		}
		set
		{
			Set(ref _max, value, "Max");
		}
	}

	public string Miss
	{
		get
		{
			return _miss;
		}
		set
		{
			Set(ref _miss, value, "Miss");
		}
	}

	public string MissDetail
	{
		get
		{
			return _missDetail;
		}
		set
		{
			Set(ref _missDetail, value, "MissDetail");
		}
	}

	public string Pet
	{
		get
		{
			return _pet;
		}
		set
		{
			if (Set(ref _pet, value, "Pet"))
			{
				Raise("IsPet");
			}
		}
	}

	public bool IsPet => _pet.Length > 0;

	public ImageSource? Icon
	{
		get
		{
			return _icon;
		}
		set
		{
			if (Set(ref _icon, value, "Icon"))
			{
				Raise("HasIcon");
			}
		}
	}

	public bool HasIcon => _icon != null;

	public bool HasExtra => _extra.Length > 0;

	public double BarFrac
	{
		get
		{
			return _frac;
		}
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
		get
		{
			return _bar;
		}
		set
		{
			Set(ref _bar, value, "BarBrush");
		}
	}

	private static readonly Dictionary<string, ImageSource?> IconCache = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);

	internal static Func<ushort, string?>? IconFallback;

	internal static Func<ushort, string?>? NameFallback;

	internal static string ResolveName(string name, ushort skillId = 0)
	{
		if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("skill#", StringComparison.OrdinalIgnoreCase))
		{
			return name;
		}
		if (skillId == 0)
		{
			return "Auto Attack";
		}
		string? resolved = NameFallback?.Invoke(skillId);
		if (!string.IsNullOrWhiteSpace(resolved))
		{
			return resolved;
		}
		return name;
	}

	internal static ImageSource? SkillIcon(string name, ushort skillId = 0)
	{
		string resolved = string.IsNullOrWhiteSpace(name)
			? ((skillId == 0) ? "icon_action_operation" : (IconFallback?.Invoke(skillId) ?? ""))
			: name.Trim();
		if (resolved.Length == 0)
		{
			return null;
		}
		string key = resolved.ToLowerInvariant();
		lock (IconCache)
		{
			if (IconCache.TryGetValue(key, out ImageSource? value))
			{
				return value;
			}
			ImageSource? imageSource = null;
			try
			{
				BitmapImage bitmapImage = new BitmapImage();
				bitmapImage.BeginInit();
				bitmapImage.UriSource = UiAssets.At("assets/skills/" + key + ".png");
				bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
				bitmapImage.EndInit();
				((Freezable)bitmapImage).Freeze();
				imageSource = bitmapImage;
			}
			catch
			{
			}
			if (imageSource == null)
			{
				imageSource = ItemIcons.Get(resolved);
			}
			IconCache[key] = imageSource;
			return imageSource;
		}
	}
}
