using System.Windows.Media;
using AionDps.Gui.Resources;

namespace AionDps.Gui.ViewModels;

public sealed class PvpRowVm : Notifier
{
	private string _time = "";

	private string _other = "";

	private bool _isKill;

	private ImageSource? _icon;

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

	public string Other
	{
		get
		{
			return _other;
		}
		set
		{
			Set(ref _other, value, "Other");
		}
	}

	public bool IsKill
	{
		get
		{
			return _isKill;
		}
		set
		{
			if (Set(ref _isKill, value, "IsKill"))
			{
				Raise("Verb");
			}
		}
	}

	public string Verb
	{
		get
		{
			if (!_isKill)
			{
				return UiMessages.Get("KilledBy");
			}
			return UiMessages.Get("Killed");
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
