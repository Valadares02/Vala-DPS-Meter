using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using AionDps.Core.Model;

namespace AionDps.Core.Storage;

public enum SessionContentFilter
{
	All,
	Pvp,
	Pve,
	Duel
}

public sealed class SessionArchive
{
	private const string IndexFileName = "index.json";

	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		WriteIndented = false,
		PropertyNameCaseInsensitive = true
	};

	private readonly object _gate = new object();

	private List<SavedSessionSummary> _index = new List<SavedSessionSummary>();

	private bool _loaded;

	public string DirectoryPath { get; }

	public double FallbackApMultiplier { get; set; } = PvpOutcomeDetector.DefaultApMultiplier;

	public event Action? Changed;

	public SessionArchive(string directoryPath)
	{
		DirectoryPath = directoryPath;
	}

	public void Save(SavedSessionRecord record)
	{
		if (record == null || string.IsNullOrWhiteSpace(record.Id))
		{
			return;
		}
		if (record.FightCount <= 0 && record.TotalDamage <= 0 && record.TotalHealing <= 0 && record.TotalDamageTaken <= 0 && !(record.IsDuel && (record.DuelWins + record.DuelLosses + record.DuelDraws > 0)))
		{
			return;
		}
		lock (_gate)
		{
			EnsureLoadedLocked();
			Directory.CreateDirectory(DirectoryPath);
			SavedSessionSummary? existing = _index.FirstOrDefault((SavedSessionSummary s) => s.Id == record.Id);
			if (existing != null && existing.OutcomeManual && !record.OutcomeManual)
			{
				record.Outcome = existing.Outcome;
				record.OutcomeManual = true;
			}
			string fileName = existing?.FileName ?? MakeFileName(record);
			string fullPath = Path.Combine(DirectoryPath, fileName);
			WriteAtomic(fullPath, JsonSerializer.Serialize(record, JsonOpts));
			SavedSessionSummary summary = SavedSessionSummary.FromRecord(record, fileName);
			if (existing != null)
			{
				_index.Remove(existing);
			}
			_index.Add(summary);
			SortIndexLocked();
			SaveIndexLocked();
		}
		Changed?.Invoke();
	}

	public IReadOnlyList<SavedSessionSummary> Search(string? query = null, DateTime? fromDateLocal = null, DateTime? toDateLocal = null, SessionContentFilter contentFilter = SessionContentFilter.All)
	{
		lock (_gate)
		{
			EnsureLoadedLocked();
			string[] tokens = string.IsNullOrWhiteSpace(query)
				? Array.Empty<string>()
				: query.Trim().Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			DateTime? from = fromDateLocal?.Date;
			DateTime? to = toDateLocal?.Date;
			List<SavedSessionSummary> results = new List<SavedSessionSummary>(_index.Count);
			foreach (SavedSessionSummary item in _index)
			{
				DateTime localDate = item.StartedUtc.ToLocalTime().Date;
				if (from.HasValue && localDate < from.Value)
				{
					continue;
				}
				if (to.HasValue && localDate > to.Value)
				{
					continue;
				}
				if (contentFilter == SessionContentFilter.Duel && !item.IsDuel)
				{
					continue;
				}
				if (contentFilter == SessionContentFilter.Pvp && !(item.PvpFightCount > 0 || item.Kills > 0))
				{
					continue;
				}
				if (contentFilter == SessionContentFilter.Pve)
				{
					bool hasPve = !item.IsDuel && (item.PveFightCount > 0 || (item.PvpFightCount == 0 && item.Kills == 0 && item.FightCount > 0));
					if (!hasPve)
					{
						continue;
					}
				}
				if (tokens.Length > 0 && !MatchesAll(item, tokens))
				{
					continue;
				}
				results.Add(item);
			}
			return results;
		}
	}

	public SavedSessionRecord? Load(string id)
	{
		if (string.IsNullOrWhiteSpace(id))
		{
			return null;
		}
		string? fullPath;
		lock (_gate)
		{
			EnsureLoadedLocked();
			SavedSessionSummary? summary = _index.FirstOrDefault((SavedSessionSummary s) => s.Id == id);
			if (summary == null)
			{
				return null;
			}
			fullPath = Path.Combine(DirectoryPath, summary.FileName);
		}
		try
		{
			if (!File.Exists(fullPath))
			{
				return null;
			}
			SavedSessionRecord? rec = JsonSerializer.Deserialize<SavedSessionRecord>(File.ReadAllText(fullPath), JsonOpts);
			if (rec != null && rec.IsDuel)
			{
				if (!string.IsNullOrWhiteSpace(rec.DuelOpponent) && (string.IsNullOrWhiteSpace(rec.MapName) || !rec.MapName.StartsWith("Duel", StringComparison.OrdinalIgnoreCase)))
				{
					rec.MapName = $"Duel vs {rec.DuelOpponent}";
				}
			}
			else if (rec != null && rec.MapId != 0)
			{
				string resolved = MapCatalog.Resolve(rec.MapId);
				if (!string.IsNullOrWhiteSpace(resolved))
				{
					rec.MapName = resolved;
				}
			}
			return rec;
		}
		catch
		{
			return null;
		}
	}

	public bool Delete(string id)
	{
		if (string.IsNullOrWhiteSpace(id))
		{
			return false;
		}
		bool removed = false;
		lock (_gate)
		{
			EnsureLoadedLocked();
			SavedSessionSummary? existing = _index.FirstOrDefault((SavedSessionSummary s) => s.Id == id);
			if (existing == null)
			{
				return false;
			}
			string fullPath = Path.Combine(DirectoryPath, existing.FileName);
			try
			{
				if (File.Exists(fullPath))
				{
					File.Delete(fullPath);
				}
			}
			catch
			{
			}
			_index.Remove(existing);
			SaveIndexLocked();
			removed = true;
		}
		if (removed)
		{
			Changed?.Invoke();
		}
		return removed;
	}

	public bool SetOutcome(string id, SessionOutcome outcome, bool manual = true)
	{
		if (string.IsNullOrWhiteSpace(id))
		{
			return false;
		}
		bool updated = false;
		lock (_gate)
		{
			EnsureLoadedLocked();
			SavedSessionSummary? existing = _index.FirstOrDefault((SavedSessionSummary s) => s.Id == id);
			if (existing == null)
			{
				return false;
			}
			string fullPath = Path.Combine(DirectoryPath, existing.FileName);
			try
			{
				if (File.Exists(fullPath))
				{
					SavedSessionRecord? rec = JsonSerializer.Deserialize<SavedSessionRecord>(File.ReadAllText(fullPath), JsonOpts);
					if (rec != null)
					{
						rec.Outcome = outcome;
						rec.OutcomeManual = manual;
						WriteAtomic(fullPath, JsonSerializer.Serialize(rec, JsonOpts));
						existing.ApGained = rec.ApGained;
					}
				}
			}
			catch
			{
			}
			existing.Outcome = outcome;
			existing.OutcomeManual = manual;
			existing.OutcomeChecked = true;
			SaveIndexLocked();
			updated = true;
		}
		if (updated)
		{
			Changed?.Invoke();
		}
		return updated;
	}

	public void Reload()
	{
		lock (_gate)
		{
			_loaded = false;
			EnsureLoadedLocked();
		}
		Changed?.Invoke();
	}

	private static bool MatchesAll(SavedSessionSummary item, string[] tokens)
	{
		DateTime local = item.StartedUtc.ToLocalTime().DateTime;
		string dateIso = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		string dateEu = local.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
		string dateDashEu = local.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
		string mapIdText = item.MapId.ToString(CultureInfo.InvariantCulture);
		string outcomeText = item.Outcome switch
		{
			SessionOutcome.Win => "win",
			SessionOutcome.Lose => "lose",
			_ => ""
		};
		string gloryBadge = (item.MapId == PvpOutcomeDetector.ArenaOfGloryMapId)
			? PvpOutcomeDetector.FormatOutcomeBadge(item.MapId, item.Outcome, item.GpGained)
			: "";
		foreach (string token in tokens)
		{
			bool hit =
				item.MapName.Contains(token, StringComparison.OrdinalIgnoreCase) ||
				item.SelfName.Contains(token, StringComparison.OrdinalIgnoreCase) ||
				(item.IsDuel && ("duel".Contains(token, StringComparison.OrdinalIgnoreCase) || item.DuelOpponent.Contains(token, StringComparison.OrdinalIgnoreCase))) ||
				dateIso.Contains(token, StringComparison.OrdinalIgnoreCase) ||
				dateEu.Contains(token, StringComparison.OrdinalIgnoreCase) ||
				dateDashEu.Contains(token, StringComparison.OrdinalIgnoreCase) ||
				mapIdText.Contains(token, StringComparison.OrdinalIgnoreCase) ||
				(outcomeText.Length > 0 && outcomeText.Equals(token, StringComparison.OrdinalIgnoreCase)) ||
				(gloryBadge.Length > 0 && gloryBadge.Equals(token, StringComparison.OrdinalIgnoreCase)) ||
				item.PlayerNames.Any((string p) => p.Contains(token, StringComparison.OrdinalIgnoreCase)) ||
				item.FightTitles.Any((string f) => f.Contains(token, StringComparison.OrdinalIgnoreCase));
			if (!hit)
			{
				return false;
			}
		}
		return true;
	}

	private static string MakeFileName(SavedSessionRecord record)
	{
		string stamp = record.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
		string shortId = (record.Id.Length > 8) ? record.Id.Substring(0, 8) : record.Id;
		return $"{stamp}_{shortId}.json";
	}

	private void EnsureLoadedLocked()
	{
		if (_loaded)
		{
			return;
		}
		_loaded = true;
		_index = new List<SavedSessionSummary>();
		if (!Directory.Exists(DirectoryPath))
		{
			return;
		}
		string indexPath = Path.Combine(DirectoryPath, IndexFileName);
		Dictionary<string, SavedSessionSummary> byFile = new Dictionary<string, SavedSessionSummary>(StringComparer.OrdinalIgnoreCase);
		if (File.Exists(indexPath))
		{
			try
			{
				List<SavedSessionSummary>? cached = JsonSerializer.Deserialize<List<SavedSessionSummary>>(File.ReadAllText(indexPath), JsonOpts);
				if (cached != null)
				{
					foreach (SavedSessionSummary s in cached)
					{
						if (!string.IsNullOrWhiteSpace(s.FileName) && !string.IsNullOrWhiteSpace(s.Id))
						{
							byFile[s.FileName] = s;
						}
					}
				}
			}
			catch
			{
			}
		}
		bool dirty = false;
		HashSet<string> existingFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
		{
			string name = Path.GetFileName(file);
			if (name.Equals(IndexFileName, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			existingFiles.Add(name);
			if (byFile.TryGetValue(name, out SavedSessionSummary? cachedSummary))
			{
				if (cachedSummary.IsDuel)
				{
					if (!string.IsNullOrWhiteSpace(cachedSummary.DuelOpponent))
					{
						string expected = $"Duel vs {cachedSummary.DuelOpponent}";
						if (cachedSummary.MapName != expected)
						{
							cachedSummary.MapName = expected;
							dirty = true;
						}
					}
				}
				else if (cachedSummary.MapId != 0)
				{
					string resolved = MapCatalog.Resolve(cachedSummary.MapId);
					if (!string.IsNullOrWhiteSpace(resolved) && cachedSummary.MapName != resolved)
					{
						cachedSummary.MapName = resolved;
						dirty = true;
					}
				}
				if (!cachedSummary.OutcomeChecked)
				{
					if (PvpOutcomeDetector.HasApRule(cachedSummary.MapId))
					{
						try
						{
							SavedSessionRecord? rec = JsonSerializer.Deserialize<SavedSessionRecord>(File.ReadAllText(file), JsonOpts);
							if (rec != null)
							{
								cachedSummary.ApGained = rec.ApGained;
								cachedSummary.OutcomeManual = rec.OutcomeManual;
								cachedSummary.Outcome = rec.GetEffectiveOutcome(FallbackApMultiplier);
							}
						}
						catch
						{
						}
					}
					cachedSummary.OutcomeChecked = true;
					dirty = true;
				}
				if (!cachedSummary.GpOutcomeChecked || (cachedSummary.MapId == PvpOutcomeDetector.ArenaOfGloryMapId && cachedSummary.GpGained == 0L))
				{
					bool needsRecalc = (!cachedSummary.OutcomeManual && PvpOutcomeDetector.HasGpRule(cachedSummary.MapId))
						&& (cachedSummary.Outcome == SessionOutcome.Unknown || cachedSummary.MapId == PvpOutcomeDetector.ArenaOfGloryMapId);
					if (needsRecalc)
					{
						try
						{
							SavedSessionRecord? rec = JsonSerializer.Deserialize<SavedSessionRecord>(File.ReadAllText(file), JsonOpts);
							if (rec != null)
							{
								cachedSummary.GpGained = rec.GpGained;
								cachedSummary.OutcomeManual = rec.OutcomeManual;
								cachedSummary.Outcome = rec.GetEffectiveOutcome(FallbackApMultiplier);
							}
						}
						catch
						{
						}
					}
					cachedSummary.GpOutcomeChecked = true;
					dirty = true;
				}
				_index.Add(cachedSummary);
				continue;
			}
			try
			{
				SavedSessionRecord? rec = JsonSerializer.Deserialize<SavedSessionRecord>(File.ReadAllText(file), JsonOpts);
				if (rec != null && !string.IsNullOrWhiteSpace(rec.Id))
				{
					_index.Add(SavedSessionSummary.FromRecord(rec, name));
					dirty = true;
				}
			}
			catch
			{
			}
		}
		if (byFile.Count != existingFiles.Count)
		{
			dirty = true;
		}
		SortIndexLocked();
		if (dirty)
		{
			SaveIndexLocked();
		}
	}

	private void SortIndexLocked()
	{
		_index.Sort((SavedSessionSummary a, SavedSessionSummary b) => b.StartedUtc.CompareTo(a.StartedUtc));
	}

	private void SaveIndexLocked()
	{
		try
		{
			Directory.CreateDirectory(DirectoryPath);
			string indexPath = Path.Combine(DirectoryPath, IndexFileName);
			WriteAtomic(indexPath, JsonSerializer.Serialize(_index, JsonOpts));
		}
		catch
		{
		}
	}

	private static void WriteAtomic(string path, string content)
	{
		string tmp = path + ".tmp";
		File.WriteAllText(tmp, content);
		File.Move(tmp, path, overwrite: true);
	}
}
