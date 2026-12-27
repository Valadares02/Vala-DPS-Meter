#if !PUBLIC_RELEASE
using System;
using System.Globalization;
using System.IO;
using AionDps.Core.Protocol;
using AionDps.Core.Storage;

namespace AionDps.Core.Transport;

public sealed class SessionPacketRecorder : IDisposable
{
	private readonly object _gate = new object();

	private readonly string _directory;

	private readonly long _maxBytesPerSession;

	private FileStream? _stream;

	private BinaryWriter? _writer;

	private string _currentSessionId = "";

	private string _activePath = "";

	private string _savedTargetPath = "";

	private bool _currentSessionSaved;

	private long _bytesWritten;

	private bool _enabled;

	private (PacketMeta Meta, byte[] Payload)? _lastWorld;

	private (PacketMeta Meta, byte[] Payload)? _lastSelf;

	public bool Enabled
	{
		get
		{
			lock (_gate)
			{
				return _enabled;
			}
		}
		set
		{
			lock (_gate)
			{
				if (_enabled == value)
				{
					return;
				}
				_enabled = value;
				if (!value)
				{
					CloseAndFinalizeLocked(forceDeleteIfUnsaved: true);
				}
			}
		}
	}

	public string DirectoryPath => _directory;

	public SessionPacketRecorder(string packetsDirectory, long maxBytesPerSession = 1024L * 1024 * 1024)
	{
		_directory = packetsDirectory;
		_maxBytesPerSession = maxBytesPerSession;
		CleanupStaleActiveFiles();
	}

	public void SetCurrentSession(string sessionGuid)
	{
		if (string.IsNullOrWhiteSpace(sessionGuid))
		{
			return;
		}
		lock (_gate)
		{
			if (_currentSessionId == sessionGuid)
			{
				return;
			}
			CloseAndFinalizeLocked(forceDeleteIfUnsaved: true);
			_currentSessionId = sessionGuid;
			_currentSessionSaved = false;
			_savedTargetPath = "";
			_bytesWritten = 0L;
		}
	}

	public void WritePacket(in PacketMeta meta, ReadOnlySpan<byte> payload)
	{
		if (payload.Length > ushort.MaxValue)
		{
			return;
		}
		lock (_gate)
		{
			if (meta.Opcode == Op.S_WORLD)
			{
				_lastWorld = (meta, payload.ToArray());
			}
			else if (meta.Opcode == Op.S_SELF_INFO)
			{
				_lastSelf = (meta, payload.ToArray());
			}
			if (!_enabled || string.IsNullOrWhiteSpace(_currentSessionId))
			{
				return;
			}
			if (_bytesWritten >= _maxBytesPerSession)
			{
				return;
			}
			EnsureOpenLocked(meta.Seq);
			BinaryWriter? w = _writer;
			if (w == null)
			{
				return;
			}
			WriteRecordLocked(w, in meta, payload);
		}
	}

	private void WriteRecordLocked(BinaryWriter w, in PacketMeta meta, ReadOnlySpan<byte> payload)
	{
		try
		{
			w.Write(meta.Seq);
			w.Write(meta.TickMs);
			w.Write(meta.BodyLen);
			w.Write(meta.Opcode);
			w.Write(meta.EncOpcode);
			w.Write(meta.LinkType);
			w.Write(meta.Flags);
			w.Write((ushort)payload.Length);
			w.Write(payload);
			_bytesWritten += ReplayLogSource.BinaryRecordHeaderSize + payload.Length;
		}
		catch
		{
		}
	}

	public void OnSessionSaved(SavedSessionRecord record)
	{
		if (record == null || string.IsNullOrWhiteSpace(record.Id))
		{
			return;
		}
		lock (_gate)
		{
			if (!_enabled || _stream == null || _activePath.Length == 0)
			{
				return;
			}
			if (!string.Equals(record.Id, _currentSessionId, StringComparison.Ordinal))
			{
				return;
			}
			try
			{
				_writer?.Flush();
				_stream.Flush();
			}
			catch
			{
			}
			_currentSessionSaved = true;
			string targetName = MakeFileName(record);
			_savedTargetPath = Path.Combine(_directory, targetName);
			try
			{
				Directory.CreateDirectory(_directory);
				File.Copy(_activePath, _savedTargetPath, overwrite: true);
			}
			catch
			{
			}
		}
	}

	public void OnSessionEnded(string newSessionGuid)
	{
		lock (_gate)
		{
			CloseAndFinalizeLocked(forceDeleteIfUnsaved: true);
			_currentSessionId = newSessionGuid ?? "";
			_currentSessionSaved = false;
			_savedTargetPath = "";
			_bytesWritten = 0L;
		}
	}

	public void Dispose()
	{
		lock (_gate)
		{
			CloseAndFinalizeLocked(forceDeleteIfUnsaved: true);
		}
	}

	private void EnsureOpenLocked(long currentSeq)
	{
		if (_stream != null)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(_directory);
			string shortId = (_currentSessionId.Length > 8) ? _currentSessionId.Substring(0, 8) : _currentSessionId;
			_activePath = Path.Combine(_directory, $"_active_{shortId}.vpkt");
			_stream = new FileStream(_activePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite, 65536);
			_writer = new BinaryWriter(_stream);
			_writer.Write(ReplayLogSource.BinaryMagic);
			_writer.Write(ReplayLogSource.BinaryVersion);
			_bytesWritten = 8L;
			if (_lastSelf.HasValue && _lastSelf.Value.Meta.Seq != currentSeq)
			{
				PacketMeta selfMeta = _lastSelf.Value.Meta;
				WriteRecordLocked(_writer, in selfMeta, _lastSelf.Value.Payload);
			}
			if (_lastWorld.HasValue && _lastWorld.Value.Meta.Seq != currentSeq)
			{
				PacketMeta worldMeta = _lastWorld.Value.Meta;
				WriteRecordLocked(_writer, in worldMeta, _lastWorld.Value.Payload);
			}
		}
		catch
		{
			_writer = null;
			_stream = null;
			_activePath = "";
		}
	}

	private void CloseAndFinalizeLocked(bool forceDeleteIfUnsaved)
	{
		try
		{
			_writer?.Flush();
			_writer?.Dispose();
		}
		catch
		{
		}
		_writer = null;
		try
		{
			_stream?.Dispose();
		}
		catch
		{
		}
		_stream = null;

		string active = _activePath;
		string target = _savedTargetPath;
		bool saved = _currentSessionSaved;
		_activePath = "";
		if (active.Length == 0)
		{
			return;
		}
		try
		{
			if (!File.Exists(active))
			{
				return;
			}
			if (saved && target.Length > 0)
			{
				File.Move(active, target, overwrite: true);
			}
			else if (forceDeleteIfUnsaved)
			{
				File.Delete(active);
			}
		}
		catch
		{
		}
	}

	private void CleanupStaleActiveFiles()
	{
		if (!Directory.Exists(_directory))
		{
			return;
		}
		try
		{
			foreach (string f in Directory.EnumerateFiles(_directory, "_active_*.vpkt"))
			{
				try
				{
					File.Delete(f);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	private static string MakeFileName(SavedSessionRecord record)
	{
		string stamp = record.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
		string shortId = (record.Id.Length > 8) ? record.Id.Substring(0, 8) : record.Id;
		return $"{stamp}_{shortId}.vpkt";
	}
}
#endif
