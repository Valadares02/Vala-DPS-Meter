using System.Runtime.InteropServices;

namespace AionDps.Core.Transport;

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 128)]
public struct RingHeader
{
	public uint Magic;

	public uint Version;

	public uint SlotCount;

	public uint SlotSize;

	public ulong SessionId;

	public long WriteSeq;

	public ulong QpcFreq;

	public ulong QpcEpoch;

	public ulong UnixMsEpoch;

	public uint ProducerPid;

	public uint ProducerFlags;

	public uint NMalformed;

	public uint NFiltered;

	public uint NWritten;

	public uint NFaulted;

	public uint HookBytes;
}
