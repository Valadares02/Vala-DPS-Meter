using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Threading;

namespace AionDps.Core.Transport;

public sealed class SharedMemorySource : IPacketSource, IDisposable
{
	private MemoryMappedFile? _mmf;

	private MemoryMappedViewAccessor? _view;

	private unsafe byte* _base;

	private unsafe RingHeader* _hdr;

	private unsafe byte* _slots;

	private long _cursor;

	private ulong _sessionId;

	private long _lost;

	private long _read;

	private DateTime _nextAttach = DateTime.MinValue;

	private volatile uint _targetPid;

	private uint _activeTarget;

	private uint _lastAttachTarget;

	private bool _attached;

	private bool _moduleRejected;

	private readonly Func<uint, bool>? _verifyModule;

	private ulong _qpcFreq;

	private ulong _qpcEpoch;

	private readonly object _statsGate = new object();

	private (uint written, uint malformed, uint filtered, uint faulted, int pid) _producerStats;

	private long _slotCount = 32768L;

	private uint _attachedPid;

	public string Name => "shm:" + RingContract.RingName(_targetPid);

	public uint TargetPid => _targetPid;

	public bool Attached => Volatile.Read(in _attached);

	public bool ModuleRejected => Volatile.Read(in _moduleRejected);

	public ulong SessionId => Volatile.Read(in _sessionId);

	public long Lost => Volatile.Read(in _lost);

	public long Read => Volatile.Read(in _read);

	public (uint written, uint malformed, uint filtered, uint faulted, int pid) ProducerStats
	{
		get
		{
			lock (_statsGate)
			{
				return _producerStats;
			}
		}
	}

	public bool IsRealTime => true;

	public bool IsExhausted => false;

	public void SetTarget(uint pid)
	{
		_targetPid = pid;
	}

	public long ToMillis(in PacketMeta meta)
	{
		if (!Attached)
		{
			return meta.TickMs;
		}
		ulong qpcFreq = _qpcFreq;
		if (qpcFreq == 0L)
		{
			return meta.TickMs;
		}
		return (long)((ulong)((meta.Qpc - (long)_qpcEpoch) * 1000) / qpcFreq);
	}

	public SharedMemorySource(Func<uint, bool>? verifyModule = null)
	{
		_verifyModule = verifyModule;
		RingContract.AssertLayout();
	}

	private bool CheckModule(uint pid)
	{
		bool flag = _verifyModule != null && !_verifyModule(pid);
		Volatile.Write(ref _moduleRejected, flag);
		return !flag;
	}

	private MemoryMappedFile OpenRing(uint targetPid)
	{
		if (targetPid != 0)
		{
			try
			{
				MemoryMappedFile result = MemoryMappedFile.OpenExisting(RingContract.RingName(targetPid), MemoryMappedFileRights.Read);
				_attachedPid = targetPid;
				return result;
			}
			catch (FileNotFoundException)
			{
			}
		}
		MemoryMappedFile result2 = MemoryMappedFile.OpenExisting("Local\\AionDpsRing.v1", MemoryMappedFileRights.Read);
		_attachedPid = 0u;
		return result2;
	}

	public unsafe bool TryAttach()
	{
		uint targetPid = _targetPid;
		if (_hdr != null && _hdr->Magic == 1397769281 && _activeTarget == targetPid)
		{
			return true;
		}
		Detach();
		if (_lastAttachTarget != targetPid)
		{
			_lastAttachTarget = targetPid;
			Volatile.Write(ref _moduleRejected, value: false);
			_nextAttach = DateTime.MinValue;
		}
		if (DateTime.UtcNow < _nextAttach)
		{
			return false;
		}
		_nextAttach = DateTime.UtcNow.AddMilliseconds(500.0);
		try
		{
			_mmf = OpenRing(targetPid);
			_view = _mmf.CreateViewAccessor(0L, 0L, MemoryMappedFileAccess.Read);
			byte* pointer = null;
			_view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
			_base = pointer;
			_hdr = (RingHeader*)pointer;
			_slots = pointer + 128;
			if (_view.Capacity < 128 || _hdr->Magic != 1397769281 || _hdr->Version != 1 || _hdr->SlotSize != 512 || _hdr->SlotCount > (_view.Capacity - 128) / 512 || _hdr->SlotCount < 256 || (_hdr->SlotCount & (_hdr->SlotCount - 1)) != 0)
			{
				Detach();
				return false;
			}
			uint producerPid = _hdr->ProducerPid;
			if ((targetPid != 0 && producerPid != targetPid) || !CheckModule(producerPid) || _targetPid != targetPid)
			{
				Detach();
				return false;
			}
			Volatile.Write(ref _sessionId, _hdr->SessionId);
			_qpcFreq = _hdr->QpcFreq;
			_qpcEpoch = _hdr->QpcEpoch;
			_slotCount = _hdr->SlotCount;
			_cursor = Volatile.Read(in _hdr->WriteSeq);
			try
			{
				using EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting(RingContract.AttachName(_attachedPid));
				eventWaitHandle.Set();
			}
			catch (WaitHandleCannotBeOpenedException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
			_activeTarget = targetPid;
			PublishProducerStats();
			Volatile.Write(ref _attached, value: true);
			return true;
		}
		catch (FileNotFoundException)
		{
			Detach();
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			Detach();
			return false;
		}
		catch (IOException)
		{
			Detach();
			return false;
		}
	}

	public unsafe bool TryNext(Span<byte> dest, out PacketMeta meta, out int copied)
	{
		meta = default;
		copied = 0;
		if (!TryAttach())
		{
			return false;
		}
		PublishProducerStats();
		if (_hdr->SessionId != _sessionId)
		{
			if ((_activeTarget != 0 && _hdr->ProducerPid != _activeTarget) || !CheckModule(_hdr->ProducerPid))
			{
				Detach();
				return false;
			}
			Volatile.Write(ref _sessionId, _hdr->SessionId);
			_qpcFreq = _hdr->QpcFreq;
			_qpcEpoch = _hdr->QpcEpoch;
			_cursor = Volatile.Read(in _hdr->WriteSeq);
			return false;
		}
		long num = Volatile.Read(in _hdr->WriteSeq);
		if (num <= _cursor)
		{
			return false;
		}
		long num2 = num - _slotCount + 2;
		if (_cursor + 1 < num2)
		{
			Interlocked.Add(ref _lost, num2 - (_cursor + 1));
			_cursor = num2 - 1;
		}
		long num3 = _cursor + 1;
		byte* ptr = _slots + (num3 & (_slotCount - 1)) * 512;
		RingRecordHead* ptr2 = (RingRecordHead*)ptr;
		long num4 = Volatile.Read(in ptr2->Seq);
		if (num4 == 0L)
		{
			return false;
		}
		if (num4 != num3)
		{
			if (num4 > num3)
			{
				Interlocked.Add(ref _lost, num4 - num3);
				_cursor = num4 - 1;
			}
			return false;
		}
		int capLen = ptr2->CapLen;
		if (capLen < 0 || capLen > 480)
		{
			return false;
		}
		int num5 = Math.Min(capLen, dest.Length);
		PacketMeta packetMeta = new PacketMeta(num4, (long)ptr2->Qpc, ptr2->TickMs, (int)ptr2->BodyLen, ptr2->Opcode, ptr2->EncOpcode, ptr2->LinkType, ptr2->Flags);
		new ReadOnlySpan<byte>(ptr + 32, num5).CopyTo(dest);
		if (Volatile.Read(in ptr2->Seq) != num4 || _targetPid != _activeTarget)
		{
			return false;
		}
		_cursor = num3;
		meta = packetMeta;
		copied = num5;
		Interlocked.Increment(ref _read);
		return true;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private unsafe void Detach()
	{
		Volatile.Write(ref _attached, value: false);
		lock (_statsGate)
		{
			_producerStats = default;
		}
		if (_view != null)
		{
			if (_base != null)
			{
				try
				{
					_view.SafeMemoryMappedViewHandle.ReleasePointer();
				}
				catch
				{
				}
			}
			_view.Dispose();
			_view = null;
		}
		_mmf?.Dispose();
		_mmf = null;
		_base = null;
		_hdr = null;
		_slots = null;
	}

	private unsafe void PublishProducerStats()
	{
		(uint, uint, uint, uint, int) producerStats = (_hdr->NWritten, _hdr->NMalformed, _hdr->NFiltered, _hdr->NFaulted, (int)_hdr->ProducerPid);
		lock (_statsGate)
		{
			_producerStats = producerStats;
		}
	}

	public void Dispose()
	{
		Detach();
	}

	long IPacketSource.ToMillis(in PacketMeta meta)
	{
		return ToMillis(in meta);
	}
}
