using System;
using System.Reflection;

namespace AionDps.Core.Engine;

[Flags]
[Obfuscation(Exclude = true, ApplyToMembers = true)]
internal enum CaptureFault
{
	None = 0,
	SourceLoss = 1,
	QueueLoss = 2,
	ShortPacket = 4,
	TruncatedPacket = 8,
	DecodeFailure = 0x10,
	DetachedDamage = 0x20
}
