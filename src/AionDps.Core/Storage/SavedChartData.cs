using System;
using System.Collections.Generic;
using System.Linq;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Model;

namespace AionDps.Core.Storage;

public sealed class SavedChartData
{
	public int StepMs { get; set; } = 1000;

	public long DurationMs { get; set; }

	public string BossName { get; set; } = "";

	public List<ChartHpSample> BossHp { get; set; } = new List<ChartHpSample>();

	public List<ChartDeathEvent> Deaths { get; set; } = new List<ChartDeathEvent>();

	public List<ChartResEvent> Resurrections { get; set; } = new List<ChartResEvent>();

	public List<ChartActorSeries> Series { get; set; } = new List<ChartActorSeries>();

	public bool HasAnySeries => Series.Count > 0 || BossHp.Count > 0 || Deaths.Count > 0 || Resurrections.Count > 0;

	public static int ChooseStepMs(long durationMs)
	{
		if (durationMs <= 360000L) // <= 6 min -> 1s
		{
			return 1000;
		}
		if (durationMs <= 900000L) // <= 15 min -> 2s
		{
			return 2000;
		}
		if (durationMs <= 1800000L) // <= 30 min -> 3s
		{
			return 3000;
		}
		if (durationMs <= 3600000L) // <= 60 min -> 5s
		{
			return 5000;
		}
		return 10000;
	}

	public static SavedChartData? BuildFromTracker(
		EncounterChartTracker? tracker,
		long baseMs,
		long durationMs,
		string bossName,
		HashSet<uint>? allowedActors = null,
		List<ChartDeathEvent>? extraDeaths = null)
	{
		if (tracker == null && (extraDeaths == null || extraDeaths.Count == 0))
		{
			return null;
		}
		long effectiveDur = Math.Max(1000L, durationMs);
		if (tracker != null && tracker.MaxOffsetMs > effectiveDur)
		{
			effectiveDur = tracker.MaxOffsetMs;
		}
		long bossDeathOff = -1L;
		if (!string.IsNullOrEmpty(bossName) && tracker != null && tracker.HpSamples.Count > 0)
		{
			for (int i = 0; i < tracker.HpSamples.Count; i++)
			{
				if (tracker.HpSamples[i].HpPct == 0)
				{
					bossDeathOff = Math.Max(1000L, tracker.HpSamples[i].TimeMs - baseMs);
					break;
				}
			}
		}
		if (bossDeathOff > 0L)
		{
			effectiveDur = bossDeathOff;
		}
		int stepMs = ChooseStepMs(effectiveDur);
		int bucketCount = Math.Clamp((int)(effectiveDur / stepMs) + 1, 1, 720);

		SavedChartData chart = new SavedChartData
		{
			StepMs = stepMs,
			DurationMs = effectiveDur,
			BossName = bossName ?? ""
		};

		if (tracker != null)
		{
			long maxBucketSec = (bossDeathOff > 0L) ? (effectiveDur / 1000L) : long.MaxValue;
			foreach (var (actorId, raw) in tracker.Actors)
			{
				if (allowedActors != null && !allowedActors.Contains(actorId))
				{
					continue;
				}
				int[] dmg = Resample(raw.Damage, stepMs, bucketCount, maxBucketSec);
				int[] heal = Resample(raw.Healing, stepMs, bucketCount, maxBucketSec);
				int[] taken = Resample(raw.DamageTaken, stepMs, bucketCount, maxBucketSec);
				int[] cc = Resample(raw.CcMs, stepMs, bucketCount, maxBucketSec);
				int[] ccTaken = Resample(raw.CcTakenMs, stepMs, bucketCount, maxBucketSec);
				List<ChartHpSample> hpSamples = ResampleHp(raw.HpSamples, baseMs, effectiveDur, dropAfterDur: bossDeathOff > 0L);
				if (dmg.Length == 0 && heal.Length == 0 && taken.Length == 0 && cc.Length == 0 && ccTaken.Length == 0 && hpSamples.Count == 0)
				{
					continue;
				}
				chart.Series.Add(new ChartActorSeries
				{
					ActorId = actorId,
					Damage = dmg,
					Healing = heal,
					DamageTaken = taken,
					CcMs = cc,
					CcTakenMs = ccTaken,
					Hp = hpSamples
				});
			}

			if (tracker.HpSamples.Count > 0)
			{
				int firstOff = (int)Math.Clamp(tracker.HpSamples[0].TimeMs - baseMs, 0L, effectiveDur);
				if (firstOff > 0 && tracker.HpSamples[0].HpPct >= 95)
				{
					chart.BossHp.Add(new ChartHpSample { OffsetMs = 0, HpPct = 100 });
				}
				int lastOff = int.MinValue;
				byte lastHp = byte.MaxValue;
				foreach (var (tMs, hp) in tracker.HpSamples)
				{
					if (bossDeathOff > 0L && tMs - baseMs > bossDeathOff)
					{
						break;
					}
					int off = (int)Math.Clamp(tMs - baseMs, 0L, effectiveDur);
					if (hp != 0 && hp == lastHp && off - lastOff < stepMs)
					{
						continue;
					}
					chart.BossHp.Add(new ChartHpSample { OffsetMs = off, HpPct = hp });
					lastOff = off;
					lastHp = hp;
					if (bossDeathOff > 0L && hp == 0)
					{
						break;
					}
				}
			}

			long deathMaxOff = (bossDeathOff > 0L) ? (effectiveDur + 1000L) : (durationMs + 2000L);
			foreach (ChartDeathEvent d in tracker.Deaths)
			{
				if (d.OffsetMs < -500 || d.OffsetMs > deathMaxOff)
				{
					continue;
				}
				chart.Deaths.Add(new ChartDeathEvent
				{
					OffsetMs = (int)Math.Clamp(d.OffsetMs, 0, (int)Math.Min(int.MaxValue, effectiveDur)),
					ActorId = d.ActorId,
					ActorName = d.ActorName,
					ActorClass = d.ActorClass,
					KillerName = d.KillerName,
					IsFriendly = d.IsFriendly
				});
			}

			long resMaxOff = (bossDeathOff > 0L) ? (effectiveDur + 1000L) : (durationMs + 20000L);
			foreach (ChartResEvent r in tracker.Resurrections)
			{
				if (r.OffsetMs < -500 || r.OffsetMs > resMaxOff)
				{
					continue;
				}
				chart.Resurrections.Add(new ChartResEvent
				{
					OffsetMs = (int)Math.Clamp(r.OffsetMs, 0, (int)Math.Min(int.MaxValue, effectiveDur)),
					ActorId = r.ActorId,
					ActorName = r.ActorName,
					ActorClass = r.ActorClass,
					ResurrectorName = r.ResurrectorName,
					IsFriendly = r.IsFriendly
				});
			}
		}

		if (extraDeaths != null)
		{
			foreach (ChartDeathEvent d in extraDeaths)
			{
				bool dup = false;
				for (int i = 0; i < chart.Deaths.Count; i++)
				{
					ChartDeathEvent existing = chart.Deaths[i];
					if (string.Equals(existing.ActorName, d.ActorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(existing.OffsetMs - d.OffsetMs) <= 3500)
					{
						if (string.IsNullOrEmpty(existing.KillerName) && !string.IsNullOrEmpty(d.KillerName))
						{
							existing.KillerName = d.KillerName;
						}
						dup = true;
						break;
					}
				}
				if (!dup)
				{
					chart.Deaths.Add(d);
				}
			}
		}

		chart.Deaths.Sort((ChartDeathEvent a, ChartDeathEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		chart.Resurrections.Sort((ChartResEvent a, ChartResEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		return chart.HasAnySeries ? chart : null;
	}

	private static int[] Resample(List<int>? oneSecBuckets, int stepMs, int targetCount, long maxSec = long.MaxValue)
	{
		if (oneSecBuckets == null || oneSecBuckets.Count == 0)
		{
			return Array.Empty<int>();
		}
		int secPerBucket = Math.Max(1, stepMs / 1000);
		int[] result = new int[targetCount];
		int lastNonZero = -1;
		for (int s = 0; s < oneSecBuckets.Count; s++)
		{
			if (s > maxSec)
			{
				break;
			}
			int val = oneSecBuckets[s];
			if (val <= 0)
			{
				continue;
			}
			int dst = Math.Min(targetCount - 1, s / secPerBucket);
			long sum = (long)result[dst] + val;
			result[dst] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
			if (dst > lastNonZero)
			{
				lastNonZero = dst;
			}
		}
		if (lastNonZero < 0)
		{
			return Array.Empty<int>();
		}
		if (lastNonZero + 1 < result.Length)
		{
			Array.Resize(ref result, lastNonZero + 1);
		}
		return result;
	}

	public static SavedChartData? MergeFights(List<SavedFight> fights)
	{
		List<SavedFight> withCharts = fights.Where((SavedFight f) => f.Chart != null && f.Chart.HasAnySeries).ToList();
		if (withCharts.Count == 0)
		{
			return null;
		}
		if (withCharts.Count == 1)
		{
			return withCharts[0].Chart;
		}

		bool hasOffsets = withCharts.Any((SavedFight f) => f.StartOffsetMs > 0L);
		long minStart = hasOffsets ? withCharts.Min((SavedFight f) => f.StartOffsetMs) : 0L;
		long[] fightOffsets = new long[withCharts.Count];
		long totalDur = 0L;
		if (hasOffsets)
		{
			for (int i = 0; i < withCharts.Count; i++)
			{
				fightOffsets[i] = Math.Max(0L, withCharts[i].StartOffsetMs - minStart);
				long end = fightOffsets[i] + Math.Max(1000L, withCharts[i].Chart!.DurationMs);
				if (end > totalDur)
				{
					totalDur = end;
				}
			}
		}
		else
		{
			long cursor = 0L;
			for (int i = 0; i < withCharts.Count; i++)
			{
				fightOffsets[i] = cursor;
				cursor += Math.Max(1000L, withCharts[i].Chart!.DurationMs);
			}
			totalDur = cursor;
		}

		totalDur = Math.Max(1000L, totalDur);
		List<SavedFight> bossCharts = withCharts.Where((SavedFight f) => f.IsBoss && f.Chart!.BossHp.Count > 1).ToList();
		SavedFight? mainBoss = (bossCharts.Count > 0) ? bossCharts.OrderByDescending((SavedFight f) => f.TotalDamage).First() : null;
		int mainBossIdx = (mainBoss != null) ? withCharts.IndexOf(mainBoss) : -1;
		if (mainBoss != null && mainBossIdx >= 0)
		{
			long mainBossBase = fightOffsets[mainBossIdx];
			ChartHpSample? zeroPt = mainBoss.Chart!.BossHp.FirstOrDefault((ChartHpSample p) => p.HpPct == 0);
			if (zeroPt != null)
			{
				long mainBossEnd = Math.Max(1000L, mainBossBase + zeroPt.OffsetMs);
				bool hasLaterFight = false;
				for (int i = 0; i < withCharts.Count; i++)
				{
					if (i != mainBossIdx && withCharts[i].TotalDamage > 0L && fightOffsets[i] > mainBossEnd + 2000L)
					{
						hasLaterFight = true;
						break;
					}
				}
				if (!hasLaterFight)
				{
					totalDur = Math.Min(totalDur, mainBossEnd);
				}
			}
		}
		int stepMs = ChooseStepMs(totalDur);
		int bucketCount = Math.Clamp((int)(totalDur / stepMs) + 1, 1, 720);

		Dictionary<uint, (int[] Dmg, int[] Heal, int[] Taken, int[] Cc, int[] CcTaken)> acc = new Dictionary<uint, (int[], int[], int[], int[], int[])>();
		Dictionary<uint, List<ChartHpSample>> hpAcc = new Dictionary<uint, List<ChartHpSample>>();
		SavedChartData merged = new SavedChartData
		{
			StepMs = stepMs,
			DurationMs = totalDur
		};

		for (int i = 0; i < withCharts.Count; i++)
		{
			SavedChartData fc = withCharts[i].Chart!;
			long baseOff = fightOffsets[i];
			int fStep = Math.Max(100, fc.StepMs);

			foreach (ChartActorSeries s in fc.Series)
			{
				if (!acc.TryGetValue(s.ActorId, out var arrays))
				{
					arrays = (new int[bucketCount], new int[bucketCount], new int[bucketCount], new int[bucketCount], new int[bucketCount]);
					acc[s.ActorId] = arrays;
				}
				Accumulate(s.Damage, arrays.Dmg, baseOff, fStep, stepMs, totalDur);
				Accumulate(s.Healing, arrays.Heal, baseOff, fStep, stepMs, totalDur);
				Accumulate(s.DamageTaken, arrays.Taken, baseOff, fStep, stepMs, totalDur);
				Accumulate(s.CcMs, arrays.Cc, baseOff, fStep, stepMs, totalDur);
				Accumulate(s.CcTakenMs, arrays.CcTaken, baseOff, fStep, stepMs, totalDur);
				if (s.Hp != null && s.Hp.Count > 0)
				{
					if (!hpAcc.TryGetValue(s.ActorId, out List<ChartHpSample>? hpList))
					{
						hpList = new List<ChartHpSample>(s.Hp.Count * 2);
						hpAcc[s.ActorId] = hpList;
					}
					for (int h = 0; h < s.Hp.Count; h++)
					{
						ChartHpSample sample = s.Hp[h];
						if (baseOff + sample.OffsetMs > totalDur)
						{
							continue;
						}
						hpList.Add(new ChartHpSample
						{
							OffsetMs = (int)Math.Clamp(baseOff + sample.OffsetMs, 0L, totalDur),
							HpPct = sample.HpPct
						});
					}
				}
			}

			foreach (ChartDeathEvent d in fc.Deaths)
			{
				if (baseOff + d.OffsetMs > totalDur + 1000L)
				{
					continue;
				}
				int off = (int)Math.Clamp(baseOff + d.OffsetMs, 0L, totalDur);
				bool dup = false;
				for (int j = 0; j < merged.Deaths.Count; j++)
				{
					if (string.Equals(merged.Deaths[j].ActorName, d.ActorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(merged.Deaths[j].OffsetMs - off) <= 3500)
					{
						if (string.IsNullOrEmpty(merged.Deaths[j].KillerName) && !string.IsNullOrEmpty(d.KillerName))
						{
							merged.Deaths[j].KillerName = d.KillerName;
						}
						dup = true;
						break;
					}
				}
				if (!dup)
				{
					merged.Deaths.Add(new ChartDeathEvent
					{
						OffsetMs = off,
						ActorId = d.ActorId,
						ActorName = d.ActorName,
						ActorClass = d.ActorClass,
						KillerName = d.KillerName,
						IsFriendly = d.IsFriendly
					});
				}
			}

			foreach (ChartResEvent r in fc.Resurrections)
			{
				if (baseOff + r.OffsetMs > totalDur + 1000L)
				{
					continue;
				}
				int off = (int)Math.Clamp(baseOff + r.OffsetMs, 0L, totalDur);
				bool dup = false;
				for (int j = 0; j < merged.Resurrections.Count; j++)
				{
					if (string.Equals(merged.Resurrections[j].ActorName, r.ActorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(merged.Resurrections[j].OffsetMs - off) <= 3500)
					{
						if (string.IsNullOrEmpty(merged.Resurrections[j].ResurrectorName) && !string.IsNullOrEmpty(r.ResurrectorName))
						{
							merged.Resurrections[j].ResurrectorName = r.ResurrectorName;
						}
						dup = true;
						break;
					}
				}
				if (!dup)
				{
					merged.Resurrections.Add(new ChartResEvent
					{
						OffsetMs = off,
						ActorId = r.ActorId,
						ActorName = r.ActorName,
						ActorClass = r.ActorClass,
						ResurrectorName = r.ResurrectorName,
						IsFriendly = r.IsFriendly
					});
				}
			}
		}

		// Carry the main boss HP curve (highest damage boss fight) onto the merged session chart
		if (mainBoss != null && mainBossIdx >= 0)
		{
			long baseOff = fightOffsets[mainBossIdx];
			merged.BossName = mainBoss.Chart!.BossName;
			foreach (ChartHpSample hp in mainBoss.Chart!.BossHp)
			{
				if (baseOff + hp.OffsetMs > totalDur)
				{
					continue;
				}
				merged.BossHp.Add(new ChartHpSample
				{
					OffsetMs = (int)Math.Clamp(baseOff + hp.OffsetMs, 0L, totalDur),
					HpPct = hp.HpPct
				});
			}
		}

		foreach (var (actorId, arrays) in acc)
		{
			int[] dmg = TrimTrailingZeros(arrays.Dmg);
			int[] heal = TrimTrailingZeros(arrays.Heal);
			int[] taken = TrimTrailingZeros(arrays.Taken);
			int[] cc = TrimTrailingZeros(arrays.Cc);
			int[] ccTaken = TrimTrailingZeros(arrays.CcTaken);
			List<ChartHpSample> hpMerged = hpAcc.TryGetValue(actorId, out List<ChartHpSample>? rawHp) ? CompactMergedHp(rawHp) : new List<ChartHpSample>();
			if (dmg.Length == 0 && heal.Length == 0 && taken.Length == 0 && cc.Length == 0 && ccTaken.Length == 0 && hpMerged.Count == 0)
			{
				continue;
			}
			merged.Series.Add(new ChartActorSeries
			{
				ActorId = actorId,
				Damage = dmg,
				Healing = heal,
				DamageTaken = taken,
				CcMs = cc,
				CcTakenMs = ccTaken,
				Hp = hpMerged
			});
		}

		merged.Deaths.Sort((ChartDeathEvent a, ChartDeathEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		merged.Resurrections.Sort((ChartResEvent a, ChartResEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		return merged.HasAnySeries ? merged : null;
	}

	private static void Accumulate(int[]? src, int[] dst, long baseOffMs, int srcStepMs, int dstStepMs, long maxDurMs = long.MaxValue)
	{
		if (src == null || src.Length == 0)
		{
			return;
		}
		for (int i = 0; i < src.Length; i++)
		{
			int val = src[i];
			if (val <= 0)
			{
				continue;
			}
			long tMs = baseOffMs + (long)i * srcStepMs;
			if (tMs > maxDurMs)
			{
				break;
			}
			int b = Math.Clamp((int)(tMs / dstStepMs), 0, dst.Length - 1);
			long sum = (long)dst[b] + val;
			dst[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
		}
	}

	private static List<ChartHpSample> ResampleHp(List<(long TimeMs, byte HpPct)>? raw, long baseMs, long effectiveDur, bool dropAfterDur = false)
	{
		if (raw == null || raw.Count == 0)
		{
			return new List<ChartHpSample>();
		}
		List<ChartHpSample> list = new List<ChartHpSample>(Math.Min(raw.Count, 12000));
		byte lastHp = byte.MaxValue;
		for (int i = 0; i < raw.Count; i++)
		{
			var (tMs, hp) = raw[i];
			if (dropAfterDur && tMs - baseMs > effectiveDur)
			{
				continue;
			}
			int off = (int)Math.Clamp(tMs - baseMs, 0L, effectiveDur);
			if (hp == lastHp)
			{
				continue;
			}
			if (list.Count > 0 && off == list[list.Count - 1].OffsetMs)
			{
				list[list.Count - 1].HpPct = Math.Min(list[list.Count - 1].HpPct, hp);
				lastHp = list[list.Count - 1].HpPct;
			}
			else
			{
				list.Add(new ChartHpSample { OffsetMs = off, HpPct = hp });
				lastHp = hp;
			}
		}
		return CompactMergedHp(list);
	}

	private static List<ChartHpSample> CompactMergedHp(List<ChartHpSample> raw)
	{
		if (raw.Count <= 1)
		{
			return raw;
		}
		raw.Sort((ChartHpSample a, ChartHpSample b) => a.OffsetMs.CompareTo(b.OffsetMs));
		const int MaxHpSamples = 12000;
		List<ChartHpSample> clean = new List<ChartHpSample>(Math.Min(raw.Count, MaxHpSamples));
		for (int i = 0; i < raw.Count; i++)
		{
			ChartHpSample s = raw[i];
			if (clean.Count > 0)
			{
				ChartHpSample prev = clean[clean.Count - 1];
				if (s.OffsetMs == prev.OffsetMs)
				{
					prev.HpPct = Math.Min(prev.HpPct, s.HpPct);
					continue;
				}
				if (s.HpPct == prev.HpPct)
				{
					continue;
				}
			}
			clean.Add(s);
		}
		if (clean.Count <= MaxHpSamples)
		{
			return clean;
		}
		// Extrema-preserving bucketing: keep min and max HP per bucket in chronological order
		// so sudden drops and spikes are never lost even on very long sessions.
		const int BucketCount = MaxHpSamples / 2;
		List<ChartHpSample> decimated = new List<ChartHpSample>(MaxHpSamples);
		for (int b = 0; b < BucketCount; b++)
		{
			int start = (int)((long)b * clean.Count / BucketCount);
			int end = (int)((long)(b + 1) * clean.Count / BucketCount);
			if (end <= start)
			{
				continue;
			}
			int minIdx = start;
			int maxIdx = start;
			for (int i = start + 1; i < end; i++)
			{
				if (clean[i].HpPct < clean[minIdx].HpPct)
				{
					minIdx = i;
				}
				if (clean[i].HpPct > clean[maxIdx].HpPct)
				{
					maxIdx = i;
				}
			}
			int firstIdx = Math.Min(minIdx, maxIdx);
			int secondIdx = Math.Max(minIdx, maxIdx);
			AppendHpDedup(decimated, clean[firstIdx]);
			if (secondIdx != firstIdx)
			{
				AppendHpDedup(decimated, clean[secondIdx]);
			}
		}
		return decimated;
	}

	private static void AppendHpDedup(List<ChartHpSample> target, ChartHpSample s)
	{
		if (target.Count > 0)
		{
			ChartHpSample prev = target[target.Count - 1];
			if (s.OffsetMs == prev.OffsetMs)
			{
				prev.HpPct = Math.Min(prev.HpPct, s.HpPct);
				return;
			}
			if (s.HpPct == prev.HpPct)
			{
				return;
			}
		}
		target.Add(s);
	}

	private static int[] TrimTrailingZeros(int[] arr)
	{
		int last = arr.Length - 1;
		while (last >= 0 && arr[last] == 0)
		{
			last--;
		}
		if (last < 0)
		{
			return Array.Empty<int>();
		}
		if (last + 1 == arr.Length)
		{
			return arr;
		}
		int[] trimmed = new int[last + 1];
		Array.Copy(arr, trimmed, last + 1);
		return trimmed;
	}

	/// <summary>
	/// Synthesizes a best-effort chart from legacy saved sessions that only recorded Timeline / TakenTimeline rows.
	/// Filters out non-combat buff durations (e.g., 3,600,000 ms) using each actor's recorded skill IDs and MaxHit bounds.
	/// </summary>
	public static SavedChartData? SynthesizeFromLegacy(MeterSnapshot snap, out bool isTruncated)
	{
		isTruncated = false;
		if (snap.Actors.Count == 0)
		{
			return null;
		}

		int maxOff = 0;
		foreach (ActorRow a in snap.Actors)
		{
			if (a.TimelineTruncated || a.TakenTimelineTruncated)
			{
				isTruncated = true;
			}
			for (int i = 0; i < a.Timeline.Count; i++)
			{
				if (a.Timeline[i].OffsetMs > maxOff)
				{
					maxOff = a.Timeline[i].OffsetMs;
				}
			}
			for (int i = 0; i < a.TakenTimeline.Count; i++)
			{
				if (a.TakenTimeline[i].OffsetMs > maxOff)
				{
					maxOff = a.TakenTimeline[i].OffsetMs;
				}
			}
		}

		if (maxOff <= 0)
		{
			return null;
		}
		// Never pad legacy charts with minutes of trailing zeros beyond the last recorded event
		long durMs = Math.Max(1000L, maxOff);

		int stepMs = ChooseStepMs(durMs);
		int bucketCount = Math.Clamp((int)(durMs / stepMs) + 1, 1, 720);

		SavedChartData chart = new SavedChartData
		{
			StepMs = stepMs,
			DurationMs = durMs
		};

		foreach (ActorRow a in snap.Actors)
		{
			if (a.Timeline.Count == 0 && a.TakenTimeline.Count == 0)
			{
				continue;
			}

			HashSet<ushort> dmgSkills = new HashSet<ushort>();
			HashSet<ushort> healSkills = new HashSet<ushort>();
			foreach (SkillRow sk in a.Skills)
			{
				if (sk.Damage > 0)
				{
					dmgSkills.Add(sk.Id);
				}
				if (sk.Healing > 0 && sk.Damage == 0)
				{
					healSkills.Add(sk.Id);
				}
			}
			int maxDmgCap = Math.Max(Math.Max(a.MaxHit, 100000), 1);
			int maxTakenCap = Math.Max(Math.Max(a.MaxHitTaken, 100000), 1);

			int[] dmg = new int[bucketCount];
			int[] heal = new int[bucketCount];
			int[] taken = new int[bucketCount];

			for (int i = 0; i < a.Timeline.Count; i++)
			{
				TimelineRow t = a.Timeline[i];
				if (t.IsCast || t.Miss || t.Damage <= 0 || t.OffsetMs < 0)
				{
					continue;
				}
				int b = Math.Clamp(t.OffsetMs / stepMs, 0, bucketCount - 1);
				bool isDmgSkill = t.SkillId == 0 || dmgSkills.Contains(t.SkillId);
				bool isHealSkill = healSkills.Contains(t.SkillId);
				if (isDmgSkill && t.Damage <= maxDmgCap)
				{
					long sum = (long)dmg[b] + t.Damage;
					dmg[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
				}
				else if (isHealSkill && t.Damage <= 200000)
				{
					long sum = (long)heal[b] + t.Damage;
					heal[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
				}
			}

			for (int i = 0; i < a.TakenTimeline.Count; i++)
			{
				TimelineRow t = a.TakenTimeline[i];
				if (t.IsCast || t.Miss || t.Damage <= 0 || t.OffsetMs < 0 || t.Damage > maxTakenCap)
				{
					continue;
				}
				int b = Math.Clamp(t.OffsetMs / stepMs, 0, bucketCount - 1);
				long sum = (long)taken[b] + t.Damage;
				taken[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
			}

			int[] dmgTrim = TrimTrailingZeros(dmg);
			int[] healTrim = TrimTrailingZeros(heal);
			int[] takenTrim = TrimTrailingZeros(taken);
			if (dmgTrim.Length == 0 && healTrim.Length == 0 && takenTrim.Length == 0)
			{
				continue;
			}
			chart.Series.Add(new ChartActorSeries
			{
				ActorId = a.Id,
				Damage = dmgTrim,
				Healing = healTrim,
				DamageTaken = takenTrim
			});
		}

		return chart.HasAnySeries ? chart : null;
	}

	/// <summary>
	/// Synthesizes a legacy chart from a list of SavedFights by placing each fight sequentially
	/// instead of stacking every fight's OffsetMs=0 hits on top of second 0.
	/// </summary>
	public static SavedChartData? SynthesizeFromLegacyFights(List<SavedFight> fights, out bool isTruncated)
	{
		isTruncated = false;
		if (fights.Count == 0)
		{
			return null;
		}
		List<(SavedFight Fight, long StartOff, long SpanMs)> laid = new List<(SavedFight, long, long)>(fights.Count);
		long cursor = 0L;
		foreach (SavedFight f in fights)
		{
			int fMaxOff = 0;
			bool hasAny = false;
			foreach (SavedActor a in f.Actors)
			{
				if (a.TimelineTruncated || a.TakenTimelineTruncated)
				{
					isTruncated = true;
				}
				for (int i = 0; i < a.Timeline.Count; i++)
				{
					if (a.Timeline[i].OffsetMs > fMaxOff) fMaxOff = a.Timeline[i].OffsetMs;
					hasAny = true;
				}
				for (int i = 0; i < a.TakenTimeline.Count; i++)
				{
					if (a.TakenTimeline[i].OffsetMs > fMaxOff) fMaxOff = a.TakenTimeline[i].OffsetMs;
					hasAny = true;
				}
			}
			if (!hasAny)
			{
				continue;
			}
			long span = Math.Max(1000L, fMaxOff);
			laid.Add((f, cursor, span));
			cursor += span + 1000L;
		}
		if (laid.Count == 0 || cursor <= 0L)
		{
			return null;
		}

		long totalDur = Math.Max(1000L, cursor);
		int stepMs = ChooseStepMs(totalDur);
		int bucketCount = Math.Clamp((int)(totalDur / stepMs) + 1, 1, 720);

		Dictionary<uint, (int[] Dmg, int[] Heal, int[] Taken)> acc = new Dictionary<uint, (int[], int[], int[])>();
		foreach (var (f, startOff, _) in laid)
		{
			foreach (SavedActor a in f.Actors)
			{
				if (a.Timeline.Count == 0 && a.TakenTimeline.Count == 0)
				{
					continue;
				}
				HashSet<ushort> dmgSkills = new HashSet<ushort>();
				HashSet<ushort> healSkills = new HashSet<ushort>();
				foreach (SavedSkill sk in a.Skills)
				{
					if (sk.Damage > 0) dmgSkills.Add(sk.Id);
					if (sk.Healing > 0 && sk.Damage == 0) healSkills.Add(sk.Id);
				}
				int maxDmgCap = Math.Max(Math.Max(a.MaxHit, 100000), 1);
				int maxTakenCap = Math.Max(Math.Max(a.MaxHitTaken, 100000), 1);

				if (!acc.TryGetValue(a.Id, out var arrays))
				{
					arrays = (new int[bucketCount], new int[bucketCount], new int[bucketCount]);
					acc[a.Id] = arrays;
				}
				for (int i = 0; i < a.Timeline.Count; i++)
				{
					SavedTimelineRow t = a.Timeline[i];
					if (t.IsCast || t.Miss || t.Damage <= 0 || t.OffsetMs < 0)
					{
						continue;
					}
					int b = Math.Clamp((int)((startOff + t.OffsetMs) / stepMs), 0, bucketCount - 1);
					bool isDmgSkill = t.SkillId == 0 || dmgSkills.Contains(t.SkillId);
					bool isHealSkill = healSkills.Contains(t.SkillId);
					if (isDmgSkill && t.Damage <= maxDmgCap)
					{
						long sum = (long)arrays.Dmg[b] + t.Damage;
						arrays.Dmg[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
					}
					else if (isHealSkill && t.Damage <= 200000)
					{
						long sum = (long)arrays.Heal[b] + t.Damage;
						arrays.Heal[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
					}
				}
				for (int i = 0; i < a.TakenTimeline.Count; i++)
				{
					SavedTimelineRow t = a.TakenTimeline[i];
					if (t.IsCast || t.Miss || t.Damage <= 0 || t.OffsetMs < 0 || t.Damage > maxTakenCap)
					{
						continue;
					}
					int b = Math.Clamp((int)((startOff + t.OffsetMs) / stepMs), 0, bucketCount - 1);
					long sum = (long)arrays.Taken[b] + t.Damage;
					arrays.Taken[b] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
				}
			}
		}

		SavedChartData chart = new SavedChartData
		{
			StepMs = stepMs,
			DurationMs = totalDur
		};
		foreach (var (actorId, arrays) in acc)
		{
			int[] dmgTrim = TrimTrailingZeros(arrays.Dmg);
			int[] healTrim = TrimTrailingZeros(arrays.Heal);
			int[] takenTrim = TrimTrailingZeros(arrays.Taken);
			if (dmgTrim.Length == 0 && healTrim.Length == 0 && takenTrim.Length == 0)
			{
				continue;
			}
			chart.Series.Add(new ChartActorSeries
			{
				ActorId = actorId,
				Damage = dmgTrim,
				Healing = healTrim,
				DamageTaken = takenTrim
			});
		}
		return chart.HasAnySeries ? chart : null;
	}
}

public sealed class ChartActorSeries
{
	public uint ActorId { get; set; }

	public int[] Damage { get; set; } = Array.Empty<int>();

	public int[] Healing { get; set; } = Array.Empty<int>();

	public int[] DamageTaken { get; set; } = Array.Empty<int>();

	public int[] CcMs { get; set; } = Array.Empty<int>();

	public int[] CcTakenMs { get; set; } = Array.Empty<int>();

	public List<ChartHpSample> Hp { get; set; } = new List<ChartHpSample>();

	public int[] GetMetricArray(MeterMode mode)
	{
		return mode switch
		{
			MeterMode.Healing => Healing,
			MeterMode.DamageTaken => DamageTaken,
			MeterMode.Cc => CcMs,
			MeterMode.CcTaken => CcTakenMs,
			_ => Damage,
		};
	}
}

public sealed class ChartHpSample
{
	public int OffsetMs { get; set; }

	public byte HpPct { get; set; }
}

public sealed class ChartDeathEvent
{
	public int OffsetMs { get; set; }

	public uint ActorId { get; set; }

	public string ActorName { get; set; } = "";

	public PlayerClass ActorClass { get; set; } = PlayerClass.Unknown;

	public string KillerName { get; set; } = "";

	public bool IsFriendly { get; set; }
}

public sealed class ChartResEvent
{
	public int OffsetMs { get; set; }

	public uint ActorId { get; set; }

	public string ActorName { get; set; } = "";

	public PlayerClass ActorClass { get; set; } = PlayerClass.Unknown;

	public string ResurrectorName { get; set; } = "";

	public bool IsFriendly { get; set; }
}

/// <summary>
/// Lightweight runtime 1-second bucket accumulator attached to live Encounters and Sessions.
/// </summary>
public sealed class EncounterChartTracker
{
	public sealed class ActorBuckets
	{
		public List<int>? Damage;
		public List<int>? Healing;
		public List<int>? DamageTaken;
		public List<int>? CcMs;
		public List<int>? CcTakenMs;
		public List<(long TimeMs, byte HpPct)>? HpSamples;
	}

	private const int MaxSeconds = 14400; // 4 hours cap

	public long BaseMs;

	public long MaxOffsetMs;

	public readonly Dictionary<uint, ActorBuckets> Actors = new Dictionary<uint, ActorBuckets>(16);

	public readonly List<(long TimeMs, byte HpPct)> HpSamples = new List<(long, byte)>(64);

	public readonly List<ChartDeathEvent> Deaths = new List<ChartDeathEvent>(8);

	public readonly List<ChartResEvent> Resurrections = new List<ChartResEvent>(8);

	public void Reset(long newBaseMs)
	{
		BaseMs = newBaseMs;
		MaxOffsetMs = 0L;
		Actors.Clear();
		HpSamples.Clear();
		Deaths.Clear();
		Resurrections.Clear();
	}

	private int BucketIndex(long t)
	{
		if (t <= 0L)
		{
			return 0;
		}
		if (BaseMs <= 0L)
		{
			BaseMs = t;
		}
		long off = t - BaseMs;
		if (off < 0L)
		{
			off = 0L;
		}
		if (off > MaxOffsetMs)
		{
			MaxOffsetMs = off;
		}
		return (int)Math.Clamp(off / 1000L, 0L, MaxSeconds);
	}

	private ActorBuckets GetOrAdd(uint actorId)
	{
		if (!Actors.TryGetValue(actorId, out ActorBuckets? b))
		{
			b = new ActorBuckets();
			Actors[actorId] = b;
		}
		return b;
	}

	private static void AddBucket(ref List<int>? list, int sec, int delta)
	{
		if (delta <= 0)
		{
			return;
		}
		list ??= new List<int>(Math.Max(16, sec + 1));
		while (list.Count <= sec)
		{
			list.Add(0);
		}
		long sum = (long)list[sec] + delta;
		list[sec] = (sum > int.MaxValue) ? int.MaxValue : (int)sum;
	}

	public void AddDamage(long t, uint actorId, int amount)
	{
		if (actorId == 0u || amount <= 0)
		{
			return;
		}
		AddBucket(ref GetOrAdd(actorId).Damage, BucketIndex(t), amount);
	}

	public void AddHealing(long t, uint actorId, int amount)
	{
		if (actorId == 0u || amount <= 0)
		{
			return;
		}
		AddBucket(ref GetOrAdd(actorId).Healing, BucketIndex(t), amount);
	}

	public void AddDamageTaken(long t, uint actorId, int amount)
	{
		if (actorId == 0u || amount <= 0)
		{
			return;
		}
		AddBucket(ref GetOrAdd(actorId).DamageTaken, BucketIndex(t), amount);
	}

	public void AddCc(long t, uint applierId, long durationMs)
	{
		if (applierId == 0u || durationMs <= 0L)
		{
			return;
		}
		int sec = BucketIndex(t);
		int ms = (int)Math.Min(durationMs, 30000L);
		AddBucket(ref GetOrAdd(applierId).CcMs, sec, ms);
	}

	public void AddCcTaken(long t, uint victimId, long durationMs)
	{
		if (victimId == 0u || durationMs <= 0L)
		{
			return;
		}
		int sec = BucketIndex(t);
		int ms = (int)Math.Min(durationMs, 30000L);
		AddBucket(ref GetOrAdd(victimId).CcTakenMs, sec, ms);
	}

	public void AddPlayerHp(long t, uint actorId, byte hpPct)
	{
		if (actorId == 0u || hpPct > 100 || t <= 0L)
		{
			return;
		}
		if (BaseMs <= 0L)
		{
			BaseMs = t;
		}
		ActorBuckets bucket = GetOrAdd(actorId);
		List<(long TimeMs, byte HpPct)> list = bucket.HpSamples ?? (bucket.HpSamples = new List<(long, byte)>(32));
		if (list.Count > 0)
		{
			var last = list[list.Count - 1];
			if (t < last.TimeMs)
			{
				return;
			}
			if (last.HpPct == hpPct)
			{
				return;
			}
		}
		if (list.Count >= 12000)
		{
			return;
		}
		list.Add((t, hpPct));
	}

	public void AddHpSample(long t, byte hpPct)
	{
		if (hpPct > 100 || t <= 0L)
		{
			return;
		}
		if (BaseMs <= 0L)
		{
			BaseMs = t;
		}
		if (HpSamples.Count > 0)
		{
			var last = HpSamples[HpSamples.Count - 1];
			if (hpPct != 0 || last.HpPct == 0)
			{
				if (last.HpPct == hpPct && t - last.TimeMs < 2000L)
				{
					return;
				}
			}
		}
		if (HpSamples.Count >= 4000)
		{
			if (hpPct == 0)
			{
				HpSamples[HpSamples.Count - 1] = (t, hpPct);
			}
			return;
		}
		HpSamples.Add((t, hpPct));
	}

	public void AddDeath(long t, uint actorId, string actorName, PlayerClass actorClass, string killerName, bool isFriendly)
	{
		if (t <= 0L || string.IsNullOrWhiteSpace(actorName))
		{
			return;
		}
		if (BaseMs <= 0L)
		{
			BaseMs = t;
		}
		int off = (int)Math.Clamp(t - BaseMs, 0L, int.MaxValue);
		for (int i = 0; i < Deaths.Count; i++)
		{
			ChartDeathEvent existing = Deaths[i];
			if (string.Equals(existing.ActorName, actorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(existing.OffsetMs - off) <= 2500)
			{
				if (string.IsNullOrEmpty(existing.KillerName) && !string.IsNullOrEmpty(killerName))
				{
					existing.KillerName = killerName;
				}
				return;
			}
		}
		if (Deaths.Count >= 200)
		{
			return;
		}
		Deaths.Add(new ChartDeathEvent
		{
			OffsetMs = off,
			ActorId = actorId,
			ActorName = actorName,
			ActorClass = actorClass,
			KillerName = killerName ?? "",
			IsFriendly = isFriendly
		});
	}

	public void RetractRecentDeath(uint actorId, long deathTimeMs, long toleranceMs = 2000L)
	{
		if (actorId == 0u || BaseMs <= 0L)
		{
			return;
		}
		int targetOff = (int)Math.Clamp(deathTimeMs - BaseMs, 0L, int.MaxValue);
		for (int i = Deaths.Count - 1; i >= 0; i--)
		{
			if (Deaths[i].ActorId == actorId && Math.Abs(Deaths[i].OffsetMs - targetOff) <= toleranceMs)
			{
				Deaths.RemoveAt(i);
			}
		}
		if (Actors.TryGetValue(actorId, out ActorBuckets? bucket) && bucket.HpSamples != null)
		{
			for (int i = bucket.HpSamples.Count - 1; i >= 0; i--)
			{
				var (tMs, hp) = bucket.HpSamples[i];
				if (hp == 0 && Math.Abs(tMs - deathTimeMs) <= toleranceMs)
				{
					bucket.HpSamples.RemoveAt(i);
				}
			}
		}
	}

	public void AddResurrection(long t, uint actorId, string actorName, PlayerClass actorClass, bool isFriendly, string resurrectorName = "")
	{
		if (t <= 0L || string.IsNullOrWhiteSpace(actorName))
		{
			return;
		}
		if (BaseMs <= 0L)
		{
			BaseMs = t;
		}
		int off = (int)Math.Clamp(t - BaseMs, 0L, int.MaxValue);
		for (int i = 0; i < Resurrections.Count; i++)
		{
			ChartResEvent existing = Resurrections[i];
			if (string.Equals(existing.ActorName, actorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(existing.OffsetMs - off) <= 2500)
			{
				if (string.IsNullOrEmpty(existing.ResurrectorName) && !string.IsNullOrEmpty(resurrectorName))
				{
					existing.ResurrectorName = resurrectorName;
				}
				return;
			}
		}
		if (Resurrections.Count >= 200)
		{
			return;
		}
		Resurrections.Add(new ChartResEvent
		{
			OffsetMs = off,
			ActorId = actorId,
			ActorName = actorName,
			ActorClass = actorClass,
			ResurrectorName = resurrectorName ?? "",
			IsFriendly = isFriendly
		});
	}

	public void FoldFrom(EncounterChartTracker? src, long targetBaseMs)
	{
		if (src == null)
		{
			return;
		}
		long dstBase = (BaseMs > 0L) ? BaseMs : targetBaseMs;
		if (dstBase <= 0L)
		{
			dstBase = src.BaseMs;
		}
		if (BaseMs <= 0L && dstBase > 0L)
		{
			BaseMs = dstBase;
		}
		long shiftMs = (src.BaseMs > 0L && BaseMs > 0L) ? Math.Max(0L, src.BaseMs - BaseMs) : 0L;
		int shiftSec = (int)Math.Clamp(shiftMs / 1000L, 0L, MaxSeconds);

		foreach (var (actorId, sb) in src.Actors)
		{
			ActorBuckets db = GetOrAdd(actorId);
			FoldList(sb.Damage, ref db.Damage, shiftSec);
			FoldList(sb.Healing, ref db.Healing, shiftSec);
			FoldList(sb.DamageTaken, ref db.DamageTaken, shiftSec);
			FoldList(sb.CcMs, ref db.CcMs, shiftSec);
			FoldList(sb.CcTakenMs, ref db.CcTakenMs, shiftSec);
			if (sb.HpSamples != null)
			{
				for (int h = 0; h < sb.HpSamples.Count; h++)
				{
					var (tMs, hp) = sb.HpSamples[h];
					AddPlayerHp(tMs, actorId, hp);
				}
			}
		}
		long endOff = shiftMs + src.MaxOffsetMs;
		if (endOff > MaxOffsetMs)
		{
			MaxOffsetMs = endOff;
		}
		foreach (var (tMs, hp) in src.HpSamples)
		{
			AddHpSample(tMs, hp);
		}
		foreach (ChartDeathEvent d in src.Deaths)
		{
			AddDeath(BaseMs + shiftMs + d.OffsetMs, d.ActorId, d.ActorName, d.ActorClass, d.KillerName, d.IsFriendly);
		}
		foreach (ChartResEvent r in src.Resurrections)
		{
			AddResurrection(BaseMs + shiftMs + r.OffsetMs, r.ActorId, r.ActorName, r.ActorClass, r.IsFriendly, r.ResurrectorName);
		}
	}

	private static void FoldList(List<int>? src, ref List<int>? dst, int shiftSec)
	{
		if (src == null || src.Count == 0)
		{
			return;
		}
		for (int i = 0; i < src.Count; i++)
		{
			int v = src[i];
			if (v > 0)
			{
				int idx = Math.Min(MaxSeconds, i + shiftSec);
				AddBucket(ref dst, idx, v);
			}
		}
	}
}
