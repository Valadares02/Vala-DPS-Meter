using System.Runtime.InteropServices;

namespace AionDps.Core.Transport;

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 32)]
public struct RingRecordHead
{
	public long Seq;

	public ulong Qpc;

	public uint TickMs;

	public uint BodyLen;

	public ushort Opcode;

	public ushort EncOpcode;

	public ushort CapLen;

	public byte LinkType;

	public byte Flags;
}
