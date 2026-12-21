using System.Windows.Media;

namespace AionDps.Gui.ViewModels;

public sealed class TimelineRowVm : Notifier
{
	private string _time = "";

	private string _name = "";

	private string _damage = "";

	private string _target = "";

	private string _pet = "";

	private ImageSource? _icon;

	private bool _crit;

	private bool _miss;

	private bool _cast;

	public string Time
	{
		get
		{
			return _time;
		}
		set
		{
			Set(ref _time, value, "Time");
		}
	}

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

	public string Target
	{
		get
		{
			return _target;
		}
		set
		{
			Set(ref _target, value, "Target");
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

	public bool Crit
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

	public bool Miss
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

	public bool IsCast
	{
		get
		{
			return _cast;
		}
		set
		{
			Set(ref _cast, value, "IsCast");
		}
	}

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
}
