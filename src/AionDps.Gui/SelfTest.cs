using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows.Media;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Install;
using AionDps.Core.Model;
using AionDps.Core.Protocol;
using AionDps.Core.Ranking;
using AionDps.Core.Transport;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.ViewModels;

namespace AionDps.Gui;

internal static class SelfTest
{
	private static readonly StringBuilder Out = new StringBuilder(65536);

	private static readonly List<string> Failures = new List<string>();

	public static int Run(CliOptions cfg)
	{
		Console2.Ensure();
		string text = cfg.Replay ?? CliOptions.FindDataFile("../captures/combat_5min_6854pkts.log");
		if (text == null || !File.Exists(text))
		{
			Console.Error.WriteLine("--selftest needs --replay <netdump.log>");
			return 2;
		}
		Rule("AION DPS METER - GUI SELFTEST");
		JsonNameResolver jsonNameResolver = cfg.LoadNames();
		string text2 = UiSettings.ResolvePath();
		W(" replay        : " + text);
		W($"                 {new FileInfo(text).Length:N0} bytes");
		W($" skills.json   : {cfg.SkillsOrigin}   -> {jsonNameResolver.SkillCount:N0} skills, {jsonNameResolver.SummonSkillCount} summon skills");
		W($" npcs.json     : {cfg.NpcsOrigin}   -> {jsonNameResolver.NpcCount:N0} npcs");
		byte[] array = Payload.ProducerDll();
		W(" producer dll  : " + ((array != null) ? $"embedded, {array.Length:N0} B, sha256 {MeterInstaller.Short(MeterInstaller.Sha256(array))}" : "MISSING"));
		Check("embedded producer Origin DPS module is present", Payload.ProducerDll() != null);
		Encounter encounter = new Encounter(1, 1000L);
		encounter.AddDamage(1200L, 1u, 2u, 500, 10, AttackStatus.Critical);
		encounter.AddHealing(1500L, 1u, 80, 20, 3u);
		encounter.AddEffect(1800L, 1u, 30, 8000, 2u, AttackStatus.Debuff);
		encounter.AddEffect(1900L, 1u, 31, 0, 1u, AttackStatus.Buff);
		List<HitRecord> log = encounter.Actors[1u].Log;
		Check("ranking: a heal logs with the Heal flag, amount and healed target", Has((HitRecord h) => h.SkillId == 20 && (h.Status & AttackStatus.Heal) != 0 && h.Damage == 80 && h.TargetId == 3));
		Check("ranking: a debuff logs with the Debuff flag, remaining ms and target", Has((HitRecord h) => h.SkillId == 30 && (h.Status & AttackStatus.Debuff) != 0 && h.Damage == 8000 && h.TargetId == 2));
		Check("ranking: a buff logs with the Buff flag", Has((HitRecord h) => h.SkillId == 31 && (h.Status & AttackStatus.Buff) != 0 && h.TargetId == 1));
		Check("ranking: a damage hit logs with no effect flags", Has((HitRecord h) => h.SkillId == 10 && (h.Status & (AttackStatus.Heal | AttackStatus.Buff | AttackStatus.Debuff)) == 0 && h.Damage == 500));
		UiSettings uiSettings = new UiSettings();
		Check("ranking upload defaults on with a configured HTTPS endpoint", uiSettings.RankingUpload && Uri.TryCreate(uiSettings.RankingUrl, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps);
		string text3 = Path.Combine(Path.GetTempPath(), "origin-dps-api-log-test-" + Guid.NewGuid().ToString("N"));
		string path = Path.Combine(text3, "origin-dps.api.log");
		try
		{
			Directory.CreateDirectory(text3);
			DateTimeOffset now = DateTimeOffset.Now;
			File.WriteAllLines(path, new string[2]
			{
				JsonSerializer.Serialize(new
				{
					timestamp = now.AddDays(-8.0),
					@event = "old"
				}),
				JsonSerializer.Serialize(new
				{
					timestamp = now.AddDays(-2.0),
					@event = "recent"
				})
			});
			ApiFileLog apiFileLog = new ApiFileLog(path);
			int num = apiFileLog.PruneOlderThan(now.AddDays(-7.0));
			apiFileLog.Write("selftest.entry", new
			{
				message = "ok"
			});
			string[] array2 = File.ReadAllLines(path);
			Check("API log retention removes only entries older than seven days", num == 1 && array2.Length == 2 && array2.All((string line) => !line.Contains("old", StringComparison.Ordinal)) && array2.All((string line) => JsonDocument.Parse(line).RootElement.TryGetProperty("timestamp", out var _)));
		}
		finally
		{
			try
			{
				if (Directory.Exists(text3))
				{
					Directory.Delete(text3, recursive: true);
				}
			}
			catch
			{
			}
		}
		Check("embedded skills.json resolved names", jsonNameResolver.SkillCount > 10000);
		Check("embedded npcs.json resolved names", jsonNameResolver.NpcCount > 40000);
		(string, int[])[] array3 = new (string, int[])[2]
		{
			("Inter", new int[3] { 400, 600, 700 }),
			("AION Atreia", new int[1] { 700 })
		};
		int value;
		for (value = 0; value < array3.Length; value++)
		{
			(string, int[]) tuple = array3[value];
			string item = tuple.Item1;
			int[] item2 = tuple.Item2;
			List<int> list = new List<int>();
			foreach (Typeface typeface in Skins.EmbeddedFamily(item).GetTypefaces())
			{
				if (typeface.TryGetGlyphTypeface(out var glyphTypeface) && glyphTypeface.FontUri.ToString().Contains("/Assets/Fonts/", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(typeface.Weight.ToOpenTypeWeight());
				}
			}
			W($" font {item,-12}: embedded weights {string.Join(", ", from x in list.Distinct()
				orderby x
				select x)}");
			Check("embedded font " + item + " resolves in weights " + string.Join("/", item2), item2.All(list.Contains));
		}
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(31, 3);
		defaultInterpolatedStringHandler.AppendLiteral(" culture       : ");
		string name = CultureInfo.CurrentCulture.Name;
		string value2 = ((!(name == "")) ? name : "(invariant)");
		defaultInterpolatedStringHandler.AppendFormatted(value2);
		defaultInterpolatedStringHandler.AppendLiteral("   sample: ");
		defaultInterpolatedStringHandler.AppendFormatted(12345.6, "0.0");
		defaultInterpolatedStringHandler.AppendLiteral(" / ");
		defaultInterpolatedStringHandler.AppendFormatted(0.5, "P1");
		W(defaultInterpolatedStringHandler.ToStringAndClear());
		Check("thread culture is invariant, so every number formats the same everywhere", CultureInfo.CurrentCulture.Name.Length == 0);
		Check("decimal separator is '.'", 1.5.ToString("0.0") == "1.5");
		W(" settings file : " + text2);
		W("                 data directory = " + Path.GetDirectoryName(text2));
		W($" idle gap      : {cfg.GapMs} ms      snapshot interval: 100 ms");
		W("");
		var (meterSnapshot, meterEngine) = RunEngine(cfg, text, jsonNameResolver, 0u);
		if (meterSnapshot.Actors.Count > 0)
		{
			meterEngine.SetSkillFocus(meterSnapshot.Actors[0].Id);
			Thread.Sleep(250);
			meterSnapshot = meterEngine.Snapshot;
		}
		PlayerClass key;
		using (meterEngine)
		{
			DumpEngine(meterSnapshot);
			Rule("NOTIFICATIONS - system messages and effect lists");
			W($"  kills {meterEngine.KillsSeen}   deaths {meterEngine.DeathsSeen}   abyss points +{meterEngine.ApGainedSeen:N0} / -{meterEngine.ApLostSeen:N0}   other kills seen {meterEngine.OtherKillsSeen}   duels {meterEngine.DuelsSeen}");
			Check("op 185 (duel) packets all balance", !meterSnapshot.UnparsedByOpcode.ContainsKey(185));
			W($"  my godstone procs {meterEngine.ProcsSeen} ({meterEngine.ProcsDamageSeen} damage, {meterEngine.ProcsSeen - meterEngine.ProcsDamageSeen} status)   my godstone element mask {meterEngine.SelfGodstoneMask}");
			Check("op 25 (system message) packets all balance", !meterSnapshot.UnparsedByOpcode.ContainsKey(25));
			W($"  self guesses blocked after S_SELF_INFO: {meterEngine.SelfGuessesBlocked}");
			Check("self is authoritative (from S_SELF_INFO) at the end of the replay", meterSnapshot.SelfAuthoritative);
			Check("op 50 (abnormal effect) packets all balance", !meterSnapshot.UnparsedByOpcode.ContainsKey(50));
			W($"  drop: kinah +{meterSnapshot.DropKinah:N0} over {meterEngine.KinahSeen} updates and {meterEngine.KinahListingsSeen} listings, xp +{meterSnapshot.DropExp:N0} over {meterEngine.ExpMessagesSeen} gain messages, abyss points +{meterSnapshot.DropAp:N0} / -{meterSnapshot.DropApLost:N0}, mobs killed {meterSnapshot.DropMobs}");
			W($"  loot: {meterSnapshot.Loot.Count} items, {meterEngine.LootPickupsSeen} pickups ({meterEngine.LootOthersSeen} by others), stigma shards {meterSnapshot.DropShards}; item table {jsonNameResolver.ItemCount:N0} items, icon pack {ItemIcons.Count:N0} icons");
			foreach (LootRow item3 in meterSnapshot.Loot.Take(8))
			{
				W($"    {item3.Name} (grade {item3.Quality}, icon {((item3.Icon.Length > 0) ? item3.Icon : "-")}) x{item3.Count}: {string.Join(", ", item3.Looters.Select((LootLooter l) => $"{l.Name} x{l.Count}"))}");
			}
			W($"  rolls: {meterEngine.RollSessionsSeen} opened, {meterEngine.RollsSeen} member rolls, {meterEngine.RollWinnersSeen} ended ({meterEngine.RollAllPassedSeen} everyone passed)");
			foreach (LootRow item4 in meterSnapshot.Loot.Where((LootRow x) => x.Rolls.Count > 0).Take(4))
			{
				W($"    roll for {item4.Name} from {((item4.Rolls[0].Mob.Length > 0) ? item4.Rolls[0].Mob : "?")}: " + string.Join(", ", item4.Rolls[0].Entries.Select((LootRollEntry e) => (!e.Passed) ? $"{e.Name} {e.Value}{(e.IsWinner ? " (won)" : "")}" : (e.Name + " passed"))) + (item4.Rolls[0].AllPassed ? " - everyone passed" : ""));
			}
			Check("op 135 (party roll) packets all balance", !meterSnapshot.UnparsedByOpcode.ContainsKey(135));
			if (Path.GetFileName(text).Equals("live_20260903-2012.log", StringComparison.OrdinalIgnoreCase))
			{
				Check("grind: 10 rolls, 59 member rolls, 4 where everyone passed", meterEngine.RollSessionsSeen == 10 && meterEngine.RollsSeen == 59 && meterEngine.RollAllPassedSeen == 4);
				Check("grind: Destiny Vambrace went to Memfis on 98 over six rollers", meterSnapshot.Loot.Any((LootRow r) => r.TemplateId == 111301393 && r.Rolls.Any((LootRollRow x) => x.Entries.Count == 6 && x.Entries[0].Name == "Memfis" && x.Entries[0].Value == 98 && x.Entries[0].IsWinner)));
				List<RankingKill> killReports = meterEngine.KillReports;
				W($"  ranking: {killReports.Count} boss kill(s) built" + ((killReports.Count > 0) ? $"; first = {killReports[0].Boss.Name} grade {killReports[0].Boss.Grade}, {killReports[0].Participants.Count} players, {killReports[0].Kill.DurationMs} ms, raid {killReports[0].Totals.RaidDamage:N0}, killId {killReports[0].KillId}, reporter {killReports[0].ReporterId}, rotation {killReports[0].ReporterRotation?.Count ?? 0} casts" : ""));
				Check("grind: a boss kill builds a valid ranking payload", killReports.Any((RankingKill k) => k.Participants.Count > 0 && k.KillId.Length == 12 && k.Kill.DurationMs > 0 && k.Totals.RaidDamage > 0 && k.ReporterId != 0L && k.Participants.Any((RankingParticipant p) => p.IsReporter)));
			}
			if (Path.GetFileName(text).Equals("live_20260903-2103.log", StringComparison.OrdinalIgnoreCase))
			{
				Check("siege: 9 kills credited by the server (1360001)", meterEngine.ServerKillsSeen == 9);
				Check("siege: boss kills carry the map id (several maps across the session)", meterEngine.KillReports.Any((RankingKill k) => k.MapId != 0) && meterEngine.KillReports.Select((RankingKill k) => k.MapId).Distinct().Count() >= 2);
				Check("siege: the self name is Sleeparrow after three logins and every zone-in", meterSnapshot.SelfName == "Sleeparrow");
				W($"  kills counted {meterEngine.KillsSeen}: {meterEngine.KillsByDamageSeen} claimed first by most damage (the 0 % arrives before the message), the server's {meterEngine.ServerKillsSeen} then agree");
				W($"  feed lines by most damage {meterEngine.FeedByDamageSeen}, server feed messages {meterEngine.OtherKillsSeen}");
				Check("siege: 22 deaths (18 x 1340001 in the zone + 4 x 1340000 in an instance)", meterEngine.DeathsSeen == 22);
				Check("siege: 7,319 abyss points gained (1320000)", meterEngine.ApGainedSeen == 7319);
				Check("siege: Drop counts 211 mobs killed (died at 0 % while I or my pet had hit them)", meterSnapshot.DropMobs == 211);
				Check("item table embedded (100k+ items)", jsonNameResolver.ItemCount > 100000);
				Check("icon pack embedded (3k+ icons)", ItemIcons.Count > 3000);
				Check("siege: my loot lists Crystalline Idium Piece x2+ for Sleeparrow (a new item, then its stack growing)", meterSnapshot.Loot.Any((LootRow r) => r.Name == "Crystalline Idium Piece" && r.Looters.Any((LootLooter l) => l.Name == "Sleeparrow" && l.Count >= 2)));
				Check("siege: the party's loot lists Meteokasia's Cosmic Fragments", meterSnapshot.Loot.Any((LootRow r) => r.Name == "Cosmic Fragment" && r.Looters.Any((LootLooter l) => l.Name == "Meteokasia")));
				Check("siege: a loot row carries its icon name", meterSnapshot.Loot.Any((LootRow r) => r.Icon.Length > 0 && ItemIcons.Get(r.Icon) != null));
				Check("siege: 8 party rolls with 24 member rolls (7 passes), every one ended", meterEngine.RollSessionsSeen == 8 && meterEngine.RollsSeen == 24 && meterEngine.RollWinnersSeen == 8);
				Dictionary<LootScope, long> dictionary = (from l in meterSnapshot.Loot.SelectMany((LootRow r) => r.Looters)
					group l by l.Scope).ToDictionary((IGrouping<LootScope, LootLooter> g) => g.Key, (IGrouping<LootScope, LootLooter> g) => g.Sum((LootLooter l) => l.Count));
				W("  loot by scope: " + string.Join(", ", from kv in dictionary
					orderby kv.Key
					select $"{kv.Key} {kv.Value}"));
				Check("siege: my pickups are scoped Me and the alliance's are scoped Party or Alliance", dictionary.GetValueOrDefault(LootScope.Me) > 0 && dictionary.GetValueOrDefault(LootScope.Party) + dictionary.GetValueOrDefault(LootScope.Alliance) > 0);
				Check("op 29 (item update) kinah packets all balance", !meterSnapshot.UnparsedByOpcode.ContainsKey(29));
				Check("siege: Drop counts 1,588,138 kinah gained over 83 kinah updates (a new item id is a new login, not a gain)", meterSnapshot.DropKinah == 1588138 && meterEngine.KinahSeen == 83);
				Check("siege: Drop counts 45,670,323 XP over 170 gain messages", meterSnapshot.DropExp == 45670323 && meterEngine.ExpMessagesSeen == 170);
				Check("siege: Drop AP equals the abyss points gained", meterSnapshot.DropAp == 7319 && meterSnapshot.DropApLost == 0);
				Check("siege: 240 other kills in the feed (1360004 + 1350001)", meterEngine.OtherKillsSeen == 240);
				Check("siege: a character without a godstone hears at most a handful of 'own' procs", meterEngine.SelfGodstoneMask == 0 && meterEngine.ProcsDamageSeen <= 30);
			}
			OverlayViewModel overlayViewModel = new OverlayViewModel();
			overlayViewModel.SetRowSize(1);
			overlayViewModel.SetWidth(420.0);
			overlayViewModel.CompactNumbers = true;
			overlayViewModel.Update(meterSnapshot);
			Rule("BOUND VIEW-MODEL - live encounter");
			DumpVm(overlayViewModel);
			DumpRows(overlayViewModel);
			if (overlayViewModel.Actors.Count > 0)
			{
				overlayViewModel.Actors[0].IsExpanded = true;
				overlayViewModel.Update(meterSnapshot);
				Rule("EXPANDED ROW 1 - " + overlayViewModel.Actors[0].DisplayName + "  (click-to-expand projection)");
				if (overlayViewModel.Actors[0].Skills.Count == 0)
				{
					W("   (no per-skill rows)");
				}
				foreach (SkillRowVm skill in overlayViewModel.Actors[0].Skills)
				{
					W($"   {Trim(skill.Name, 32),-32} {skill.Damage,10}  hits {skill.Hits,5}  crit {skill.Crit,6}   {skill.Extra}");
				}
				overlayViewModel.Actors[0].IsExpanded = false;
				overlayViewModel.Update(meterSnapshot);
			}
			Rule("RESPONSIVE COLUMNS - what survives as the overlay is narrowed");
			W("   width   name  damage   dps   share    crit    hits");
			int[] array4 = new int[8] { 420, 400, 399, 358, 357, 320, 319, 280 };
			for (value = 0; value < array4.Length; value++)
			{
				int num2 = array4[value];
				overlayViewModel.SetWidth(num2);
				W($"   {num2,4}     yes     yes   yes   {YN(overlayViewModel.ShowShare)}   {YN(overlayViewModel.ShowCrit)}   {YN(overlayViewModel.ShowHits)}");
			}
			overlayViewModel.SetWidth(420.0);
			Rule("ENCOUNTER SELECTOR - EncounterChoices (item 0 is the live fight)");
			foreach (ChoiceVm encounterChoice in overlayViewModel.EncounterChoices)
			{
				W($"  [{(encounterChoice.IsCurrent ? "*" : " ")}] key={encounterChoice.Key,-4} {encounterChoice.Label}");
			}
			Rule("TARGET SELECTOR - TargetChoices");
			foreach (ChoiceVm targetChoice in overlayViewModel.TargetChoices)
			{
				W($"  [{(targetChoice.IsCurrent ? "*" : " ")}] id=0x{(uint)targetChoice.Key:X8}  {targetChoice.Label}");
			}
			int num3 = ((meterSnapshot.History.Count > 0) ? meterSnapshot.History[0].Index : 0);
			if (num3 != 0)
			{
				overlayViewModel.SelectEncounter(num3);
				Rule($"ENCOUNTER SELECTOR - history fight #{num3} selected");
				DumpVm(overlayViewModel);
				DumpRows(overlayViewModel);
				overlayViewModel.SelectEncounter(0);
			}
			else
			{
				W("\n  (no closed fights in this capture - history selector not exercised)\n");
			}
			Rule("CLIPBOARD - live encounter, every format");
			DumpFormats(overlayViewModel);
			if (num3 != 0)
			{
				Rule($"CLIPBOARD - history fight #{num3}, every format");
				overlayViewModel.SelectEncounter(num3);
				DumpFormats(overlayViewModel);
				overlayViewModel.SelectEncounter(0);
			}
			EncounterRow encounterRow = null;
			foreach (EncounterRow item5 in meterSnapshot.History)
			{
				if (item5.Title.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || item5.Title.StartsWith("npc#", StringComparison.OrdinalIgnoreCase))
				{
					encounterRow = item5;
					break;
				}
			}
			if (encounterRow != null)
			{
				Rule("EXPORT RULE - a target the engine never got a name for (\"" + encounterRow.Title + "\")");
				ExportFight exportFight = ChatExporter.FromHistory(encounterRow, new ExportOptions());
				W("  engine title : " + encounterRow.Title);
				W("  export title : " + exportFight.Title + "   <- a hex id means nothing to the people reading chat");
				if (exportFight.Title != ChatExporter.UnknownTarget)
				{
					Failures.Add($"raw-id title '{encounterRow.Title}' was not rewritten to '{ChatExporter.UnknownTarget}'");
				}
				W("");
				(string, string)[] array5 = new (string, string)[2]
				{
					("compact", ChatFormatter.Compact(exportFight, new ExportOptions())),
					("detailed", ChatFormatter.Detailed(exportFight, new ExportOptions()))
				};
				for (value = 0; value < array5.Length; value++)
				{
					var (text4, text5) = array5[value];
					W(text5);
					W($"    [len={text5.Length}]");
					CheckChatSafe(text5, text4 + "/unnamed");
				}
				CheckShares(exportFight, "unnamed target");
			}
			Rule("EXPORT RULE (a) - dropping NPC attackers, shown by turning it OFF");
			ExportFight exportFight2 = ChatExporter.FromLive(meterSnapshot, new ExportOptions
			{
				PlayersOnly = false
			});
			ExportFight exportFight3 = ChatExporter.FromLive(meterSnapshot, new ExportOptions
			{
				PlayersOnly = true
			});
			W($"  PlayersOnly=false -> {exportFight2.Actors.Count} rows, total {exportFight2.TotalDamage:N0}");
			W("    " + ChatFormatter.Compact(exportFight2, new ExportOptions
			{
				PlayersOnly = false
			}));
			W($"  PlayersOnly=true  -> {exportFight3.Actors.Count} rows, total {exportFight3.TotalDamage:N0}   <- what Copy sends");
			W("    " + ChatFormatter.Compact(exportFight3, new ExportOptions()));
			CheckShares(exportFight3, "live/playersOnly");
			Rule("EXPORT - Compact / Detailed are cut to the chat line at a whole entry");
			W("  " + ChatFormatter.Compact(exportFight3, new ExportOptions()));
			CheckChatCut(exportFight3, ChatStyle.Compact);
			CheckChatCut(exportFight3, ChatStyle.Detailed);
			Rule("SCOPE - one class only (the filter chip's Class submenu)");
			Dictionary<PlayerClass, int> dictionary2 = new Dictionary<PlayerClass, int>();
			foreach (ExportActor actor in exportFight3.Actors)
			{
				if (actor.Class != PlayerClass.Unknown)
				{
					dictionary2[actor.Class] = dictionary2.GetValueOrDefault(actor.Class) + 1;
				}
			}
			if (dictionary2.Count > 0)
			{
				PlayerClass playerClass = PlayerClass.Warrior;
				int num4 = 0;
				foreach (KeyValuePair<PlayerClass, int> item6 in dictionary2)
				{
					item6.Deconstruct(out key, out value);
					PlayerClass playerClass2 = key;
					int num5 = value;
					if (num5 > num4)
					{
						num4 = num5;
						playerClass = playerClass2;
					}
				}
				meterEngine.SetClassFilter(playerClass);
				MeterSnapshot snapshot = meterEngine.Snapshot;
				overlayViewModel.Update(snapshot);
				ExportFight exportFight4 = overlayViewModel.BuildExportFight(new ExportOptions
				{
					PlayersOnly = true,
					MaxActors = 0
				});
				W($"  {PlayerClasses.Short(playerClass)}: {exportFight4.Actors.Count} of {exportFight3.Actors.Count} players   (scope {snapshot.ClassFilter})");
				W("  " + ChatFormatter.Compact(exportFight4, new ExportOptions()));
				foreach (ExportActor actor2 in exportFight4.Actors)
				{
					if (actor2.Class != playerClass)
					{
						Failures.Add($"class scope leaked {actor2.Name} ({actor2.Class})");
					}
				}
				if (exportFight4.Actors.Count != num4)
				{
					Failures.Add($"class scope kept {exportFight4.Actors.Count} players, expected {num4}");
				}
				CheckShares(exportFight4, "class scope");
				meterEngine.SetClassFilter(null);
				overlayViewModel.Update(meterEngine.Snapshot);
				ExportFight exportFight5 = overlayViewModel.BuildExportFight(new ExportOptions
				{
					PlayersOnly = true,
					MaxActors = 0
				});
				if (exportFight5.Actors.Count != exportFight3.Actors.Count)
				{
					Failures.Add($"Everyone after the class scope shows {exportFight5.Actors.Count} players, had {exportFight3.Actors.Count}");
				}
			}
			else
			{
				W("  (no classed players in the live fight - not exercised)");
			}
		}
		if (meterSnapshot.Targets.Count > 0)
		{
			_ = meterSnapshot.Targets[0].Id;
		}
		EncounterRow encounterRow2 = meterSnapshot.History.FirstOrDefault((EncounterRow h) => h.Actors.Count > 0);
		if (encounterRow2 != null)
		{
			meterEngine.SelectFight(encounterRow2.Index);
			meterEngine.SetSkillFocus(encounterRow2.Actors[0].Id);
			Thread.Sleep(200);
			MeterSnapshot snapshot2 = meterEngine.Snapshot;
			if (snapshot2.Actors.Count > 0)
			{
				Rule("SKILL BREAKDOWN - " + snapshot2.Actors[0].Name);
				foreach (SkillRow skill2 in snapshot2.Actors[0].Skills)
				{
					W($"   {skill2.Name,-34} {skill2.Damage,10:N0}  hits {skill2.Hits,4}" + ((skill2.PetName.Length > 0) ? ("   <- pet: " + skill2.PetName) : ""));
				}
				if (snapshot2.Actors[0].Skills.Count == 0)
				{
					W("   (engine returned no skill rows)");
				}
				IReadOnlyList<TimelineRow> timeline = snapshot2.Actors[0].Timeline;
				W($"   timeline: {timeline.Count} swings" + (snapshot2.Actors[0].TimelineTruncated ? " (truncated)" : ""));
				foreach (TimelineRow item7 in timeline.Take(8))
				{
					W($"      {item7.Time,-7} {item7.Name,-30} {item7.Damage,7:N0}" + (item7.Crit ? " CRIT" : (item7.Miss ? " miss" : "")) + ((item7.PetName.Length > 0) ? ("  [" + item7.PetName + "]") : "") + "  -> " + item7.Target);
				}
			}
			meterEngine.SelectFight(0);
		}
		meterEngine.SelectFight(-1);
		Thread.Sleep(250);
		MeterSnapshot snapshot3 = meterEngine.Snapshot;
		long num6 = 0L;
		foreach (EncounterRow item8 in snapshot3.History)
		{
			num6 += item8.Damage;
		}
		Rule("EVERYTHING AROUND - merged view");
		W($"  fights held      : {snapshot3.History.Count}");
		W($"  merged damage    : {snapshot3.TotalDamage:N0}");
		W($"  sum of fights    : {num6:N0}");
		int num7 = 0;
		int num8 = 0;
		List<string> list2 = new List<string>();
		for (int num9 = 0; num9 + 1 < snapshot3.History.Count; num9++)
		{
			EncounterRow encounterRow3 = snapshot3.History[num9];
			EncounterRow encounterRow4 = snapshot3.History[num9 + 1];
			if (encounterRow3.TargetId != 0 && encounterRow3.TargetId == encounterRow4.TargetId)
			{
				num7++;
				if (encounterRow3.Category.ToString() == "MobBoss")
				{
					num8++;
				}
				if (list2.Count < 12)
				{
					list2.Add($"    same target 0x{encounterRow3.TargetId:X8} \"{encounterRow3.Title}\" [{encounterRow3.Category}]: #{encounterRow4.Index} {encounterRow4.Damage:N0} dmg {Num.Dur(encounterRow4.DurationMs)}  ->  #{encounterRow3.Index} {encounterRow3.Damage:N0} dmg {Num.Dur(encounterRow3.DurationMs)}");
				}
			}
		}
		W($"  same-target adjacent fights (splits): {num7}   of which bosses: {num8}");
		foreach (string item9 in list2)
		{
			W(item9);
		}
		W($"  merged duration  : {Num.Dur(snapshot3.DurationMs)}   dps {snapshot3.RaidDps:N0}");
		W($"  actors           : {snapshot3.Actors.Count}");
		W($"  sessions         : {snapshot3.Sessions.Count}");
		if (snapshot3.Actors.Count > 0 && snapshot3.Actors[0].Skills.Count > 0)
		{
			W("  merged breakdown:");
			foreach (SkillRow skill3 in snapshot3.Actors[0].Skills)
			{
				W($"      {skill3.Name,-32} {skill3.Damage,10:N0}" + ((skill3.PetName.Length > 0) ? ("   <- pet: " + skill3.PetName) : ""));
			}
			IReadOnlyList<TimelineRow> timeline2 = snapshot3.Actors[0].Timeline;
			W($"  merged timeline: {timeline2.Count} swings" + (snapshot3.Actors[0].TimelineTruncated ? " (truncated)" : ""));
			int num10 = -1;
			bool flag = true;
			foreach (TimelineRow item10 in timeline2)
			{
				if (item10.OffsetMs < num10)
				{
					flag = false;
				}
				num10 = item10.OffsetMs;
			}
			if (!flag)
			{
				Failures.Add("merged timeline is out of order");
			}
			foreach (TimelineRow item11 in timeline2.Take(4))
			{
				W($"      {item11.Time,-7} {item11.Name,-28} {item11.Damage,7:N0}" + ((item11.PetName.Length > 0) ? ("  [" + item11.PetName + "]") : ""));
			}
			if (timeline2.Count > 4)
			{
				W("      ... " + timeline2[timeline2.Count - 1].Time + " at the end");
			}
		}
		foreach (SessionRow session in snapshot3.Sessions)
		{
			W($"     session {session.Index}  {Num.Dur(session.DurationMs)}  {Num.Abbrev(session.Damage)}  {session.FightCount} mobs{(session.IsCurrent ? "   <- viewing" : "")}");
		}
		if (num6 > 0 && snapshot3.Sessions.Count == 0)
		{
			Failures.Add("no session row even though fights exist");
		}
		long totalDamage = snapshot3.TotalDamage;
		long num11 = 0L;
		if (snapshot3.Actors.Count > 0)
		{
			foreach (SkillRow skill4 in snapshot3.Actors[0].Skills)
			{
				num11 += skill4.Damage;
			}
		}
		meterEngine.SelectFight(0);
		meterEngine.SelectFight(-1);
		MeterSnapshot snapshot4 = meterEngine.Snapshot;
		long totalDamage2 = snapshot4.TotalDamage;
		long num12 = 0L;
		if (snapshot4.Actors.Count > 0)
		{
			foreach (SkillRow skill5 in snapshot4.Actors[0].Skills)
			{
				num12 += skill5.Damage;
			}
		}
		W($"  rebuilt damage   : {totalDamage2:N0}   (skills {num12:N0} vs {num11:N0})");
		if (totalDamage2 != totalDamage)
		{
			Failures.Add($"merged view is not idempotent: {totalDamage} then {totalDamage2}");
		}
		if (num12 != num11)
		{
			Failures.Add($"merged skill totals drift on rebuild: {num11} then {num12}");
		}
		if (snapshot3.Actors.Count > 0 && num11 > snapshot3.Actors[0].Damage)
		{
			Failures.Add($"skill damage {num11} exceeds that actor's own total {snapshot3.Actors[0].Damage}");
		}
		if (num6 > 0)
		{
			if (snapshot3.Actors.Count == 0)
			{
				Failures.Add("the merged view was empty even though fights exist");
			}
			if (snapshot3.TotalDamage <= 0)
			{
				Failures.Add("the merged view reported no damage");
			}
			if (snapshot3.DurationMs <= 0)
			{
				Failures.Add("the merged view reported no duration");
			}
		}
		ExportFight exportFight6 = ChatExporter.FromLive(meterEngine.Snapshot, new ExportOptions());
		string text6 = ChatFormatter.Compact(exportFight6, new ExportOptions(), out var listed);
		Rule("CLIPBOARD - the merged view, cut to the chat line");
		W($"  {exportFight6.Actors.Count} players");
		W("  " + text6);
		CheckChatCut(exportFight6, ChatStyle.Compact);
		CheckChatCut(exportFight6, ChatStyle.Detailed);
		if (exportFight6.Actors.Count >= 40 && listed >= exportFight6.Actors.Count)
		{
			Failures.Add($"compact: {exportFight6.Actors.Count} players all fit in {255} chars - the cut never engaged");
		}
		if (exportFight6.Actors.Count < 40)
		{
			W("  (fewer than 40 players - this capture cannot force the cut to engage)");
		}
		string text7 = ChatFormatter.Kills(exportFight6, new ExportOptions(), out var listed2);
		W("  K/D: " + text7);
		W($"  {listed2} players with a kill or a death; {exportFight6.Actors.Sum((ExportActor a) => a.Kills)} kills, {exportFight6.Actors.Sum((ExportActor a) => a.Deaths)} deaths on the board");
		CheckChatSafe(text7, "kd/merged");
		if (text7.Length > 255)
		{
			Failures.Add("merged K/D line over the chat limit");
		}
		Check("the ownerless Procs row never gets a kill", !text7.Contains(".Procs "));
		string text8 = ChatFormatter.Kills(exportFight6, new ExportOptions
		{
			Race = (byte)1
		}, out var listed3);
		string text9 = ChatFormatter.Kills(exportFight6, new ExportOptions
		{
			Race = 0
		}, out var listed4);
		W("  K/D asmo: " + text8);
		W("  K/D ely:  " + text9);
		CheckChatSafe(text8, "kd/asmo");
		CheckChatSafe(text9, "kd/ely");
		if (text8.Length > 255 || text9.Length > 255)
		{
			Failures.Add("one-faction K/D line over the chat limit");
		}
		bool flag2 = exportFight6.Actors.Any((ExportActor a) => a.Race == 1 && (a.Kills > 0 || a.Deaths > 0));
		bool flag3 = exportFight6.Actors.Any((ExportActor a) => a.Race == 0 && (a.Kills > 0 || a.Deaths > 0));
		Check("K/D Asmodian alone carries only the asmo side", text8.Contains(" | asmo:") == flag2 && !text8.Contains(" | ely:") && !text8.Contains(" | other:"));
		Check("K/D Elyos alone carries only the ely side", text9.Contains(" | ely:") == flag3 && !text9.Contains(" | asmo:") && !text9.Contains(" | other:"));
		Check($"one faction alone lists no fewer than on the shared line (asmo {listed3}, ely {listed4}, shared {listed2})", listed3 + listed4 >= listed2);
		OverlayViewModel overlayViewModel2 = new OverlayViewModel();
		overlayViewModel2.SetRowSize(1);
		overlayViewModel2.SetWidth(600.0);
		overlayViewModel2.Update(meterEngine.Snapshot);
		overlayViewModel2.ToggleKdSort();
		overlayViewModel2.Update(meterEngine.Snapshot);
		bool flag4 = true;
		for (int num13 = 1; num13 < overlayViewModel2.Actors.Count; num13++)
		{
			if (KillsOf(overlayViewModel2.Actors[num13]) > KillsOf(overlayViewModel2.Actors[num13 - 1]))
			{
				flag4 = false;
				break;
			}
		}
		Check($"K/D sort puts the most kills first (top row {overlayViewModel2.Actors.FirstOrDefault()?.DisplayName} {overlayViewModel2.Actors.FirstOrDefault()?.KdText})", flag4 && overlayViewModel2.SortByKd);
		ActorRow topK = meterEngine.Snapshot.Actors.OrderByDescending((ActorRow a) => a.Kills).FirstOrDefault();
		if (topK != null && topK.Kills > 0)
		{
			meterEngine.SetSkillFocus(topK.Id);
			Thread.Sleep(250);
			ActorRow actorRow = meterEngine.Snapshot.Actors.FirstOrDefault((ActorRow a) => a.Id == topK.Id);
			int num14 = ((actorRow != null) ? Enumerable.Count(actorRow.PvpHistory, (PvpEventRow h) => h.IsKill) : (-1));
			int num15 = ((actorRow != null) ? Enumerable.Count(actorRow.PvpHistory, (PvpEventRow h) => !h.IsKill) : (-1));
			W($"  PvP history of {topK.Name}: {num14} kills, {num15} deaths listed (board {topK.Kills}/{topK.Deaths}); first: {actorRow?.PvpHistory.FirstOrDefault()?.Time} {((actorRow != null && actorRow.PvpHistory.FirstOrDefault()?.IsKill == true) ? "killed" : "killed by")} {actorRow?.PvpHistory.FirstOrDefault()?.Other}");
			Check("PvP history matches the scoreboard", num14 == topK.Kills && num15 == topK.Deaths);
			meterEngine.SetSkillFocus(0u);
		}
		ExportFight exportFight7 = ChatExporter.FromLive(meterEngine.Snapshot, new ExportOptions());
		Dictionary<PlayerClass, int> dictionary3 = new Dictionary<PlayerClass, int>();
		foreach (ExportActor actor3 in exportFight7.Actors)
		{
			if (actor3.Class != PlayerClass.Unknown)
			{
				dictionary3[actor3.Class] = dictionary3.GetValueOrDefault(actor3.Class) + 1;
			}
		}
		Rule("SCOPE - one class only, on the merged view");
		if (dictionary3.Count > 0)
		{
			PlayerClass playerClass3 = PlayerClass.Warrior;
			int num16 = 0;
			foreach (KeyValuePair<PlayerClass, int> item12 in dictionary3)
			{
				item12.Deconstruct(out key, out value);
				PlayerClass playerClass4 = key;
				int num17 = value;
				if (num17 > num16)
				{
					num16 = num17;
					playerClass3 = playerClass4;
				}
			}
			meterEngine.SetClassFilter(playerClass3);
			ExportFight exportFight8 = ChatExporter.FromLive(meterEngine.Snapshot, new ExportOptions());
			W($"  {PlayerClasses.Short(playerClass3)}: {exportFight8.Actors.Count} of {exportFight7.Actors.Count} players");
			W("  " + ChatFormatter.Compact(exportFight8, new ExportOptions()));
			foreach (ExportActor actor4 in exportFight8.Actors)
			{
				if (actor4.Class != playerClass3)
				{
					Failures.Add($"class scope (merged) leaked {actor4.Name} ({actor4.Class})");
				}
			}
			if (exportFight8.Actors.Count != num16)
			{
				Failures.Add($"class scope (merged) kept {exportFight8.Actors.Count} players, expected {num16}");
			}
			CheckShares(exportFight8, "class scope (merged)");
			meterEngine.SetClassFilter(null);
			ExportFight exportFight9 = ChatExporter.FromLive(meterEngine.Snapshot, new ExportOptions());
			if (exportFight9.Actors.Count != exportFight7.Actors.Count)
			{
				Failures.Add($"Everyone after the class scope shows {exportFight9.Actors.Count} players, had {exportFight7.Actors.Count}");
			}
		}
		else
		{
			W("  (no classed players - not exercised)");
		}
		meterEngine.SelectFight(0);
		if (meterSnapshot.History.Count > 0)
		{
			EncounterRow encounterRow5 = meterSnapshot.History[0];
			Rule($"FIGHT PICK - #{encounterRow5.Index} {encounterRow5.Title}");
			OverlayViewModel overlayViewModel3 = new OverlayViewModel();
			overlayViewModel3.SetRowSize(1);
			overlayViewModel3.SetWidth(420.0);
			overlayViewModel3.SelectEncounter(encounterRow5.Index);
			overlayViewModel3.Update(meterSnapshot);
			DumpVm(overlayViewModel3);
			ExportFight exportFight10 = ChatExporter.FromHistory(encounterRow5, new ExportOptions());
			W("  header: \"" + exportFight10.Title + "\"");
			if (exportFight10.Title.Length == 0)
			{
				Failures.Add("a picked fight exported with an empty header");
			}
			W("  " + ChatFormatter.Compact(exportFight10, new ExportOptions()));
		}
		InstallerSection();
		Rule("VERDICT");
		if (Failures.Count == 0)
		{
			W("  SELFTEST OK - every assertion held.");
		}
		else
		{
			foreach (string failure in Failures)
			{
				W("  FAIL: " + failure);
			}
		}
		W("");
		string text10 = Out.ToString();
		Console.Out.Write(text10);
		Console.Out.Flush();
		if (cfg.OutFile != null)
		{
			try
			{
				File.WriteAllText(cfg.OutFile, text10, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("--out failed: " + ex.Message);
			}
		}
		return (Failures.Count != 0) ? 1 : 0;
		bool Has(Func<HitRecord, bool> f)
		{
			return log.Any(f);
		}
		static int KillsOf(ActorRowVm r)
		{
			if (r.KdText.Length != 0)
			{
				return int.Parse(r.KdText.Split('/')[0]);
			}
			return 0;
		}
	}

	private static void InstallerSection()
	{
		Rule("INSTALLER (against a throwaway fake client, not a real game folder)");
		byte[] array = Payload.ProducerDll();
		if (array == null)
		{
			Failures.Add("no embedded Origin DPS module to install");
			W("  SKIPPED - no payload");
			return;
		}
		string text = Path.Combine(Path.GetTempPath(), "origindpsmeter-selftest-" + Environment.ProcessId);
		string text2 = Path.Combine(text, "Client");
		string text3 = Path.Combine(text2, "bin64");
		try
		{
			Directory.CreateDirectory(text3);
			File.WriteAllText(Path.Combine(text3, "aion.bin"), "not a real client");
			File.WriteAllText(Path.Combine(text2, "OriginLauncher.cmd"), "@echo off\r\n");
			File.WriteAllBytes(Path.Combine(text3, "dinput8.dll"), new byte[4] { 77, 90, 222, 173 });
			W("  sandbox : " + text2);
			W("  planted a foreign 4-byte Origin DPS module - it must simply be replaced, never backed up");
			W("");
			ClientFolder clientFolder = ClientFolder.Inspect(text2, "selftest");
			Check("fake client validates as an Aion client", clientFolder != null);
			Check("fake client is recognised as Origin (OriginLauncher.cmd)", clientFolder?.IsOrigin ?? false);
			if (clientFolder == null)
			{
				return;
			}
			InstallResult installResult = MeterInstaller.Install(clientFolder, array);
			foreach (Step step in installResult.Steps)
			{
				W("   " + step);
			}
			Check("install succeeded", installResult.Success);
			Check("installed DLL matches the bundled producer", MeterInstaller.Check(clientFolder, array).Installed);
			Check("installation needs no INI", Directory.GetFiles(text3, "*.ini").Length == 0);
			Check("no DLL backup was created", Directory.GetFiles(text3, "*.dll").Length == 1);
			DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(clientFolder.DllPath);
			InstallResult installResult2 = MeterInstaller.Install(clientFolder, array);
			Check("repeated installation is a no-op", installResult2.Success && installResult2.AlreadyCurrent);
			Check("repeated installation did not write the DLL", File.GetLastWriteTimeUtc(clientFolder.DllPath) == lastWriteTimeUtc);
			string path = Path.Combine(text3, "client.ini");
			File.WriteAllText(path, "[Other]\r\nkeep=me\r\n");
			Check("an existing game INI is not required for the meter", MeterInstaller.Check(clientFolder, array).Installed);
			InstallResult installResult3 = MeterInstaller.Uninstall(clientFolder, array);
			foreach (Step step2 in installResult3.Steps)
			{
				W("   " + step2);
			}
			Check("uninstall succeeded", installResult3.Success);
			Check("uninstall removed the DLL", !File.Exists(clientFolder.DllPath));
			Check("uninstall leaves the unrelated INI unchanged", File.ReadAllText(path) == "[Other]\r\nkeep=me\r\n");
		}
		catch (Exception ex)
		{
			Failures.Add("installer section threw: " + ex.Message);
			W("  EXCEPTION: " + ex);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
				W("");
				W("  sandbox deleted.");
			}
			catch
			{
			}
		}
	}

	public static int EmitRankingSample(CliOptions cfg)
	{
		Console2.Ensure();
		string rankingSample = cfg.RankingSample;
		if (rankingSample == null || !File.Exists(rankingSample))
		{
			Console.Error.WriteLine("--rankingsample needs a capture path");
			return 2;
		}
		JsonNameResolver names = cfg.LoadNames();
		MeterEngine item = RunEngine(cfg, rankingSample, names, 0u).Item2;
		foreach (RankingKill killReport in item.KillReports)
		{
			if (killReport.Server.Length == 0)
			{
				killReport.Server = "Origin";
			}
			if (killReport.MeterVersion.Length == 0)
			{
				killReport.MeterVersion = "sample";
			}
		}
		JsonSerializerOptions options = new JsonSerializerOptions
		{
			WriteIndented = true,
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
		};
		Console2.Write(JsonSerializer.Serialize(item.KillReports, options));
		return 0;
	}

	private static (MeterSnapshot, MeterEngine) RunEngine(CliOptions cfg, string replay, JsonNameResolver names, uint targetFilter)
	{
		MeterEngine meterEngine = new MeterEngine(new ReplayLogSource(replay), cfg.CreateOptions(), names);
		meterEngine.SetTargetFilter(targetFilter);
		meterEngine.WantKillReports = () => true;
		meterEngine.Start();
		DateTime dateTime = DateTime.UtcNow.AddSeconds(60.0);
		while (!meterEngine.SourceExhausted && DateTime.UtcNow < dateTime)
		{
			Thread.Sleep(20);
		}
		Thread.Sleep(800);
		return (meterEngine.Snapshot, meterEngine);
	}

	private static void DumpEngine(MeterSnapshot s)
	{
		Rule("ENGINE");
		W($"  source     : {s.SourceName}    attached={s.Attached}");
		W($"  packets    : read={s.PacketsRead:N0}  lost={s.PacketsLost}  parsed={s.EventsParsed:N0}  unparsed={s.EventsUnparsed:N0}  truncated={s.PacketsTruncated}");
		if (s.UnparsedByOpcode.Count > 0)
		{
			W("  unparsed by opcode: " + string.Join("  ", from k in s.UnparsedByOpcode
				orderby k.Value descending
				select $"op{k.Key}={k.Value:N0}"));
		}
		W("  parser branches taken:");
		foreach (var (value, num2) in s.ParserBranches)
		{
			W($"      {value,-36} {num2,10:N0}{((num2 == 0L) ? "   <- never seen in this capture" : "")}");
		}
		W($"  entities   : {s.KnownEntities:N0}   closed fights in history: {s.HistoryCount}");
		W($"  self       : {((s.SelfId != 0) ? $"{s.SelfName} (0x{s.SelfId:X8})" : "not identified")}   mapId={s.MapId}{(s.MapPersonal ? " (personal)" : "")}   authoritative={s.SelfAuthoritative}");
		W($"  dot attrib : resolved={s.DotsAttributed} ownerless={s.DotsOwnerless} unattributed={s.DotsUnattributed}");
		long num3 = 0L;
		foreach (UnresolvedSkill unresolvedSkill in s.UnresolvedSkills)
		{
			num3 += unresolvedSkill.Damage;
		}
		long num4 = 0L;
		foreach (SessionRow session in s.Sessions)
		{
			num4 += session.Damage;
		}
		W($"  unattributed DoT damage (outside the ranking): {num3:N0} in {s.UnresolvedSkills.Count} skills" + ((num4 > 0) ? $"   = {100.0 * (double)num3 / (double)(num4 + num3):F2}% of all damage" : ""));
		foreach (UnresolvedSkill item in s.UnresolvedSkills.Take(6))
		{
			W($"      {item.Name,-30} {item.Hits,7:N0} ticks {item.Damage,12:N0}");
		}
		if (s.HiddenNpcs.Count > 0)
		{
			W("  hidden npc actors (dropped by the players-only view):");
			foreach (ActorRow hiddenNpc in s.HiddenNpcs)
			{
				W($"      {hiddenNpc.Name,-28} {hiddenNpc.Damage,12:N0}   owner=" + ((hiddenNpc.OwnerId != 0) ? $"0x{hiddenNpc.OwnerId:X8}" : "none - NOT attributed"));
			}
		}
		W($"  summons    : adopted={s.SummonsAdopted}   biggest hidden npc actor={s.NpcDamageHidden:N0} (an unadopted pet would land here)");
	}

	private static void DumpVm(OverlayViewModel vm)
	{
		W("  EncounterLabel  : " + vm.EncounterLabel);
		W("  SummaryText     : " + vm.SummaryText);
		W($"  InCombat        : {vm.InCombat}        ViewingHistory: {vm.ViewingHistory}");
		W($"  TargetLabel     : {vm.TargetLabel}     HasTargetFilter: {vm.HasTargetFilter}");
		W("  StatusText      : " + (vm.HasStatus ? vm.StatusText : "(hidden - nothing is wrong)"));
		W($"  IsEmpty         : {vm.IsEmpty}         Actors bound: {vm.Actors.Count}");
		W($"  Columns @420dip : hits={vm.ShowHits} crit={vm.ShowCrit} share={vm.ShowShare}");
		W($"  Row metrics     : height={vm.RowHeight} font={vm.FontMain}/{vm.FontSmall}  panelAlpha={vm.PanelAlpha}");
	}

	private static void DumpRows(OverlayViewModel vm)
	{
		W("");
		W("   rank name                       damage      dps       %    crit   hits   bar  flags");
		W("   " + new string('-', 84));
		int num = 0;
		foreach (ActorRowVm actor in vm.Actors)
		{
			if (num++ >= 12)
			{
				W($"   ... and {vm.Actors.Count - 12} more bound rows");
				break;
			}
			string value = (actor.IsSelf ? "self " : "") + (actor.IsPet ? "pet" : "");
			W($"   {actor.RankText,-4} {Trim(actor.DisplayName, 25),-25} {actor.TotalText,9} {actor.DpsText,8} {actor.ShareText,7} {actor.CritText,6} {actor.HitsText,6}  {actor.BarFrac,4:0.00}  {value}");
		}
		W("");
	}

	private static void DumpFormats(OverlayViewModel vm)
	{
		ExportOptions opt = new ExportOptions
		{
			PlayersOnly = true,
			MaxActors = 0
		};
		ExportFight exportFight = vm.BuildExportFight(opt);
		W($"  fight: \"{exportFight.Title}\"   {Num.Dur(exportFight.DurationMs)}   {exportFight.TotalDamage:N0} dmg   {exportFight.RaidDps:N0} raid dps   {exportFight.Actors.Count} actors");
		CheckShares(exportFight, exportFight.Title);
		W("");
		W("--- 1. COMPACT (the default; one chat line, cut at a whole entry) ---");
		string text = ChatFormatter.Compact(exportFight, opt, out var listed);
		W(text);
		W($"    [len={text.Length} of {255}, {listed} of {exportFight.Actors.Count} players]");
		CheckChatSafe(text, "compact");
		CheckChatCut(exportFight, ChatStyle.Compact);
		W("");
		W("--- 2. DETAILED (one line, \" | \"-separated, damage/dps/share; same cut) ---");
		string text2 = ChatFormatter.Detailed(exportFight, opt, out var listed2);
		W(text2);
		W($"    [len={text2.Length} of {255}, {listed2} of {exportFight.Actors.Count} players]");
		CheckChatSafe(text2, "detailed");
		CheckChatCut(exportFight, ChatStyle.Detailed);
		W("");
		W("--- 3. DISCORD (Detailed, one player per line, code fence) ---");
		string text3 = ChatFormatter.Discord(exportFight, opt);
		W(text3);
		W($"    [{text3.Length} chars, longest line {LongestLine(text3)} - Discord's limit is 2000]");
		if (text3.Length > 2000)
		{
			Failures.Add("Discord export exceeded 2000 characters");
		}
		W("");
		W("--- 5. K/D (players by kills, one chat line) ---");
		string text4 = ChatFormatter.Kills(exportFight, opt, out var listed3);
		W(text4);
		W($"    [len={text4.Length} of {255}, {listed3} players with a kill or a death]");
		CheckChatSafe(text4, "kd");
		if (text4.Length > 255)
		{
			Failures.Add("K/D line over the chat limit");
		}
		Dictionary<PlayerClass, int> dictionary = new Dictionary<PlayerClass, int>();
		foreach (ExportActor actor in exportFight.Actors)
		{
			if (actor.Class != PlayerClass.Unknown)
			{
				dictionary[actor.Class] = dictionary.GetValueOrDefault(actor.Class) + 1;
			}
		}
		if (dictionary.Count <= 0)
		{
			return;
		}
		PlayerClass playerClass = PlayerClass.Warrior;
		int num = 0;
		foreach (var (playerClass3, num3) in dictionary)
		{
			if (num3 > num)
			{
				num = num3;
				playerClass = playerClass3;
			}
		}
		string text5 = PlayerClasses.Short(playerClass);
		ExportFight exportFight2 = vm.BuildExportFight(new ExportOptions
		{
			PlayersOnly = true,
			MaxActors = 0,
			ClassFilter = playerClass
		});
		W("");
		W($"--- 4. CLASS FILTER ({text5}: {exportFight2.Actors.Count} of {exportFight.Actors.Count}) ---");
		string text6 = ChatFormatter.Compact(exportFight2, opt);
		W(text6);
		W($"    [len={text6.Length}]");
		CheckChatSafe(text6, "compact/class");
		if (!text6.Contains(" (" + text5 + ") |"))
		{
			Failures.Add("class-filtered Compact lost its class tag");
		}
		if (exportFight2.Actors.Count != num)
		{
			Failures.Add($"class filter kept {exportFight2.Actors.Count} actors, expected {num}");
		}
		foreach (ExportActor actor2 in exportFight2.Actors)
		{
			if (actor2.Class != playerClass)
			{
				Failures.Add($"class filter leaked {actor2.Name} ({actor2.Class})");
			}
		}
		CheckShares(exportFight2, "class filter");
	}

	private static int LongestLine(string s)
	{
		int num = 0;
		string[] array = s.Split('\n');
		foreach (string text in array)
		{
			if (text.TrimEnd('\r').Length > num)
			{
				num = text.TrimEnd('\r').Length;
			}
		}
		return num;
	}

	private static void CheckShares(ExportFight f, string what)
	{
		if (f.Actors.Count == 0)
		{
			return;
		}
		double num = 0.0;
		foreach (ExportActor actor in f.Actors)
		{
			num += actor.Share;
		}
		if (Math.Abs(num - 100.0) > 0.5)
		{
			Failures.Add($"shares for '{what}' sum to {num:0.00}, not 100");
		}
		long num2 = 0L;
		foreach (ExportActor actor2 in f.Actors)
		{
			num2 += actor2.Damage;
		}
		if (num2 != f.TotalDamage)
		{
			Failures.Add($"'{what}' header total {f.TotalDamage} != sum of rows {num2}");
		}
	}

	private static void CheckChatCut(ExportFight f, ChatStyle style)
	{
		string text = ChatFormatter.Render(f, style, new ExportOptions(), out var listed);
		string value = style.ToString().ToLowerInvariant();
		W($"  {value}: {f.Actors.Count} players -> {listed} listed, {text.Length} of {255} chars");
		if (text.Length > 255)
		{
			Failures.Add($"{value}: {text.Length} chars, over the {255} chat line");
		}
		if (listed > f.Actors.Count)
		{
			Failures.Add($"{value}: listed {listed} of {f.Actors.Count}");
		}
		if (listed > 0)
		{
			ExportActor exportActor = f.Actors[listed - 1];
			string value2 = ((style == ChatStyle.Compact) ? Num.Abbrev(exportActor.Damage) : Num.Pct(exportActor.Share));
			if (!text.EndsWith(value2) || !text.Contains(exportActor.Name))
			{
				Failures.Add($"{value}: does not end on the last listed entry ({exportActor.Name} {value2})");
			}
		}
		if (listed < f.Actors.Count)
		{
			ExportActor exportActor2 = f.Actors[listed];
			string text2 = ((style == ChatStyle.Compact) ? $"{listed + 1}.{exportActor2.Name} {Num.Abbrev(exportActor2.Damage)}" : $"{listed + 1}.{exportActor2.Name} {Num.Abbrev(exportActor2.Damage)}/{Num.Abbrev(exportActor2.Dps)}/{Num.Pct(exportActor2.Share)}");
			int num = ((style == ChatStyle.Compact && listed > 0) ? 1 : 3);
			if (text.Length + num + text2.Length <= 255)
			{
				Failures.Add($"{value}: not packed - entry {listed + 1} ({exportActor2.Name}) would have fit");
			}
		}
	}

	private static void CheckChatSafe(string s, string what)
	{
		foreach (char c in s)
		{
			if (c < ' ' || c > '~')
			{
				Failures.Add($"{what}: non-ASCII 0x{c:X4} in chat payload");
				break;
			}
			if ((c == '[' || c == ']') ? true : false)
			{
				Failures.Add(what + ": bracket in chat payload (Aion item-link delimiter)");
				break;
			}
		}
	}

	private static void Check(string what, bool ok)
	{
		W("   " + (ok ? "[ok]  " : "[FAIL]") + " " + what);
		if (!ok)
		{
			Failures.Add(what);
		}
	}

	private static string YN(bool b)
	{
		if (!b)
		{
			return "HID ";
		}
		return "yes ";
	}

	private static string Trim(string s, int n)
	{
		if (s.Length > n)
		{
			return s.Substring(0, n - 1) + "~";
		}
		return s;
	}

	private static void W(string line)
	{
		Out.AppendLine(line);
	}

	private static void Rule(string title)
	{
		Out.AppendLine();
		Out.AppendLine(new string('=', 88));
		Out.AppendLine(" " + title);
		Out.AppendLine(new string('=', 88));
	}
}
