using System;

namespace AionDps.Core.Protocol;

public static class OpcodeCodec
{
	public const byte XorKey = 221;

	public const byte SubKey = 204;

	public const byte StaticCode = 70;

	public static int Decode(int enc)
	{
		return ((enc ^ 0xDD) - 204) & 0xFFFF;
	}

	public static bool HeaderIsSane(ReadOnlySpan<byte> body)
	{
		if (body.Length >= 5 && body[2] == 70 && (byte)(body[0] ^ body[3]) == byte.MaxValue)
		{
			return (byte)(body[1] ^ body[4]) == byte.MaxValue;
		}
		return false;
	}
}
