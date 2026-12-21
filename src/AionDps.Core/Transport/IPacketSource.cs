using System;

namespace AionDps.Core.Transport;

public interface IPacketSource : IDisposable
{
	string Name { get; }

	bool Attached { get; }

	bool IsExhausted { get; }

	ulong SessionId { get; }

	long Lost { get; }

	long Read { get; }

	bool IsRealTime { get; }

	bool TryNext(Span<byte> dest, out PacketMeta meta, out int copied);

	long ToMillis(in PacketMeta meta);
}
