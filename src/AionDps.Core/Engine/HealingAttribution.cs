using System.Collections.Generic;
using System.Linq;
using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public static class HealingAttribution
{
	public static (Encounter? Fight, HealingAssignment Reason) Resolve(IEnumerable<Encounter> fights, uint healer, uint target, long timeMs, int activeWindowMs)
	{
		Encounter[] array = fights.Where((Encounter f) => !f.Closed && timeMs >= f.StartMs && timeMs >= f.LastDamageMs && timeMs - f.LastDamageMs <= activeWindowMs).ToArray();
		if (array.Length == 0)
		{
			return (Fight: null, Reason: HealingAssignment.NoActiveFight);
		}
		Encounter[] array2 = array.Where((Encounter f) => Involved(f, target)).ToArray();
		if (array2.Length == 1)
		{
			return (Fight: array2[0], Reason: HealingAssignment.Assigned);
		}
		Encounter[] array3 = ((array2.Length != 0) ? array2 : array).Where((Encounter f) => Involved(f, healer)).ToArray();
		if (array3.Length == 1)
		{
			return (Fight: array3[0], Reason: HealingAssignment.Assigned);
		}
		return (Fight: null, Reason: (array3.Length > 1 || array2.Length > 1) ? HealingAssignment.Ambiguous : HealingAssignment.UnrelatedParticipants);
		static bool Involved(Encounter f, uint id)
		{
			if (id != 0 && f.Actors.TryGetValue(id, out CombatantStats value))
			{
				if (value.TotalDamage <= 0)
				{
					return value.DamageTaken > 0;
				}
				return true;
			}
			return false;
		}
	}
}
