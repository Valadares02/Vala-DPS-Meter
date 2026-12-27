using System.Collections.Generic;

namespace AionDps.Core.Model;

public readonly record struct BossEnrageInfo(long EnrageMs, long MaxHp, string? SharedGroup = null);

public static class BossEnrageCatalog
{
	private static readonly Dictionary<uint, BossEnrageInfo> Entries = new Dictionary<uint, BossEnrageInfo>
	{
		// Infinity Shard (20:00 — 4 chargers / hard timeover)
		[231073u] = new BossEnrageInfo(1_200_000L, 8_769_974L), // Hyperion
		[284500u] = new BossEnrageInfo(1_200_000L, 8_769_974L), // Hyperion (variant)

		// Danuar Reliquary (15:00 — 15m despawn / all-kill, shared across phases)
		[231304u] = new BossEnrageInfo(900_000L, 3_512_029L, "modor"), // Cursed Queen Modor
		[284375u] = new BossEnrageInfo(900_000L, 3_512_029L, "modor"), // Cursed Queen Modor (variant)
		[231305u] = new BossEnrageInfo(900_000L, 1_584_351L, "modor"), // Enraged Queen Modor
		[284376u] = new BossEnrageInfo(900_000L, 1_584_351L, "modor"), // Enraged Queen Modor (variant)
		[284383u] = new BossEnrageInfo(900_000L, 283_366L, "modor"),   // Modor's Clone
		[284428u] = new BossEnrageInfo(900_000L, 283_366L, "modor"),   // Modor's Clone
		[284429u] = new BossEnrageInfo(900_000L, 283_366L, "modor"),   // Modor's Clone

		// Illuminary Obelisk (6:00 — BossTimer 6×60s)
		[233740u] = new BossEnrageInfo(360_000L, 2_927_908L), // Test Weapon Dynatoum
		[284858u] = new BossEnrageInfo(360_000L, 2_788_484L), // Dynatoum (variant)

		// Sauro Supply Base (6:30 — 120+120+80+60+10s)
		[230858u] = new BossEnrageInfo(390_000L, 2_557_492L), // Brigade General Sheba
		[284430u] = new BossEnrageInfo(390_000L, 2_557_492L), // Brigade General Sheba (variant)
		[230857u] = new BossEnrageInfo(390_000L, 1_736_993L), // Guard Captain Ahuradim
		[284431u] = new BossEnrageInfo(390_000L, 1_736_993L), // Guard Captain Ahuradim (variant)
		[230856u] = new BossEnrageInfo(390_000L, 1_377_644L), // Inquisitor Jardaraka
		[230855u] = new BossEnrageInfo(390_000L, 444_847L),   // Medical Officer Surkihan
		[284433u] = new BossEnrageInfo(390_000L, 444_847L),   // Chief Medical Officer (variant)

		// Dragon Lord's Refuge (30:00 — IDTIAMAT_TIAMAT_COUNTDOWN_START)
		[219361u] = new BossEnrageInfo(1_800_000L, 9_238_956L, "tiamat_dlr"), // Tiamat (Phase 1)
		[219362u] = new BossEnrageInfo(1_800_000L, 9_022_312L, "tiamat_dlr"), // Tiamat (Phase 2)

		// Dark Poeta / Crucible Challenge (10:00 — BT9 despawn/wipe)
		[215280u] = new BossEnrageInfo(600_000L, 925_191L),   // Tahabata Pyrelord
		[217166u] = new BossEnrageInfo(600_000L, 925_191L),   // Tahabata Pyrelord (EpicLess)
		[281257u] = new BossEnrageInfo(600_000L, 1_541_985L), // Tahabata Pyrelord (variant)
		[217608u] = new BossEnrageInfo(600_000L, 1_115_318L), // Tahabata Pyrelord (Crucible)
		[215281u] = new BossEnrageInfo(600_000L, 570_534L),   // Calindi Flamelord
		[281266u] = new BossEnrageInfo(600_000L, 1_141_069L), // Calindi Flamelord (variant)

		// Abyssal Splinter (10:00 — BT29 enrage skill)
		[216960u] = new BossEnrageInfo(600_000L, 1_474_968L), // Yamennes Painflare
		[219563u] = new BossEnrageInfo(600_000L, 1_759_801L), // Unstable Yamennes Painflare

		// Elementis Forest
		[217277u] = new BossEnrageInfo(480_000L, 1_418_976L), // Head Kutol (8:00)
		[217238u] = new BossEnrageInfo(480_000L, 2_141_363L), // Jurdin the Cursed (8:00)
		[217249u] = new BossEnrageInfo(480_000L, 1_498_954L), // Jurdin the Cursed H (8:00)
		[282200u] = new BossEnrageInfo(480_000L, 1_625_534L), // Jurdin the Cursed (variant) (8:00)
		[217233u] = new BossEnrageInfo(600_000L, 1_483_475L), // The Canyonguard (10:00)
		[217244u] = new BossEnrageInfo(600_000L, 1_483_475L), // The Canyonguard H (10:00)
		[217234u] = new BossEnrageInfo(900_000L, 2_373_559L), // Tuali (15:00)
		[217245u] = new BossEnrageInfo(900_000L, 1_854_343L), // Tuali H (15:00)

		// Argent Manor
		[217237u] = new BossEnrageInfo(480_000L, 1_612_472L), // Cadella (8:00)
		[217248u] = new BossEnrageInfo(480_000L, 1_612_472L), // Cadella H (8:00)
		[217239u] = new BossEnrageInfo(900_000L, 2_676_704L), // Unfinished Pletus (15:00)
		[217250u] = new BossEnrageInfo(900_000L, 1_606_023L), // Unfinished Pletus H (15:00)
		[282145u] = new BossEnrageInfo(900_000L, 1_923_502L), // Unfinished Pletus (variant) (15:00)

		// Sarpan Field / Raid Bosses
		[218005u] = new BossEnrageInfo(600_000L, 6_674_705L),  // Chieftain Haridoo (10:00)
		[282504u] = new BossEnrageInfo(600_000L, 2_887_356L),  // Sarpan Calydon Chieftain (10:00)
		[217965u] = new BossEnrageInfo(600_000L, 5_540_005L),  // Grand Chieftain Zakufu (10:00)
		[282497u] = new BossEnrageInfo(600_000L, 1_742_913L),  // Sarpan Strigik Chieftain (10:00)
		[218085u] = new BossEnrageInfo(750_000L, 7_019_370L),  // Debarim the Omnipotent (12:30)
		[282609u] = new BossEnrageInfo(750_000L, 3_067_070L),  // Debarim the Omnipotent (variant) (12:30)
		[218782u] = new BossEnrageInfo(750_000L, 5_888_749L),  // Empress Muada (12:30)
		[282526u] = new BossEnrageInfo(750_000L, 18_687_714L), // Empress Muada (variant) (12:30)

		// Tiamaranta's Eye (20:00 — BT6 Berserk)
		[259400u] = new BossEnrageInfo(1_200_000L, 20_990_400L), // Wrath Incarnate
		[259401u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259402u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259403u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259404u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259405u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259406u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259407u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259408u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259409u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259410u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259411u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259412u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259413u] = new BossEnrageInfo(1_200_000L, 20_990_400L),
		[259414u] = new BossEnrageInfo(1_200_000L, 20_990_400L),

		// Tiamat Stronghold (HP-threshold rage only — MaxHp for instant TTK from 100%)
		[219354u] = new BossEnrageInfo(0L, 1_028_521L), // Brigade General Terath
		[219355u] = new BossEnrageInfo(0L, 1_363_100L), // Brigade General Kumbanda
		[219356u] = new BossEnrageInfo(0L, 1_142_801L), // Brigade General Laksyaka
		[219358u] = new BossEnrageInfo(0L, 1_945_262L), // Brigade General Tahabata
	};

	public static bool TryGet(uint templateId, out BossEnrageInfo info)
	{
		return Entries.TryGetValue(templateId, out info);
	}

	public static bool IsFinalPhaseOfGroup(uint templateId)
	{
		return templateId == 231305u || templateId == 284376u || templateId == 219362u;
	}
}
