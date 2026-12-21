using System.Runtime.InteropServices;

namespace AionDps.Core.Transport;

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 512)]
public struct RingRecord
{
	public RingRecordHead Head;
}
