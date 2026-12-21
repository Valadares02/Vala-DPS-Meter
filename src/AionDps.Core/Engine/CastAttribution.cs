using System.Collections.Generic;
using System.Linq;

namespace AionDps.Core.Engine;

public sealed class CastAttribution
{
	private readonly Dictionary<(ushort Skill, uint Target), Dictionary<uint, long>> _casts = new Dictionary<(ushort, uint), Dictionary<uint, long>>();

	private readonly int _windowMs;

	private long _nextPrune;

	public CastAttribution(int windowMs)
	{
		_windowMs = windowMs;
	}

	public void Stamp(ushort skill, uint target, uint caster, long timeMs)
	{
		if (skill == 0 || caster == 0)
		{
			return;
		}
		if (timeMs >= _nextPrune)
		{
			(ushort, uint)[] array = _casts.Keys.ToArray();
			foreach ((ushort, uint) key in array)
			{
				Dictionary<uint, long> dictionary = _casts[key];
				uint[] array2 = (from c in dictionary
					where timeMs - c.Value > _windowMs
					select c.Key).ToArray();
				foreach (uint key2 in array2)
				{
					dictionary.Remove(key2);
				}
				if (dictionary.Count == 0)
				{
					_casts.Remove(key);
				}
			}
			_nextPrune = timeMs + _windowMs;
		}
		(ushort, uint) key3 = (skill, target);
		if (!_casts.TryGetValue(key3, out Dictionary<uint, long> value))
		{
			value = (_casts[key3] = new Dictionary<uint, long>());
		}
		if (!value.TryGetValue(caster, out var value2) || timeMs >= value2)
		{
			value[caster] = timeMs;
		}
	}

	public bool TryResolve(ushort skill, uint target, long timeMs, out uint caster)
	{
		caster = 0u;
		if (!_casts.TryGetValue((skill, target), out Dictionary<uint, long> value))
		{
			return false;
		}
		foreach (var (num3, num4) in value)
		{
			if (timeMs >= num4 && timeMs - num4 <= _windowMs)
			{
				if (caster != 0)
				{
					caster = 0u;
					return false;
				}
				caster = num3;
			}
		}
		return caster != 0;
	}

	public void Clear()
	{
		_casts.Clear();
		_nextPrune = 0L;
	}
}
