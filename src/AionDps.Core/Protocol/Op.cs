namespace AionDps.Core.Protocol;

public static class Op
{
	public const int S_ATTACK = 54;

	public const int S_SKILL_SUCCEDED = 43;

	public const int S_HIT_POINT_OTHER = 5;

	public const int S_USE_SKILL = 33;

	public const int S_PUT_USER = 32;

	public const int S_PUT_NPC = 14;

	public const int S_REMOVE_OBJECT = 22;

	public const int S_WORLD = 15;

	public const int S_SELF_INFO = 1;

	public const int S_PARTY_MEMBER_INFO = 91;

	public const int S_ALLIANCE_MEMBER_INFO = 246;

	public const int S_SYSTEM_MESSAGE = 25;

	public const int S_ABNORMAL_EFFECT = 50;

	public const int S_DUEL = 185;

	public const int S_INVENTORY_INFO = 26;

	public const int S_INVENTORY_UPDATE_ITEM = 29;

	public const int S_INVENTORY_ADD_ITEM = 27;

	public const int S_GROUP_LOOT = 135;

	public static string Name(int op)
	{
		return op switch
		{
			54 => "S_ATTACK", 
			43 => "S_SKILL_SUCCEDED", 
			5 => "S_HIT_POINT_OTHER", 
			33 => "S_USE_SKILL", 
			32 => "S_PUT_USER", 
			14 => "S_PUT_NPC", 
			22 => "S_REMOVE_OBJECT", 
			15 => "S_WORLD", 
			1 => "S_SELF_INFO", 
			91 => "S_PARTY_MEMBER_INFO", 
			246 => "S_ALLIANCE_MEMBER_INFO", 
			25 => "S_SYSTEM_MESSAGE", 
			50 => "S_ABNORMAL_EFFECT", 
			185 => "S_DUEL", 
			26 => "S_INVENTORY_INFO", 
			29 => "S_INVENTORY_UPDATE_ITEM", 
			27 => "S_INVENTORY_ADD_ITEM", 
			135 => "S_GROUP_LOOT", 
			_ => "op" + op, 
		};
	}

	public static bool CarriesDamage(int op)
	{
		switch (op)
		{
		case 5:
		case 33:
		case 43:
		case 54:
			return true;
		default:
			return false;
		}
	}

	internal static bool AffectsBossCapture(int op)
	{
		bool flag;
		switch (op)
		{
		case 25:
		case 26:
		case 27:
		case 29:
		case 135:
		case 185:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		return !flag;
	}
}
