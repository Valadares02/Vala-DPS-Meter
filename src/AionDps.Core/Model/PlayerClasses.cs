namespace AionDps.Core.Model;

public static class PlayerClasses
{
	public static readonly PlayerClass[] Ascended = new PlayerClass[8]
	{
		PlayerClass.Gladiator,
		PlayerClass.Templar,
		PlayerClass.Assassin,
		PlayerClass.Ranger,
		PlayerClass.Sorcerer,
		PlayerClass.Spiritmaster,
		PlayerClass.Cleric,
		PlayerClass.Chanter
	};

	public static string Tag(PlayerClass c)
	{
		return c switch
		{
			PlayerClass.Gladiator => "GL", 
			PlayerClass.Templar => "TE", 
			PlayerClass.Assassin => "AS", 
			PlayerClass.Ranger => "RA", 
			PlayerClass.Sorcerer => "SO", 
			PlayerClass.Spiritmaster => "SM", 
			PlayerClass.Cleric => "CL", 
			PlayerClass.Chanter => "CH", 
			PlayerClass.Aethertech => "AT", 
			PlayerClass.Gunner => "GU", 
			PlayerClass.Bard => "BA", 
			PlayerClass.Artist => "AR", 
			PlayerClass.Warrior => "WA", 
			PlayerClass.Scout => "SC", 
			PlayerClass.Mage => "MA", 
			PlayerClass.Priest => "PR", 
			PlayerClass.Engineer => "EN", 
			_ => "??", 
		};
	}

	public static string Name(PlayerClass c)
	{
		if (c != PlayerClass.Unknown)
		{
			return c.ToString();
		}
		return "";
	}

	public static string Short(PlayerClass c)
	{
		return c switch
		{
			PlayerClass.Gladiator => "Glad", 
			PlayerClass.Templar => "Templar", 
			PlayerClass.Assassin => "Sin", 
			PlayerClass.Ranger => "Ranger", 
			PlayerClass.Sorcerer => "Sorc", 
			PlayerClass.Spiritmaster => "SM", 
			PlayerClass.Cleric => "Cleric", 
			PlayerClass.Chanter => "Chanter", 
			PlayerClass.Aethertech => "AT", 
			PlayerClass.Gunner => "Gunner", 
			PlayerClass.Bard => "Bard", 
			PlayerClass.Artist => "Artist", 
			PlayerClass.Unknown => "", 
			_ => c.ToString(), 
		};
	}
}
