using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace AionDps.Core.Transport;

public sealed class ReplayLogSource : IPacketSource, IDisposable
{
	private readonly IEnumerator<string> _lines;

	private readonly int _speed;

	private readonly bool _paceByTick;

	private uint _firstTick;

	private uint _lastTick;

	private long _read;

	private bool _done;

	private readonly Stopwatch _wall = Stopwatch.StartNew();

	public string Name { get; }

	public bool Attached => !_done;

	public bool IsRealTime => false;

	public bool IsExhausted => _done;

	public ulong SessionId => 1uL;

	public long Lost => 0L;

	public long Read => _read;

	public long ToMillis(in PacketMeta meta)
	{
		return meta.TickMs;
	}

	public ReplayLogSource(string path, int speed = 0)
	{
		Name = "replay:" + Path.GetFileName(path);
		_speed = speed;
		_paceByTick = speed > 0;
		_lines = File.ReadLines(path).GetEnumerator();
	}

	public bool TryNext(Span<byte> dest, out PacketMeta meta, out int copied)
	{
		meta = default;
		copied = 0;
		string current;
		do
		{
			if (_done)
			{
				return false;
			}
			if (!_lines.MoveNext())
			{
				_done = true;
				return false;
			}
			current = _lines.Current;
		}
		while (!current.StartsWith("[PKT]", StringComparison.Ordinal) || !TryParse(current, dest, out meta, out copied));
		if (_paceByTick)
		{
			if (_firstTick == 0)
			{
				_firstTick = meta.TickMs;
			}
			_lastTick = meta.TickMs;
			long num = (_lastTick - _firstTick) / Math.Max(1, _speed) - _wall.ElapsedMilliseconds;
			if (num > 1)
			{
				Thread.Sleep((int)Math.Min(num, 200L));
			}
		}
		_read++;
		return true;
	}

	private static bool TryParse(string line, Span<byte> dest, out PacketMeta meta, out int copied)
	{
		meta = default;
		copied = 0;
		string[] array = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		long result = 0L;
		uint result2 = 0u;
		int result3 = 0;
		int result4 = 0;
		int result5 = 0;
		int result6 = -1;
		int result7 = 0;
		string text = null;
		for (int i = 1; i < array.Length; i++)
		{
			string text2 = array[i];
			if (text2.Length > 1 && text2[0] == '#')
			{
				long.TryParse(text2.AsSpan(1), out result);
			}
			else if (text2.StartsWith("t=", StringComparison.Ordinal))
			{
				uint.TryParse(text2.AsSpan(2), out result2);
			}
			else if (text2.StartsWith("ty=", StringComparison.Ordinal))
			{
				int.TryParse(text2.AsSpan(3), out result4);
			}
			else if (text2.StartsWith("len=", StringComparison.Ordinal))
			{
				int.TryParse(text2.AsSpan(4), out result3);
			}
			else if (text2.StartsWith("enc=0x", StringComparison.Ordinal))
			{
				int.TryParse(text2.AsSpan(6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result5);
			}
			else if (text2.StartsWith("op=", StringComparison.Ordinal))
			{
				int.TryParse(text2.AsSpan(3), out result6);
			}
			else if (text2.StartsWith("f=", StringComparison.Ordinal))
			{
				int.TryParse(text2.AsSpan(2), out result7);
			}
			else if (IsHexBlob(text2))
			{
				text = text2;
			}
		}
		if (text == null || result6 < 0)
		{
			return false;
		}
		int num = Math.Min(text.Length / 2, dest.Length);
		for (int j = 0; j < num; j++)
		{
			dest[j] = (byte)((HexVal(text[j * 2]) << 4) | HexVal(text[j * 2 + 1]));
		}
		byte b = 0;
		if ((result7 & 1) != 0)
		{
			b |= 1;
		}
		if ((result7 & 2) != 0)
		{
			b |= 2;
		}
		if (result3 > num)
		{
			b |= 4;
		}
		meta = new PacketMeta(result, (long)result2 * 10000L, result2, result3, (ushort)result6, (ushort)result5, (byte)result4, b);
		copied = num;
		return true;
	}

	private static bool IsHexBlob(string s)
	{
		if (s.Length < 10 || (s.Length & 1) != 0)
		{
			return false;
		}
		for (int i = 0; i < s.Length; i++)
		{
			if (HexVal(s[i]) < 0)
			{
				return false;
			}
		}
		return true;
	}

	private static int HexVal(char c)
	{
		if (c < '0' || c > '9')
		{
			if (c < 'A' || c > 'F')
			{
				if (c < 'a' || c > 'f')
				{
					return -1;
				}
				return c - 97 + 10;
			}
			return c - 65 + 10;
		}
		return c - 48;
	}

	public void Dispose()
	{
		_lines.Dispose();
	}

	long IPacketSource.ToMillis(in PacketMeta meta)
	{
		return ToMillis(in meta);
	}
}
