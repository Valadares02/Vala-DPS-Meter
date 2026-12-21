namespace AionDps.Core.Protocol;

public static class ObjectId
{
	public static bool LooksLikeNpc(uint id)
	{
		return (id & 0x80000000u) != 0;
	}

	public static bool LooksLikePlayer(uint id)
	{
		return (id & 0xFFFF0000u) == 33554432;
	}
}
