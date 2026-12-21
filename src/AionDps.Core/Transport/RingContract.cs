using System;
using System.Runtime.InteropServices;

namespace AionDps.Core.Transport;

public static class RingContract
{
	public const string MapName = "Local\\AionDpsRing.v1";

	public const uint Magic = 1397769281u;

	public const uint Version = 1u;

	public const int SlotCount = 32768;

	public const int SlotSize = 512;

	public const int SlotData = 480;

	public const int HeaderSize = 128;

	public const long MapSize = 16777344L;

	public const byte FlagRecvBuf = 1;

	public const byte FlagHdrSane = 2;

	public const byte FlagTruncated = 4;

	public const byte FlagReplay = 8;

	public const string AttachEventName = "Local\\AionDpsAttach.v1";

	public const uint ProdHooked = 1u;

	public static string RingName(uint pid)
	{
		if (pid != 0)
		{
			return "Local\\AionDpsRing.v1." + pid;
		}
		return "Local\\AionDpsRing.v1";
	}

	public static string AttachName(uint pid)
	{
		if (pid != 0)
		{
			return "Local\\AionDpsAttach.v1." + pid;
		}
		return "Local\\AionDpsAttach.v1";
	}

	public static void AssertLayout()
	{
		int num = Marshal.SizeOf<RingHeader>();
		int num2 = Marshal.SizeOf<RingRecord>();
		if (num != 128)
		{
			throw new InvalidOperationException($"RingHeader is {num} bytes, expected {128}");
		}
		if (num2 != 512)
		{
			throw new InvalidOperationException($"RingRecord is {num2} bytes, expected {512}");
		}
	}
}
