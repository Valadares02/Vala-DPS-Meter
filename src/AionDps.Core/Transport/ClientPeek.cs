using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using AionDps.Core.Protocol;

namespace AionDps.Core.Transport;

public static class ClientPeek
{
	public static string? CharacterName(uint pid, Func<uint, bool> verifyModule, int budgetMs = 2500)
	{
		using SharedMemorySource sharedMemorySource = new SharedMemorySource(verifyModule);
		sharedMemorySource.SetTarget(pid);
		if (!sharedMemorySource.TryAttach())
		{
			return null;
		}
		OriginV46Parser originV46Parser = new OriginV46Parser();
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		uint num = 0u;
		byte[] array = new byte[480];
		Stopwatch stopwatch = Stopwatch.StartNew();
		int num2 = 0;
		while (stopwatch.ElapsedMilliseconds < budgetMs)
		{
			if (!sharedMemorySource.TryNext(array, out var meta, out var copied))
			{
				if (++num2 < 200)
				{
					Thread.SpinWait(64);
				}
				else
				{
					Thread.Sleep(1);
				}
				continue;
			}
			num2 = 0;
			if (copied < 5)
			{
				continue;
			}
			IReadOnlyList<CombatEvent> readOnlyList = originV46Parser.Parse(meta.Opcode, array.AsSpan(0, copied), sharedMemorySource.ToMillis(in meta), meta.BodyLen, meta.IsReplay);
			for (int i = 0; i < readOnlyList.Count; i++)
			{
				CombatEvent combatEvent = readOnlyList[i];
				switch (combatEvent.Kind)
				{
				case EventKind.SpawnPlayer:
					if (combatEvent.Name != null)
					{
						dictionary[combatEvent.SourceId] = combatEvent.Name;
					}
					break;
				case EventKind.SelfIdentity:
					num = combatEvent.SourceId;
					break;
				}
			}
			if (num == 0 || !dictionary.TryGetValue(num, out var value))
			{
				continue;
			}
			return value;
		}
		return null;
	}
}
