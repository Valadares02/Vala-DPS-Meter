using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using AionDps.Core.Configuration;
using AionDps.Core.Export;
using AionDps.Core.Model;
using AionDps.Core.Protocol;
using AionDps.Core.Ranking;
using AionDps.Core.Storage;
using AionDps.Core.Transport;

namespace AionDps.Core.Engine;

public sealed class MeterEngine : IDisposable
{
	private readonly record struct QueuedEvent(CombatEvent Event, ulong SessionId, long Sequence, long PacketSequence, long PacketTimeMs, long IncompleteSinceMs, CaptureFault Faults, int? FaultOpcode, PacketReadFailure? Failure, bool HasEvent);

	private sealed class LootEntry
	{
		public uint TemplateId;

		public string Name = "";

		public byte Quality;

		public string Icon = "";

		public long Count;

		public long LastMs;

		public readonly Dictionary<string, (long Count, LootScope Scope)> ByLooter = new Dictionary<string, (long, LootScope)>();
	}

	private sealed class RollSession
	{
		public uint Corpse;

		public uint Item;

		public int Index;

		public string Mob = "";

		public DateTime OpenedLocal;

		public readonly List<(uint Player, int Value, bool IsMe)> Entries = new List<(uint, int, bool)>();

		public readonly Dictionary<uint, string> Names = new Dictionary<uint, string>();

		public uint Winner;

		public bool Done;
	}

	private readonly Dictionary<uint, (Encounter Fight, long UntilMs)> _retiredBossPhases = new Dictionary<uint, (Encounter, long)>();

	private long _queuedSequence;

	private long _queuedPacketSequence;

	private int _capturePending;

	private long _appliedSequence;

	private long _appliedPacketTime;

	private long _damagedPacketSequence = -1L;

	private long _activePacketSequence;

	private const CaptureFault StreamFaults = CaptureFault.SourceLoss | CaptureFault.QueueLoss;

	private CaptureFault _packetCaptureFaults;

	private int? _packetFaultOpcode;

	private PacketReadFailure? _packetFailure;

	private readonly HashSet<uint> _detachedDamageTargets = new HashSet<uint>();

	private readonly Dictionary<(int Opcode, CaptureFault Fault, string Stage, bool HasTarget), long> _captureWarningCounts = new Dictionary<(int, CaptureFault, string, bool), long>();

	private readonly IPacketSource _source;

	private readonly MeterOptions _opt;

	private readonly INameResolver? _names;

	private readonly OriginV46Parser _parser = new OriginV46Parser();

	private readonly Channel<QueuedEvent> _chan;

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private Thread? _reader;

	private Thread? _aggregator;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private MeterSnapshot _snapshot = MeterSnapshot.Empty;

	private long _lastEventMs;

	private long _originPacketMs = -1L;

	private long _originClockMs;

	private EntityRegistry _entities;

	private readonly Dictionary<uint, Encounter> _live = new Dictionary<uint, Encounter>();

	private volatile int _selection = -1;

	public const int SelectAuto = 0;

	public const int SelectAllLive = -1;

	public const int SelectAllLivePvp = -2;

	private volatile uint _skillFocus;

	private int _aggregatorDone;

	private Session _session = new Session
	{
		Index = 1
	};

	private readonly List<Session> _sessions = new List<Session>();

	private volatile int _viewSession;

	private int _encounterSeq;

	private ulong _sessionId;

	private long _channelDrops;

	private volatile uint _targetFilter;

	private volatile bool _resetRequested;

	private volatile bool _splitRequested;

	private sealed class CopySnapshotRequest
	{
		public int Battle;
		public int Boss;
		public TaskCompletionSource<MeterSnapshot> Tcs = new TaskCompletionSource<MeterSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	private CopySnapshotRequest? _pendingCopySnap;

	private volatile bool _newSessionRequested;

	// Training Dummy mode state (aggregator thread owned; commands sent via Interlocked)
	private int _dummyCommand; // 0 = none, -1 = stop, >0 = start (duration in seconds)
	private int _dummyState;   // 0 = Off, 1 = Armed, 2 = Running, 3 = Finished
	private long _dummyTargetMs;
	private long _dummyStartMs;
	private Encounter? _dummyEncounter;
	private SavedSessionRecord? _lastDummyRecord;

	public SavedSessionRecord? LastDummySessionRecord => Volatile.Read(in _lastDummyRecord);

	private uint _authSelfId;

	public long SelfGuessesBlocked;

	private readonly CastAttribution _castTable;

	private readonly Dictionary<uint, List<(long T, ushort Skill, uint Target)>> _recentCasts = new Dictionary<uint, List<(long, ushort, uint)>>(32);

	private const int PrebuffWindowMs = 20000;

	private const int PrebuffDepth = 16;

	private bool _awaitingSelf;

	private float _selfX;

	private float _selfY;

	private float _selfZ;


	private uint _currentMap;

	private uint _currentInstance;

	private bool _currentMapPersonal;

	private readonly Dictionary<uint, (float X, float Y, float Z)> _playerPos = new Dictionary<uint, (float, float, float)>(64);

	private long _dotsAttributed;

	private long _dotsUnattributed;

	private long _dotsOwnerless;

	private long _dotsShared;

	private readonly List<uint> _candBuf = new List<uint>(16);

	public const uint ProcsActorId = 4294901761u;

	private const ushort ProcLogId = 93;

	private readonly Dictionary<ushort, (int Hits, long Damage)> _unresolved = new Dictionary<ushort, (int, long)>(32);

	private readonly Dictionary<ulong, bool> _dotCrit = new Dictionary<ulong, bool>(128);

	private long _summonsAdopted;

	private long _npcDamageHidden;

	private const uint PetTypeUnknown = 4294967294u;

	private readonly Dictionary<uint, ActorRow> _hidden = new Dictionary<uint, ActorRow>();

	public const uint AllTargets = uint.MaxValue;

	private volatile int _memberScope;

	private volatile PlayerClass _classFilter = PlayerClass.Unknown;

	public long KillsSeen;

	public long DeathsSeen;

	public long ApGainedSeen;

	public long ApLostSeen;

	public long ProcsSeen;

	public long OtherKillsSeen;

	public long DuelsSeen;

	public long KillsByDamageSeen;

	public long ServerKillsSeen;

	private readonly Dictionary<string, long> _deathMs = new Dictionary<string, long>();

	private readonly Dictionary<uint, long> _confirmedDeathMs = new Dictionary<uint, long>();

	private readonly record struct ProvisionalKill(long TimeMs, uint KillerId, uint VictimId, bool KillerIsSelf, Session SessionRef);

	private readonly Dictionary<string, ProvisionalKill> _provisionalKills = new Dictionary<string, ProvisionalKill>(StringComparer.OrdinalIgnoreCase);

	public long FeedByDamageSeen;

	private readonly Dictionary<uint, HashSet<(uint, ushort)>> _effects = new Dictionary<uint, HashSet<(uint, ushort)>>();

	private readonly Dictionary<(uint Effected, ushort SkillId), long> _lastConsumableEnd = new Dictionary<(uint, ushort), long>(64);

	private HashSet<(uint, ushort)>? _effectCur;

	private Dictionary<(uint, ushort), int>? _effectRemainingCur;

	private uint _effectTarget;

	private int _effectLeft;

	private bool _inActiveDuel;

	private uint _duelOpponentId;

	private string _duelOpponentName = "";

	private long _duelEndedMs;

	private sealed class ActiveCc
	{
		public uint TargetId;
		public uint OwnerId;
		public ushort SkillId;
		public CcCategory Category;
		public bool IsGodstone;
		public long StartMs;
		public long ExpectedEndMs;
		public int InitialRemainingMs;
		public long EffectiveMs;
		public long MissingSinceMs;
		public long EffectiveAtMissingMs;
		public Encounter? Encounter;
	}

	private readonly Dictionary<uint, Dictionary<(uint Effector, ushort SkillId), ActiveCc>> _activeCc = new Dictionary<uint, Dictionary<(uint, ushort), ActiveCc>>();

	private readonly Dictionary<uint, long> _ccClockMs = new Dictionary<uint, long>(32);

	private readonly Dictionary<(uint TargetId, CcCategory Category), long> _recentNonGenericCcEnd = new Dictionary<(uint, CcCategory), long>();

	private sealed class PendingSpellCc
	{
		public uint TargetId;
		public uint OwnerId;
		public ushort SkillId;
		public CcCategory Category;
		public bool IsGodstone;
		public long StartMs;
		public long CommitAfterMs;
		public long ExpectedEndMs;
		public int DurationMs;
		public long EffectiveMs;
		public Encounter? Encounter;
	}

	private readonly List<PendingSpellCc> _pendingSpellCc = new List<PendingSpellCc>(16);

	private readonly List<ActiveCc> _syntheticCc = new List<ActiveCc>(16);

	private readonly Dictionary<uint, (uint OwnerId, long TimeMs)> _recentCasterOnTarget = new Dictionary<uint, (uint, long)>(32);

	private long _evSeq;

	private readonly Dictionary<uint, long> _selfHitEv = new Dictionary<uint, long>();

	private readonly Dictionary<uint, (long Seq, ushort Skill)> _pendingProc = new Dictionary<uint, (long, ushort)>();

	public long ProcsDamageSeen;

	private readonly HashSet<uint> _group = new HashSet<uint>(8);

	private readonly HashSet<uint> _alliance = new HashSet<uint>(64);

	private uint _groupId;

	private uint _allianceId;

	private uint _autoTarget;

	private long _dropKinah;

	private long _dropExp;

	private long _dropAp;

	private long _dropApLost;

	private long _dropMobs;

	private long _dropShards;

	private const uint StigmaShardTemplate = 141000001u;

	private DateTime _dropSince = DateTime.UtcNow;

	private volatile bool _dropResetRequested;

	private uint _kinahItem;

	private long _kinahTotal = -1L;

	public long KinahSeen;

	public long KinahListingsSeen;

	public long ExpMessagesSeen;

	public long MobsKilledSeen;

	private readonly Dictionary<uint, LootEntry> _loot = new Dictionary<uint, LootEntry>();

	private readonly Dictionary<string, PlayerClass> _lootClasses = new Dictionary<string, PlayerClass>(StringComparer.Ordinal);

	private readonly Dictionary<uint, (uint Template, long Count)> _stacks = new Dictionary<uint, (uint, long)>();

	private readonly HashSet<uint> _liveInventory = new HashSet<uint>();

	private long _lootVersion;

	private long _lootRowsVersion = -1L;

	private string _lootRowsMe = "";

	private IReadOnlyList<LootRow> _lootRows = Array.Empty<LootRow>();

	public long LootPickupsSeen;

	public long LootOthersSeen;

	public long LootMissingBaselinesSeen;

	private readonly List<RollSession> _rolls = new List<RollSession>();

	private (RollSession Session, uint Player)? _lastRoll;

	public long RollsSeen;

	public long RollSessionsSeen;

	public long RollWinnersSeen;

	public long RollAllPassedSeen;

	private const long ProcAdjacency = 2L;

	public Func<bool>? WantKillReports;

	public readonly List<RankingKill> KillReports = new List<RankingKill>();

	private static readonly List<SkillRow> EmptySkills = new List<SkillRow>();

	private const int FrozenSkillDepth = 30;

	private const int TimelineDepth = 500;

#if !PUBLIC_RELEASE
	private SessionPacketRecorder? _packetRecorder;

	public void AttachPacketRecorder(SessionPacketRecorder? recorder)
	{
		_packetRecorder = recorder;
		if (recorder != null)
		{
			recorder.SetCurrentSession(_session.Guid);
		}
	}
#endif

	private static string ProcsActorName => MeterMeasure.Text("Procs");

	public int SnapshotIntervalMs { get; init; } = MeterDefaults.Int("engine.SnapshotIntervalMs");

	public MeterSnapshot Snapshot => Volatile.Read(in _snapshot);

	public OriginV46Parser Parser => _parser;

	public uint CurrentClientPid => (_source as SharedMemorySource)?.TargetPid ?? 0;

	public byte SelfGodstoneMask
	{
		get
		{
			if (_entities.SelfId == 0)
			{
				return 0;
			}
			return _entities.Get(_entities.SelfId)?.GodstoneMask ?? 0;
		}
	}

	public bool SourceExhausted { get; private set; }

	public bool AggregatorDone => Volatile.Read(in _aggregatorDone) == 1;

	public event Action<BossAttemptDecision>? BossAttemptDecided;

	public event Action<CapturePacketWarning>? CapturePacketWarned;

	public event Action<Notification>? Notified;

	public event Action<RankingKill>? BossKilled;

	public event Action<SavedSessionRecord>? SessionSaved;

	public event Action<uint, uint, uint, uint, int, bool, bool>? WorldEntered;

	public event Action<string, IReadOnlyList<InstanceEnemy>>? InstanceEnemiesChanged;

	private readonly Dictionary<uint, InstanceEnemy> _instanceEnemies = new Dictionary<uint, InstanceEnemy>();

	public void SetAutoNewSessionOnMapChange(bool enabled)
	{
		_opt.AutoNewSessionOnMapChange = enabled;
	}

	public void SetIgnoreDamageItems(bool enabled)
	{
		_opt.IgnoreDamageItems = enabled;
	}

	private volatile int _selectedBattle;

	private volatile int _selectedBossEncounter;

	private volatile bool _bossAutoLocked;

	private volatile int _bossAutoLockDismissedIndex;

	public void SelectBattle(int battleIndex)
	{
		int prevBoss = _selectedBossEncounter;
		if (prevBoss > 0)
		{
			_bossAutoLockDismissedIndex = prevBoss;
		}
		_selectedBattle = Math.Max(0, battleIndex);
		_selectedBossEncounter = 0;
		_bossAutoLocked = false;
	}

	public void SelectBossEncounter(int encounterIndex)
	{
		int idx = Math.Max(0, encounterIndex);
		if (idx == 0 && _selectedBossEncounter > 0)
		{
			_bossAutoLockDismissedIndex = _selectedBossEncounter;
		}
		else if (idx > 0)
		{
			_bossAutoLockDismissedIndex = 0;
		}
		_selectedBossEncounter = idx;
		_bossAutoLocked = false;
		_selectedBattle = 0;
	}

	public Task<MeterSnapshot> CaptureSnapshotForCopyAsync(int battleIndex, int bossEncounterIndex)
	{
		if (Volatile.Read(in _aggregatorDone) == 1)
		{
			return Task.FromResult(BuildSnapshotForFilter(Now(), battleIndex, bossEncounterIndex));
		}
		CopySnapshotRequest req = new CopySnapshotRequest
		{
			Battle = Math.Max(0, battleIndex),
			Boss = Math.Max(0, bossEncounterIndex)
		};
		CopySnapshotRequest? prev = Interlocked.Exchange(ref _pendingCopySnap, req);
		prev?.Tcs.TrySetResult(_snapshot);
		return req.Tcs.Task;
	}

	private MeterSnapshot BuildSnapshotForFilter(long now, int battleIndex, int bossEncounterIndex)
	{
		int prevSel = _selection;
		int prevBattle = _selectedBattle;
		int prevBoss = _selectedBossEncounter;
		_selection = -1;
		_selectedBattle = Math.Max(0, battleIndex);
		_selectedBossEncounter = Math.Max(0, bossEncounterIndex);
		try
		{
			return BuildSnapshot(now);
		}
		finally
		{
			_selection = prevSel;
			_selectedBattle = prevBattle;
			_selectedBossEncounter = prevBoss;
		}
	}

	public void SetPvpSessionsOnly(bool enabled)
	{
		_opt.PvpSessionsOnly = enabled;
	}

	public void SetSaveInstanceSessionsOnly(bool enabled)
	{
		_opt.SaveInstanceSessionsOnly = enabled;
	}

	public void SetApMultiplier(double multiplier)
	{
		_opt.ApMultiplier = PvpOutcomeDetector.ClampMultiplier(multiplier);
	}

	private static readonly string[] IgnoredDamageItemNames = new string[5]
	{
		"Annihilation Marble",
		"Aetheric Bombardment",
		"Wide Area Bombardment",
		"Explosive Bead",
		"Aetheric Cannon Level"
	};

	private static readonly HashSet<ushort> KnownIgnoredDamageItemSkills = new HashSet<ushort>
	{
		3455, 3456, 3457, 9835, 10383, 10600, 10624, 10796, 10803, 10980,
		21406, 21407, 21420, 21439, 21452, 21453
	};

	private readonly Dictionary<ushort, bool> _ignoredDamageSkillCache = new Dictionary<ushort, bool>();

	private bool IsIgnoredDamageItem(ushort skillId, int damage)
	{
		if (!_opt.IgnoreDamageItems)
		{
			return false;
		}
		if (damage > 100000)
		{
			return true;
		}
		if (skillId == 0)
		{
			return false;
		}
		if (KnownIgnoredDamageItemSkills.Contains(skillId))
		{
			return true;
		}
		if (_ignoredDamageSkillCache.TryGetValue(skillId, out bool cached))
		{
			return cached;
		}
		bool ignored = false;
		string? name = _names?.ResolveSkill(skillId);
		if (!string.IsNullOrEmpty(name))
		{
			for (int i = 0; i < IgnoredDamageItemNames.Length; i++)
			{
				if (name.IndexOf(IgnoredDamageItemNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
				{
					ignored = true;
					break;
				}
			}
		}
		_ignoredDamageSkillCache[skillId] = ignored;
		return ignored;
	}

	private Encounter? FindEncounter(uint targetId, long timeMs)
	{
		if (_live.TryGetValue(targetId, out Encounter value))
		{
			return value;
		}
		if (!_retiredBossPhases.TryGetValue(targetId, out (Encounter, long) value2) || timeMs > value2.Item2 || value2.Item1.Closed)
		{
			return null;
		}
		return value2.Item1;
	}

	private void ApplyDamage(long timeMs, uint sourceId, uint targetId, int damage, ushort skillId, AttackStatus status)
	{
		if (IsIgnoredDamageItem(skillId, damage))
		{
			return;
		}
		_entities.Touch(sourceId, timeMs);
		if (targetId != 0)
		{
			_entities.Touch(targetId, timeMs);
		}
		if ((status & (AttackStatus.Estimated | AttackStatus.Shared | AttackStatus.Unassigned)) == 0 && IsRealPlayerActor(sourceId))
		{
			NotePlayerAliveAction(sourceId, timeMs);
		}
		uint num = (_opt.AttributeSummonsToOwner ? _entities.ResolveOwner(sourceId) : sourceId);
		Entity? attackerEnt = _entities.Get(num);
		if (!_opt.IncludeNpcAttackers)
		{
			if (attackerEnt != null && attackerEnt.Kind == EntityKind.Npc)
			{
				return;
			}
		}
		if (damage > 0 && attackerEnt != null && attackerEnt.Kind == EntityKind.Npc && attackerEnt.OwnerId == 0 && !attackerEnt.LooksLikePet)
		{
			INameResolver? names = _names;
			if (names != null && names.IsSummonedName(attackerEnt.Name))
			{
				attackerEnt.LooksLikePet = true;
			}
		}
		bool attackerIsHostileNpc = attackerEnt != null && attackerEnt.Kind == EntityKind.Npc && attackerEnt.OwnerId == 0u && !attackerEnt.LooksLikePet;
		if (_session.IsDuelSession)
		{
			uint selfId = _entities.SelfId;
			uint resolvedTarget = (_opt.AttributeSummonsToOwner && targetId != 0u) ? _entities.ResolveOwner(targetId) : targetId;
			bool involvesSelf = selfId != 0u && (num == selfId || resolvedTarget == selfId);
			bool involvesOpp = _duelOpponentId != 0u && (num == _duelOpponentId || resolvedTarget == _duelOpponentId);
			if (!involvesSelf && !involvesOpp)
			{
				return;
			}
			if (_inActiveDuel)
			{
				if (_duelOpponentId != 0u && selfId != 0u)
				{
					bool srcIsDuel = num == selfId || num == _duelOpponentId;
					bool tgtIsDuel = resolvedTarget == selfId || resolvedTarget == _duelOpponentId;
					if (!srcIsDuel || !tgtIsDuel)
					{
						return;
					}
				}
			}
			else
			{
				// Between rematches: never end the duel session on self-damage / HP-cost buffs
				// (e.g. Gladiator skill 287), fall/unattributed damage, or 0-damage hits.
				if (num == 0u || resolvedTarget == 0u || num == resolvedTarget || damage <= 0)
				{
					return;
				}
				// Only leave the Duel session when the player engages real combat (>3s post-duel)
				// with a different combatant (mob, dummy, or another player != duel opponent).
				if (_duelEndedMs > 0L && timeMs - _duelEndedMs > 3000L && involvesSelf && !involvesOpp)
				{
					StartNewSession(timeMs, 0L);
				}
				else
				{
					return;
				}
			}
		}
		if (attackerIsHostileNpc)
		{
			Entity? targetEnt = _entities.Get(targetId);
			if (targetEnt != null && (targetEnt.Kind == EntityKind.Summon || (targetEnt.Kind == EntityKind.Npc && (targetEnt.OwnerId != 0u || targetEnt.LooksLikePet || (_names != null && _names.IsSummonedName(targetEnt.Name))))))
			{
				return;
			}
		}
		if (attackerIsHostileNpc && IsPvp(targetId))
		{
			if (_opt.PvpSessionsOnly)
			{
				return;
			}
			Encounter? pveTakenEnc = ResolveHostileNpcTakenEncounter(num, targetId, timeMs);
			if (pveTakenEnc == null)
			{
				if (attackerEnt != null && attackerEnt.Removed && BossTemplate(num) != 0)
				{
					return;
				}
				pveTakenEnc = NewEncounter(timeMs, num, countsForBattle: false);
				_live[num] = pveTakenEnc;
			}
			if (!_opt.PlayersOnly)
			{
				pveTakenEnc.AddDamage(timeMs, num, targetId, damage, skillId, status, 0u, recordDamageTaken: true);
			}
			else
			{
				pveTakenEnc.AddDamageTaken(timeMs, num, targetId, damage, skillId, status);
				if (damage > 0 && timeMs > pveTakenEnc.LastDamageMs)
				{
					pveTakenEnc.LastDamageMs = timeMs;
				}
			}
			return;
		}
		bool countsForBattle = damage > 0L && num != targetId && (!_opt.PvpSessionsOnly || IsPvpHit(num, targetId));
		Encounter encounter = FindEncounter(targetId, timeMs);
		if (encounter == null)
		{
			Entity? entity2 = _entities.Get(targetId);
			if (entity2 != null && entity2.Removed && BossTemplate(targetId) != 0)
			{
				return;
			}
			encounter = NewEncounter(timeMs, targetId, countsForBattle);
			_live[targetId] = encounter;
		}
		else if (countsForBattle)
		{
			int bIdx = TouchBattle(timeMs);
			if (_opt.PvpSessionsOnly && !IsPvpEncounter(encounter))
			{
				encounter.BattleIndex = bIdx;
			}
		}
		uint viaSummon = 0u;
		if (num != sourceId)
		{
			uint num2 = _entities.Get(sourceId)?.TemplateId ?? 0;
			viaSummon = ((num2 != 0) ? num2 : 4294967294u);
		}
		if ((_dummyState == 1 || _dummyState == 2) && _dummyEncounter != null && num != 0 && num == _entities.SelfId)
		{
			if (_dummyState == 1 && damage > 0)
			{
				_dummyState = 2;
				_dummyStartMs = timeMs;
				_dummyEncounter.StartMs = timeMs;
				_dummyEncounter.Chart.BaseMs = timeMs;
			}
			if (_dummyState == 2)
			{
				if (timeMs - _dummyStartMs <= _dummyTargetMs)
				{
					_dummyEncounter.AddDamage(timeMs, num, targetId, damage, skillId, status, viaSummon, recordDamageTaken: false);
				}
				else
				{
					FinishDummyParse();
				}
			}
		}
		if (!encounter.Actors.ContainsKey(num))
		{
			FlushPrebuffs(encounter, num, timeMs);
		}
		Encounter? takenEnc = ResolveDamageTakenEncounter(num, targetId, timeMs, encounter);
		bool recordTakenHere = takenEnc == null || takenEnc == encounter;
		encounter.AddDamage(timeMs, num, targetId, damage, skillId, status, viaSummon, recordTakenHere);
		if (!recordTakenHere && takenEnc != null)
		{
			takenEnc.AddDamageTaken(timeMs, num, targetId, damage, skillId, status);
		}
		if (skillId == 0 && num == _entities.SelfId && encounter.TargetId == targetId && targetId != 0)
		{
			Entity entity3 = _entities.Get(targetId);
			if (entity3 != null && entity3.Kind == EntityKind.Npc)
			{
				_autoTarget = targetId;
			}
		}
		if (damage <= 0)
		{
			return;
		}
		TryAutoLockPveBoss(encounter, num, targetId, timeMs);
		Entity entity4 = _entities.Get(num);
		if (entity4 != null && entity4.Kind == EntityKind.Npc && entity4.OwnerId == 0 && !entity4.LooksLikePet)
		{
			INameResolver? names = _names;
			if (names != null && names.IsSummonedName(entity4.Name))
			{
				entity4.LooksLikePet = true;
			}
		}
	}

	private Encounter? ResolveHostileNpcTakenEncounter(uint attackerId, uint targetId, long timeMs)
	{
		if (targetId == 0)
		{
			return null;
		}
		if (attackerId != 0)
		{
			Encounter? srcEnc = FindEncounter(attackerId, timeMs);
			if (srcEnc != null && !srcEnc.Closed && !IsPvp(srcEnc.TargetId))
			{
				return srcEnc;
			}
		}
		Encounter? matched = null;
		int matches = 0;
		foreach (Encounter live in _live.Values)
		{
			if (live.Closed || timeMs - live.LastDamageMs > _opt.IdleGapMs)
			{
				continue;
			}
			Entity? liveTarget = _entities.Get(live.TargetId);
			if (liveTarget != null && liveTarget.Kind == EntityKind.Npc && live.Actors.TryGetValue(targetId, out CombatantStats? st) && (st.TotalDamage > 0 || st.Healing > 0 || st.DamageTaken > 0))
			{
				matched = live;
				matches++;
			}
		}
		if (matches == 1 && matched != null)
		{
			return matched;
		}
		if (targetId == _entities.SelfId && _autoTarget != 0 && _live.TryGetValue(_autoTarget, out Encounter? autoEnc) && !autoEnc.Closed && !IsPvp(autoEnc.TargetId) && timeMs - autoEnc.LastDamageMs <= _opt.IdleGapMs)
		{
			return autoEnc;
		}
		return null;
	}

	private Encounter? ResolveDamageTakenEncounter(uint attackerId, uint targetId, long timeMs, Encounter defaultEnc)
	{
		if (targetId == 0 || attackerId == 0 || attackerId == targetId)
		{
			return defaultEnc;
		}
		Entity? targetEnt = _entities.Get(targetId);
		bool targetIsPlayerOrPet = targetId == _entities.SelfId || targetEnt == null || targetEnt.Kind != EntityKind.Npc || targetEnt.LooksLikePet;
		if (!targetIsPlayerOrPet)
		{
			return defaultEnc;
		}
		Entity? attackerEnt = _entities.Get(attackerId);
		bool attackerIsHostileNpc = attackerEnt != null && attackerEnt.Kind == EntityKind.Npc && attackerEnt.OwnerId == 0 && !attackerEnt.LooksLikePet;
		if (attackerIsHostileNpc)
		{
			Encounter? srcEnc = FindEncounter(attackerId, timeMs);
			if (srcEnc != null && !srcEnc.Closed)
			{
				return srcEnc;
			}
			Encounter? matched = null;
			int matches = 0;
			foreach (Encounter live in _live.Values)
			{
				if (live.Closed || live == defaultEnc || timeMs - live.LastDamageMs > _opt.IdleGapMs)
				{
					continue;
				}
				Entity? liveTarget = _entities.Get(live.TargetId);
				if (liveTarget != null && liveTarget.Kind == EntityKind.Npc && live.Actors.TryGetValue(targetId, out CombatantStats? st) && (st.TotalDamage > 0 || st.Healing > 0 || st.DamageTaken > 0))
				{
					matched = live;
					matches++;
				}
			}
			if (matches == 1 && matched != null)
			{
				return matched;
			}
			if (targetId == _entities.SelfId && _autoTarget != 0 && _live.TryGetValue(_autoTarget, out Encounter? autoEnc) && !autoEnc.Closed && timeMs - autoEnc.LastDamageMs <= _opt.IdleGapMs)
			{
				return autoEnc;
			}
			return defaultEnc;
		}
		if (attackerId != _entities.SelfId)
		{
			Encounter? srcEnc = FindEncounter(attackerId, timeMs);
			if (srcEnc != null && !srcEnc.Closed && timeMs - srcEnc.LastDamageMs <= _opt.IdleGapMs && srcEnc.Actors.TryGetValue(targetId, out CombatantStats? st) && (st.TotalDamage > 0 || st.Healing > 0))
			{
				return srcEnc;
			}
		}
		return defaultEnc;
	}

	private IReadOnlyList<UnresolvedSkill> BuildUnresolved()
	{
		if (_unresolved.Count == 0)
		{
			return Array.Empty<UnresolvedSkill>();
		}
		List<UnresolvedSkill> list = new List<UnresolvedSkill>(_unresolved.Count);
		foreach (var (num2, tuple2) in _unresolved)
		{
			list.Add(new UnresolvedSkill(num2, _names?.ResolveSkill(num2) ?? MeterMeasure.Format("SkillFallback", num2), tuple2.Item1, tuple2.Item2));
		}
		list.Sort((UnresolvedSkill a, UnresolvedSkill b) => b.Damage.CompareTo(a.Damage));
		return list;
	}

	private void NoteCast(uint caster, ushort skill, uint target, long t)
	{
		if (caster == 0 || skill == 0 || ObjectId.LooksLikeNpc(caster))
		{
			return;
		}
		Encounter value = null;
		if (target != 0 && ObjectId.LooksLikeNpc(target))
		{
			_live.TryGetValue(target, out value);
		}
		else
		{
			if (caster == _entities.SelfId && _autoTarget != 0)
			{
				_live.TryGetValue(_autoTarget, out value);
			}
			if (value == null)
			{
				value = MostRecentLive();
			}
		}
		if (value != null && !value.Closed)
		{
			if (!value.Actors.ContainsKey(caster))
			{
				FlushPrebuffs(value, caster, t);
			}
			value.AddCast(t, caster, skill, target);
			return;
		}
		if (!_recentCasts.TryGetValue(caster, out List<(long, ushort, uint)> value2))
		{
			value2 = (_recentCasts[caster] = new List<(long, ushort, uint)>(16));
		}
		value2.Add((t, skill, target));
		if (value2.Count > 16)
		{
			value2.RemoveAt(0);
		}
	}

	private void FlushPrebuffs(Encounter enc, uint actor, long now)
	{
		if (!_recentCasts.TryGetValue(actor, out List<(long, ushort, uint)> value))
		{
			return;
		}
		foreach (var (num, skill, target) in value)
		{
			if (now - num <= 20000)
			{
				enc.AddCast(num, actor, skill, target);
			}
		}
		_recentCasts.Remove(actor);
	}

	private bool IsEchoedCast(List<HitRecord> log, int i)
	{
		HitRecord hitRecord = log[i];
		if ((hitRecord.Status & AttackStatus.Cast) == 0)
		{
			return false;
		}
		int num = (_names?.SkillCastMs(hitRecord.SkillId) ?? 0) + 2500;
		string text = _names?.ResolveSkill(hitRecord.SkillId);
		for (int j = i + 1; j < log.Count && log[j].OffsetMs - hitRecord.OffsetMs <= num; j++)
		{
			HitRecord hitRecord2 = log[j];
			if ((hitRecord2.Status & AttackStatus.Cast) == 0)
			{
				if (hitRecord2.SkillId == hitRecord.SkillId)
				{
					return true;
				}
				if (text != null && hitRecord2.SkillId != 0 && _names?.ResolveSkill(hitRecord2.SkillId) == text)
				{
					return true;
				}
			}
		}
		return false;
	}

	private void StampCast(ushort skill, uint target, uint caster, long t)
	{
		_castTable.Stamp(skill, target, caster, t);
	}

	private bool TryResolveCaster(ushort skill, uint target, long t, out uint caster)
	{
		return _castTable.TryResolve(skill, target, t, out caster);
	}

	private void TryAutoLockPveBoss(Encounter encounter, uint attackerId, uint targetId, long now)
	{
		if (encounter.Closed || _selection != -1 || _viewSession != 0 || _dummyState != 0)
		{
			return;
		}
		if (_opt.PvpSessionsOnly || PvpOutcomeDetector.IsPvpOutcomeMap(_currentMap))
		{
			return;
		}
		if (!IsRealPlayerActor(attackerId) || BossTemplate(targetId) == 0u)
		{
			return;
		}
		int bossIdx = encounter.Index;
		if (bossIdx <= 0 || _selectedBossEncounter == bossIdx || _bossAutoLockDismissedIndex == bossIdx)
		{
			return;
		}
		int curLocked = _selectedBossEncounter;
		if (curLocked > 0)
		{
			foreach (Encounter live in _live.Values)
			{
				if (live.Index == curLocked && !live.Closed && live.DeathMs == 0L && live.CurrentHp > 0 && (live.LastDamageMs <= 0L || now - live.LastDamageMs <= 15_000L))
				{
					return;
				}
			}
		}
		_selectedBossEncounter = bossIdx;
		_bossAutoLocked = true;
		_selectedBattle = 0;
	}

	private uint BossTemplate(uint targetId)
	{
		Entity entity = _entities.Get(targetId);
		if (entity == null || entity.Kind != EntityKind.Npc || entity.TemplateId == 0)
		{
			return 0u;
		}
		if (!(_names?.ResolveNpcGrade(entity.TemplateId) >= 3))
		{
			return 0u;
		}
		return entity.TemplateId;
	}

	private void LogBossDecision(Encounter fight, string reason, long now, uint? successor = null)
	{
		Action<BossAttemptDecision> action = BossAttemptDecided;
		if (action != null)
		{
			uint num = BossTemplate(fight.TargetId);
			if (num != 0)
			{
				action(new BossAttemptDecision(reason, fight.Index, now, num, fight.TargetId, successor, fight.BossPhaseCount, fight.DeathMs != 0));
			}
		}
	}

	private bool HoldBossPhase(Encounter fight, long now, string reason)
	{
		if (fight.TotalDamage <= 0 || BossTemplate(fight.TargetId) == 0)
		{
			return false;
		}
		if (!fight.BossPhaseExitMs.HasValue)
		{
			fight.BossPhaseExitMs = now;
			LogBossDecision(fight, reason, now);
		}
		return true;
	}

	private void PrepareBossDamage(long now, uint source, uint target, byte hp)
	{
		if (hp == 100 && _live.TryGetValue(target, out Encounter value) && value.DeathMs == 0L && value.SawBelowFull && (value.MinHp <= _opt.ResetEngageHp || value.BossPhaseCount > 1) && now - value.LastDamageMs >= _opt.ResetQuietMs && BossTemplate(target) != 0)
		{
			FinishEncounter(value, "reset_full_hp", now);
		}
		TryContinueBossPhase(now, source, target, hp);
	}

	private void TryContinueBossPhase(long now, uint source, uint target, byte hp)
	{
		if (_live.ContainsKey(target))
		{
			return;
		}
		Entity entity = _entities.Get(target);
		if (entity == null || entity.Removed)
		{
			return;
		}
		long? spawnedAtMs = entity.SpawnedAtMs;
		if (!spawnedAtMs.HasValue)
		{
			return;
		}
		long valueOrDefault = spawnedAtMs.GetValueOrDefault();
		uint num = BossTemplate(target);
		if (num == 0)
		{
			return;
		}
		uint num2 = (_opt.AttributeSummonsToOwner ? _entities.ResolveOwner(source) : source);
		if (num2 != _entities.SelfId)
		{
			entity = _entities.Get(num2);
			if (entity == null || entity.Kind != EntityKind.Player)
			{
				return;
			}
		}
		Encounter encounter = null;
		foreach (Encounter value2 in _live.Values)
		{
			spawnedAtMs = value2.BossPhaseExitMs;
			if (!spawnedAtMs.HasValue)
			{
				continue;
			}
			long valueOrDefault2 = spawnedAtMs.GetValueOrDefault();
			if (now < valueOrDefault2 || now - valueOrDefault2 > _opt.BossPhaseWindowMs || valueOrDefault < valueOrDefault2 - _opt.DeathGraceMs || valueOrDefault > now || value2.MinHp > _opt.ResetEngageHp || BossTemplate(value2.TargetId) != num || !value2.Actors.TryGetValue(num2, out CombatantStats value) || value.TotalDamage <= 0)
			{
				continue;
			}
			bool flag = value2.DeathMs != 0;
			if (flag)
			{
				Entity? entity2 = _entities.Get(value2.TargetId);
				bool flag2 = entity2 == null || !entity2.Removed;
				if (!flag2)
				{
					bool flag3 = ((hp >= 95 || hp == 0) ? true : false);
					flag2 = flag3;
				}
				flag = flag2;
			}
			if (!flag)
			{
				if (encounter != null)
				{
					LogBossDecision(encounter, "ambiguous_successor", now, target);
					return;
				}
				encounter = value2;
			}
		}
		if (encounter != null)
		{
			uint targetId = encounter.TargetId;
			encounter.BossPhaseCount++;
			LogBossDecision(encounter, "phase_joined", now, target);
			_live.Remove(targetId);
			_retiredBossPhases[targetId] = (encounter, now + _opt.DeathGraceMs);
			encounter.TargetId = target;
			encounter.BossPhaseExitMs = null;
			encounter.DeathMs = 0L;
			encounter.SawBelowFull = false;
			encounter.MinHp = 100;
			encounter.RearmStart = false;
			encounter.Rearmed = false;
			_live.Add(target, encounter);
			if (_autoTarget == targetId)
			{
				_autoTarget = target;
			}
			NoteIncomingCapture(encounter, target, _detachedDamageTargets.Remove(target) ? CaptureFault.DetachedDamage : CaptureFault.None);
		}
	}

	private readonly Dictionary<uint, (uint CasterId, string CasterName, long TimeMs, bool Completed)> _pendingResByTarget = new Dictionary<uint, (uint, string, long, bool)>(16);

	private readonly List<(uint CasterId, string CasterName, byte CasterRace, bool CasterFriendly, long TimeMs, bool Completed)> _pendingAreaRes = new List<(uint, string, byte, bool, long, bool)>(8);

	private readonly Dictionary<uint, (uint CasterId, string CasterName, long TimeMs)> _handOfReincarnation = new Dictionary<uint, (uint, string, long)>(16);

	private static bool IsSingleTargetResSkill(ushort skillId)
	{
		return skillId is 972 or 973 or 974 or 990 or 8301 // Light of Resurrection I-IV
			or 3110 // Rising Song I (Songweaver)
			or 2768 // Restoration Sacrifice I (Templar)
			or 9912 or 9913 or 10801 or 10802 // Resurrection Stone / Item
			or 9870 or 9871; // Resurrection Scroll
	}

	private static bool IsAreaResSkill(ushort skillId)
	{
		return skillId is 1051 or 2139 // Grace of Resurrection I-II
			or 1057 or 1128 or 19614 // Resurrection Loci I-II
			or 3111 // Cherubim Call I (Songweaver)
			or 21097 or 21098 or 21099; // Tombstone Energy
	}

	private static bool IsPreResBuffSkill(ushort skillId)
	{
		return skillId is 1041 or 2130 or 2137 or 2153; // Hand of Reincarnation I-IV
	}

	private void NoteResurrectionCast(uint casterId, uint targetId, ushort skillId, long timeMs, bool completed)
	{
		if (casterId == 0u || skillId == 0 || !IsRealPlayerActor(casterId))
		{
			return;
		}
		bool single = IsSingleTargetResSkill(skillId);
		bool area = IsAreaResSkill(skillId);
		bool preBuff = IsPreResBuffSkill(skillId);
		if (!single && !area && !preBuff)
		{
			return;
		}
		string casterName = _entities.Display(casterId);
		if (string.IsNullOrWhiteSpace(casterName) || casterName == "Unnamed")
		{
			return;
		}
		if (preBuff)
		{
			if (targetId != 0u && targetId != casterId)
			{
				_handOfReincarnation[targetId] = (casterId, casterName, timeMs);
			}
			return;
		}
		if (targetId != 0u && targetId != casterId)
		{
			if (!_pendingResByTarget.TryGetValue(targetId, out var prev) || completed || !prev.Completed || timeMs - prev.TimeMs > 8000L)
			{
				_pendingResByTarget[targetId] = (casterId, casterName, timeMs, completed);
			}
		}
		if (area)
		{
			Entity? ce = _entities.Get(casterId);
			byte cRace = ce?.Race ?? byte.MaxValue;
			bool cFriendly = casterId == _entities.SelfId || _group.Contains(casterId) || _alliance.Contains(casterId);
			_pendingAreaRes.Add((casterId, casterName, cRace, cFriendly, timeMs, completed));
			if (_pendingAreaRes.Count > 16)
			{
				_pendingAreaRes.RemoveAt(0);
			}
		}
	}

	private string ResolveResurrector(uint victimId, bool victimFriendly, byte victimRace, long now)
	{
		const long ResWindowMs = 65000L;
		if (_pendingResByTarget.TryGetValue(victimId, out var direct))
		{
			if (now - direct.TimeMs <= ResWindowMs && direct.CasterId != victimId)
			{
				_pendingResByTarget.Remove(victimId);
				return direct.CasterName;
			}
			_pendingResByTarget.Remove(victimId);
		}
		string bestArea = "";
		bool bestAreaCompleted = false;
		long bestAreaTime = long.MinValue;
		for (int i = _pendingAreaRes.Count - 1; i >= 0; i--)
		{
			var a = _pendingAreaRes[i];
			if (now - a.TimeMs > ResWindowMs)
			{
				_pendingAreaRes.RemoveAt(i);
				continue;
			}
			if (a.CasterId == victimId)
			{
				continue;
			}
			bool sameTeam = (a.CasterFriendly == victimFriendly)
				|| (victimRace <= 1 && a.CasterRace <= 1 && a.CasterRace == victimRace);
			if (!sameTeam)
			{
				continue;
			}
			if ((a.Completed && !bestAreaCompleted) || (a.Completed == bestAreaCompleted && a.TimeMs > bestAreaTime))
			{
				bestArea = a.CasterName;
				bestAreaCompleted = a.Completed;
				bestAreaTime = a.TimeMs;
			}
		}
		if (!string.IsNullOrEmpty(bestArea))
		{
			return bestArea;
		}
		if (_handOfReincarnation.TryGetValue(victimId, out var hand))
		{
			_handOfReincarnation.Remove(victimId);
			if (now - hand.TimeMs <= 600000L && hand.CasterId != victimId)
			{
				return hand.CasterName;
			}
		}
		return "";
	}

	private void RetractDeathAcrossCharts(uint id, long prevDeathMs)
	{
		_session.Totals.Chart.RetractRecentDeath(id, prevDeathMs);
		_session.PvpTotals.Chart.RetractRecentDeath(id, prevDeathMs);
		foreach (Encounter liveEnc in _live.Values)
		{
			if (!liveEnc.Closed)
			{
				liveEnc.Chart.RetractRecentDeath(id, prevDeathMs);
			}
		}
	}

	private void NotePlayerAliveAction(uint id, long now)
	{
		Entity? entity = _entities.Get(id);
		if (entity == null || entity.Kind != EntityKind.Player || !entity.ObservedDeathMs.HasValue)
		{
			return;
		}
		long prevDeathMs = entity.ObservedDeathMs.Value;
		// A dead player cannot auto-attack, cast skills, or directly heal.
		// If they act within 4s of a 0% HP packet, that 0% HP was a client/status glitch — retract it!
		if (now - prevDeathMs < 4000L)
		{
			entity.ObservedDeathMs = null;
			RetractDeathAcrossCharts(id, prevDeathMs);
		}
	}

	private void ObservePlayerHealth(uint id, byte hp, long now)
	{
		Entity entity = _entities.Get(id);
		if (entity == null || entity.Kind != EntityKind.Player)
		{
			return;
		}
		if (hp != 0 && _confirmedDeathMs.TryGetValue(id, out long cMs) && now >= cMs && now - cMs <= 500L)
		{
			return;
		}
		bool wasDead = entity.ObservedDeathMs.HasValue;
		long prevDeathMs = entity.ObservedDeathMs ?? 0L;
		entity.ObservedDeathMs = ((hp == 0) ? new long?(entity.ObservedDeathMs ?? now) : ((long?)null));
		uint selfId = _entities.SelfId;
		bool isFriendlyPlayer = id == selfId || _group.Contains(id) || _alliance.Contains(id);
		string resolvedResurrector = "";
		if (hp != 0 && wasDead)
		{
			resolvedResurrector = ResolveResurrector(id, isFriendlyPlayer, entity.Race, now);
			long deadSpanMs = now - prevDeathMs;
			bool confirmedBySysMsg = _confirmedDeathMs.TryGetValue(id, out long confMs) && Math.Abs(prevDeathMs - confMs) <= 2000L;
			if (!confirmedBySysMsg && (deadSpanMs < 1500L || (string.IsNullOrEmpty(resolvedResurrector) && deadSpanMs < 2500L)))
			{
				// Impossible in Aion to die and be resurrected in <1.5s (or <2.5s with no res cast):
				// retract the glitchy 0% HP death & sample.
				RetractDeathAcrossCharts(id, prevDeathMs);
				wasDead = false;
			}
		}
		if (hp <= 100)
		{
			_session.Totals.Chart.AddPlayerHp(now, id, hp);
			_session.PvpTotals.Chart.AddPlayerHp(now, id, hp);
			foreach (Encounter liveEnc in _live.Values)
			{
				if (!liveEnc.Closed && (liveEnc.Actors.ContainsKey(id) || liveEnc.TargetId == id || isFriendlyPlayer))
				{
					liveEnc.Chart.AddPlayerHp(now, id, hp);
				}
			}
		}
		if (hp != 0)
		{
			if (wasDead)
			{
				string resName = _entities.Display(id);
				_session.Totals.Chart.AddResurrection(now, id, resName, entity.Class, isFriendlyPlayer, resolvedResurrector);
				_session.PvpTotals.Chart.AddResurrection(now, id, resName, entity.Class, isFriendlyPlayer, resolvedResurrector);
				foreach (Encounter liveEnc in _live.Values)
				{
					bool recentCombat = liveEnc.LastDamageMs == 0L || now - liveEnc.LastDamageMs <= 20000L;
					if (!liveEnc.Closed && recentCombat && (liveEnc.Actors.ContainsKey(id) || liveEnc.TargetId == id || isFriendlyPlayer))
					{
						liveEnc.Chart.AddResurrection(now, id, resName, entity.Class, isFriendlyPlayer, resolvedResurrector);
					}
				}
			}
			return;
		}
		if (!wasDead)
		{
			FlushTargetCc(id, now);
			string deadName = _entities.Display(id);
			_session.Totals.Chart.AddDeath(now, id, deadName, entity.Class, "", isFriendlyPlayer);
			_session.PvpTotals.Chart.AddDeath(now, id, deadName, entity.Class, "", isFriendlyPlayer);
			foreach (Encounter liveEnc in _live.Values)
			{
				bool activeCombat = liveEnc.LastDamageMs == 0L || now - liveEnc.LastDamageMs <= 4000L;
				if (!liveEnc.Closed && activeCombat && (liveEnc.Actors.ContainsKey(id) || liveEnc.TargetId == id || isFriendlyPlayer))
				{
					liveEnc.Chart.AddDeath(now, id, deadName, entity.Class, "", isFriendlyPlayer);
				}
			}
		}
		Entity? entity2 = _entities.Get(selfId);
		if (entity2 == null || !entity2.ObservedDeathMs.HasValue)
		{
			return;
		}
		List<Encounter> list = null;
		foreach (Encounter value in _live.Values)
		{
			long start = value.StartMs;
			if (value.DeathMs == 0L && BossTemplate(value.TargetId) != 0 && IsDead(selfId, start) && value.Actors.ContainsKey(selfId) && _group.All((uint member) => IsDead(member, start)) && _alliance.All((uint member) => IsDead(member, start)) && !value.Actors.Values.Any((CombatantStats actor) =>
			{
				if ((actor.TotalDamage > 0 || actor.Healing > 0) && actor.Id != 4294901761u)
				{
					Entity entity3 = _entities.Get(actor.Id);
					if (entity3 != null && entity3.Kind == EntityKind.Player)
					{
						return !IsDead(actor.Id, start);
					}
				}
				return false;
			}))
			{
				(list ?? (list = new List<Encounter>())).Add(value);
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (Encounter item in list)
		{
			FinishEncounter(item, "group_wipe", now);
		}
		bool IsDead(uint member, long since)
		{
			Entity? entity3 = _entities.Get(member);
			if (entity3 == null)
			{
				return false;
			}
			return entity3.ObservedDeathMs >= since;
		}
	}

	private void FinishEncounter(Encounter fight, string reason, long now)
	{
		LogBossDecision(fight, reason, now);
		CloseEncounter(fight);
	}

	private void QueueCapture(IReadOnlyList<CombatEvent> events, ulong session, long timeMs, CaptureFault faults, long? incompleteSinceMs = null, int? faultOpcode = null, PacketReadFailure? failure = null)
	{
		long packetSequence = ++_queuedPacketSequence;
		long incompleteSinceMs2 = incompleteSinceMs ?? timeMs;
		if (events.Count == 0)
		{
			if ((faults & (CaptureFault.SourceLoss | CaptureFault.QueueLoss)) == 0)
			{
				if ((object)failure == null)
				{
					return;
				}
				uint[] targetIds = failure.TargetIds;
				if (targetIds == null || targetIds.Length <= 0)
				{
					return;
				}
			}
			_chan.Writer.TryWrite(new QueuedEvent(default, session, ++_queuedSequence, packetSequence, timeMs, incompleteSinceMs2, faults, faultOpcode, failure, HasEvent: false));
		}
		else
		{
			for (int i = 0; i < events.Count; i++)
			{
				_chan.Writer.TryWrite(new QueuedEvent(events[i], session, ++_queuedSequence, packetSequence, timeMs, incompleteSinceMs2, faults, faultOpcode, failure, HasEvent: true));
			}
		}
	}

	private void WarnAboutPacket(int opcode, CaptureFault faults, PacketReadFailure failure, int captured, int declared)
	{
		if (CapturePacketWarned != null)
		{
			CaptureFault item = faults & ~(CaptureFault.SourceLoss | CaptureFault.QueueLoss);
			(int, CaptureFault, string, bool) key = (opcode, item, failure.Stage, failure.TargetIds.Length != 0);
			long num = _captureWarningCounts.GetValueOrDefault(key) + 1;
			_captureWarningCounts[key] = num;
			if ((num & (num - 1)) == 0L)
			{
				CapturePacketWarned?.Invoke(new CapturePacketWarning(Op.Name(opcode), item.ToString(), failure.Stage, failure.Offset, captured, declared, failure.SkillId, Array.AsReadOnly(failure.TargetIds), num));
			}
		}
	}

	private void ApplyQueued(QueuedEvent queued)
	{
		bool flag = queued.Sequence != _appliedSequence + 1;
		_appliedSequence = queued.Sequence;
		if (flag)
		{
			MarkStreamLoss(_appliedPacketTime, (queued.SessionId == _sessionId) ? queued.PacketTimeMs : long.MaxValue, CaptureFault.QueueLoss);
			_damagedPacketSequence = queued.PacketSequence;
		}
		PrepareEventSession(queued.SessionId, queued.PacketTimeMs);
		_appliedPacketTime = queued.PacketTimeMs;
		_activePacketSequence = queued.PacketSequence;
		_packetCaptureFaults = queued.Faults;
		if (queued.PacketSequence == _damagedPacketSequence)
		{
			_packetCaptureFaults |= CaptureFault.QueueLoss;
		}
		_packetFaultOpcode = queued.FaultOpcode;
		_packetFailure = queued.Failure;
		try
		{
			CaptureFault captureFault = _packetCaptureFaults & (CaptureFault.SourceLoss | CaptureFault.QueueLoss);
			if (captureFault != CaptureFault.None)
			{
				MarkStreamLoss(queued.IncompleteSinceMs, queued.PacketTimeMs, captureFault);
			}
			PacketReadFailure packetFailure = _packetFailure;
			if ((object)packetFailure != null)
			{
				uint[] targetIds = packetFailure.TargetIds;
				foreach (uint targetId in targetIds)
				{
					Encounter encounter = FindEncounter(targetId, queued.PacketTimeMs);
					if (encounter != null && OverlapsCapture(encounter, queued.PacketTimeMs, queued.PacketTimeMs))
					{
						NotePacketFault(encounter);
					}
				}
			}
			if (queued.HasEvent)
			{
				ApplyForSession(queued.Event, queued.SessionId);
			}
		}
		finally
		{
			_packetCaptureFaults = CaptureFault.None;
			_packetFaultOpcode = null;
			_packetFailure = null;
		}
	}

	private void MarkStreamLoss(long fromMs, long toMs, CaptureFault faults)
	{
		foreach (Encounter value in _live.Values)
		{
			if (OverlapsCapture(value, fromMs, toMs))
			{
				value.NoteCaptureFault(faults);
			}
		}
	}

	private bool OverlapsCapture(Encounter encounter, long fromMs, long toMs)
	{
		if (!encounter.Closed && encounter.StartMs <= toMs)
		{
			if (encounter.DeathMs != 0L)
			{
				return fromMs - Math.Max(encounter.LastDamageMs, encounter.DeathMs) <= _opt.DeathGraceMs;
			}
			return true;
		}
		return false;
	}

	private void NoteIncomingCapture(Encounter encounter, uint target, CaptureFault extra)
	{
		encounter.NoteCaptureFault((_packetCaptureFaults & (CaptureFault.SourceLoss | CaptureFault.QueueLoss)) | extra);
		PacketReadFailure? packetFailure = _packetFailure;
		if ((object)packetFailure != null && packetFailure.TargetIds.Contains(target))
		{
			NotePacketFault(encounter);
		}
	}

	private void NotePacketFault(Encounter encounter)
	{
		int? packetFaultOpcode = _packetFaultOpcode;
		if (packetFaultOpcode.HasValue)
		{
			int valueOrDefault = packetFaultOpcode.GetValueOrDefault();
			encounter.NotePacketFault(_activePacketSequence, _packetCaptureFaults & ~(CaptureFault.SourceLoss | CaptureFault.QueueLoss), valueOrDefault);
		}
	}

	private void PrepareEventSession(ulong session, long timeMs)
	{
		if (_resetRequested)
		{
			DoReset();
			_resetRequested = false;
		}
		if (_dropResetRequested)
		{
			DoResetDrop();
			_dropResetRequested = false;
		}
		if (session != _sessionId)
		{
			_sessionId = session;
			HardResetIdentities(timeMs);
		}
	}

	public void SetSkillFocus(uint actorId)
	{
		_skillFocus = actorId;
		if (Volatile.Read(in _aggregatorDone) == 1)
		{
			Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
		}
	}

	public void SelectFight(int key)
	{
		_selection = key;
		if (Volatile.Read(in _aggregatorDone) == 1)
		{
			Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
		}
	}

	public void SelectSession(int index)
	{
		if (index == 0 && _viewSession == 0 && _selectedBossEncounter > 0)
		{
			_bossAutoLockDismissedIndex = _selectedBossEncounter;
			_selectedBossEncounter = 0;
		}
		else if (index != _viewSession)
		{
			_selectedBossEncounter = 0;
			_selectedBattle = 0;
			_bossAutoLockDismissedIndex = 0;
		}
		_viewSession = index;
		_selection = -1;
		if (Volatile.Read(in _aggregatorDone) == 1)
		{
			Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
		}
	}

	private Session Viewed()
	{
		int viewSession = _viewSession;
		if (viewSession != 0)
		{
			foreach (Session session in _sessions)
			{
				if (session.Index == viewSession)
				{
					return session;
				}
			}
		}
		return _session;
	}

	private IEnumerable<Encounter> ViewedFights()
	{
		Session sess = Viewed();
		if (sess == _session)
		{
			foreach (Encounter value in _live.Values)
			{
				yield return value;
			}
		}
		foreach (Encounter fight in sess.Fights)
		{
			yield return fight;
		}
	}

	private static ulong DotCritKey(ushort skill, uint target)
	{
		return ((ulong)skill << 32) | target;
	}

	public MeterEngine(IPacketSource source, MeterOptions? options = null, INameResolver? names = null)
	{
		_source = source;
		_opt = options ?? new MeterOptions();
		_castTable = new CastAttribution(_opt.DotWindowMs);
		_names = names;
		_entities = new EntityRegistry(names);
		_chan = (_source.IsRealTime ? Channel.CreateBounded(new BoundedChannelOptions(65536)
		{
			SingleReader = true,
			SingleWriter = true,
			FullMode = BoundedChannelFullMode.DropOldest
		}, (QueuedEvent _) =>
		{
			Interlocked.Increment(ref _channelDrops);
		}) : Channel.CreateUnbounded<QueuedEvent>(new UnboundedChannelOptions
		{
			SingleReader = true,
			SingleWriter = true
		}));
	}

	public void Start()
	{
		_reader = new Thread(ReaderLoop)
		{
			IsBackground = true,
			Name = "AionDps.Reader"
		};
		_aggregator = new Thread(AggregatorLoop)
		{
			IsBackground = true,
			Name = "AionDps.Aggregator"
		};
		_reader.Start();
		_aggregator.Start();
	}

	public void Reset()
	{
		_resetRequested = true;
	}

	public void SplitEncounter()
	{
		_splitRequested = true;
	}

	public void NewSession()
	{
		_newSessionRequested = true;
	}

	public void StartTrainingDummy(int durationSeconds)
	{
		int sec = Math.Clamp(durationSeconds, 10, 3600);
		Interlocked.Exchange(ref _dummyCommand, sec);
	}

	public void StopTrainingDummy()
	{
		Interlocked.Exchange(ref _dummyCommand, -1);
	}

	public void SetTargetFilter(uint targetId)
	{
		_targetFilter = targetId;
	}

	public void SelectClient(uint pid)
	{
		(_source as SharedMemorySource)?.SetTarget(pid);
	}

	private void FinalizeEffects(uint effected, HashSet<(uint, ushort)> cur, Dictionary<(uint, ushort), int>? remMap, long t)
	{
		_effects.TryGetValue(effected, out HashSet<(uint, ushort)>? prevEffects);
		if (prevEffects != null)
		{
			foreach (var item in prevEffects)
			{
				if (item.Item1 == _entities.SelfId && !cur.Contains(item))
				{
					LogSelfEffect(effected, item.Item2, 0, ended: true, t);
				}
			}
		}
		Entity? effEnt = _entities.Get(effected);
		if (effEnt != null && effEnt.Kind == EntityKind.Player)
		{
			foreach (var item in cur)
			{
				if (item.Item1 != 0 && item.Item1 != effected)
				{
					continue;
				}
				if (!IsConsumableSkill(item.Item2, out string consName, out string consIcon))
				{
					continue;
				}
				int rawRem = (remMap != null && remMap.TryGetValue(item, out int r)) ? r : 0;
				long newEnd = (rawRem > 0) ? (t + rawRem) : 0L;
				bool hadPrevEnd = _lastConsumableEnd.TryGetValue((effected, item.Item2), out long prevEnd);
				if (newEnd > 0 && (!hadPrevEnd || newEnd > prevEnd))
				{
					_lastConsumableEnd[(effected, item.Item2)] = newEnd;
				}
				bool isNew = prevEffects != null
					&& !prevEffects.Contains(item)
					&& !prevEffects.Contains((0u, item.Item2))
					&& !prevEffects.Contains((effected, item.Item2));
				if (isNew && (!hadPrevEnd || (newEnd > 0 && newEnd > prevEnd + 5000L)))
				{
					RecordPlayerItemUse(effected, t, 0u, consName, consIcon);
				}
			}
		}
		_effects[effected] = cur;
		UpdateActiveCc(effected, cur, remMap, t);
	}

	private uint ResolveCcOwner(uint effectorId)
	{
		if (effectorId == 0)
		{
			return 0u;
		}
		Entity? ent = _entities.Get(effectorId);
		if (ent != null && ent.OwnerId != 0 && ent.OwnerId != effectorId)
		{
			return ent.OwnerId;
		}
		return effectorId;
	}

	private bool AreFriendlyForCc(uint ownerId, uint targetId)
	{
		if (ownerId == targetId)
		{
			return true;
		}
		if (IsCrossRaceBattlefield(_currentMap))
		{
			byte r1 = _entities.Get(ownerId)?.Race ?? byte.MaxValue;
			byte r2 = _entities.Get(targetId)?.Race ?? byte.MaxValue;
			if (r1 <= 1 && r2 <= 1 && r1 == r2)
			{
				return true;
			}
		}
		return false;
	}

	private Encounter? ResolveCcEncounter(uint targetId, long t)
	{
		if (targetId != 0 && _live.TryGetValue(targetId, out Encounter? direct) && !direct.Closed)
		{
			return direct;
		}
		Encounter? recent = MostRecentLive();
		if (recent != null && !recent.Closed)
		{
			return recent;
		}
		return null;
	}

	private void AdvanceTargetCcClock(uint targetId, long upToMs)
	{
		if (targetId == 0 || upToMs <= 0)
		{
			return;
		}
		List<ActiveCc>? activeList = null;
		if (_activeCc.TryGetValue(targetId, out Dictionary<(uint, ushort), ActiveCc>? map) && map.Count > 0)
		{
			activeList = new List<ActiveCc>(map.Count + 2);
			foreach (ActiveCc a in map.Values)
			{
				activeList.Add(a);
			}
		}
		for (int i = 0; i < _syntheticCc.Count; i++)
		{
			if (_syntheticCc[i].TargetId == targetId)
			{
				(activeList ??= new List<ActiveCc>(4)).Add(_syntheticCc[i]);
			}
		}
		List<PendingSpellCc>? pendingList = null;
		for (int i = 0; i < _pendingSpellCc.Count; i++)
		{
			if (_pendingSpellCc[i].TargetId == targetId)
			{
				(pendingList ??= new List<PendingSpellCc>(4)).Add(_pendingSpellCc[i]);
			}
		}
		if (activeList == null && pendingList == null)
		{
			_ccClockMs[targetId] = upToMs;
			return;
		}
		long prevClock = _ccClockMs.TryGetValue(targetId, out long c) ? c : long.MaxValue;
		long minStart = long.MaxValue;
		if (activeList != null)
		{
			foreach (ActiveCc a in activeList)
			{
				if (a.StartMs < minStart) minStart = a.StartMs;
			}
		}
		if (pendingList != null)
		{
			foreach (PendingSpellCc p in pendingList)
			{
				if (p.StartMs < minStart) minStart = p.StartMs;
			}
		}
		long cursor = (prevClock == long.MaxValue) ? minStart : prevClock;
		if (cursor >= upToMs)
		{
			return;
		}
		List<long> pts = new List<long>(8) { cursor, upToMs };
		if (activeList != null)
		{
			foreach (ActiveCc a in activeList)
			{
				if (a.StartMs > cursor && a.StartMs < upToMs) pts.Add(a.StartMs);
				if (a.ExpectedEndMs > cursor && a.ExpectedEndMs < upToMs) pts.Add(a.ExpectedEndMs);
			}
		}
		if (pendingList != null)
		{
			foreach (PendingSpellCc p in pendingList)
			{
				if (p.StartMs > cursor && p.StartMs < upToMs) pts.Add(p.StartMs);
				if (p.ExpectedEndMs > cursor && p.ExpectedEndMs < upToMs) pts.Add(p.ExpectedEndMs);
			}
		}
		pts.Sort();
		for (int i = 0; i < pts.Count - 1; i++)
		{
			long segStart = pts[i];
			long segEnd = pts[i + 1];
			long dt = segEnd - segStart;
			if (dt <= 0)
			{
				continue;
			}
			// Find the single winning CC on this segment: highest priority rank (1 > 2 > 3), and among same rank the FIRST applied (lowest StartMs)
			ActiveCc? winActive = null;
			PendingSpellCc? winPending = null;
			int winRank = int.MaxValue;
			long winStart = long.MaxValue;
			ushort winSkill = ushort.MaxValue;
			if (activeList != null)
			{
				foreach (ActiveCc a in activeList)
				{
					if (a.MissingSinceMs > 0L)
					{
						continue;
					}
					if (a.StartMs <= segStart && segStart < a.ExpectedEndMs)
					{
						int r = CcRules.PriorityRank(a.Category);
						if (r >= 0 && (r < winRank || (r == winRank && (a.StartMs < winStart || (a.StartMs == winStart && a.SkillId < winSkill)))))
						{
							winRank = r;
							winStart = a.StartMs;
							winSkill = a.SkillId;
							winActive = a;
							winPending = null;
						}
					}
				}
			}
			if (pendingList != null)
			{
				foreach (PendingSpellCc p in pendingList)
				{
					if (p.StartMs <= segStart && segStart < p.ExpectedEndMs)
					{
						int r = CcRules.PriorityRank(p.Category);
						if (r >= 0 && (r < winRank || (r == winRank && winActive == null && (p.StartMs < winStart || (p.StartMs == winStart && p.SkillId < winSkill)))))
						{
							winRank = r;
							winStart = p.StartMs;
							winSkill = p.SkillId;
							winActive = null;
							winPending = p;
						}
					}
				}
			}
			if (winActive != null)
			{
				winActive.EffectiveMs += dt;
			}
			else if (winPending != null)
			{
				winPending.EffectiveMs += dt;
			}
		}
		_ccClockMs[targetId] = upToMs;
	}

	private void UpdateActiveCc(uint effected, HashSet<(uint, ushort)> cur, Dictionary<(uint, ushort), int>? remMap, long t)
	{
		if (effected == 0 || t <= 0)
		{
			return;
		}
		AdvanceTargetCcClock(effected, t);
		HashSet<ushort> presentSkills = new HashSet<ushort>(cur.Count);
		foreach (var (_, sid) in cur)
		{
			if (sid != 0)
			{
				presentSkills.Add(sid);
			}
		}
		if (_activeCc.TryGetValue(effected, out Dictionary<(uint, ushort), ActiveCc>? existingMap))
		{
			List<(uint, ushort)>? ended = null;
			foreach (var (key, act) in existingMap)
			{
				if (!cur.Contains(key) && !presentSkills.Contains(key.Item2) && !presentSkills.Contains(act.SkillId))
				{
					if (act.MissingSinceMs == 0L)
					{
						act.MissingSinceMs = t;
						act.EffectiveAtMissingMs = act.EffectiveMs;
					}
					else if (t - act.MissingSinceMs >= 2000L)
					{
						CommitActiveCc(act, act.MissingSinceMs);
						(ended ??= new List<(uint, ushort)>(4)).Add(key);
					}
				}
			}
			if (ended != null)
			{
				foreach (var k in ended)
				{
					existingMap.Remove(k);
				}
				if (existingMap.Count == 0)
				{
					_activeCc.Remove(effected);
					existingMap = null;
				}
			}
		}
		Entity? tgtEnt = _entities.Get(effected);
		PlayerClass tgtClass = tgtEnt?.Class ?? PlayerClass.Unknown;
		EntityKind tgtKind = tgtEnt?.Kind ?? EntityKind.Unknown;
		foreach (var (effector, skillId) in cur)
		{
			if (skillId == 0)
			{
				continue;
			}
			uint resolvedEffector = effector;
			if (resolvedEffector == 0)
			{
				if (TryResolveCaster(skillId, effected, t, out uint matchedCaster) && matchedCaster != 0)
				{
					resolvedEffector = matchedCaster;
				}
				else if (_recentCasterOnTarget.TryGetValue(effected, out var recent) && t - recent.TimeMs <= 1500L)
				{
					resolvedEffector = recent.OwnerId;
				}
			}
			if (resolvedEffector == 0)
			{
				continue;
			}
			uint ownerId = ResolveCcOwner(resolvedEffector);
			if (ownerId == 0 || AreFriendlyForCc(ownerId, effected))
			{
				continue;
			}
			CcSkillInfo info = _names?.ResolveCc(skillId) ?? default;
			if (info.Category == CcCategory.None)
			{
				continue;
			}
			if (!CcRules.AppliesToTarget(info.Category, tgtClass, tgtKind))
			{
				continue;
			}
			int rawRem = (remMap != null && remMap.TryGetValue((effector, skillId), out int r)) ? r : 0;
			if (rawRem <= 0)
			{
				continue;
			}
			int clampedRem = Math.Clamp(rawRem, 200, 60000);
			long inheritedEff = CancelPendingSpellCc(effected, ownerId, info.Category, skillId, out ushort inheritedSkillId);
			ushort resolvedSkillId = (CcRules.IsGenericStatusSkill(skillId) && inheritedSkillId != 0 && !CcRules.IsGenericStatusSkill(inheritedSkillId))
				? inheritedSkillId
				: skillId;
			if (CcRules.IsGenericStatusSkill(resolvedSkillId))
			{
				bool hasParentActive = false;
				if (existingMap != null)
				{
					foreach (ActiveCc cand in existingMap.Values)
					{
						if (cand.Category == info.Category && !CcRules.IsGenericStatusSkill(cand.SkillId))
						{
							hasParentActive = true;
							break;
						}
					}
				}
				if (hasParentActive)
				{
					continue;
				}
				if (_recentNonGenericCcEnd.TryGetValue((effected, info.Category), out long lastEnd) && t - lastEnd <= 2500L)
				{
					continue;
				}
			}
			ActiveCc? active = null;
			if (existingMap != null && !existingMap.TryGetValue((effector, skillId), out active))
			{
				foreach (ActiveCc cand in existingMap.Values)
				{
					if (cand.SkillId == skillId)
					{
						active = cand;
						break;
					}
				}
			}
			if (active != null)
			{
				if (active.MissingSinceMs > 0L)
				{
					long newEnd = t + clampedRem;
					bool sameInstance = newEnd <= active.ExpectedEndMs + 750L || Math.Abs(newEnd - active.ExpectedEndMs) <= 1200L;
					if (sameInstance)
					{
						long gap = Math.Max(0L, t - active.MissingSinceMs);
						active.EffectiveMs = Math.Min(active.InitialRemainingMs, active.EffectiveAtMissingMs + gap);
						active.MissingSinceMs = 0L;
						active.EffectiveAtMissingMs = 0L;
						if (newEnd < active.ExpectedEndMs)
						{
							active.ExpectedEndMs = newEnd;
						}
					}
					else
					{
						CommitActiveCc(active, active.MissingSinceMs);
						active.MissingSinceMs = 0L;
						active.EffectiveAtMissingMs = 0L;
						active.OwnerId = ownerId;
						active.StartMs = t;
						active.InitialRemainingMs = clampedRem;
						active.ExpectedEndMs = newEnd;
						active.EffectiveMs = inheritedEff;
						active.Encounter = ResolveCcEncounter(effected, t);
					}
				}
				else
				{
					long expectedRem = active.ExpectedEndMs - t;
					if (clampedRem > expectedRem + 750L)
					{
						CommitActiveCc(active, t);
						active.OwnerId = ownerId;
						active.StartMs = t;
						active.InitialRemainingMs = clampedRem;
						active.ExpectedEndMs = t + clampedRem;
						active.EffectiveMs = inheritedEff;
						active.Encounter = ResolveCcEncounter(effected, t);
					}
					else if (t + clampedRem < active.ExpectedEndMs)
					{
						active.ExpectedEndMs = t + clampedRem;
					}
				}
			}
			else
			{
				if (existingMap == null)
				{
					existingMap = new Dictionary<(uint, ushort), ActiveCc>(4);
					_activeCc[effected] = existingMap;
				}
				existingMap[(effector, skillId)] = new ActiveCc
				{
					TargetId = effected,
					OwnerId = ownerId,
					SkillId = resolvedSkillId,
					Category = info.Category,
					IsGodstone = info.IsGodstone,
					StartMs = t,
					InitialRemainingMs = clampedRem,
					ExpectedEndMs = t + clampedRem,
					EffectiveMs = inheritedEff,
					Encounter = ResolveCcEncounter(effected, t)
				};
			}
		}
	}

	private void CommitActiveCc(ActiveCc act, long endMs)
	{
		if (act.OwnerId == 0 || act.TargetId == 0 || act.Category == CcCategory.None)
		{
			return;
		}
		long rawEff = (act.MissingSinceMs > 0L) ? act.EffectiveAtMissingMs : act.EffectiveMs;
		long commitEnd = (act.MissingSinceMs > 0L) ? act.MissingSinceMs : endMs;
		long durMs = Math.Min(rawEff, act.InitialRemainingMs);
		if (durMs <= 0)
		{
			if (act.InitialRemainingMs <= 0 && commitEnd <= act.StartMs)
			{
				return;
			}
			durMs = 0L;
		}
		else if (durMs < 100L)
		{
			durMs = 100L;
		}
		if (!CcRules.IsGenericStatusSkill(act.SkillId) && (durMs > 0L || commitEnd > act.StartMs))
		{
			_recentNonGenericCcEnd[(act.TargetId, act.Category)] = commitEnd;
		}
		if (durMs == 0L && CcRules.IsGenericStatusSkill(act.SkillId))
		{
			return;
		}
		bool targetIsPvp = IsPvp(act.TargetId);
		bool applierIsPlayer = IsRealPlayerActor(act.OwnerId);
		bool isPvpCc = targetIsPvp && applierIsPlayer && act.OwnerId != act.TargetId;
		if (_opt.PvpSessionsOnly && !isPvpCc)
		{
			return;
		}
		if (_session.IsDuelSession)
		{
			if (!_inActiveDuel)
			{
				return;
			}
			uint selfId = _entities.SelfId;
			uint ccOwner = (_opt.AttributeSummonsToOwner && act.OwnerId != 0u) ? _entities.ResolveOwner(act.OwnerId) : act.OwnerId;
			uint ccTarget = (_opt.AttributeSummonsToOwner && act.TargetId != 0u) ? _entities.ResolveOwner(act.TargetId) : act.TargetId;
			bool ownerIsDuel = (selfId != 0u && ccOwner == selfId) || (_duelOpponentId != 0u && ccOwner == _duelOpponentId);
			bool targetIsDuel = (selfId != 0u && ccTarget == selfId) || (_duelOpponentId != 0u && ccTarget == _duelOpponentId);
			if (!ownerIsDuel || !targetIsDuel)
			{
				return;
			}
		}
		Encounter? enc = act.Encounter;
		if (enc != null && enc.Closed)
		{
			enc = null;
		}
		if (!applierIsPlayer && targetIsPvp)
		{
			if (enc != null && IsPvp(enc.TargetId))
			{
				enc = null;
			}
			if (enc == null && _live.TryGetValue(act.OwnerId, out Encounter? mobEnc) && !mobEnc.Closed && !IsPvp(mobEnc.TargetId))
			{
				enc = mobEnc;
			}
			if (enc == null)
			{
				enc = ResolveHostileNpcTakenEncounter(act.OwnerId, act.TargetId, act.StartMs);
			}
			if (enc == null)
			{
				Encounter? recent = MostRecentLive();
				if (recent != null && !IsPvp(recent.TargetId))
				{
					enc = recent;
				}
			}
		}
		else
		{
			if (enc != null && isPvpCc && !IsPvp(enc.TargetId))
			{
				enc = null;
			}
			if (enc != null && !isPvpCc && IsPvp(enc.TargetId))
			{
				enc = null;
			}
			if (enc == null && _live.TryGetValue(act.TargetId, out Encounter? direct) && !direct.Closed)
			{
				enc = direct;
			}
			if (enc == null && !isPvpCc)
			{
				Encounter? recent = MostRecentLive();
				if (recent != null && !IsPvp(recent.TargetId))
				{
					enc = recent;
				}
			}
			if (enc == null && isPvpCc)
			{
				enc = NewEncounter(act.StartMs, act.TargetId);
				_live[act.TargetId] = enc;
			}
		}
		if (enc != null)
		{
			enc.AddCc(act.StartMs, act.OwnerId, act.TargetId, durMs, act.SkillId, act.Category, act.IsGodstone);
			if (commitEnd > enc.LastDamageMs)
			{
				enc.LastDamageMs = commitEnd;
			}
		}
	}

	private long CancelPendingSpellCc(uint targetId, uint ownerId, CcCategory category, ushort skillId, out ushort inheritedSkillId)
	{
		long inherited = 0L;
		inheritedSkillId = 0;
		for (int i = _pendingSpellCc.Count - 1; i >= 0; i--)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			if (p.TargetId == targetId && p.OwnerId == ownerId && (p.Category == category || p.SkillId == skillId))
			{
				inherited += p.EffectiveMs;
				if (inheritedSkillId == 0 && p.SkillId != 0 && !CcRules.IsGenericStatusSkill(p.SkillId))
				{
					inheritedSkillId = p.SkillId;
				}
				_pendingSpellCc.RemoveAt(i);
			}
		}
		return inherited;
	}

	private void FlushSyntheticCcWhere(uint targetId, long now, Func<CcCategory, bool> match, long minAgeMs = 0L)
	{
		if (targetId == 0 || now <= 0)
		{
			return;
		}
		bool any = false;
		for (int i = 0; i < _pendingSpellCc.Count; i++)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			if (p.TargetId == targetId && match(p.Category) && now - p.StartMs >= minAgeMs)
			{
				any = true;
				break;
			}
		}
		if (!any)
		{
			for (int i = 0; i < _syntheticCc.Count; i++)
			{
				ActiveCc s = _syntheticCc[i];
				if (s.TargetId == targetId && match(s.Category) && now - s.StartMs >= minAgeMs)
				{
					any = true;
					break;
				}
			}
		}
		if (!any)
		{
			return;
		}
		AdvanceTargetCcClock(targetId, now);
		for (int i = _pendingSpellCc.Count - 1; i >= 0; i--)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			if (p.TargetId == targetId && match(p.Category) && now - p.StartMs >= minAgeMs)
			{
				_pendingSpellCc.RemoveAt(i);
				if (p.EffectiveMs > 0)
				{
					CommitActiveCc(new ActiveCc
					{
						TargetId = p.TargetId,
						OwnerId = p.OwnerId,
						SkillId = p.SkillId,
						Category = p.Category,
						IsGodstone = p.IsGodstone,
						StartMs = p.StartMs,
						InitialRemainingMs = p.DurationMs,
						ExpectedEndMs = now,
						EffectiveMs = p.EffectiveMs,
						Encounter = p.Encounter ?? ResolveCcEncounter(p.TargetId, now)
					}, now);
				}
			}
		}
		for (int i = _syntheticCc.Count - 1; i >= 0; i--)
		{
			ActiveCc syn = _syntheticCc[i];
			if (syn.TargetId == targetId && match(syn.Category) && now - syn.StartMs >= minAgeMs)
			{
				_syntheticCc.RemoveAt(i);
				CommitActiveCc(syn, now);
			}
		}
	}

	private static bool IsSelfDispelAll(ushort skill)
	{
		// Cleanse, Ripple of Purification I-VI, Splendor of Purification, Purifying Paean I-III, Purifying Wave, Regular/Greater Health Potion
		return skill is 2372 or 1042 or 2143 or 2550 or 2569 or 3001 or 3025
			or 1180 or 19632 or 20477 or 20553
			or 3086 or 3087 or 3088 or 18689
			or 9857 or 9859;
	}

	private static bool IsSelfMentalDispel(ushort skill)
	{
		// Cure Mind I-III (plus variants)
		return skill is 1063 or 1064 or 1110 or 17217 or 17381;
	}

	private static bool IsSelfPhysicalDispel(ushort skill)
	{
		// Dispel I-III (plus variants)
		return skill is 1062 or 1190 or 1191 or 17218 or 17380;
	}

	private static bool IsSelfRootBreak(ushort skill)
	{
		// Strengthen Wings, Prayer of Freedom, Break Away, Magic's Freedom, Escape I, Teleport Escape I, Afterburner I
		return skill is 383 or 537 or 2734 or 2761 or 20714 or 937 or 3350 or 3833;
	}

	private static bool IsPartyAoeDispel(ushort skill)
	{
		// Ripple of Purification I-VI, Splendor of Purification, Purifying Paean I-III, Purifying Wave
		return skill is 1042 or 2143 or 2550 or 2569 or 3001 or 3025
			or 1180 or 19632 or 20477 or 20553
			or 3086 or 3087 or 3088 or 18689;
	}

	private static bool IsRemoveShock(ushort skill)
	{
		return skill is 1968 or 4641;
	}

	private static bool IsHardActionBlockingCc(CcCategory cat)
	{
		return cat is CcCategory.Stun or CcCategory.Knockdown or CcCategory.Knockback or CcCategory.Spin or CcCategory.AetherHold
			or CcCategory.Fear or CcCategory.Sleep or CcCategory.Paralyze or CcCategory.Polymorph or CcCategory.Pull;
	}

	private void ObserveSelfCcBreak(uint sourceId, uint targetId, ushort skill, int damage, long timeMs, bool isCastOrAttack, bool isCastStart = false)
	{
		uint self = _entities.SelfId;
		if (self == 0 || timeMs <= 0)
		{
			return;
		}
		// 1. Dispel / cleanse / potion / root-break hitting SelfId (Aion does not send op 50 for SelfId)
		// Also catch completed party-wide AoE dispels from group/alliance teammates even when targetId != self.
		bool fromTeamAoeDispel = !isCastStart
			&& IsPartyAoeDispel(skill)
			&& sourceId != 0
			&& (_group.Contains(sourceId) || _alliance.Contains(sourceId));
		if (targetId == self || (sourceId == self && (skill is 9857 or 9859 || IsSelfRootBreak(skill))) || fromTeamAoeDispel)
		{
			if (IsSelfDispelAll(skill))
			{
				FlushSyntheticCcWhere(self, timeMs, static c => c is CcCategory.Root or CcCategory.Sleep or CcCategory.Silence or CcCategory.Blind or CcCategory.Bind or CcCategory.Paralyze or CcCategory.Polymorph);
			}
			else if (IsSelfMentalDispel(skill))
			{
				FlushSyntheticCcWhere(self, timeMs, static c => c is CcCategory.Root or CcCategory.Sleep or CcCategory.Silence or CcCategory.Paralyze or CcCategory.Polymorph);
			}
			else if (IsSelfPhysicalDispel(skill))
			{
				FlushSyntheticCcWhere(self, timeMs, static c => c is CcCategory.Root or CcCategory.Blind or CcCategory.Bind);
			}
			else if (IsSelfRootBreak(skill))
			{
				FlushSyntheticCcWhere(self, timeMs, static c => c is CcCategory.Root or CcCategory.Bind);
			}
		}
		// 2. Taking any damage breaks Sleep immediately
		if (targetId == self && damage > 0)
		{
			FlushSyntheticCcWhere(self, timeMs, static c => c == CcCategory.Sleep);
		}
		// 3. Performing an attack or skill cast proves SelfId is no longer under hard action-blocking CC (Stun/KD/Fear/Sleep/Paralyze)
		if (isCastOrAttack && sourceId == self && !IsRemoveShock(skill) && skill != 9857 && skill != 9859)
		{
			FlushSyntheticCcWhere(self, timeMs, IsHardActionBlockingCc, minAgeMs: 250L);
		}
	}

	private void ObserveSkillHitForCc(in CombatEvent ev, ushort canonicalSkill)
	{
		if (IsRemoveShock(canonicalSkill) && ev.SourceId != 0)
		{
			FlushTargetRank1Cc(ev.SourceId, ev.TimeMs);
			return;
		}
		ObserveSelfCcBreak(ev.SourceId, ev.TargetId, canonicalSkill, ev.Damage, ev.TimeMs, isCastOrAttack: true);
		if (ev.SourceId == 0 || ev.TargetId == 0)
		{
			return;
		}
		uint ownerId = ResolveCcOwner(ev.SourceId);
		if (ownerId == 0)
		{
			return;
		}
		_recentCasterOnTarget[ev.TargetId] = (ownerId, ev.TimeMs);
		if (AreFriendlyForCc(ownerId, ev.TargetId))
		{
			return;
		}
		if (AttackStatusCodec.IsAvoided(ev.Status))
		{
			return;
		}
		CcSkillInfo info = (canonicalSkill != 0) ? (_names?.ResolveCc(canonicalSkill) ?? default) : default;
		CcCategory statusCat = CcRules.FromSpellStatus(ev.SpellStatus);
		Entity? tgtEnt = _entities.Get(ev.TargetId);
		PlayerClass tgtClass = tgtEnt?.Class ?? PlayerClass.Unknown;
		EntityKind tgtKind = tgtEnt?.Kind ?? EntityKind.Unknown;

		// 1. Physical displacement CC confirmed directly by SpellStatus (KD, Aerial, KB, Spin, Pull) - works for Self, Players, and NPCs!
		if (statusCat != CcCategory.None)
		{
			int dur = (info.Category == statusCat && info.DurationMs > 0) ? info.DurationMs : CcRules.DefaultDurationMs(statusCat);
			EnqueuePendingSpellCc(ev.TargetId, ownerId, canonicalSkill, statusCat, info.IsGodstone, ev.TimeMs, dur);
			return;
		}

		// 2. Debuff CC hitting SelfId (Aion sends SM_ABNORMAL_STATE op 49 to self instead of SM_ABNORMAL_EFFECT op 50)
		if (ev.TargetId == _entities.SelfId && info.Category != CcCategory.None && info.DurationMs > 0)
		{
			if (CcRules.AppliesToTarget(info.Category, tgtClass, tgtKind))
			{
				EnqueuePendingSpellCc(ev.TargetId, ownerId, canonicalSkill, info.Category, info.IsGodstone, ev.TimeMs, info.DurationMs);
			}
		}
	}

	private void EnqueuePendingSpellCc(uint targetId, uint ownerId, ushort skillId, CcCategory category, bool isGodstone, long t, int durationMs)
	{
		if (durationMs <= 0 || t <= 0)
		{
			return;
		}
		// Skip if op 50 already actively tracks this CC on target
		if (_activeCc.TryGetValue(targetId, out var activeMap))
		{
			foreach (ActiveCc a in activeMap.Values)
			{
				if (a.OwnerId == ownerId && (a.Category == category || a.SkillId == skillId) && t - a.StartMs <= 600L)
				{
					return;
				}
			}
		}
		int clamped = Math.Clamp(durationMs, 200, 60000);
		AdvanceTargetCcClock(targetId, t);
		_pendingSpellCc.Add(new PendingSpellCc
		{
			TargetId = targetId,
			OwnerId = ownerId,
			SkillId = skillId,
			Category = category,
			IsGodstone = isGodstone,
			StartMs = t,
			CommitAfterMs = t + 350L,
			ExpectedEndMs = t + clamped,
			DurationMs = clamped,
			EffectiveMs = 0L,
			Encounter = ResolveCcEncounter(targetId, t)
		});
	}

	private void FlushExpiredCc(long now)
	{
		if (now <= 0)
		{
			return;
		}
		// Advance clocks for all targets that have any expiring/promoting CC
		HashSet<uint>? targetsToAdvance = null;
		for (int i = 0; i < _pendingSpellCc.Count; i++)
		{
			if (now >= _pendingSpellCc[i].CommitAfterMs)
			{
				(targetsToAdvance ??= new HashSet<uint>()).Add(_pendingSpellCc[i].TargetId);
			}
		}
		for (int i = 0; i < _syntheticCc.Count; i++)
		{
			if (now >= _syntheticCc[i].ExpectedEndMs)
			{
				(targetsToAdvance ??= new HashSet<uint>()).Add(_syntheticCc[i].TargetId);
			}
		}
		foreach (var (tid, map) in _activeCc)
		{
			foreach (ActiveCc act in map.Values)
			{
				if (now >= act.ExpectedEndMs || (act.MissingSinceMs > 0L && now >= act.MissingSinceMs + 2000L))
				{
					(targetsToAdvance ??= new HashSet<uint>()).Add(tid);
					break;
				}
			}
		}
		if (targetsToAdvance != null)
		{
			foreach (uint tid in targetsToAdvance)
			{
				AdvanceTargetCcClock(tid, now);
			}
		}
		for (int i = _pendingSpellCc.Count - 1; i >= 0; i--)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			if (now >= p.CommitAfterMs)
			{
				_pendingSpellCc.RemoveAt(i);
				ActiveCc syn = new ActiveCc
				{
					TargetId = p.TargetId,
					OwnerId = p.OwnerId,
					SkillId = p.SkillId,
					Category = p.Category,
					IsGodstone = p.IsGodstone,
					StartMs = p.StartMs,
					InitialRemainingMs = p.DurationMs,
					ExpectedEndMs = p.ExpectedEndMs,
					EffectiveMs = p.EffectiveMs,
					Encounter = p.Encounter ?? ResolveCcEncounter(p.TargetId, now)
				};
				if (now >= syn.ExpectedEndMs)
				{
					CommitActiveCc(syn, syn.ExpectedEndMs);
				}
				else
				{
					_syntheticCc.Add(syn);
				}
			}
		}
		for (int i = _syntheticCc.Count - 1; i >= 0; i--)
		{
			ActiveCc syn = _syntheticCc[i];
			if (now >= syn.ExpectedEndMs)
			{
				_syntheticCc.RemoveAt(i);
				CommitActiveCc(syn, syn.ExpectedEndMs);
			}
		}
		if (_activeCc.Count == 0)
		{
			return;
		}
		List<uint>? emptyTargets = null;
		foreach (var (targetId, map) in _activeCc)
		{
			List<(uint, ushort)>? expired = null;
			foreach (var (key, act) in map)
			{
				if (now >= act.ExpectedEndMs || (act.MissingSinceMs > 0L && now >= act.MissingSinceMs + 2000L))
				{
					CommitActiveCc(act, (act.MissingSinceMs > 0L) ? act.MissingSinceMs : act.ExpectedEndMs);
					(expired ??= new List<(uint, ushort)>(4)).Add(key);
				}
			}
			if (expired != null)
			{
				foreach (var k in expired)
				{
					map.Remove(k);
				}
				if (map.Count == 0)
				{
					(emptyTargets ??= new List<uint>(4)).Add(targetId);
				}
			}
		}
		if (emptyTargets != null)
		{
			foreach (uint tid in emptyTargets)
			{
				_activeCc.Remove(tid);
			}
		}
	}

	private void FlushTargetRank1Cc(uint targetId, long now)
	{
		if (targetId == 0)
		{
			return;
		}
		AdvanceTargetCcClock(targetId, now);
		for (int i = _pendingSpellCc.Count - 1; i >= 0; i--)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			if (p.TargetId == targetId && CcRules.IsRank1(p.Category))
			{
				_pendingSpellCc.RemoveAt(i);
				CommitActiveCc(new ActiveCc
				{
					TargetId = p.TargetId,
					OwnerId = p.OwnerId,
					SkillId = p.SkillId,
					Category = p.Category,
					IsGodstone = p.IsGodstone,
					StartMs = p.StartMs,
					InitialRemainingMs = p.DurationMs,
					ExpectedEndMs = p.ExpectedEndMs,
					EffectiveMs = p.EffectiveMs,
					Encounter = p.Encounter
				}, now);
			}
		}
		for (int i = _syntheticCc.Count - 1; i >= 0; i--)
		{
			ActiveCc syn = _syntheticCc[i];
			if (syn.TargetId == targetId && CcRules.IsRank1(syn.Category))
			{
				_syntheticCc.RemoveAt(i);
				CommitActiveCc(syn, now);
			}
		}
		if (_activeCc.TryGetValue(targetId, out Dictionary<(uint, ushort), ActiveCc>? map))
		{
			List<(uint, ushort)>? rem = null;
			foreach (var (key, act) in map)
			{
				if (CcRules.IsRank1(act.Category))
				{
					CommitActiveCc(act, now);
					(rem ??= new List<(uint, ushort)>(2)).Add(key);
				}
			}
			if (rem != null)
			{
				foreach (var k in rem)
				{
					map.Remove(k);
				}
				if (map.Count == 0)
				{
					_activeCc.Remove(targetId);
				}
			}
		}
	}

	private void FlushTargetCc(uint targetId, long now)
	{
		if (targetId == 0)
		{
			return;
		}
		AdvanceTargetCcClock(targetId, now);
		for (int i = _pendingSpellCc.Count - 1; i >= 0; i--)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			if (p.TargetId == targetId)
			{
				_pendingSpellCc.RemoveAt(i);
				CommitActiveCc(new ActiveCc
				{
					TargetId = p.TargetId,
					OwnerId = p.OwnerId,
					SkillId = p.SkillId,
					Category = p.Category,
					IsGodstone = p.IsGodstone,
					StartMs = p.StartMs,
					InitialRemainingMs = p.DurationMs,
					ExpectedEndMs = p.ExpectedEndMs,
					EffectiveMs = p.EffectiveMs,
					Encounter = p.Encounter
				}, now);
			}
		}
		for (int i = _syntheticCc.Count - 1; i >= 0; i--)
		{
			ActiveCc syn = _syntheticCc[i];
			if (syn.TargetId == targetId)
			{
				_syntheticCc.RemoveAt(i);
				CommitActiveCc(syn, now);
			}
		}
		if (!_activeCc.Remove(targetId, out Dictionary<(uint, ushort), ActiveCc>? map))
		{
			_ccClockMs.Remove(targetId);
			return;
		}
		foreach (ActiveCc act in map.Values)
		{
			CommitActiveCc(act, now);
		}
		_ccClockMs.Remove(targetId);
	}

	private void FlushAllCc(long now)
	{
		HashSet<uint> allTargets = new HashSet<uint>();
		foreach (uint tid in _activeCc.Keys) allTargets.Add(tid);
		for (int i = 0; i < _syntheticCc.Count; i++) allTargets.Add(_syntheticCc[i].TargetId);
		for (int i = 0; i < _pendingSpellCc.Count; i++) allTargets.Add(_pendingSpellCc[i].TargetId);
		foreach (uint tid in allTargets)
		{
			AdvanceTargetCcClock(tid, now);
		}
		for (int i = _pendingSpellCc.Count - 1; i >= 0; i--)
		{
			PendingSpellCc p = _pendingSpellCc[i];
			CommitActiveCc(new ActiveCc
			{
				TargetId = p.TargetId,
				OwnerId = p.OwnerId,
				SkillId = p.SkillId,
				Category = p.Category,
				IsGodstone = p.IsGodstone,
				StartMs = p.StartMs,
				InitialRemainingMs = p.DurationMs,
				ExpectedEndMs = p.ExpectedEndMs,
				EffectiveMs = p.EffectiveMs,
				Encounter = p.Encounter
			}, now);
		}
		_pendingSpellCc.Clear();
		for (int i = _syntheticCc.Count - 1; i >= 0; i--)
		{
			CommitActiveCc(_syntheticCc[i], now);
		}
		_syntheticCc.Clear();
		if (_activeCc.Count == 0)
		{
			_ccClockMs.Clear();
			_recentNonGenericCcEnd.Clear();
			return;
		}
		foreach (Dictionary<(uint, ushort), ActiveCc> map in _activeCc.Values)
		{
			foreach (ActiveCc act in map.Values)
			{
				CommitActiveCc(act, now);
			}
		}
		_activeCc.Clear();
		_ccClockMs.Clear();
		_recentNonGenericCcEnd.Clear();
	}

	private void LogSelfEffect(uint effected, ushort skill, int remainingMs, bool ended, long t)
	{
		uint selfId = _entities.SelfId;
		if (selfId != 0)
		{
			Encounter encounter = (_live.TryGetValue(effected, out Encounter value) ? value : MostRecentLive());
			if (encounter != null)
			{
				Entity? entity = _entities.Get(effected);
				AttackStatus kind = (AttackStatus)(((entity != null && entity.Kind == EntityKind.Npc) ? 1024 : 2048) | (ended ? 512 : 0));
				encounter.AddEffect(t, selfId, skill, remainingMs, effected, kind);
			}
		}
	}

	public void SetMemberScope(int scope)
	{
		if ((scope < 0 || scope > 4) ? true : false)
		{
			throw new ArgumentOutOfRangeException("scope");
		}
		_memberScope = scope;
		if (Volatile.Read(in _aggregatorDone) == 1)
		{
			Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
		}
	}

	public void SetClassFilter(PlayerClass? playerClass)
	{
		_classFilter = playerClass ?? PlayerClass.Unknown;
		if (Volatile.Read(in _aggregatorDone) == 1)
		{
			Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
		}
	}

	private void OnMember(uint memberId, uint teamId, bool alliance)
	{
		if (alliance)
		{
			if (teamId != 0)
			{
				_allianceId = teamId;
			}
			_alliance.Add(memberId);
		}
		else
		{
			if (teamId != 0 && teamId != _groupId)
			{
				_group.Clear();
				_groupId = teamId;
			}
			_group.Add(memberId);
		}
		if (_instanceEnemies.Remove(memberId))
		{
			EmitInstanceEnemies();
		}
	}

	private bool IsInInstance()
	{
		return (_currentMap >= 300_000_000u && _currentMap < 400_000_000u) || _currentMapPersonal;
	}

	private static bool IsCrossRaceBattlefield(uint mapId)
	{
		return mapId is 300110000u or 300210000u or 300440000u // Dredgions
			or 301120000u // Kamar Battlefield
			or 301210000u or 300590000u // Ophidan Bridge
			or 301220000u // Iron Wall Warfront
			or 301310000u; // Idgel Dome
	}

	private void TrackInstanceEnemy(uint id, string? name, PlayerClass cls, byte race, ushort level, bool replay)
	{
		if (replay || !IsInInstance() || id == 0u || id == _entities.SelfId || id == _authSelfId || string.IsNullOrWhiteSpace(name))
		{
			return;
		}
		byte selfRace = (_entities.SelfId != 0u) ? (_entities.Get(_entities.SelfId)?.Race ?? byte.MaxValue) : byte.MaxValue;
		bool crossRaceKnown = IsCrossRaceBattlefield(_currentMap) && selfRace <= 1 && race <= 1;
		if (crossRaceKnown)
		{
			if (race == selfRace)
			{
				if (_instanceEnemies.Remove(id))
				{
					EmitInstanceEnemies();
				}
				return;
			}
		}
		else if (_group.Contains(id) || _alliance.Contains(id))
		{
			if (_instanceEnemies.Remove(id))
			{
				EmitInstanceEnemies();
			}
			return;
		}
		if (!_instanceEnemies.ContainsKey(id) && _instanceEnemies.Count >= 24)
		{
			return;
		}
		InstanceEnemy entry = new InstanceEnemy(id, name.Trim(), cls, race, level);
		if (!_instanceEnemies.TryGetValue(id, out InstanceEnemy? prev) || prev.Name != entry.Name || prev.Class != entry.Class)
		{
			_instanceEnemies[id] = entry;
			EmitInstanceEnemies();
		}
	}

	private void ClearInstanceEnemies()
	{
		_instanceEnemies.Clear();
		EmitInstanceEnemies();
	}

	private void EmitInstanceEnemies()
	{
		Action<string, IReadOnlyList<InstanceEnemy>>? handler = InstanceEnemiesChanged;
		if (handler == null)
		{
			return;
		}
		string mapName = MapCatalog.Resolve(_currentMap);
		List<InstanceEnemy> list = _instanceEnemies.Values
			.OrderBy((InstanceEnemy e) => e.Class)
			.ThenBy((InstanceEnemy e) => e.Name, StringComparer.OrdinalIgnoreCase)
			.ToList();
		try
		{
			handler(mapName, list);
		}
		catch
		{
		}
	}

	private void OnMemberLeft(uint memberId, uint teamId, bool alliance)
	{
		HashSet<uint> hashSet = (alliance ? _alliance : _group);
		if (memberId == _entities.SelfId || (memberId != 0u && memberId == _authSelfId))
		{
			hashSet.Clear();
			if (alliance)
			{
				_allianceId = 0u;
			}
			else
			{
				_groupId = 0u;
			}
			return;
		}
		if (!alliance && _groupId != 0u && teamId != _groupId)
		{
			return;
		}
		hashSet.Remove(memberId);
	}

	private bool InScope(uint id)
	{
		Entity entity = _entities.Get(id);
		return InScope(id, entity?.Class ?? PlayerClass.Unknown, entity?.Race ?? byte.MaxValue);
	}

	private bool InScope(uint id, PlayerClass playerClass, byte race)
	{
		if (_classFilter != PlayerClass.Unknown && playerClass != _classFilter)
		{
			return false;
		}
		return _memberScope switch
		{
			1 => id == _entities.SelfId || _alliance.Contains(id), 
			2 => id == _entities.SelfId || _group.Contains(id), 
			3 => race == 0, 
			4 => race == 1, 
			_ => true, 
		};
	}

	private List<ActorRow> Scoped(IReadOnlyList<ActorRow> rows, out long total)
	{
		total = 0L;
		if (_memberScope == 0 && _classFilter == PlayerClass.Unknown)
		{
			List<ActorRow> list = new List<ActorRow>(rows.Count);
			{
				foreach (ActorRow row in rows)
				{
					total += row.Damage;
					list.Add(row);
				}
				return list;
			}
		}
		List<ActorRow> list2 = new List<ActorRow>(rows.Count);
		foreach (ActorRow row2 in rows)
		{
			if (InScope(row2.Id, row2.Class, row2.Race))
			{
				total += row2.Damage;
				list2.Add(row2);
			}
		}
		for (int i = 0; i < list2.Count; i++)
		{
			list2[i] = list2[i].CloneWithShare((total > 0) ? (100.0 * (double)list2[i].Damage / (double)total) : 0.0);
		}
		return list2;
	}

	private uint EffectiveTarget()
	{
		if (_targetFilter != uint.MaxValue)
		{
			if (_targetFilter == 0)
			{
				if (!_opt.AutoTargetSelf)
				{
					return 0u;
				}
				return _autoTarget;
			}
			return _targetFilter;
		}
		return 0u;
	}

	private void ReaderLoop()
	{
		Span<byte> dest = stackalloc byte[480];
		ChannelWriter<QueuedEvent> writer = _chan.Writer;
		int num = 0;
		ulong num2 = 0uL;
		bool flag = false;
		long num3 = _source.Lost;
		long num4 = 0L;
		while (!_cts.IsCancellationRequested)
		{
			Volatile.Write(ref _capturePending, 1);
			if (!_source.TryNext(dest, out var meta, out var copied))
			{
				long lost = _source.Lost;
				if (lost != num3)
				{
					if (flag && _source.SessionId == num2)
					{
						QueueCapture(Array.Empty<CombatEvent>(), num2, num4, CaptureFault.SourceLoss);
					}
					num3 = lost;
				}
				Volatile.Write(ref _capturePending, 0);
				if (_source.IsExhausted)
				{
					SourceExhausted = true;
					break;
				}
				if (++num < 200)
				{
					Thread.SpinWait(64);
				}
				else
				{
					Thread.Sleep(1);
				}
				continue;
			}
			num = 0;
#if !PUBLIC_RELEASE
			if (_source.IsRealTime)
			{
				_packetRecorder?.WritePacket(in meta, dest.Slice(0, copied));
			}
#endif
			long num5 = _source.ToMillis(in meta);
			ulong sessionId = _source.SessionId;
			long lost2 = _source.Lost;
			bool flag2 = flag && num2 == sessionId && lost2 != num3;
			long value = (flag2 ? num4 : num5);
			num3 = lost2;
			num4 = num5;
			if (!flag || num2 != sessionId)
			{
				num2 = sessionId;
				flag = true;
				Volatile.Write(ref _originPacketMs, -1L);
			}
			if (Volatile.Read(in _originPacketMs) < 0)
			{
				Volatile.Write(ref _originClockMs, _clock.ElapsedMilliseconds);
				Volatile.Write(ref _originPacketMs, num5);
			}
			Volatile.Write(ref _lastEventMs, num5);
			CaptureFault captureFault = (flag2 ? CaptureFault.SourceLoss : CaptureFault.None);
			bool flag3 = Op.AffectsBossCapture(meta.Opcode);
			if (copied < 5)
			{
				PacketReadFailure failure = null;
				if (flag3)
				{
					captureFault |= CaptureFault.ShortPacket;
					failure = new PacketReadFailure("packet_header", copied, null, Array.Empty<uint>());
					WarnAboutPacket(meta.Opcode, captureFault, failure, copied, meta.BodyLen);
				}
				QueueCapture(Array.Empty<CombatEvent>(), sessionId, num5, captureFault, value, flag3 ? new int?(meta.Opcode) : ((int?)null), failure);
				Volatile.Write(ref _capturePending, 0);
				continue;
			}
			long unparsed = _parser.Unparsed;
			long truncated = _parser.Truncated;
			IReadOnlyList<CombatEvent> events = _parser.Parse(meta.Opcode, dest.Slice(0, copied), num5, meta.BodyLen, meta.IsReplay);
			int? faultOpcode = null;
			PacketReadFailure failure2 = null;
			if (flag3)
			{
				if (_parser.Unparsed != unparsed)
				{
					captureFault |= CaptureFault.DecodeFailure;
				}
				if (_parser.Truncated != truncated)
				{
					captureFault |= CaptureFault.TruncatedPacket;
				}
				if ((failure2 = _parser.LastReadFailure) != null)
				{
					faultOpcode = meta.Opcode;
					WarnAboutPacket(meta.Opcode, captureFault, failure2, copied, meta.BodyLen);
				}
			}
			QueueCapture(events, sessionId, num5, captureFault, value, faultOpcode, failure2);
			Volatile.Write(ref _capturePending, 0);
		}
		writer.TryComplete();
	}

	private void AggregatorLoop()
	{
		ChannelReader<QueuedEvent> reader = _chan.Reader;
		long num = 0L;
		while (!_cts.IsCancellationRequested)
		{
			if (_resetRequested)
			{
				DoReset();
				_resetRequested = false;
			}
			if (_dropResetRequested)
			{
				DoResetDrop();
				_dropResetRequested = false;
			}
			if (_newSessionRequested)
			{
				_newSessionRequested = false;
				StartNewSession(Now(), 0L);
			}
			int dummyCmd = Interlocked.Exchange(ref _dummyCommand, 0);
			if (dummyCmd != 0)
			{
				if (dummyCmd < 0)
				{
					_dummyState = 0;
					_dummyTargetMs = 0L;
					_dummyStartMs = 0L;
					_dummyEncounter = null;
					Volatile.Write(ref _lastDummyRecord, null);
				}
				else
				{
					_dummyTargetMs = dummyCmd * 1000L;
					_dummyStartMs = 0L;
					_dummyEncounter = new Encounter(0, 0L);
					_dummyState = 1;
					Volatile.Write(ref _lastDummyRecord, null);
				}
				Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
			}
			if (_splitRequested)
			{
				_splitRequested = false;
				foreach (Encounter item3 in _live.Values.ToList())
				{
					if (!item3.Closed && item3.TotalDamage > 0)
					{
						FinishEncounter(item3, "manual_split", Now());
					}
				}
			}
			CopySnapshotRequest? copyReq = Interlocked.Exchange(ref _pendingCopySnap, null);
			if (copyReq != null)
			{
				copyReq.Tcs.TrySetResult(BuildSnapshotForFilter(Now(), copyReq.Battle, copyReq.Boss));
			}
			bool flag = false;
			QueuedEvent item;
			while (reader.TryRead(out item))
			{
				ApplyQueued(item);
				flag = true;
			}
			long now = Now();
			if (Volatile.Read(in _capturePending) == 0 && !reader.TryPeek(out var _))
			{
				FlushExpiredCc(now);
				MaybeCloseEncounter(now);
			}
			long elapsed = _clock.ElapsedMilliseconds;
			if (elapsed >= num)
			{
				Volatile.Write(ref _snapshot, BuildSnapshot(now));
				num = elapsed + SnapshotIntervalMs;
			}
			if (!flag)
			{
				if (SourceExhausted && reader.Completion.IsCompleted)
				{
					Volatile.Write(ref _snapshot, BuildSnapshot(Now()));
					Volatile.Write(ref _aggregatorDone, 1);
					break;
				}
				Thread.Sleep(5);
			}
		}
	}

	private long Now()
	{
		long num = Volatile.Read(in _originPacketMs);
		if (num < 0)
		{
			return 0L;
		}
		long num2 = Volatile.Read(in _lastEventMs);
		if (!_source.IsRealTime)
		{
			return num2;
		}
		long num3 = _clock.ElapsedMilliseconds - Volatile.Read(in _originClockMs);
		return Math.Max(num2, num + num3);
	}

	private void Apply(in CombatEvent ev)
	{
		ApplyForSession(in ev, _source.SessionId);
	}

	private void ApplyForSession(in CombatEvent ev, ulong packetSession)
	{
		PrepareEventSession(packetSession, ev.TimeMs);
		_evSeq++;
		switch (ev.Kind)
		{
		case EventKind.SpawnPlayer:
			_entities.OnPlayerSpawn(ev.SourceId, ev.Name, ev.TimeMs, ev.Class, ev.Level, ev.GodstoneMask, ev.Race);
			_playerPos[ev.SourceId] = (ev.X, ev.Y, ev.Z);
			if (_awaitingSelf && Same(ev.X, _selfX) && Same(ev.Y, _selfY) && Same(ev.Z, _selfZ))
			{
				_entities.OnWorldEnter(ev.SourceId, ev.TimeMs);
				_awaitingSelf = false;
			}
			RefreshLootClass(ev.SourceId);
			TrackInstanceEnemy(ev.SourceId, ev.Name, ev.Class, ev.Race, ev.Level, ev.Replay);
			break;
		case EventKind.SpawnNpc:
		{
			_retiredBossPhases.Remove(ev.SourceId);
			if (_live.TryGetValue(ev.SourceId, out Encounter value5))
			{
				Entity? entity = _entities.Get(ev.SourceId);
				if (entity != null && entity.Removed)
				{
					bool sameBossPhaseReposition = !value5.Closed
						&& value5.DeathMs == 0L
						&& entity.TemplateId != 0u
						&& entity.TemplateId == ev.TemplateId
						&& BossTemplate(ev.SourceId) != 0u
						&& ev.TargetHpPct > 0 && ev.TargetHpPct < 100;
					if (sameBossPhaseReposition)
					{
						value5.BossPhaseExitMs = null;
						LogBossDecision(value5, "same_object_reposition", ev.TimeMs);
					}
					else
					{
						FinishEncounter(value5, "object_reused", ev.TimeMs);
					}
				}
			}
			_entities.OnNpcSpawn(ev.SourceId, ev.TemplateId, ev.TimeMs);
			TryInferMapFromNpc(ev.TemplateId);
			if (_opt.AttributeSummonsToOwner && ev.TargetId != 0)
			{
				_entities.AttributeSummon(ev.SourceId, ev.TargetId, ev.TimeMs);
				_summonsAdopted++;
			}
			if (ev.TargetHpPct == 0 && _live.TryGetValue(ev.SourceId, out Encounter deadEnc) && !deadEnc.Closed)
			{
				NoteTargetHp(ev.SourceId, 0, ev.TimeMs);
			}
			break;
		}
		case EventKind.Despawn:
		{
			FlushTargetCc(ev.SourceId, ev.TimeMs);
			_entities.OnDespawn(ev.SourceId, ev.TimeMs);
			_effects.Remove(ev.SourceId);
			_selfHitEv.Remove(ev.SourceId);
			_pendingProc.Remove(ev.SourceId);
			if (_live.TryGetValue(ev.SourceId, out Encounter value8) && !value8.Closed && !HoldBossPhase(value8, ev.TimeMs, "despawn_wait"))
			{
				FinishEncounter(value8, "despawn", ev.TimeMs);
			}
			_detachedDamageTargets.Remove(ev.SourceId);
			break;
		}
		case EventKind.SelfIdentity:
			if (_authSelfId != ev.SourceId)
			{
				if (_authSelfId != 0)
				{
					HardResetIdentities(ev.TimeMs);
				}
				_authSelfId = ev.SourceId;
			}
			if (_entities.SelfId != ev.SourceId)
			{
				_entities.OnWorldEnter(ev.SourceId, ev.TimeMs);
				_awaitingSelf = false;
			}
			RefreshLootClass(ev.SourceId);
			TrackInstanceEnemy(ev.SourceId, ev.Name, ev.Class, ev.Race, ev.Level, ev.Replay);
			break;
		case EventKind.SystemMessage:
			OnSystemMessage(in ev);
			break;
		case EventKind.Kinah:
			OnKinah(in ev);
			break;
		case EventKind.ItemListed:
			OnItemListed(in ev);
			break;
		case EventKind.ItemAdd:
			OnItemAdd(in ev);
			break;
		case EventKind.ItemStack:
			OnItemStack(in ev);
			break;
		case EventKind.LootRoll:
			OnLootRoll(in ev);
			break;
		case EventKind.DuelStart:
			HandleDuelStart(ev.TimeMs, ev.SourceId);
			break;
		case EventKind.DuelResult:
			HandleDuelResult(ev.TimeMs, ev.Damage, ev.Name ?? "");
			break;
		case EventKind.EffectList:
			_effectTarget = ev.TargetId;
			_effectLeft = ev.Damage;
			_effectCur = new HashSet<(uint, ushort)>();
			_effectRemainingCur = new Dictionary<(uint, ushort), int>();
			if (_effectLeft == 0)
			{
				FinalizeEffects(_effectTarget, _effectCur, _effectRemainingCur, ev.TimeMs);
				_effectCur = null;
				_effectRemainingCur = null;
			}
			break;
		case EventKind.Effect:
			if (_effectCur != null && ev.TargetId == _effectTarget)
			{
				(uint, ushort) item = (ev.SourceId, ev.SkillId);
				if (_effectRemainingCur != null)
				{
					int prevRem = _effectRemainingCur.GetValueOrDefault(item);
					if (ev.Damage > prevRem)
					{
						_effectRemainingCur[item] = ev.Damage;
					}
				}
				if (_effectCur.Add(item) && ev.SourceId != 0 && ev.SourceId == _entities.SelfId && (!_effects.TryGetValue(ev.TargetId, out HashSet<(uint, ushort)> value4) || !value4.Contains(item)))
				{
					NoteProc(ev.SkillId, ev.TargetId, fromEffect: true);
					LogSelfEffect(ev.TargetId, ev.SkillId, ev.Damage, ended: false, ev.TimeMs);
				}
				if (--_effectLeft <= 0)
				{
					FinalizeEffects(ev.TargetId, _effectCur, _effectRemainingCur, ev.TimeMs);
					_effectCur = null;
					_effectRemainingCur = null;
				}
			}
			break;
		case EventKind.GroupMember:
			OnMember(ev.SourceId, ev.TemplateId, alliance: false);
			break;
		case EventKind.AllianceMember:
			OnMember(ev.SourceId, ev.TemplateId, alliance: true);
			break;
		case EventKind.GroupMemberLeft:
			OnMemberLeft(ev.SourceId, ev.TemplateId, alliance: false);
			break;
		case EventKind.AllianceMemberLeft:
			OnMemberLeft(ev.SourceId, ev.TemplateId, alliance: true);
			break;
		case EventKind.WorldEnter:
		{
			uint mapId = ev.SourceId;
			if (mapId == 0)
			{
				break;
			}
			uint instanceId = ev.TemplateId;
			bool personal = ev.Damage != 0;
			bool mapChanged = _currentMap != 0 && _currentMap != mapId;
			bool instanceChanged = _currentInstance != 0 && instanceId != 0 && _currentInstance != instanceId;
			bool freshInstanceEntry = personal && _currentMap != 0 && (_session.FightCount > 0 || _live.Count > 0);
			bool shouldSplit = !ev.Replay && (mapChanged || instanceChanged || freshInstanceEntry);
			if (shouldSplit)
			{
				foreach (Encounter item2 in _live.Values.Where((Encounter fight) => BossTemplate(fight.TargetId) != 0).ToList())
				{
					FinishEncounter(item2, "map_changed", ev.TimeMs);
				}
				_retiredBossPhases.Clear();
				if (_opt.AutoNewSessionOnMapChange)
				{
					StartNewSession(ev.TimeMs, 0L);
				}
			}
			_currentMap = mapId;
			_currentInstance = instanceId;
			_currentMapPersonal = personal;
			if (shouldSplit || mapChanged || instanceChanged)
			{
				_playerPos.Clear();
				ClearInstanceEnemies();
				if (IsCrossRaceBattlefield(mapId))
				{
					_group.Clear();
					_alliance.Clear();
					_groupId = 0u;
					_allianceId = 0u;
				}
			}
			if (mapId != 0 && (_session.MapId == 0 || (_session.FightCount == 0 && _live.Count == 0) || (!ev.Replay && _opt.AutoNewSessionOnMapChange)))
			{
				_session.MapId = mapId;
				_session.MapName = MapCatalog.Resolve(mapId);
			}
			WorldEntered?.Invoke(mapId, (uint)ev.Amount, ev.TargetId, instanceId, ev.Damage, ev.Replay, shouldSplit && _opt.AutoNewSessionOnMapChange);
			_selfX = ev.X;
			_selfY = ev.Y;
			_selfZ = ev.Z;
			uint key;
			(float, float, float) value6;
			if (_authSelfId != 0)
			{
				foreach (KeyValuePair<uint, (float, float, float)> playerPo in _playerPos)
				{
					playerPo.Deconstruct(out key, out value6);
					uint num5 = key;
					(float, float, float) tuple = value6;
					if (num5 != _authSelfId && Same(tuple.Item1, ev.X) && Same(tuple.Item2, ev.Y) && Same(tuple.Item3, ev.Z))
					{
						SelfGuessesBlocked++;
						break;
					}
				}
				break;
			}
			_awaitingSelf = true;
			{
				foreach (KeyValuePair<uint, (float, float, float)> playerPo2 in _playerPos)
				{
					playerPo2.Deconstruct(out key, out value6);
					uint num6 = key;
					(float, float, float) tuple2 = value6;
					if (Same(tuple2.Item1, ev.X) && Same(tuple2.Item2, ev.Y) && Same(tuple2.Item3, ev.Z))
					{
						_entities.OnWorldEnter(num6, ev.TimeMs);
						RefreshLootClass(num6);
						_awaitingSelf = false;
						break;
					}
				}
				break;
			}
		}
		case EventKind.SkillCastStart:
		{
			ushort skill = MeterDefaults.CanonicalDamageSkill(ev.SkillId);
			_entities.Touch(ev.SourceId, ev.TimeMs);
			if (ev.TargetId != 0)
			{
				StampCast(skill, ev.TargetId, ev.SourceId, ev.TimeMs);
			}
			NoteCast(ev.SourceId, skill, ev.TargetId, ev.TimeMs);
			if (IsRealPlayerActor(ev.SourceId))
			{
				NotePlayerAliveAction(ev.SourceId, ev.TimeMs);
			}
			NoteResurrectionCast(ev.SourceId, ev.TargetId, skill, ev.TimeMs, completed: false);
			ObserveSelfCcBreak(ev.SourceId, ev.TargetId, skill, 0, ev.TimeMs, isCastOrAttack: true, isCastStart: true);
			if (ev.SourceId == _entities.SelfId && ev.TargetId != 0)
			{
				Entity entity2 = _entities.Get(ev.TargetId);
				if (entity2 != null && entity2.Kind == EntityKind.Npc)
				{
					_autoTarget = ev.TargetId;
				}
			}
			break;
		}
		case EventKind.HpUpdate:
			_entities.Touch(ev.TargetId, ev.TimeMs);
			NoteTargetHp(ev.TargetId, ev.TargetHpPct, ev.TimeMs);
			break;
		case EventKind.Damage:
		{
			ushort num7 = MeterDefaults.CanonicalDamageSkill(ev.SkillId);
			NoteResurrectionCast(ev.SourceId, ev.TargetId, num7, ev.TimeMs, completed: true);
			if (IsIgnoredDamageItem(num7, ev.Damage))
			{
				break;
			}
			if (num7 != 0 && ev.TargetId != 0)
			{
				StampCast(num7, ev.TargetId, ev.SourceId, ev.TimeMs);
				_dotCrit[DotCritKey(num7, ev.TargetId)] = (ev.Status & AttackStatus.Critical) != 0;
			}
			if (ev.Damage > 0)
			{
				PrepareBossDamage(ev.TimeMs, ev.SourceId, ev.TargetId, ev.TargetHpPct);
			}
			ApplyDamage(ev.TimeMs, ev.SourceId, ev.TargetId, ev.Damage, num7, ev.Status);
			ObserveSkillHitForCc(in ev, num7);
			if (ev.SourceId != 0 && ev.SourceId == _entities.SelfId)
			{
				_selfHitEv[ev.TargetId] = _evSeq;
				if (_pendingProc.Remove(ev.TargetId, out (long, ushort) value7) && _evSeq - value7.Item1 <= 2 && ElementFits(value7.Item2))
				{
					NoteProc(value7.Item2, ev.TargetId, fromEffect: false);
				}
			}
			if (ev.TargetHpPct > 0 || ev.Damage > 0)
			{
				uint resolvedSrc = (_opt.AttributeSummonsToOwner && ev.SourceId != 0) ? _entities.ResolveOwner(ev.SourceId) : ev.SourceId;
				Entity? srcEnt = (resolvedSrc != 0) ? _entities.Get(resolvedSrc) : null;
				bool srcIsHostileNpc = srcEnt != null && srcEnt.Kind == EntityKind.Npc && srcEnt.OwnerId == 0u && !srcEnt.LooksLikePet;
				NoteTargetHp(ev.TargetId, ev.TargetHpPct, ev.TimeMs, killedByHostileNpc: srcIsHostileNpc);
			}
			break;
		}
		case EventKind.DotDamage:
		{
			ushort num = MeterDefaults.CanonicalDamageSkill(ev.SkillId);
			if (IsIgnoredDamageItem(num, ev.Damage))
			{
				break;
			}
			Entity? dotTgt = _entities.Get(ev.TargetId);
			bool dotTargetIsFriendlySummon = dotTgt != null && (dotTgt.Kind == EntityKind.Summon
				|| (dotTgt.Kind == EntityKind.Npc && (dotTgt.OwnerId != 0u || dotTgt.LooksLikePet || (_names != null && _names.IsSummonedName(dotTgt.Name)))));
			bool flag = false;
			AttackStatus attackStatus = ev.Status;
			if (_dotCrit.TryGetValue(DotCritKey(num, ev.TargetId), out var value) & value)
			{
				attackStatus |= AttackStatus.Critical;
			}
			if (TryResolveCaster(num, ev.TargetId, ev.TimeMs, out var caster))
			{
				if (dotTargetIsFriendlySummon && !IsPvp(caster))
				{
					break;
				}
				if (ev.Damage > 0)
				{
					PrepareBossDamage(ev.TimeMs, caster, ev.TargetId, ev.TargetHpPct);
				}
				_dotsAttributed++;
				ApplyDamage(ev.TimeMs, caster, ev.TargetId, ev.Damage, num, attackStatus | AttackStatus.Estimated);
				flag |= ProcMine(caster, in ev);
			}
			else if (dotTargetIsFriendlySummon)
			{
				break;
			}
			else if (ev.LogId == 93)
			{
				bool targetIsPlayer = IsPvp(ev.TargetId);
				bool isKnownPlayerProc = (_names?.ProcElementBit(ev.SkillId) ?? 0) != 0
					|| (_names?.ProcSkillClass(ev.SkillId) ?? PlayerClass.Unknown) != PlayerClass.Unknown;
				bool hasActivePvp = targetIsPlayer
					&& _live.TryGetValue(ev.TargetId, out Encounter? curPvp)
					&& !curPvp.Closed
					&& IsPvpEncounter(curPvp);
				if (targetIsPlayer && !isKnownPlayerProc)
				{
					if (!_opt.PvpSessionsOnly && ev.Damage > 0)
					{
						Encounter? pveEnc = ResolveHostileNpcTakenEncounter(0u, ev.TargetId, ev.TimeMs);
						if (pveEnc != null)
						{
							pveEnc.AddDamageTaken(ev.TimeMs, 0u, ev.TargetId, ev.Damage, ev.SkillId, attackStatus | AttackStatus.Unassigned);
							if (ev.TimeMs > pveEnc.LastDamageMs)
							{
								pveEnc.LastDamageMs = ev.TimeMs;
							}
						}
					}
					_dotsUnattributed++;
					_entities.Touch(ev.TargetId, ev.TimeMs);
				}
				else if (TryLoneAttacker(ev.TargetId, out var player))
				{
					_dotsAttributed++;
					ApplyDamage(ev.TimeMs, player, ev.TargetId, ev.Damage, ev.SkillId, attackStatus | AttackStatus.Estimated);
					flag |= ProcMine(player, in ev);
				}
				else
				{
					List<uint> list = TryProcCandidates(ev.TargetId, ev.SkillId);
					if (list != null && list.Count > 0)
					{
						if (list.Count == 1)
						{
							_dotsAttributed++;
							ApplyDamage(ev.TimeMs, list[0], ev.TargetId, ev.Damage, ev.SkillId, attackStatus | AttackStatus.Estimated);
							flag |= ProcMine(list[0], in ev);
						}
						else
						{
							_dotsShared++;
							int count = list.Count;
							int num2 = ev.Damage / count;
							int num3 = ev.Damage % count;
							for (int i = 0; i < count; i++)
							{
								int num4 = num2 + ((i < num3) ? 1 : 0);
								if (num4 > 0)
								{
									ApplyDamage(ev.TimeMs, list[i], ev.TargetId, num4, ev.SkillId, attackStatus | AttackStatus.Shared);
								}
							}
						}
					}
					else if (targetIsPlayer && (!hasActivePvp || _opt.PvpSessionsOnly))
					{
						_dotsUnattributed++;
						_entities.Touch(ev.TargetId, ev.TimeMs);
					}
					else
					{
						_dotsOwnerless++;
						_entities.OnPlayerSpawn(4294901761u, ProcsActorName, ev.TimeMs, PlayerClass.Unknown, 0, 0);
						ApplyDamage(ev.TimeMs, 4294901761u, ev.TargetId, ev.Damage, ev.SkillId, attackStatus | AttackStatus.Unassigned);
					}
				}
			}
			else
			{
				_dotsUnattributed++;
				if (ev.Damage > 0)
				{
					_unresolved.TryGetValue(ev.SkillId, out (int, long) value2);
					_unresolved[ev.SkillId] = (value2.Item1 + 1, value2.Item2 + ev.Damage);
					if (_live.TryGetValue(ev.TargetId, out Encounter value3))
					{
						value3.UnresolvedDamage += ev.Damage;
					}
					else
					{
						_session.DetachedDamage += ev.Damage;
						_detachedDamageTargets.Add(ev.TargetId);
					}
				}
				_entities.Touch(ev.TargetId, ev.TimeMs);
			}
			if (!flag && ev.LogId == 93)
			{
				if (ProcFollowsMyHit(in ev))
				{
					flag = true;
				}
				else
				{
					_pendingProc[ev.TargetId] = (_evSeq, ev.SkillId);
				}
			}
			if (flag)
			{
				NoteProc(ev.SkillId, ev.TargetId, fromEffect: false);
			}
			if (ev.TargetId == _entities.SelfId && ev.Damage > 0)
			{
				FlushSyntheticCcWhere(_entities.SelfId, ev.TimeMs, static c => c == CcCategory.Sleep);
			}
			if (ev.TargetHpPct > 0 || ev.Damage > 0)
			{
				uint resolvedSrc = (_opt.AttributeSummonsToOwner && ev.SourceId != 0) ? _entities.ResolveOwner(ev.SourceId) : ev.SourceId;
				Entity? srcEnt = (resolvedSrc != 0) ? _entities.Get(resolvedSrc) : null;
				bool srcIsHostileNpc = srcEnt != null && srcEnt.Kind == EntityKind.Npc && srcEnt.OwnerId == 0u && !srcEnt.LooksLikePet;
				NoteTargetHp(ev.TargetId, ev.TargetHpPct, ev.TimeMs, killedByHostileNpc: srcIsHostileNpc);
			}
			break;
		}
		case EventKind.Heal:
			ObserveSelfCcBreak(ev.SourceId, ev.TargetId, ev.SkillId, 0, ev.TimeMs, isCastOrAttack: false);
			if (ev.TargetHpPct > 0)
			{
				ObservePlayerHealth(ev.TargetId, ev.TargetHpPct, ev.TimeMs);
			}
			ApplyHealing(ev);
			break;
		}
	}

	private static bool Same(float a, float b)
	{
		return BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
	}

	private void TryInferMapFromNpc(uint templateId)
	{
		if (_currentMap >= 300_000_000u && _currentMap < 400_000_000u)
		{
			return;
		}
		uint inferred = templateId switch
		{
			// Kamar Battlefield (301120000) exclusive NPCs & siege objects
			232853u or 233321u or 233322u or 233323u // General Varga
			or 233859u // Captain Avran (Kamar)
			or 233492u or 701984u or 701986u // Daeva of Zephyr Rearguard
			or 233494u // Centurion Telekesis
			or 701806u or 701902u // Kamar Cannon
			or 701943u or 701944u or 701945u // Elyos / Asmodian / Balaur Power Generator
				=> 301120000u,
			// Terath Dredgion (300440000)
			>= 219240u and <= 219264u
			or 219354u
			or (>= 219382u and <= 219389u)
			or (>= 284713u and <= 284737u)
			or (>= 701441u and <= 701454u)
			or (>= 730692u and <= 730700u)
				=> 300440000u,
			// Chantra Dredgion (300210000)
			>= 216854u and <= 216886u
			or (>= 217388u and <= 217398u)
			or 217615u or 217616u or 219353u
			or (>= 700838u and <= 700851u)
				=> 300210000u,
			// Dredgion / Baranath (300110000)
			>= 214805u and <= 214823u
			or (>= 216850u and <= 216853u)
			or (>= 700485u and <= 700498u)
				=> 300110000u,
			// Idgel Dome (301310000)
			234190u or 855009u // Destroyer Kunax
				=> 301310000u,
			_ => 0u
		};
		if (inferred == 0u || _currentMap == inferred)
		{
			return;
		}
		_currentMap = inferred;
		if (_session.MapId != inferred)
		{
			_session.MapId = inferred;
			_session.MapName = MapCatalog.Resolve(inferred);
		}
	}

	private void HardResetIdentities(long now)
	{
		StartNewSession(now, 0L);
		_currentMap = 0u;
		_currentInstance = 0u;
		_currentMapPersonal = false;
		ClearInstanceEnemies();
		if (_session.Fights.Count == 0 && _live.Count == 0)
		{
			_session.MapId = 0u;
			_session.MapName = "";
		}
		DoResetDrop();
		_entities = new EntityRegistry(_names);
		_castTable.Clear();
		_unresolved.Clear();
		_dotCrit.Clear();
		_group.Clear();
		_alliance.Clear();
		_groupId = 0u;
		_allianceId = 0u;
		_recentCasts.Clear();
		_playerPos.Clear();
		_selfX = 0f;
		_selfY = 0f;
		_selfZ = 0f;
		_effects.Clear();
		_effectCur = null;
		_effectRemainingCur = null;
		_activeCc.Clear();
		_ccClockMs.Clear();
		_recentNonGenericCcEnd.Clear();
		_pendingSpellCc.Clear();
		_syntheticCc.Clear();
		_recentCasterOnTarget.Clear();
		_selfHitEv.Clear();
		_pendingProc.Clear();
		_pendingResByTarget.Clear();
		_pendingAreaRes.Clear();
		_handOfReincarnation.Clear();
		_deathMs.Clear();
		_confirmedDeathMs.Clear();
		_provisionalKills.Clear();
		_awaitingSelf = false;
		_authSelfId = 0u;
		_stacks.Clear();
		_liveInventory.Clear();
		_kinahItem = 0u;
		_kinahTotal = -1L;
	}

	private bool IsRealPlayerActor(uint id)
	{
		if (id == 0u || id == ProcsActorId)
		{
			return false;
		}
		if (id == _entities.SelfId)
		{
			return true;
		}
		Entity? ent = _entities.Get(id);
		if (ent == null)
		{
			return false;
		}
		if (ent.Kind == EntityKind.Player)
		{
			return true;
		}
		if (ent.OwnerId != 0u)
		{
			uint owner = _entities.ResolveOwner(id);
			if (owner != 0u && owner != ProcsActorId)
			{
				if (owner == _entities.SelfId)
				{
					return true;
				}
				Entity? ownerEnt = _entities.Get(owner);
				return ownerEnt != null && ownerEnt.Kind == EntityKind.Player;
			}
		}
		return false;
	}

	private bool IsPvpHit(uint attackerId, uint targetId)
	{
		return attackerId != targetId && IsPvp(targetId) && IsRealPlayerActor(attackerId);
	}

	private int TouchBattle(long t)
	{
		if (t > 0L)
		{
			if (!_inActiveDuel && _session.CurrentBattleHasActivity && _session.LastCombatMs > 0L && t - _session.LastCombatMs >= 30000L)
			{
				_session.CurrentBattleIndex++;
				_session.CurrentBattleHasActivity = false;
			}
			if (t > _session.LastCombatMs)
			{
				_session.LastCombatMs = t;
			}
			_session.CurrentBattleHasActivity = true;
		}
		return _session.CurrentBattleIndex;
	}

	private Encounter NewEncounter(long t, uint targetId, bool countsForBattle = true)
	{
		if (_session.StartMs == 0L)
		{
			_session.StartMs = t;
		}
		bool flag = _detachedDamageTargets.Remove(targetId);
		int battleIdx = countsForBattle ? TouchBattle(t) : _session.CurrentBattleIndex;
		Encounter encounter = new Encounter(++_encounterSeq, t)
		{
			TargetId = targetId,
			BattleIndex = battleIdx
		};
		NoteIncomingCapture(encounter, targetId, flag ? CaptureFault.DetachedDamage : CaptureFault.None);
		return encounter;
	}

	private bool TryLoneAttacker(uint targetId, out uint player)
	{
		player = 0u;
		if (targetId == 0 || !_live.TryGetValue(targetId, out Encounter value) || value.Closed)
		{
			return false;
		}
		foreach (var (num2, combatantStats2) in value.Actors)
		{
			if (combatantStats2.TotalDamage <= 0 || num2 == ProcsActorId || num2 == targetId)
			{
				continue;
			}
			if (num2 != _entities.SelfId)
			{
				Entity entity = _entities.Get(num2);
				if (entity == null || entity.Kind != EntityKind.Player)
				{
					continue;
				}
			}
			if (player != 0 && player != num2)
			{
				player = 0u;
				return false;
			}
			player = num2;
		}
		return player != 0;
	}

	private List<uint>? TryProcCandidates(uint targetId, ushort skillId)
	{
		if (targetId == 0 || !_live.TryGetValue(targetId, out Encounter value) || value.Closed)
		{
			return null;
		}
		byte b = _names?.ProcElementBit(skillId) ?? 0;
		PlayerClass playerClass = _names?.ProcSkillClass(skillId) ?? PlayerClass.Unknown;
		if (b == 0 && playerClass == PlayerClass.Unknown)
		{
			return null;
		}
		_candBuf.Clear();
		foreach (var (num2, combatantStats2) in value.Actors)
		{
			if (combatantStats2.TotalDamage > 0 && num2 != ProcsActorId && num2 != targetId)
			{
				Entity entity = _entities.Get(num2);
				if ((num2 == _entities.SelfId || (entity != null && entity.Kind == EntityKind.Player)) && entity != null && ((b != 0) ? ((entity.GodstoneMask & b) != 0) : (entity.Class == playerClass)))
				{
					_candBuf.Add(num2);
				}
			}
		}
		if (_candBuf.Count <= 0)
		{
			return null;
		}
		return _candBuf;
	}

	private void DoReset()
	{
		DoResetDrop();
		_live.Clear();
		_retiredBossPhases.Clear();
		_autoTarget = 0u;
		_selection = -1;
		_viewSession = 0;
		_selectedBattle = 0;
		_selectedBossEncounter = 0;
		_bossAutoLocked = false;
		_bossAutoLockDismissedIndex = 0;
		_sessions.Clear();
		_session = new Session
		{
			Index = 1,
			MapId = _currentMap,
			MapName = MapCatalog.Resolve(_currentMap),
			SelfName = ((_entities.SelfId != 0) ? _entities.Display(_entities.SelfId) : "")
		};
		_encounterSeq = 0;
		_castTable.Clear();
		_unresolved.Clear();
		_dotCrit.Clear();
		_group.Clear();
		_alliance.Clear();
		_groupId = 0u;
		_allianceId = 0u;
		_recentCasts.Clear();
		_detachedDamageTargets.Clear();
	}

	public void Dispose()
	{
		_cts.Cancel();
		_reader?.Join(500);
		_aggregator?.Join(500);
		FlushSessionOnDispose();
#if !PUBLIC_RELEASE
		_packetRecorder?.Dispose();
#endif
		_cts.Dispose();
		_source.Dispose();
	}

	private void FlushSessionOnDispose()
	{
		try
		{
			if (SessionSaved == null)
			{
				return;
			}
			long now = Now();
			FlushAllCc(now);
			foreach (Encounter item in _live.Values.ToList())
			{
				if (!item.Closed)
				{
					CloseEncounter(item);
				}
			}
			SavedSessionRecord? rec = BuildSavedSessionRecord(_session, now);
			if (rec != null)
			{
				SessionSaved.Invoke(rec);
			}
		}
		catch
		{
		}
	}

	private Encounter? MostRecentLive()
	{
		Encounter encounter = null;
		foreach (Encounter value in _live.Values)
		{
			if (!value.Closed && (encounter == null || value.LastDamageMs > encounter.LastDamageMs))
			{
				encounter = value;
			}
		}
		return encounter;
	}

	private void StartNewSession(long now, long endAt = 0L, bool keepViewing = false)
	{
		FlushAllCc(now);
		foreach (Encounter item in _live.Values.ToList())
		{
			if (!item.Closed)
			{
				FinishEncounter(item, "session_ended", now);
			}
		}
		_retiredBossPhases.Clear();
		_detachedDamageTargets.Clear();
		_selectedBattle = 0;
		_selectedBossEncounter = 0;
		_bossAutoLocked = false;
		_bossAutoLockDismissedIndex = 0;
		_castTable.Clear();
		_recentCasts.Clear();
		_dotCrit.Clear();
		_lastConsumableEnd.Clear();
		bool hasDamage = _opt.PvpSessionsOnly
			? (_session.PvpTotals.TotalDamage > 0L || _session.PvpTotals.Actors.Values.Any((CombatantStats st) => st.TotalDamage > 0L || st.DamageTaken > 0L) || _session.Fights.Any((Encounter f) => IsPvpEncounter(f) && f.TotalDamage > 0L))
			: (_session.TotalDamage > 0L || _session.DetachedDamage > 0L || _session.Totals.Actors.Values.Any((CombatantStats st) => st.TotalDamage > 0L || st.DamageTaken > 0L));
		bool hasDuelResult = _session.IsDuelSession && (_session.DuelWins + _session.DuelLosses + _session.DuelDraws > 0);
		if (!hasDamage && !hasDuelResult)
		{
			_session = new Session
			{
				Index = _session.Index,
				StartMs = now,
				StartedUtc = DateTimeOffset.UtcNow,
				MapId = _currentMap,
				MapName = MapCatalog.Resolve(_currentMap),
				SelfName = ((_entities.SelfId != 0) ? _entities.Display(_entities.SelfId) : "")
			};
			_viewSession = 0;
			_selectedBattle = 0;
			_selectedBossEncounter = 0;
			_autoTarget = 0u;
			_inActiveDuel = false;
			_duelOpponentId = 0u;
			_duelOpponentName = "";
			_duelEndedMs = 0L;
			DoResetDrop();
#if !PUBLIC_RELEASE
			_packetRecorder?.OnSessionEnded(_session.Guid);
#endif
			return;
		}
		long num = endAt;
		if (num == 0L)
		{
			foreach (Encounter fight in _session.Fights)
			{
				if (fight.EndMs > num)
				{
					num = fight.EndMs;
				}
			}
		}
		_session.EndMs = ((num != 0L) ? num : now);
		_session.EndedUtc = DateTimeOffset.UtcNow;
		if (_session.MapId == 0 && _currentMap != 0)
		{
			_session.MapId = _currentMap;
			_session.MapName = MapCatalog.Resolve(_currentMap);
		}
		if (string.IsNullOrEmpty(_session.SelfName) && _entities.SelfId != 0)
		{
			_session.SelfName = _entities.Display(_entities.SelfId);
		}
		_session.ArchivedRows = BuildRows(_session.Totals, 0u, now, out var total, allSkills: false, scoped: false);
		_session.ArchivedPvpRows = BuildRows(_session.PvpTotals, 0u, now, out total, allSkills: false, scoped: false);
		SavedSessionRecord? savedRecord = BuildSavedSessionRecord(_session, now);
		if (savedRecord != null)
		{
			EmitSessionSaved(savedRecord);
		}
		_sessions.Insert(0, _session);
		while (_sessions.Count > _opt.SessionDepth)
		{
			_sessions.RemoveAt(_sessions.Count - 1);
		}
		_session = new Session
		{
			Index = _session.Index + 1,
			StartMs = now,
			StartedUtc = DateTimeOffset.UtcNow,
			MapId = _currentMap,
			MapName = MapCatalog.Resolve(_currentMap),
			SelfName = ((_entities.SelfId != 0) ? _entities.Display(_entities.SelfId) : "")
		};
#if !PUBLIC_RELEASE
		_packetRecorder?.OnSessionEnded(_session.Guid);
#endif
		_autoTarget = 0u;
		_selectedBattle = 0;
		_selectedBossEncounter = 0;
		_bossAutoLocked = false;
		_bossAutoLockDismissedIndex = 0;
		_inActiveDuel = false;
		_duelOpponentId = 0u;
		_duelOpponentName = "";
		_duelEndedMs = 0L;
		_confirmedDeathMs.Clear();
		DoResetDrop();
		_viewSession = ((keepViewing && _viewSession == 0) ? _sessions[0].Index : 0);
	}

	private void HandleDuelStart(long timeMs, uint oppId)
	{
		string oppName = (oppId != 0u) ? (_entities.Get(oppId)?.Name ?? "") : "";
		if (oppName.StartsWith('#') || string.IsNullOrWhiteSpace(oppName) || string.Equals(oppName, "Unnamed", StringComparison.OrdinalIgnoreCase))
		{
			oppName = "";
		}
		bool sameOpponent = _session.IsDuelSession && (
			(oppId != 0u && _session.DuelOpponentId == oppId) ||
			(!string.IsNullOrEmpty(oppName) && string.Equals(_session.DuelOpponentName, oppName, StringComparison.OrdinalIgnoreCase)));
		if (sameOpponent)
		{
			FlushAllCc(timeMs);
			foreach (Encounter enc in _live.Values.ToList())
			{
				if (!enc.Closed)
				{
					FinishEncounter(enc, "duel_rematch", timeMs);
				}
			}
			if (_session.CurrentBattleHasActivity)
			{
				_session.CurrentBattleIndex++;
				_session.CurrentBattleHasActivity = false;
			}
			if (_session.DuelOpponentId == 0u && oppId != 0u)
			{
				_session.DuelOpponentId = oppId;
			}
			if ((string.IsNullOrEmpty(_session.DuelOpponentName) || string.Equals(_session.DuelOpponentName, "Unnamed", StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrEmpty(oppName))
			{
				_session.DuelOpponentName = oppName;
				_session.MapName = $"Duel vs {oppName}";
			}
		}
		else
		{
			StartNewSession(timeMs, 0L);
			_session.IsDuelSession = true;
			_session.DuelOpponentId = oppId;
			_session.DuelOpponentName = oppName;
			_session.MapName = string.IsNullOrEmpty(oppName) ? "Duel" : $"Duel vs {oppName}";
		}
		_inActiveDuel = true;
		_duelOpponentId = oppId;
		_duelOpponentName = _session.DuelOpponentName;
		_duelEndedMs = 0L;
	}

	private void HandleDuelResult(long timeMs, int resultRaw, string rawOppName)
	{
		DuelsSeen++;
		uint selfId = _entities.SelfId;
		Entity? oppEnt = (!string.IsNullOrWhiteSpace(rawOppName)) ? _entities.FindPlayer(rawOppName) : null;
		uint oppId = oppEnt?.Id ?? ((_duelOpponentId != 0u) ? _duelOpponentId : _session.DuelOpponentId);
		if (oppEnt == null && oppId != 0u)
		{
			oppEnt = _entities.Get(oppId);
		}
		if (oppId == 0u)
		{
			Dictionary<uint, long> scores = new Dictionary<uint, long>();
			foreach (Encounter enc in _live.Values)
			{
				if (enc.Closed)
				{
					continue;
				}
				bool encInvolvesSelf = selfId != 0u && (enc.TargetId == selfId || enc.Actors.ContainsKey(selfId));
				if (!encInvolvesSelf)
				{
					continue;
				}
				foreach (KeyValuePair<uint, CombatantStats> kv in enc.Actors)
				{
					if (kv.Key == 0u || kv.Key == selfId)
					{
						continue;
					}
					Entity? cand = _entities.Get(kv.Key);
					if (cand != null && cand.Kind != EntityKind.Player)
					{
						continue;
					}
					long s = kv.Value.TotalDamage + kv.Value.DamageTaken;
					if (s > 0L)
					{
						scores[kv.Key] = scores.GetValueOrDefault(kv.Key) + s;
					}
				}
				if (enc.TargetId != 0u && enc.TargetId != selfId && enc.TotalDamage > 0L)
				{
					Entity? tgtCand = _entities.Get(enc.TargetId);
					if (tgtCand == null || tgtCand.Kind == EntityKind.Player)
					{
						scores[enc.TargetId] = scores.GetValueOrDefault(enc.TargetId) + enc.TotalDamage;
					}
				}
			}
			if (scores.Count == 0)
			{
				foreach (KeyValuePair<uint, CombatantStats> kv in _session.Totals.Actors)
				{
					if (kv.Key == 0u || kv.Key == selfId)
					{
						continue;
					}
					Entity? cand = _entities.Get(kv.Key);
					if (cand != null && cand.Kind != EntityKind.Player)
					{
						continue;
					}
					long s = kv.Value.TotalDamage + kv.Value.DamageTaken;
					if (s > 0L)
					{
						scores[kv.Key] = scores.GetValueOrDefault(kv.Key) + s;
					}
				}
			}
			long bestDmg = 0L;
			foreach (KeyValuePair<uint, long> kv in scores)
			{
				if (kv.Value > bestDmg)
				{
					bestDmg = kv.Value;
					oppId = kv.Key;
				}
			}
			if (oppId != 0u)
			{
				oppEnt = _entities.Get(oppId);
			}
		}
		if (oppId != 0u && !string.IsNullOrWhiteSpace(rawOppName))
		{
			Entity touchedOpp = _entities.Touch(oppId, timeMs);
			touchedOpp.Kind = EntityKind.Player;
			if (string.IsNullOrEmpty(touchedOpp.Name))
			{
				touchedOpp.Name = rawOppName;
			}
			oppEnt = touchedOpp;
		}
		string oppName = !string.IsNullOrWhiteSpace(rawOppName) ? rawOppName : (!string.IsNullOrEmpty(_session.DuelOpponentName) ? _session.DuelOpponentName : ((oppId != 0u) ? (_entities.Get(oppId)?.Name ?? "") : ""));
		if (oppName.StartsWith('#') || string.Equals(oppName, "Unnamed", StringComparison.OrdinalIgnoreCase))
		{
			oppName = "";
		}
		string selfName = (selfId != 0u) ? _entities.Display(selfId) : "";
		PlayerClass selfCls = (selfId != 0u) ? (_entities.Get(selfId)?.Class ?? PlayerClass.Unknown) : PlayerClass.Unknown;
		PlayerClass oppCls = oppEnt?.Class ?? PlayerClass.Unknown;

		Raise(new Notification(NotificationKind.Duel, ProcKind.None, oppName, resultRaw, 0, oppCls, selfName, selfCls));

		if (!_session.IsDuelSession)
		{
			_session.IsDuelSession = true;
			_session.DuelOpponentId = oppId;
			_session.DuelOpponentName = oppName;
			_session.MapName = string.IsNullOrEmpty(oppName) ? "Duel" : $"Duel vs {oppName}";
		}
		else
		{
			if (_session.DuelOpponentId == 0u && oppId != 0u)
			{
				_session.DuelOpponentId = oppId;
			}
			if ((string.IsNullOrEmpty(_session.DuelOpponentName) || string.Equals(_session.DuelOpponentName, "Unnamed", StringComparison.OrdinalIgnoreCase)) && !string.IsNullOrEmpty(oppName))
			{
				_session.DuelOpponentName = oppName;
				_session.MapName = $"Duel vs {oppName}";
			}
		}

		DuelOutcome outcome = (DuelOutcome)resultRaw;
		if (outcome == DuelOutcome.Won)
		{
			_session.DuelWins++;
			_session.Kills++;
			if (selfId != 0u)
			{
				_session.ScoreOf(selfId).Kills++;
			}
			if (oppId != 0u)
			{
				_session.ScoreOf(oppId).Deaths++;
			}
			_session.LogPvp(new Session.PvpEvent(timeMs, selfId, selfName, selfCls, oppId, oppName, oppCls));
		}
		else if (outcome == DuelOutcome.Lost)
		{
			_session.DuelLosses++;
			_session.Deaths++;
			if (selfId != 0u)
			{
				_session.ScoreOf(selfId).Deaths++;
			}
			if (oppId != 0u)
			{
				_session.ScoreOf(oppId).Kills++;
			}
			_session.LogPvp(new Session.PvpEvent(timeMs, oppId, oppName, oppCls, selfId, selfName, selfCls));
		}
		else
		{
			_session.DuelDraws++;
		}

		if (_session.DuelWins > _session.DuelLosses)
		{
			_session.Outcome = SessionOutcome.Win;
		}
		else if (_session.DuelLosses > _session.DuelWins)
		{
			_session.Outcome = SessionOutcome.Lose;
		}
		else
		{
			_session.Outcome = SessionOutcome.Unknown;
		}
		_session.OutcomeAuthoritative = true;

		FlushAllCc(timeMs);
		foreach (Encounter enc in _live.Values.ToList())
		{
			if (!enc.Closed)
			{
				FinishEncounter(enc, "duel_ended", timeMs);
			}
		}
		_inActiveDuel = false;
		_duelOpponentId = oppId;
		_duelOpponentName = _session.DuelOpponentName;
		_duelEndedMs = timeMs;
		_session.EndMs = timeMs;
		_session.EndedUtc = DateTimeOffset.UtcNow;

		SavedSessionRecord? duelRec = BuildSavedSessionRecord(_session, timeMs);
		if (duelRec != null)
		{
			EmitSessionSaved(duelRec);
		}
	}

	private void MaybeCloseEncounter(long now)
	{
		if (_retiredBossPhases.Count != 0)
		{
			foreach (var (key, tuple2) in _retiredBossPhases)
			{
				if (now > tuple2.Item2 || tuple2.Item1.Closed)
				{
					_retiredBossPhases.Remove(key);
				}
			}
		}
		List<(Encounter, string)> list = null;
		foreach (Encounter value in _live.Values)
		{
			if (value.Closed)
			{
				continue;
			}
			bool flag = value.DeathMs != 0L && now - Math.Max(value.LastDamageMs, value.DeathMs) > _opt.DeathGraceMs;
			long? bossPhaseExitMs = value.BossPhaseExitMs;
			if (bossPhaseExitMs.HasValue)
			{
				long valueOrDefault = bossPhaseExitMs.GetValueOrDefault();
				Entity? entity = _entities.Get(value.TargetId);
				if (entity != null && entity.Removed)
				{
					if (now - valueOrDefault > _opt.BossPhaseWindowMs && (value.DeathMs == 0L || flag))
					{
						(list ?? (list = new List<(Encounter, string)>())).Add((value, (value.DeathMs != 0L) ? "final_kill" : "successor_timeout"));
					}
					continue;
				}
			}
			if (flag || now - value.LastDamageMs > _opt.AbandonMs)
			{
				(list ?? (list = new List<(Encounter, string)>())).Add((value, flag ? "final_kill" : "abandoned"));
			}
		}
		if (list == null)
		{
			return;
		}
		foreach (var (fight, reason) in list)
		{
			FinishEncounter(fight, reason, now);
		}
	}

	private void NoteTargetHp(uint targetId, byte hp, long now, bool killedByHostileNpc = false)
	{
		if (hp > 100)
		{
			return;
		}
		if (targetId != 0)
		{
			Entity? hpEnt = _entities.Get(targetId);
			if (hpEnt != null)
			{
				hpEnt.LastHpPct = hp;
			}
		}
		ObservePlayerHealth(targetId, hp, now);
		if (targetId == 0 || !_live.TryGetValue(targetId, out Encounter value) || value.Closed)
		{
			return;
		}
		if (value.DeathMs != 0L && hp > 0 && hp <= 2 && now - value.DeathMs <= 1500L)
		{
			return;
		}
		if (hp != 0 && value.FirstHp == 0)
		{
			value.FirstHp = hp;
		}
		value.CurrentHp = hp;
		value.Chart.AddHpSample(now, hp);
		if (hp == 0)
		{
			FlushTargetCc(targetId, now);
			if (value.DeathMs == 0L)
			{
				value.DeathMs = now;
				if (!(killedByHostileNpc && IsPvp(targetId)) && !HoldBossPhase(value, now, "zero_hp_wait"))
				{
					OnTargetDied(value, now);
				}
			}
			return;
		}
		if (value.DeathMs != 0L)
		{
			value.DeathMs = 0L;
			if (value.BossPhaseExitMs.HasValue)
			{
				Entity? entity = _entities.Get(targetId);
				if (entity == null || !entity.Removed)
				{
					LogBossDecision(value, "same_target_resumed", now);
					value.BossPhaseExitMs = null;
				}
			}
		}
		if (hp < 100)
		{
			value.SawBelowFull = true;
			if (hp < value.MinHp)
			{
				value.MinHp = hp;
			}
		}
		else if (value.SawBelowFull)
		{
			if (value.MinHp > _opt.ResetEngageHp && value.BossPhaseCount == 1)
			{
				value.SawBelowFull = false;
				value.MinHp = 100;
				value.RearmStart = true;
				value.Rearmed = true;
			}
			else if (now - value.LastDamageMs >= _opt.ResetQuietMs)
			{
				FinishEncounter(value, "reset_full_hp", now);
			}
		}
	}

	private void CloseEncounter(Encounter c)
	{
		if (!c.Closed)
		{
			if (_bossAutoLocked && _selectedBossEncounter == c.Index)
			{
				// Auto-locked PvE boss died/finished: return automatically to full dungeon Session DPS
				_selectedBossEncounter = 0;
				_bossAutoLocked = false;
				_bossAutoLockDismissedIndex = c.Index;
			}
			if (c.TargetId != 0)
			{
				FlushTargetCc(c.TargetId, (c.LastDamageMs > 0L) ? c.LastDamageMs : Now());
			}
			if (c.DeathMs != 0L && c.BossPhaseExitMs.HasValue)
			{
				OnTargetDied(c, c.DeathMs);
			}
			c.EndMs = c.LastDamageMs;
			c.Title = _entities.Display((c.TargetId != 0) ? c.TargetId : c.PrimaryTarget());
			c.ClosedRows = BuildRows(c, 0u, c.EndMs, out var _, allSkills: true, scoped: false);
			if (c.ClosedRows.Count > 30)
			{
				for (int i = 30; i < c.ClosedRows.Count; i++)
				{
					c.ClosedRows[i].Skills = EmptySkills;
					c.ClosedRows[i].TakenSkills = EmptySkills;
					c.ClosedRows[i].CcSkills = EmptySkills;
					c.ClosedRows[i].CcTakenSkills = EmptySkills;
				}
			}
		}
		_live.Remove(c.TargetId);
		if ((c.TotalDamage <= 0 && c.TotalHealing <= 0 && c.TotalCcMs <= 0) || c.Filed)
		{
			return;
		}
		c.Filed = true;
		_session.Totals.FoldActorsFrom(c);
		bool flag = IsPvpEncounter(c);
		if (flag)
		{
			_session.PvpTotals.FoldActorsFrom(c);
		}
		if (c.Rearmed && !c.SawBelowFull && c.DeathMs == 0L)
		{
			return;
		}
		_session.FightCount++;
		long spanStart = (c.FirstDamageMs > 0L) ? c.FirstDamageMs : c.StartMs;
		long spanEnd = Math.Max(spanStart, (c.LastDamageMs > 0L) ? Math.Min(c.EndMs, c.LastDamageMs) : c.EndMs);
		_session.AddSpan(spanStart, spanEnd);
		if (flag)
		{
			_session.PvpFightCount++;
			_session.AddPvpSpan(spanStart, spanEnd);
		}
		Func<bool>? wantKillReports = WantKillReports;
		if (wantKillReports != null && wantKillReports())
		{
			RankingKill rankingKill = TryBuildKill(c);
			if (rankingKill != null)
			{
				KillReports.Add(rankingKill);
				if (KillReports.Count > 100)
				{
					KillReports.RemoveAt(0);
				}
				BossKilled?.Invoke(rankingKill);
			}
		}
		_session.Fights.Insert(0, c);
		while (_session.Fights.Count > _opt.HistoryDepth)
		{
			_session.Fights.RemoveAt(_session.Fights.Count - 1);
		}
		if (_session.MapId == 0 && _currentMap != 0)
		{
			_session.MapId = _currentMap;
			_session.MapName = MapCatalog.Resolve(_currentMap);
		}
		if (string.IsNullOrEmpty(_session.SelfName) && _entities.SelfId != 0)
		{
			_session.SelfName = _entities.Display(_entities.SelfId);
		}
		SavedSessionRecord? incrementalSave = BuildSavedSessionRecord(_session, c.EndMs);
		if (incrementalSave != null)
		{
			EmitSessionSaved(incrementalSave);
		}
		for (int j = TimelineDepth; j < _session.Fights.Count; j++)
		{
			Encounter encounter = _session.Fights[j];
			if (encounter.LogsDropped)
			{
				break;
			}
			foreach (var (_, combatantStats2) in encounter.Actors)
			{
				combatantStats2.Log = null;
				combatantStats2.LogTruncated = false;
				combatantStats2.TakenLog = null;
				combatantStats2.TakenLogTruncated = false;
			}
			encounter.LogsDropped = true;
		}
	}

	private void ApplyHealing(CombatEvent ev)
	{
		if (ev.Damage <= 0)
		{
			return;
		}
		uint caster = ev.SourceId;
		bool estimated = caster == 0;
		if (!estimated && IsRealPlayerActor(caster))
		{
			NotePlayerAliveAction(caster, ev.TimeMs);
		}
		if (caster == 0 && !TryResolveCaster(ev.SkillId, ev.TargetId, ev.TimeMs, out caster))
		{
			KeepUnassigned(HealingAssignment.UnknownHealer);
			return;
		}
		_entities.Touch(caster, ev.TimeMs);
		uint num = (_opt.AttributeSummonsToOwner ? _entities.ResolveOwner(caster) : caster);
		uint target = (_opt.AttributeSummonsToOwner ? _entities.ResolveOwner(ev.TargetId) : ev.TargetId);
		if (_session.IsDuelSession)
		{
			uint selfId = _entities.SelfId;
			bool srcIsDuel = (selfId != 0u && num == selfId) || (_duelOpponentId != 0u && num == _duelOpponentId);
			bool tgtIsDuel = (selfId != 0u && target == selfId) || (_duelOpponentId != 0u && target == _duelOpponentId);
			if (!srcIsDuel || !tgtIsDuel)
			{
				return;
			}
		}
		if (_opt.PvpSessionsOnly && !IsRealPlayerActor(num))
		{
			return;
		}
		IEnumerable<Encounter> healPool = _opt.PvpSessionsOnly
			? _live.Values.Where(IsPvpEncounter)
			: _live.Values;
		var (encounter, why) = HealingAttribution.Resolve(healPool, num, target, ev.TimeMs, _opt.IdleGapMs);
		if (encounter == null)
		{
			KeepUnassigned(why);
			return;
		}
		if (!encounter.Actors.ContainsKey(num))
		{
			FlushPrebuffs(encounter, num, ev.TimeMs);
		}
		encounter.AddHealing(ev.TimeMs, num, ev.Damage, ev.SkillId, ev.TargetId, estimated);
		if (ev.SourceId != 0 && IsConsumableSkill(ev.SkillId, out string healConsName, out string healConsIcon))
		{
			RecordPlayerItemUse(num, ev.TimeMs, 0u, healConsName, healConsIcon);
		}
		void KeepUnassigned(HealingAssignment reason)
		{
			_session.RecordUnassignedHeal(new UnassignedHeal(ev.TimeMs, ev.SourceId, ev.TargetId, ev.SkillId, ev.Damage, reason));
		}
	}

	public void ResetDrop()
	{
		_dropResetRequested = true;
	}

	private void DoResetDrop()
	{
		_dropKinah = (_dropExp = (_dropAp = (_dropApLost = (_dropMobs = (_dropShards = 0L)))));
		_dropSince = DateTime.UtcNow;
		_loot.Clear();
		_lootClasses.Clear();
		_rolls.Clear();
		_lastRoll = null;
		_lootVersion++;
	}

	private static bool IsPickup(int type)
	{
		if (type != 25)
		{
			return type == 107;
		}
		return true;
	}

	private RollSession? FindRoll(uint corpse, int index, uint item)
	{
		for (int num = _rolls.Count - 1; num >= 0; num--)
		{
			RollSession rollSession = _rolls[num];
			if (rollSession.Corpse == corpse && rollSession.Index == index && rollSession.Item == item)
			{
				return rollSession;
			}
		}
		return null;
	}

	private RollSession NewRoll(uint corpse, int index, uint item)
	{
		RollSession rollSession = new RollSession
		{
			Corpse = corpse,
			Index = index,
			Item = item,
			OpenedLocal = DateTime.Now
		};
		Entity entity = _entities.Get(corpse);
		rollSession.Mob = ((entity != null && entity.Kind == EntityKind.Npc) ? _entities.Display(corpse) : "");
		RollSession rollSession2 = rollSession;
		_rolls.Add(rollSession2);
		if (_rolls.Count > 500)
		{
			_rolls.RemoveAt(0);
		}
		RollSessionsSeen++;
		return rollSession2;
	}

	private void OnLootRoll(in CombatEvent ev)
	{
		uint targetId = ev.TargetId;
		uint templateId = ev.TemplateId;
		uint player = ev.SourceId;
		int skillId = ev.SkillId;
		RollSession rollSession = FindRoll(targetId, skillId, templateId);
		if (player == 0 && ev.Damage != -1)
		{
			if (rollSession == null || rollSession.Done || rollSession.Entries.Count > 0)
			{
				NewRoll(targetId, skillId, templateId);
			}
		}
		else
		{
			if (rollSession == null)
			{
				rollSession = NewRoll(targetId, skillId, templateId);
			}
			string text = _entities.Get(player)?.Name;
			if (text != null && text.Length > 0)
			{
				rollSession.Names[player] = text;
			}
			if (ev.Damage == -1)
			{
				rollSession.Done = true;
				rollSession.Winner = ((player > 1) ? player : 0u);
				RollWinnersSeen++;
				if (rollSession.Winner == 0)
				{
					RollAllPassedSeen++;
				}
			}
			else
			{
				bool item = player == _entities.SelfId;
				int num = rollSession.Entries.FindIndex(((uint Player, int Value, bool IsMe) x) => x.Player == player);
				if (num >= 0)
				{
					rollSession.Entries[num] = (player, ev.Damage, item);
				}
				else
				{
					rollSession.Entries.Add((player, ev.Damage, item));
				}
				_lastRoll = (rollSession, player);
				RollsSeen++;
			}
		}
		_lootVersion++;
	}

	private IReadOnlyList<LootRollRow> RollRows(uint item, string me)
	{
		List<LootRollRow> list = null;
		for (int num = _rolls.Count - 1; num >= 0; num--)
		{
			RollSession r = _rolls[num];
			if (r.Item == item)
			{
				List<LootRollEntry> list2 = new List<LootRollEntry>(r.Entries.Count);
				foreach (var (num2, num3, flag) in r.Entries)
				{
					object obj;
					if (!flag)
					{
						if (!r.Names.TryGetValue(num2, out string value))
						{
							string text = _entities.Get(num2)?.Name;
							obj = ((text != null && text.Length > 0) ? text : MeterMeasure.Text("Unnamed"));
						}
						else
						{
							obj = value;
						}
					}
					else
					{
						obj = me;
					}
					string name = (string)obj;
					list2.Add(new LootRollEntry(name, num3, num3 == 0, flag, r.Done && num2 == r.Winner));
				}
				list2.Sort((LootRollEntry a, LootRollEntry b) =>
				{
					if (a.Passed == b.Passed)
					{
						return b.Value.CompareTo(a.Value);
					}
					return a.Passed ? 1 : (-1);
				});
				(list ?? (list = new List<LootRollRow>())).Add(new LootRollRow
				{
					Time = r.OpenedLocal.ToString("HH:mm"),
					Mob = r.Mob,
					Entries = list2,
					Done = r.Done,
					AllPassed = (r.Done && r.Winner == 0),
					MeWon = (r.Done && r.Winner != 0 && r.Entries.Exists(((uint Player, int Value, bool IsMe) x) => x.Player == r.Winner && x.IsMe))
				});
			}
		}
		IReadOnlyList<LootRollRow> readOnlyList = list;
		return readOnlyList ?? Array.Empty<LootRollRow>();
	}

	private string MyName()
	{
		if (_entities.SelfId == 0)
		{
			return "";
		}
		return _entities.Display(_entities.SelfId);
	}

	private void OnItemListed(in CombatEvent ev)
	{
		if (!ev.Replay || !_liveInventory.Contains(ev.SourceId))
		{
			if (!ev.Replay)
			{
				_liveInventory.Add(ev.SourceId);
			}
			_stacks[ev.SourceId] = (ev.TemplateId, ev.Amount);
		}
	}

	private void OnItemAdd(in CombatEvent ev)
	{
		_liveInventory.Add(ev.SourceId);
		_stacks[ev.SourceId] = (ev.TemplateId, ev.Amount);
		if (IsPickup(ev.Damage))
		{
			NoteLoot(null, ev.TemplateId, ev.Amount, ev.TimeMs);
		}
	}

	private void OnItemStack(in CombatEvent ev)
	{
		if (ev.Replay && _liveInventory.Contains(ev.SourceId))
		{
			return;
		}
		if (!ev.Replay)
		{
			_liveInventory.Add(ev.SourceId);
		}
		uint num;
		long num2;
		if (_stacks.TryGetValue(ev.SourceId, out (uint, long) value) && value.Item1 != 0)
		{
			(num, num2) = value;
		}
		else
		{
			string name = ev.Name;
			if (name == null || name.Length <= 0)
			{
				num = _names?.ItemTemplateByNameId(ev.TemplateId) ?? 0;
			}
			else
			{
				num = (TryItemLink(name, out var templateId) ? templateId : (_names?.ItemTemplateByName(name) ?? 0));
			}
			num2 = (_stacks.TryGetValue(ev.SourceId, out value) ? value.Item2 : (-1));
		}
		_stacks[ev.SourceId] = (num, ev.Amount);
		if (!ev.Replay && num != 0 && num2 > 0 && ev.Amount < num2)
		{
			uint selfId = _entities.SelfId;
			if (selfId != 0)
			{
				if (ev.Amount == num2 - 1 && IsDispelPotionItem(num))
				{
					FlushSyntheticCcWhere(selfId, ev.TimeMs, static c => c is CcCategory.Root or CcCategory.Sleep or CcCategory.Silence or CcCategory.Blind or CcCategory.Bind or CcCategory.Paralyze or CcCategory.Polymorph);
				}
				ItemInfo? info = _names?.ResolveItem(num);
				if (IsTimelineConsumableItem(num, info))
				{
					string itemName = (info.HasValue && !string.IsNullOrWhiteSpace(info.Value.Name)) ? info.Value.Name : (ev.Name ?? "");
					string itemIcon = (info.HasValue && !string.IsNullOrWhiteSpace(info.Value.Icon)) ? info.Value.Icon : "";
					if (!string.IsNullOrWhiteSpace(itemName))
					{
						RecordPlayerItemUse(selfId, ev.TimeMs, num, itemName, itemIcon);
					}
				}
			}
		}
		if (ev.Replay || !IsPickup(ev.Damage))
		{
			return;
		}
		if (num == 0 || num2 < 0)
		{
			LootMissingBaselinesSeen++;
			return;
		}
		long num3 = ev.Amount - num2;
		if (num3 > 0)
		{
			NoteLoot(null, num, num3, ev.TimeMs);
		}
	}

	private bool IsDispelPotionItem(uint templateId)
	{
		if (templateId is 162000022u or 162000023u or 162000105u or 162000106u or 162000116u or 162000923u)
		{
			return true;
		}
		if (templateId < 162000000u || templateId >= 163000000u)
		{
			return false;
		}
		string? itemName = _names?.ResolveItem(templateId)?.Name;
		if (string.IsNullOrEmpty(itemName))
		{
			return false;
		}
		return itemName.IndexOf("Healing Potion", StringComparison.OrdinalIgnoreCase) >= 0
			|| itemName.IndexOf("Health Potion", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static bool IsTimelineConsumableItem(uint templateId, ItemInfo? info)
	{
		if (templateId < 160000000u || templateId >= 165000000u)
		{
			return false;
		}
		if (templateId is >= 163000000u and < 164000000u)
		{
			return false;
		}
		return info.HasValue && !string.IsNullOrWhiteSpace(info.Value.Name);
	}

	private bool IsConsumableSkill(ushort skillId, out string name, out string icon)
	{
		name = "";
		icon = "";
		if (skillId == 0 || _names == null)
		{
			return false;
		}
		string? skIcon = _names.SkillIcon(skillId);
		string? skName = _names.ResolveSkill(skillId);
		if (!string.IsNullOrEmpty(skName) && (skName.Contains("_SHAPE_INVISIBLE", StringComparison.OrdinalIgnoreCase) || skName.StartsWith("Classic_Candy_SHAPE_", StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		bool isItemIcon = !string.IsNullOrEmpty(skIcon) && skIcon.StartsWith("icon_item", StringComparison.OrdinalIgnoreCase);
		bool isConsumableName = false;
		if (!isItemIcon && skillId >= 9000 && !string.IsNullOrEmpty(skName))
		{
			isConsumableName =
				skName.Contains("Potion", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Serum", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Scroll", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Jelly", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Elixir", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Panacea", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Resurrection", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Candy", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Food", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Vial", StringComparison.OrdinalIgnoreCase) ||
				skName.Contains("Draught", StringComparison.OrdinalIgnoreCase);
		}
		if (!isItemIcon && !isConsumableName)
		{
			return false;
		}
		name = !string.IsNullOrWhiteSpace(skName) ? skName : MeterMeasure.Format("SkillFallback", skillId);
		icon = skIcon ?? "";
		return true;
	}

	private void RecordPlayerItemUse(uint actorId, long t, uint templateId, string name, string icon)
	{
		if (actorId == 0u || string.IsNullOrWhiteSpace(name))
		{
			return;
		}
		if (_session.IsDuelSession && _duelOpponentId != 0u)
		{
			uint selfId = _entities.SelfId;
			if ((selfId != 0u && actorId != selfId) && actorId != _duelOpponentId)
			{
				return;
			}
		}
		if (_session.StartMs == 0L)
		{
			_session.StartMs = t;
		}
		long totBase = _session.StartMs;
		int totOff = (int)Math.Clamp(t - totBase, 0L, int.MaxValue);
		_session.Totals.Actor(actorId).RecordItemUse(totOff, templateId, name, icon);
		if (_session.IsDuelSession || _opt.PvpSessionsOnly)
		{
			int pvpOff = (int)Math.Clamp(t - totBase, 0L, int.MaxValue);
			_session.PvpTotals.Actor(actorId).RecordItemUse(pvpOff, templateId, name, icon);
		}
		foreach (Encounter enc in _live.Values)
		{
			if (enc.Closed || enc.RearmStart)
			{
				continue;
			}
			if (enc.Actors.ContainsKey(actorId) || enc.TargetId == actorId || _inActiveDuel)
			{
				int encOff = (int)Math.Clamp(t - enc.StartMs, 0L, int.MaxValue);
				enc.Actor(actorId).RecordItemUse(encOff, templateId, name, icon);
			}
		}
	}

	private void NoteLoot(string? looter, uint templateId, long count, long t)
	{
		if (!_loot.TryGetValue(templateId, out LootEntry value))
		{
			ItemInfo? itemInfo = _names?.ResolveItem(templateId);
			LootEntry lootEntry = new LootEntry();
			lootEntry.TemplateId = templateId;
			string text = itemInfo?.Name;
			lootEntry.Name = ((text != null && text.Length > 0) ? text : MeterMeasure.Format("ItemFallback", templateId));
			lootEntry.Quality = itemInfo?.Quality ?? 0;
			lootEntry.Icon = itemInfo?.Icon ?? "";
			value = lootEntry;
			_loot[templateId] = value;
		}
		string key = looter ?? "";
		Entity entity = ((looter == null) ? _entities.Get(_entities.SelfId) : _entities.FindPlayer(looter));
		if (entity != null && entity.Class != PlayerClass.Unknown)
		{
			_lootClasses[key] = entity.Class;
		}
		else
		{
			_lootClasses.TryAdd(key, PlayerClass.Unknown);
		}
		value.Count += count;
		if (looter == null && templateId == 141000001)
		{
			_dropShards += count;
		}
		LootScope lootScope = ((looter == null) ? LootScope.Me : ScopeOf(looter));
		(long, LootScope) valueOrDefault = value.ByLooter.GetValueOrDefault(key);
		value.ByLooter[key] = (valueOrDefault.Item1 + count, ((int)lootScope > (int)valueOrDefault.Item2) ? lootScope : valueOrDefault.Item2);
		value.LastMs = t;
		string looterDisplay = string.IsNullOrEmpty(looter) ? MyName() : looter;
		if (string.IsNullOrEmpty(looterDisplay))
		{
			looterDisplay = MeterMeasure.Text("You");
		}
		_session.RecordLoot(templateId, value.Name, value.Quality, value.Icon, count, t, looterDisplay);
		LootPickupsSeen++;
		_lootVersion++;
	}

	private LootScope ScopeOf(string looter)
	{
		Entity entity = _entities.FindPlayer(looter);
		if (entity == null)
		{
			return LootScope.Other;
		}
		if (entity.Id == _entities.SelfId)
		{
			return LootScope.Me;
		}
		if (_group.Contains(entity.Id))
		{
			return LootScope.Party;
		}
		if (_alliance.Contains(entity.Id))
		{
			return LootScope.Alliance;
		}
		return LootScope.Other;
	}

	private void RefreshLootClass(uint playerId)
	{
		Entity entity = _entities.Get(playerId);
		if (entity != null)
		{
			if (playerId == _entities.SelfId)
			{
				Update("");
			}
			if (!string.IsNullOrEmpty(entity.Name))
			{
				Update(entity.Name);
			}
		}
		void Update(string key)
		{
			if (_lootClasses.TryGetValue(key, out var value) && value != entity.Class && (key.Length == 0 || entity.Class != PlayerClass.Unknown))
			{
				_lootClasses[key] = entity.Class;
				_lootVersion++;
			}
		}
	}

	private static bool TryItemLink(string? s, out uint templateId)
	{
		templateId = 0u;
		if (s == null)
		{
			return false;
		}
		int num = s.IndexOf("[item:", StringComparison.Ordinal);
		if (num < 0)
		{
			return false;
		}
		int num2 = s.IndexOf(']', num);
		if (num2 > num && uint.TryParse(s.AsSpan(num + 6, num2 - num - 6), out templateId))
		{
			return templateId != 0;
		}
		return false;
	}

	private IReadOnlyList<LootRow> LootRows()
	{
		string text = MyName();
		if (text.Length == 0)
		{
			text = MeterMeasure.Text("You");
		}
		if (_lootRowsVersion == _lootVersion && _lootRowsMe == text)
		{
			return _lootRows;
		}
		List<LootRow> list = new List<LootRow>(_loot.Count);
		foreach (LootEntry value in _loot.Values)
		{
			List<LootLooter> list2 = new List<LootLooter>(value.ByLooter.Count);
			foreach (var (text3, tuple2) in value.ByLooter)
			{
				list2.Add(new LootLooter((text3.Length == 0) ? text : text3, tuple2.Item1, tuple2.Item2, _lootClasses.GetValueOrDefault(text3, PlayerClass.Unknown)));
			}
			list2.Sort((LootLooter a, LootLooter b) => b.Count.CompareTo(a.Count));
			list.Add(new LootRow
			{
				TemplateId = value.TemplateId,
				Name = value.Name,
				Quality = value.Quality,
				Icon = value.Icon,
				Count = value.Count,
				LastMs = value.LastMs,
				Looters = list2,
				Rolls = RollRows(value.TemplateId, text)
			});
		}
		list.Sort((LootRow a, LootRow b) => b.LastMs.CompareTo(a.LastMs));
		_lootRows = list;
		_lootRowsVersion = _lootVersion;
		_lootRowsMe = text;
		return list;
	}

	private void OnSystemMessage(in CombatEvent ev)
	{
		switch (ev.TemplateId)
		{
		case 1360001u:
		case 1360003u:
		{
			ServerKillsSeen++;
			string victimName = ev.Name ?? "";
			uint selfId = _entities.SelfId;
			string selfName = (selfId != 0) ? _entities.Display(selfId) : "";
			PlayerClass selfCls = _entities.Get(selfId)?.Class ?? PlayerClass.Unknown;
			Entity entity3 = _entities.FindPlayer(victimName);
			if (entity3 != null)
			{
				FlushTargetCc(entity3.Id, ev.TimeMs);
			}
			PlayerClass victimCls = entity3?.Class ?? PlayerClass.Unknown;
			if (TryReconcileProvisionalKill(victimName, ev.TimeMs, selfId, selfName, selfCls, selfId != 0, entity3?.Id ?? 0u, victimCls, out bool alreadySelfKill))
			{
				if (entity3 != null)
				{
					RecordConfirmedDeathHp(entity3.Id, ev.TimeMs);
				}
				if (!alreadySelfKill)
				{
					KillsSeen++;
					Raise(new Notification(NotificationKind.Kill, ProcKind.None, victimName, _session.Kills, 0, victimCls, selfName, selfCls));
				}
			}
			else if (Claim(_deathMs, victimName, ev.TimeMs))
			{
				if (entity3 != null)
				{
					RecordConfirmedDeathHp(entity3.Id, ev.TimeMs);
				}
				KillsSeen++;
				_session.Kills++;
				if (selfId != 0)
				{
					_session.ScoreOf(selfId).Kills++;
				}
				if (entity3 != null)
				{
					_session.ScoreOf(entity3.Id).Deaths++;
				}
				if (selfId != 0)
				{
					_session.LogPvp(new Session.PvpEvent(ev.TimeMs, selfId, selfName, selfCls, entity3?.Id ?? 0, victimName, victimCls));
				}
				Raise(new Notification(NotificationKind.Kill, ProcKind.None, victimName, _session.Kills, 0, victimCls, selfName, selfCls));
			}
			break;
		}
		case 1340000u:
		case 1340001u:
		case 1340002u:
		{
			DeathsSeen++;
			_session.Deaths++;
			if (_entities.SelfId != 0)
			{
				uint selfId2 = _entities.SelfId;
				FlushTargetCc(selfId2, ev.TimeMs);
				RecordConfirmedDeathHp(selfId2, ev.TimeMs);
				string selfName2 = _entities.Display(selfId2);
				PlayerClass selfCls2 = _entities.Get(selfId2)?.Class ?? PlayerClass.Unknown;
				Entity entity4 = _entities.FindPlayer(ev.Name);
				bool killerIsPlayer = entity4 != null && entity4.Kind == EntityKind.Player && entity4.Id != selfId2;
				uint killerId = killerIsPlayer ? entity4!.Id : 0u;
				PlayerClass killerCls = killerIsPlayer ? entity4!.Class : PlayerClass.Unknown;
				if (!TryReconcileProvisionalKill(selfName2, ev.TimeMs, killerId, ev.Name ?? "", killerCls, killerIsPlayer, selfId2, selfCls2, out _)
					&& Claim(_deathMs, selfName2, ev.TimeMs))
				{
					_session.ScoreOf(selfId2).Deaths++;
					if (killerIsPlayer)
					{
						_session.ScoreOf(killerId).Kills++;
					}
					_session.LogPvp(new Session.PvpEvent(ev.TimeMs, killerId, ev.Name ?? "", killerCls, selfId2, selfName2, selfCls2));
				}
			}
			Raise(new Notification(NotificationKind.Death, ProcKind.None, ev.Name ?? "", _session.Deaths, 0, _entities.FindPlayer(ev.Name)?.Class ?? PlayerClass.Unknown));
			break;
		}
		case 1370000u:
		case 1370001u:
		case 1370002u:
		case 1400342u:
		case 1400343u:
		case 1400344u:
		case 1400348u:
		case 1400349u:
		case 1400350u:
			ExpMessagesSeen++;
			_dropExp += ev.Damage;
			break;
		case 1390002u:
		{
			string name = ev.Name;
			if (name != null && name.Length > 0 && TryItemLink(ev.Name2, out var templateId) && name != MyName())
			{
				LootOthersSeen++;
				NoteLoot(name, templateId, 1L, ev.TimeMs);
			}
			break;
		}
		case 1390163u:
		case 1390165u:
		{
			(RollSession, uint)? lastRoll = _lastRoll;
			if (!lastRoll.HasValue)
			{
				break;
			}
			(RollSession Session, uint Player) lr = lastRoll.GetValueOrDefault();
			string name2 = ev.Name;
			if (name2 != null && name2.Length > 0)
			{
				int item = lr.Session.Entries.Find(((uint Player, int Value, bool IsMe) x) => x.Player == lr.Player).Value;
				if ((ev.TemplateId == 1390165) ? (item == 0) : (item == ev.Damage))
				{
					lr.Session.Names.TryAdd(lr.Player, name2);
				}
				_lastRoll = null;
			}
			break;
		}
		case 1320000u:
		{
			ApGainedSeen += ev.Damage;
			_session.ApGained += ev.Damage;
			if (ev.Damage > _session.MaxSingleApGain)
			{
				_session.MaxSingleApGain = ev.Damage;
			}
			_dropAp += ev.Damage;
			if (!_session.OutcomeAuthoritative)
			{
				uint outcomeMapId = (_session.MapId != 0) ? _session.MapId : _currentMap;
				double apMult = _opt.ApMultiplier;
				SessionOutcome inferred = PvpOutcomeDetector.InferFromSingleApGain(outcomeMapId, ev.Damage, apMult);
				if (inferred == SessionOutcome.Unknown)
				{
					inferred = PvpOutcomeDetector.Infer(outcomeMapId, _session.ApGained, _session.MaxSingleApGain, _session.GpGained, apMult);
				}
				if (inferred != SessionOutcome.Unknown && (_session.Outcome == SessionOutcome.Unknown || (_session.Outcome == SessionOutcome.Lose && inferred == SessionOutcome.Win)))
				{
					_session.Outcome = inferred;
					SavedSessionRecord? outcomeSave = BuildSavedSessionRecord(_session, ev.TimeMs);
					if (outcomeSave != null)
					{
						EmitSessionSaved(outcomeSave);
					}
				}
			}
			Raise(new Notification(NotificationKind.ApGain, ProcKind.None, "", ev.Damage, 0, PlayerClass.Unknown));
			break;
		}
		case 1402081u:
		{
			if (ev.Damage > 0)
			{
				_session.GpGained += ev.Damage;
				uint gpMapId = (_session.MapId != 0) ? _session.MapId : _currentMap;
				SessionOutcome fromGp = PvpOutcomeDetector.InferFromGp(gpMapId, _session.GpGained);
				if (fromGp != SessionOutcome.Unknown)
				{
					bool changed = _session.Outcome != fromGp || !_session.OutcomeAuthoritative;
					_session.Outcome = fromGp;
					_session.OutcomeAuthoritative = true;
					if (changed)
					{
						SavedSessionRecord? gpSave = BuildSavedSessionRecord(_session, ev.TimeMs);
						if (gpSave != null)
						{
							EmitSessionSaved(gpSave);
						}
					}
				}
			}
			break;
		}
		case 1400264u:
		case 1401896u:
		{
			if (_session.Outcome != SessionOutcome.Win || !_session.OutcomeAuthoritative)
			{
				_session.Outcome = SessionOutcome.Win;
				_session.OutcomeAuthoritative = true;
				SavedSessionRecord? winSave = BuildSavedSessionRecord(_session, ev.TimeMs);
				if (winSave != null)
				{
					EmitSessionSaved(winSave);
				}
			}
			break;
		}
		case 1300965u:
			ApLostSeen += ev.Damage;
			_session.ApLost += ev.Damage;
			_dropApLost += ev.Damage;
			Raise(new Notification(NotificationKind.ApLoss, ProcKind.None, "", ev.Damage, 0, PlayerClass.Unknown));
			break;
		case 1350001u:
		case 1360002u:
		case 1360004u:
		{
			OtherKillsSeen++;
			bool flag = ev.TemplateId != 1350001;
			string text = (flag ? ev.Name2 : ev.Name) ?? "";
			string text2 = (flag ? ev.Name : ev.Name2) ?? "";
			if (text.Length == 0 || text2.Length == 0)
			{
				break;
			}
			string text3 = ((_entities.SelfId != 0) ? _entities.Display(_entities.SelfId) : "");
			if (text3.Length <= 0 || (!(text == text3) && !(text2 == text3)))
			{
				Entity entity = _entities.FindPlayer(text2);
				Entity entity2 = _entities.FindPlayer(text);
				bool killerIsPlayer = entity != null && entity.Kind == EntityKind.Player && (entity2 == null || entity.Id != entity2.Id);
				bool victimIsPlayer = entity2 != null && entity2.Kind == EntityKind.Player;
				uint killerId = killerIsPlayer ? entity!.Id : 0u;
				PlayerClass killerCls = killerIsPlayer ? entity!.Class : PlayerClass.Unknown;
				uint victimId = victimIsPlayer ? entity2!.Id : 0u;
				if (victimId != 0)
				{
					FlushTargetCc(victimId, ev.TimeMs);
				}
				PlayerClass victimCls = victimIsPlayer ? entity2!.Class : PlayerClass.Unknown;
				if (TryReconcileProvisionalKill(text, ev.TimeMs, killerId, text2, killerCls, killerIsPlayer, victimId, victimCls, out _))
				{
					if (victimIsPlayer)
					{
						RecordConfirmedDeathHp(victimId, ev.TimeMs);
					}
				}
				else if (Claim(_deathMs, text, ev.TimeMs))
				{
					if (victimIsPlayer)
					{
						RecordConfirmedDeathHp(victimId, ev.TimeMs);
					}
					if (killerIsPlayer)
					{
						_session.ScoreOf(killerId).Kills++;
					}
					if (victimIsPlayer)
					{
						_session.ScoreOf(victimId).Deaths++;
					}
					_session.LogPvp(new Session.PvpEvent(ev.TimeMs, killerId, text2, killerCls, victimId, text, victimCls));
					Raise(new Notification(NotificationKind.KillFeed, ProcKind.None, text, flag ? 1 : 0, 0, victimCls, text2, killerCls));
				}
			}
			break;
		}
		}
	}

	private void RecordConfirmedDeathHp(uint victimId, long now)
	{
		if (victimId == 0u || now <= 0L)
		{
			return;
		}
		Entity? ent = _entities.Get(victimId);
		if (ent == null || ent.Kind != EntityKind.Player)
		{
			return;
		}
		_confirmedDeathMs[victimId] = now;
		ent.LastHpPct = 0;
		ent.ObservedDeathMs = ent.ObservedDeathMs ?? now;
		_session.Totals.Chart.AddPlayerHp(now, victimId, 0);
		_session.PvpTotals.Chart.AddPlayerHp(now, victimId, 0);
		foreach (Encounter liveEnc in _live.Values)
		{
			if (!liveEnc.Closed && (liveEnc.Actors.ContainsKey(victimId) || liveEnc.TargetId == victimId))
			{
				liveEnc.Chart.AddPlayerHp(now, victimId, 0);
			}
		}
	}

	private void MarkPlayerDead(uint playerId, long now)
	{
		if (playerId == 0u || now <= 0L)
		{
			return;
		}
		foreach (Encounter liveEnc in _live.Values)
		{
			if (liveEnc.Actors.TryGetValue(playerId, out CombatantStats? st))
			{
				st.MarkDead(now);
			}
		}
		if (_session.PvpTotals.Actors.TryGetValue(playerId, out CombatantStats? pvpSt))
		{
			pvpSt.MarkDead(now);
		}
		if (_session.Totals.Actors.TryGetValue(playerId, out CombatantStats? totSt))
		{
			totSt.MarkDead(now);
		}
	}

	private void OnTargetDied(Encounter enc, long now)
	{
		if (!IsPvp(enc.TargetId))
		{
			OnMobDied(enc);
			return;
		}
		if (!IsPvpEncounter(enc))
		{
			return;
		}
		FlushTargetCc(enc.TargetId, now);
		string text = _entities.Display(enc.TargetId);
		if (!Claim(_deathMs, text, now))
		{
			return;
		}
		_session.ScoreOf(enc.TargetId).Deaths++;
		Entity entity = _entities.Get(enc.TargetId);
		PlayerClass playerClass = entity?.Class ?? PlayerClass.Unknown;
		uint num = 0u;
		long num2 = 0L;
		foreach (var (num4, combatantStats2) in enc.Actors)
		{
			if (num4 != 4294901761u && num4 != enc.TargetId && combatantStats2.TotalDamage > num2)
			{
				Entity? attEnt = _entities.Get(num4);
				if (attEnt == null || attEnt.Kind != EntityKind.Player)
				{
					continue;
				}
				num2 = combatantStats2.TotalDamage;
				num = num4;
			}
		}
		if (num == 0 || num2 <= 0)
		{
			_session.LogPvp(new Session.PvpEvent(now, 0u, "", PlayerClass.Unknown, enc.TargetId, text, playerClass));
			_provisionalKills[text] = new ProvisionalKill(now, 0u, enc.TargetId, KillerIsSelf: false, _session);
			return;
		}
		uint selfId = _entities.SelfId;
		Entity entity2 = _entities.Get(num);
		PlayerClass playerClass2 = entity2?.Class ?? PlayerClass.Unknown;
		_session.LogPvp(new Session.PvpEvent(now, num, _entities.Display(num), playerClass2, enc.TargetId, text, playerClass));
		if (num == selfId)
		{
			KillsSeen++;
			KillsByDamageSeen++;
			_session.Kills++;
			_session.ScoreOf(selfId).Kills++;
			_provisionalKills[text] = new ProvisionalKill(now, selfId, enc.TargetId, KillerIsSelf: true, _session);
			Raise(new Notification(NotificationKind.Kill, ProcKind.None, text, _session.Kills, 0, playerClass, _entities.Display(selfId), _entities.Get(selfId)?.Class ?? PlayerClass.Unknown));
		}
		else if (entity2 != null && entity2.Kind == EntityKind.Player)
		{
			_session.ScoreOf(num).Kills++;
			_provisionalKills[text] = new ProvisionalKill(now, num, enc.TargetId, KillerIsSelf: false, _session);
			FeedByDamageSeen++;
			byte b = entity?.Race ?? byte.MaxValue;
			byte b2 = ((selfId == 0) ? byte.MaxValue : (_entities.Get(selfId)?.Race ?? byte.MaxValue));
			bool value = b == byte.MaxValue || b2 == byte.MaxValue || b != b2;
			Raise(new Notification(NotificationKind.KillFeed, ProcKind.None, text, value ? 1 : 0, 0, playerClass, _entities.Display(num), playerClass2));
		}
	}

	private bool TryReconcileProvisionalKill(
		string victimName,
		long now,
		uint realKillerId,
		string realKillerName,
		PlayerClass realKillerClass,
		bool realKillerIsPlayer,
		uint victimId,
		PlayerClass victimClass,
		out bool alreadySelfKill)
	{
		alreadySelfKill = false;
		if (string.IsNullOrEmpty(victimName) || !_provisionalKills.Remove(victimName, out ProvisionalKill prov))
		{
			return false;
		}
		if (!ReferenceEquals(prov.SessionRef, _session) || now - prov.TimeMs >= 5000L)
		{
			return false;
		}
		_deathMs[victimName] = now;
		uint targetKillerId = (realKillerIsPlayer && realKillerId != 0 && realKillerId != victimId && realKillerId != prov.VictimId) ? realKillerId : 0u;
		alreadySelfKill = prov.KillerIsSelf && targetKillerId == _entities.SelfId && targetKillerId != 0;
		if (prov.KillerId != targetKillerId)
		{
			if (prov.KillerId != 0)
			{
				Session.PvpScore prevScore = _session.ScoreOf(prov.KillerId);
				if (prevScore.Kills > 0)
				{
					prevScore.Kills--;
				}
			}
			if (prov.KillerIsSelf && _session.Kills > 0)
			{
				_session.Kills--;
			}
			if (targetKillerId != 0)
			{
				_session.ScoreOf(targetKillerId).Kills++;
				if (targetKillerId == _entities.SelfId)
				{
					_session.Kills++;
				}
			}
			List<Session.PvpEvent> log = _session.PvpLog;
			for (int i = log.Count - 1; i >= Math.Max(0, log.Count - 12); i--)
			{
				if (log[i].Ms == prov.TimeMs && log[i].VictimId == prov.VictimId)
				{
					log[i] = new Session.PvpEvent(now, targetKillerId, realKillerName, realKillerClass, (victimId != 0) ? victimId : prov.VictimId, victimName, (victimClass != PlayerClass.Unknown) ? victimClass : log[i].VictimClass);
					break;
				}
			}
		}
		return true;
	}

	private void OnKinah(in CombatEvent ev)
	{
		if (ev.Replay && _liveInventory.Contains(ev.SourceId))
		{
			return;
		}
		if (!ev.Replay)
		{
			_liveInventory.Add(ev.SourceId);
		}
		if (ev.TemplateId == 1)
		{
			KinahListingsSeen++;
		}
		else
		{
			KinahSeen++;
		}
		if (ev.SourceId != _kinahItem || _kinahTotal < 0 || ev.TemplateId == 1 || ev.Replay)
		{
			_kinahItem = ev.SourceId;
			_kinahTotal = ev.Amount;
			return;
		}
		long num = ev.Amount - _kinahTotal;
		_kinahTotal = ev.Amount;
		if (num > 0)
		{
			_dropKinah += num;
			_session.Kinah += num;
		}
	}

	private void OnMobDied(Encounter enc)
	{
		uint selfId = _entities.SelfId;
		if (selfId == 0)
		{
			return;
		}
		Entity entity = _entities.Get(enc.TargetId);
		if (entity != null && (entity.OwnerId != 0 || entity.LooksLikePet))
		{
			return;
		}
		foreach (var (num2, combatantStats2) in enc.Actors)
		{
			if (combatantStats2.TotalDamage <= 0)
			{
				continue;
			}
			if (num2 != selfId)
			{
				Entity? entity2 = _entities.Get(num2);
				if (entity2 == null || entity2.OwnerId != selfId)
				{
					continue;
				}
			}
			_dropMobs++;
			MobsKilledSeen++;
			break;
		}
	}

	private static bool Claim(Dictionary<string, long> seen, string victim, long now)
	{
		if (victim.Length == 0)
		{
			return true;
		}
		if (seen.TryGetValue(victim, out var value) && now - value < 5000)
		{
			return false;
		}
		seen[victim] = now;
		if (seen.Count > 64)
		{
			foreach (string item in (from kv in seen
				where now - kv.Value > 10000
				select kv.Key).ToList())
			{
				seen.Remove(item);
			}
		}
		return true;
	}

	private bool ProcMine(uint credited, in CombatEvent ev)
	{
		if (ev.LogId == 93 && credited != 0)
		{
			return credited == _entities.SelfId;
		}
		return false;
	}

	private bool ProcFollowsMyHit(in CombatEvent ev)
	{
		if (_selfHitEv.TryGetValue(ev.TargetId, out var value) && _evSeq - value <= 2)
		{
			return ElementFits(ev.SkillId);
		}
		return false;
	}

	private bool ElementFits(ushort procSkill)
	{
		uint selfId = _entities.SelfId;
		if (selfId == 0)
		{
			return false;
		}
		byte b = _names?.ProcElementBit(procSkill) ?? 0;
		byte b2 = _entities.Get(selfId)?.GodstoneMask ?? 0;
		if (b != 0 && b2 != 0)
		{
			return (b2 & b) != 0;
		}
		return true;
	}

	private void NoteProc(ushort skillId, uint targetId, bool fromEffect)
	{
		ProcKind procKind = ((!fromEffect) ? ProcKind.Damage : (_names?.ProcStatusKind(skillId) ?? ProcKind.None));
		if (procKind != ProcKind.None)
		{
			ProcsSeen++;
			if (procKind == ProcKind.Damage)
			{
				ProcsDamageSeen++;
			}
			Raise(new Notification(NotificationKind.Proc, procKind, _entities.Display(targetId), 0, skillId, _entities.Get(targetId)?.Class ?? PlayerClass.Unknown));
		}
	}

	private void Raise(in Notification n)
	{
		Action<Notification> action = Notified;
		if (action == null)
		{
			return;
		}
		try
		{
			action(n);
		}
		catch
		{
		}
	}

	private RankingKill? TryBuildKill(Encounter c)
	{
		uint selfId = _entities.SelfId;
		if (selfId == 0)
		{
			return null;
		}
		if (c.DeathMs == 0L)
		{
			return null;
		}
		uint num = _entities.Get(c.TargetId)?.TemplateId ?? 0;
		if (num == 0)
		{
			return null;
		}
		byte b = _names?.ResolveNpcGrade(num) ?? 0;
		if (b < 3)
		{
			return null;
		}
		IReadOnlyList<ActorRow> closedRows = c.ClosedRows;
		if (closedRows == null || closedRows.Count == 0)
		{
			return null;
		}
		Dictionary<uint, long> dictionary = new Dictionary<uint, long>();
		foreach (ActorRow item in closedRows)
		{
			if (item.OwnerId != 0)
			{
				dictionary[item.OwnerId] = dictionary.GetValueOrDefault(item.OwnerId) + item.Damage;
			}
		}
		long num2 = c.EndMs - c.StartMs;
		if (num2 < 1)
		{
			num2 = 1L;
		}
		double num3 = (double)num2 / 1000.0;
		List<(ActorRow, long)> list = new List<(ActorRow, long)>();
		long num4 = 0L;
		foreach (ActorRow item2 in closedRows)
		{
			if (!(item2.Kind != "Player") && item2.OwnerId == 0 && item2.Id != 4294901761u)
			{
				long num5 = item2.Damage + dictionary.GetValueOrDefault(item2.Id);
				if (num5 > 0 || item2.Healing > 0)
				{
					list.Add((item2, num5));
					num4 += num5;
				}
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		long num6 = ((_source.IsRealTime && c.BossPhaseExitMs.HasValue) ? Math.Max(0L, Now() - c.EndMs) : 0);
		long num7 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - num6;
		long startedAt = num7 - num2;
		bool flag = c.FirstHp >= 95;
		bool flag2 = c.CaptureFaults == CaptureFault.TruncatedPacket && c.TruncatedPacketCount == 1;
		RankingKill rankingKill = new RankingKill
		{
			Quality = c.Quality,
			HasEstimatedHealing = c.Actors.Values.Any((CombatantStats a) => a.EstimatedHealing > 0),
			CaptureIncomplete = (c.CaptureIncomplete && !(flag & flag2)),
			CaptureFaults = c.CaptureFaults,
			CaptureOpcodes = (c.CaptureOpcodes?.Order().ToArray() ?? Array.Empty<int>()),
			TruncatedPacketCount = c.TruncatedPacketCount,
			PacketFaultCount = c.PacketFaultCount,
			Partial = !flag,
			ReporterId = selfId,
			Boss = new RankingBoss
			{
				TemplateId = num,
				Name = (c.Title ?? _entities.Display(c.TargetId)),
				Grade = b
			},
			Kill = new RankingTiming
			{
				StartedAt = startedAt,
				EndedAt = num7,
				DurationMs = num2
			},
			Totals = new RankingTotals
			{
				RaidDamage = num4,
				RaidDps = (long)Math.Round((double)num4 / num3),
				BossMaxHp = null
			},
			MapId = _currentMap,
			PersonalMap = _currentMapPersonal
		};
		foreach (var (actorRow, num8) in list)
		{
			rankingKill.Participants.Add(new RankingParticipant
			{
				Id = actorRow.Id,
				Name = actorRow.Name,
				Class = actorRow.Class.ToString(),
				ClassId = (int)actorRow.Class,
				Race = actorRow.Race,
				Level = actorRow.Level,
				Damage = num8,
				Dps = (long)Math.Round((double)num8 / num3),
				SharePct = ((num4 > 0) ? Math.Round(100.0 * (double)num8 / (double)num4, 1) : 0.0),
				CritPct = Math.Round(actorRow.CritPct, 1),
				Hits = actorRow.Hits,
				MaxHit = actorRow.MaxHit,
				Healing = actorRow.Healing,
				Deaths = actorRow.Deaths,
				IsReporter = (actorRow.Id == selfId)
			});
		}
		if (c.Actors.TryGetValue(selfId, out CombatantStats value))
		{
			List<HitRecord> log = value.Log;
			if (log != null && log.Count > 0)
			{
				List<RankingEvent> list2 = new List<RankingEvent>(value.Log.Count);
				foreach (HitRecord item3 in value.Log)
				{
					string name = ((item3.SkillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(item3.SkillId) ?? MeterMeasure.Format("SkillFallback", item3.SkillId)));
					AttackStatus status = item3.Status;
					RankingEvent rankingEvent;
					if ((status & AttackStatus.Heal) != 0)
					{
						rankingEvent = new RankingEvent
						{
							T = item3.OffsetMs,
							SkillId = item3.SkillId,
							Name = name,
							EventType = "effect",
							EffectType = "heal",
							Amount = item3.Damage,
							Outcome = "hit",
							TargetId = ((item3.TargetId == 0) ? ((long?)null) : new long?(item3.TargetId)),
							TargetType = TargetTypeOf(item3.TargetId, selfId),
							Pet = (item3.ViaSummon != 0)
						};
					}
					else if ((status & (AttackStatus.Buff | AttackStatus.Debuff)) != 0)
					{
						bool flag3 = (status & AttackStatus.EffectEnd) != 0;
						rankingEvent = new RankingEvent
						{
							T = item3.OffsetMs,
							SkillId = item3.SkillId,
							Name = name,
							EventType = "effect",
							EffectType = (((status & AttackStatus.Buff) != 0) ? "buff" : "debuff"),
							EffectId = item3.SkillId,
							TargetId = ((item3.TargetId == 0) ? ((long?)null) : new long?(item3.TargetId)),
							TargetType = TargetTypeOf(item3.TargetId, selfId),
							Pet = (item3.ViaSummon != 0)
						};
						if (flag3)
						{
							rankingEvent.Ended = true;
						}
						else if (item3.Damage > 0)
						{
							rankingEvent.ExpiresAt = item3.OffsetMs + item3.Damage;
						}
					}
					else
					{
						bool flag4 = item3.Damage <= 0 && (item3.Status & (AttackStatus.Dodge | AttackStatus.Parry | AttackStatus.Block | AttackStatus.Resist)) != 0;
						bool flag5 = (status & AttackStatus.Cast) != 0 || (item3.Damage <= 0 && !flag4);
						rankingEvent = new RankingEvent
						{
							T = item3.OffsetMs,
							SkillId = item3.SkillId,
							Name = name,
							EventType = (flag5 ? "cast" : "effect"),
							Pet = (item3.ViaSummon != 0)
						};
						if (!flag5)
						{
							rankingEvent.EffectType = "damage";
							rankingEvent.Amount = item3.Damage;
							rankingEvent.Outcome = OutcomeOf(item3.Status);
							rankingEvent.TargetId = ((item3.TargetId == 0) ? ((long?)null) : new long?(item3.TargetId));
							rankingEvent.TargetType = TargetTypeOf(item3.TargetId, selfId);
						}
					}
					list2.Add(rankingEvent);
				}
				rankingKill.ReporterRotation = list2;
				rankingKill.RotationTruncated = value.LogTruncated;
			}
		}
		rankingKill.KillId = MakeKillId(num, num7, rankingKill.Participants);
		return rankingKill;
	}

	private static string OutcomeOf(AttackStatus st)
	{
		if ((st & AttackStatus.Dodge) == 0)
		{
			if ((st & AttackStatus.Parry) == 0)
			{
				if ((st & AttackStatus.Block) == 0)
				{
					if ((st & AttackStatus.Resist) == 0)
					{
						if ((st & AttackStatus.Critical) == 0)
						{
							return "hit";
						}
						return "crit";
					}
					return "resist";
				}
				return "block";
			}
			return "parry";
		}
		return "dodge";
	}

	private string? TargetTypeOf(uint targetId, uint selfId)
	{
		if (targetId == 0)
		{
			return null;
		}
		return (targetId != selfId) ? (_entities.Get(targetId)?.Kind switch
		{
			EntityKind.Player => "player", 
			EntityKind.Npc => "npc", 
			EntityKind.Summon => "npc", 
			_ => null, 
		}) : "self";
	}

	private static string MakeKillId(uint tid, long endedAtMs, List<RankingParticipant> parts)
	{
		IOrderedEnumerable<long> values = from p in parts
			select p.Id into x
			orderby x
			select x;
		string s = tid + "|" + endedAtMs / 1000 / 10 + "|" + string.Join(",", values);
		using SHA1 sHA = SHA1.Create();
		byte[] array = sHA.ComputeHash(Encoding.UTF8.GetBytes(s));
		StringBuilder stringBuilder = new StringBuilder(12);
		for (int num = 0; num < 6; num++)
		{
			stringBuilder.Append(array[num].ToString("x2"));
		}
		return stringBuilder.ToString();
	}

	private List<EncounterRow> BuildFights(long now, int selectedIndex)
	{
		List<EncounterRow> list = new List<EncounterRow>();
		Session session = Viewed();
		if (session == _session)
		{
			List<Encounter> list2 = new List<Encounter>(_live.Values);
			list2.Sort((Encounter a, Encounter b) => b.LastDamageMs.CompareTo(a.LastDamageMs));
			foreach (Encounter item in list2)
			{
				if ((item.TotalDamage > 0 || item.TotalHealing > 0) && Listable(item))
				{
					list.Add(Row(item, live: true, now, item.Index == selectedIndex));
				}
			}
		}
		foreach (Encounter fight in session.Fights)
		{
			if (Listable(fight))
			{
				list.Add(Row(fight, live: false, now, wantRanking: false));
			}
		}
		return list;
		bool Listable(Encounter c)
		{
			if (!_opt.PlayersOnly)
			{
				return true;
			}
			foreach (var (num2, combatantStats2) in c.Actors)
			{
				if (combatantStats2.TotalDamage > 0 || combatantStats2.Healing > 0 || combatantStats2.DamageTaken > 0)
				{
					if (num2 == _entities.SelfId)
					{
						return true;
					}
					Entity entity = _entities.Get(num2);
					if (entity == null || entity.Kind != EntityKind.Npc)
					{
						return true;
					}
				}
			}
			return false;
		}
		EncounterRow Row(Encounter c, bool live, long at, bool wantRanking)
		{
			uint num = 0u;
			long num2 = 0L;
			foreach (var (num4, combatantStats2) in c.Actors)
			{
				if (combatantStats2.TotalDamage > num2)
				{
					num2 = combatantStats2.TotalDamage;
					num = num4;
				}
			}
			long num5 = (live ? Math.Max(1L, c.DurationMs(at)) : Math.Max(1L, c.EndMs - c.StartMs));
			IReadOnlyList<ActorRow> readOnlyList = Array.Empty<ActorRow>();
			long total;
			if (!live)
			{
				readOnlyList = c.ClosedRows ?? Array.Empty<ActorRow>();
			}
			else if (wantRanking)
			{
				readOnlyList = BuildRows(c, 0u, at, out total, allSkills: false, scoped: false);
			}
			if (readOnlyList.Count > 0)
			{
				readOnlyList = Scoped(readOnlyList, out total);
			}
			long num6 = c.TotalDamage;
			if (readOnlyList.Count > 0)
			{
				num6 = 0L;
				foreach (ActorRow item2 in readOnlyList)
				{
					num6 += item2.Damage;
				}
			}
			string topActor = ((num != 0) ? _entities.Display(num) : "");
			if (readOnlyList.Count > 0)
			{
				num = readOnlyList[0].Id;
				topActor = readOnlyList[0].Name;
				num2 = readOnlyList[0].Damage;
			}
			uint num7 = ((c.TargetId != 0) ? c.TargetId : c.PrimaryTarget());
			return new EncounterRow
			{
				Index = c.Index,
				Quality = c.Quality,
				TargetId = c.TargetId,
				IsLive = (live && at - c.LastDamageMs <= _opt.IdleGapMs),
				Category = Categorize(num7),
				Title = (c.Title ?? _entities.Display(num7)),
				DurationMs = num5,
				Damage = num6,
				Healing = c.TotalHealing,
				RaidDps = (double)num6 / ((double)num5 / 1000.0),
				TopActor = topActor,
				TopActorDamage = num2,
				Actors = StampScore(readOnlyList)
			};
		}
	}

	private FightCategory Categorize(uint targetId)
	{
		if (targetId == 0)
		{
			return FightCategory.Unknown;
		}
		Entity entity = _entities.Get(targetId);
		if (entity == null)
		{
			return FightCategory.Unknown;
		}
		if (entity.Kind == EntityKind.Player)
		{
			if (entity.Race != 0)
			{
				if (entity.Race != 1)
				{
					return FightCategory.PlayerUnknownSide;
				}
				return FightCategory.PlayerAsmodian;
			}
			return FightCategory.PlayerElyos;
		}
		byte b = (byte)((entity.TemplateId != 0) ? (_names?.ResolveNpcGrade(entity.TemplateId) ?? 0) : 0);
		if (b < 3)
		{
			return b switch
			{
				1 => FightCategory.MobCommon, 
				2 => FightCategory.MobElite, 
				_ => FightCategory.Unknown, 
			};
		}
		return FightCategory.MobBoss;
	}

	private bool IsPvp(uint targetId)
	{
		if (targetId == 0u || targetId == ProcsActorId)
		{
			return false;
		}
		FightCategory fightCategory = Categorize(targetId);
		if (fightCategory - 1 <= FightCategory.PlayerAsmodian)
		{
			return true;
		}
		return false;
	}

	private bool IsPvpEncounter(Encounter c)
	{
		if (!IsPvp(c.TargetId))
		{
			return false;
		}
		foreach (var (actorId, st) in c.Actors)
		{
			if (actorId == c.TargetId || !IsRealPlayerActor(actorId))
			{
				continue;
			}
			if (st.TotalDamage > 0L || st.CcMs > 0L)
			{
				return true;
			}
		}
		return false;
	}

	private Encounter? Selected(out bool mergeLive, out bool pvpOnly)
	{
		int selection = _selection;
		pvpOnly = selection == -2 || (selection == -1 && _opt.PvpSessionsOnly);
		mergeLive = (selection == -1) || selection == -2;
		if (mergeLive)
		{
			return null;
		}
		if (selection != 0)
		{
			foreach (Encounter item in ViewedFights())
			{
				if (item.Index == selection)
				{
					return item;
				}
			}
		}
		if (_autoTarget != 0 && _live.TryGetValue(_autoTarget, out Encounter value))
		{
			return value;
		}
		return MostRecentMine();
	}

	private Encounter? MostRecentMine()
	{
		uint me = _entities.SelfId;
		if (me == 0)
		{
			return null;
		}
		Encounter? encounter = null;
		Encounter? takenLive = null;
		foreach (Encounter value2 in _live.Values)
		{
			if (value2.Closed)
			{
				continue;
			}
			if (MineActive(value2))
			{
				if (encounter == null || value2.LastDamageMs > encounter.LastDamageMs)
				{
					encounter = value2;
				}
			}
			else if (MineTaken(value2))
			{
				if (takenLive == null || value2.LastDamageMs > takenLive.LastDamageMs)
				{
					takenLive = value2;
				}
			}
		}
		if (encounter != null)
		{
			return encounter;
		}
		if (takenLive != null)
		{
			return takenLive;
		}
		foreach (Encounter fight in Viewed().Fights)
		{
			if (MineActive(fight))
			{
				return fight;
			}
		}
		foreach (Encounter fight in Viewed().Fights)
		{
			if (MineTaken(fight))
			{
				return fight;
			}
		}
		return null;
		bool MineActive(Encounter e)
		{
			if (e.Actors.TryGetValue(me, out CombatantStats? value))
			{
				return value.TotalDamage > 0 || value.Healing > 0;
			}
			return false;
		}
		bool MineTaken(Encounter e)
		{
			if (e.Actors.TryGetValue(me, out CombatantStats? value))
			{
				return value.DamageTaken > 0;
			}
			return false;
		}
	}

	private List<BattleSummary> BuildBattles(Session session, bool pvpOnly, long now)
	{
		Dictionary<int, (List<(long A, long B)> Spans, long Dmg, bool IsPvp, bool IsLive, string BossName, long BossDmg)> groups = new Dictionary<int, (List<(long, long)>, long, bool, bool, string, long)>();
		void AddEnc(Encounter e, bool isLive)
		{
			bool isPvp = IsPvpEncounter(e);
			if (pvpOnly && !isPvp)
			{
				return;
			}
			bool hasDmg = e.TotalDamage > 0L || e.Actors.Values.Any((CombatantStats st) => st.TotalDamage > 0L || st.DamageTaken > 0L);
			if (!hasDmg)
			{
				return;
			}
			int bIdx = (e.BattleIndex > 0) ? e.BattleIndex : 1;
			if (!groups.TryGetValue(bIdx, out var acc))
			{
				acc = (new List<(long, long)>(), 0L, false, false, "", 0L);
			}
			long end = isLive ? Math.Max(e.LastDamageMs, e.StartMs) : ((e.EndMs > 0L) ? e.EndMs : Math.Max(e.LastDamageMs, e.StartMs));
			acc.Spans.Add((e.StartMs, Math.Max(e.StartMs, end)));
			acc.Dmg += e.TotalDamage;
			if (isPvp)
			{
				acc.IsPvp = true;
			}
			else if (e.TotalDamage > acc.BossDmg && BossTemplate(e.TargetId) != 0u)
			{
				acc.BossDmg = e.TotalDamage;
				acc.BossName = e.Title ?? _entities.Display(e.TargetId);
			}
			if (isLive && !e.Closed && now - e.LastDamageMs <= 30000L)
			{
				acc.IsLive = true;
			}
			groups[bIdx] = acc;
		}
		foreach (Encounter f in session.Fights)
		{
			AddEnc(f, isLive: false);
		}
		if (session == _session)
		{
			foreach (Encounter v in _live.Values)
			{
				AddEnc(v, isLive: true);
			}
		}
		return groups
			.OrderBy((KeyValuePair<int, (List<(long A, long B)> Spans, long Dmg, bool IsPvp, bool IsLive, string BossName, long BossDmg)> kv) => kv.Key)
			.Select((KeyValuePair<int, (List<(long A, long B)> Spans, long Dmg, bool IsPvp, bool IsLive, string BossName, long BossDmg)> kv) => new BattleSummary(kv.Key, Math.Max(1L, UnionMs(kv.Value.Spans)), kv.Value.Dmg, kv.Value.IsPvp, kv.Value.IsLive, kv.Value.IsPvp ? "" : kv.Value.BossName))
			.ToList();
	}

	private List<BossFightSummary> BuildBossFights(Session session, bool pvpOnly, long now)
	{
		if (pvpOnly)
		{
			return new List<BossFightSummary>();
		}
		List<(Encounter Enc, string Name, bool IsLive)> raw = new List<(Encounter, string, bool)>();
		void TryAdd(Encounter e, bool isLive)
		{
			if (e.TotalDamage <= 0L || IsPvpEncounter(e) || BossTemplate(e.TargetId) == 0u)
			{
				return;
			}
			string name = e.Title ?? _entities.Display((e.TargetId != 0u) ? e.TargetId : e.PrimaryTarget());
			raw.Add((e, name, isLive && !e.Closed && now - e.LastDamageMs <= 30000L));
		}
		for (int i = session.Fights.Count - 1; i >= 0; i--)
		{
			TryAdd(session.Fights[i], isLive: false);
		}
		if (session == _session)
		{
			foreach (Encounter v in _live.Values.OrderBy((Encounter e) => e.Index))
			{
				TryAdd(v, isLive: true);
			}
		}
		Dictionary<string, int> totalByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (var item in raw)
		{
			totalByName[item.Name] = totalByName.GetValueOrDefault(item.Name) + 1;
		}
		Dictionary<string, int> seenByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		List<BossFightSummary> result = new List<BossFightSummary>(raw.Count);
		foreach (var (enc, name, isLive) in raw)
		{
			int attempt = 0;
			if (totalByName[name] > 1)
			{
				attempt = seenByName.GetValueOrDefault(name) + 1;
				seenByName[name] = attempt;
			}
			long dur = !enc.Closed
				? Math.Max(1L, enc.DurationMs(now))
				: Math.Max(1L, ((enc.FirstDamageMs > 0L) ? Math.Max(0L, enc.EndMs - enc.FirstDamageMs) : Math.Max(0L, enc.EndMs - enc.StartMs)));
			result.Add(new BossFightSummary(enc.Index, name, attempt, dur, enc.TotalDamage, isLive));
		}
		return result;
	}

	private List<ActorRow> MergeAll(long now, bool pvpOnly, int battleFilter, out long total, out long durMs)
	{
		Dictionary<uint, ActorRow> rowOf = new Dictionary<uint, ActorRow>();
		Dictionary<uint, Dictionary<(ushort, string), SkillRow>> skillsOf = new Dictionary<uint, Dictionary<(ushort, string), SkillRow>>();
		Dictionary<uint, Dictionary<ushort, SkillRow>> takenSkillsOf = new Dictionary<uint, Dictionary<ushort, SkillRow>>();
		Dictionary<uint, Dictionary<ushort, SkillRow>> ccSkillsOf = new Dictionary<uint, Dictionary<ushort, SkillRow>>();
		Dictionary<uint, Dictionary<ushort, SkillRow>> ccTakenSkillsOf = new Dictionary<uint, Dictionary<ushort, SkillRow>>();
		Dictionary<uint, Dictionary<uint, CounterpartAcc>> dmgTargetsOf = new Dictionary<uint, Dictionary<uint, CounterpartAcc>>();
		Dictionary<uint, Dictionary<uint, CounterpartAcc>> dmgSourcesOf = new Dictionary<uint, Dictionary<uint, CounterpartAcc>>();
		Dictionary<uint, Dictionary<uint, CounterpartAcc>> healTargetsOf = new Dictionary<uint, Dictionary<uint, CounterpartAcc>>();
		Dictionary<uint, Dictionary<uint, CounterpartAcc>> ccTargetsOf = new Dictionary<uint, Dictionary<uint, CounterpartAcc>>();
		Dictionary<uint, Dictionary<uint, CounterpartAcc>> ccSourcesOf = new Dictionary<uint, Dictionary<uint, CounterpartAcc>>();
		Dictionary<uint, List<(long Start, CombatantStats Stats)>> logOf = new Dictionary<uint, List<(long, CombatantStats)>>();
		Dictionary<uint, List<(long A, long B)>> aliveSpansOf = new Dictionary<uint, List<(long, long)>>();
		List<(long, long)> list = new List<(long, long)>();
		total = 0L;
		Session session = Viewed();
		long total2;
		if (battleFilter > 0)
		{
			foreach (Encounter fight in session.Fights)
			{
				int bIdx = (fight.BattleIndex > 0) ? fight.BattleIndex : 1;
				if (bIdx == battleFilter && (!pvpOnly || IsPvpEncounter(fight)))
				{
					Merge(BuildRows(fight, 0u, (fight.EndMs > 0L) ? fight.EndMs : now, out total2, allSkills: false, scoped: false));
					long end = (fight.EndMs > 0L) ? fight.EndMs : Math.Max(fight.LastDamageMs, fight.StartMs);
					list.Add((fight.StartMs, Math.Max(fight.StartMs, end)));
					TakeLog(fight);
				}
			}
			if (session == _session)
			{
				foreach (Encounter value5 in _live.Values)
				{
					int bIdx = (value5.BattleIndex > 0) ? value5.BattleIndex : 1;
					if (bIdx == battleFilter && (value5.TotalDamage > 0 || value5.TotalHealing > 0 || value5.TotalCcMs > 0) && (!pvpOnly || IsPvpEncounter(value5)))
					{
						Merge(BuildRows(value5, 0u, now, out total2, allSkills: false, scoped: false));
						list.Add((value5.StartMs, Math.Max(value5.LastDamageMs, value5.StartMs)));
						TakeLog(value5);
					}
				}
			}
		}
		else
		{
			IReadOnlyList<ActorRow> readOnlyList = (pvpOnly ? session.ArchivedPvpRows : session.ArchivedRows);
			Encounter enc = (pvpOnly ? session.PvpTotals : session.Totals);
			IReadOnlyList<ActorRow> src;
			if (readOnlyList == null)
			{
				IReadOnlyList<ActorRow> readOnlyList2 = BuildRows(enc, 0u, now, out total2, allSkills: false, scoped: false);
				src = readOnlyList2;
			}
			else
			{
				src = WithFocusedSkills(enc, readOnlyList);
			}
			Merge(src);
			foreach (var item3 in pvpOnly ? session.PvpSpans : session.ActiveSpans)
			{
				list.Add(item3);
			}
			if (session == _session)
			{
				foreach (Encounter value5 in _live.Values)
				{
					if ((value5.TotalDamage > 0 || value5.TotalHealing > 0 || value5.TotalCcMs > 0) && (!pvpOnly || IsPvpEncounter(value5)))
					{
						Merge(BuildRows(value5, 0u, now, out total2, allSkills: false, scoped: false));
						list.Add((value5.StartMs, Math.Max(value5.LastDamageMs, value5.StartMs)));
						TakeLog(value5);
					}
				}
			}
			if (_skillFocus != 0)
			{
				foreach (Encounter fight in session.Fights)
				{
					if (!pvpOnly || IsPvpEncounter(fight))
					{
						TakeLog(fight);
					}
				}
			}
		}
		durMs = Math.Max(1L, UnionMs(list));
		long num = long.MaxValue;
		foreach (var item4 in list)
		{
			long item = item4.Item1;
			if (item < num)
			{
				num = item;
			}
		}
		if (num == long.MaxValue)
		{
			num = 0L;
		}
		List<ActorRow> list2 = new List<ActorRow>(rowOf.Count);
		foreach (KeyValuePair<uint, ActorRow> item5 in rowOf)
		{
			item5.Deconstruct(out var key, out var value);
			uint num2 = key;
			ActorRow actorRow = value;
			if (InScope(num2, actorRow.Class, actorRow.Race))
			{
				List<SkillRow> list3 = new List<SkillRow>(skillsOf[num2].Values);
				list3.Sort((SkillRow x, SkillRow y) => (y.Damage + y.Healing).CompareTo(x.Damage + x.Healing));
				actorRow.Skills = list3;
				List<SkillRow> list4 = new List<SkillRow>(takenSkillsOf[num2].Values);
				list4.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
				actorRow.TakenSkills = list4;
				List<SkillRow> listCc = new List<SkillRow>(ccSkillsOf[num2].Values);
				listCc.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
				actorRow.CcSkills = listCc;
				List<SkillRow> listCcTaken = new List<SkillRow>(ccTakenSkillsOf[num2].Values);
				listCcTaken.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
				actorRow.CcTakenSkills = listCcTaken;
				actorRow.DamageTargets = FinalizeCounterparts(dmgTargetsOf[num2]);
				actorRow.DamageSources = FinalizeCounterparts(dmgSourcesOf[num2]);
				actorRow.HealTargets = FinalizeCounterparts(healTargetsOf[num2]);
				actorRow.CcTargets = FinalizeCounterparts(ccTargetsOf[num2]);
				actorRow.CcSources = FinalizeCounterparts(ccSourcesOf[num2]);
				if (logOf.TryGetValue(num2, out List<(long, CombatantStats)> value2) && value2.Count > 0)
				{
					List<ItemUseRecord>? liveTotItems = null;
					int liveMaxItemOffset = int.MaxValue;
					if (battleFilter <= 0)
					{
						Encounter totEnc = pvpOnly ? session.PvpTotals : session.Totals;
						if (totEnc.Actors.TryGetValue(num2, out CombatantStats? totSt) && totSt.ItemLog != null && totSt.ItemLog.Count > 0)
						{
							liveTotItems = totSt.ItemLog;
						}
						if (pvpOnly && list.Count > 0)
						{
							long maxEnd = 0L;
							foreach (var itemSpan in list)
							{
								if (itemSpan.Item2 > maxEnd)
								{
									maxEnd = itemSpan.Item2;
								}
							}
							if (maxEnd > num)
							{
								liveMaxItemOffset = (int)Math.Min(int.MaxValue, (maxEnd - num) + 2000L);
							}
						}
					}
					value = actorRow;
					(List<TimelineRow>, bool) tuple = MergeTimeline(value2, num, liveTotItems, session.StartMs, liveMaxItemOffset);
					IReadOnlyList<TimelineRow> item2 = tuple.Item1;
					actorRow.Timeline = item2;
					value.TimelineTruncated = tuple.Item2;
					(List<TimelineRow> takenTl, bool takenTrunc) = MergeTakenTimeline(value2, num);
					actorRow.TakenTimeline = takenTl;
					actorRow.TakenTimelineTruncated = takenTrunc;
					(List<TimelineRow> healTl, bool healTrunc) = MergeHealTimeline(value2, num);
					actorRow.HealTimeline = healTl;
					actorRow.HealTimelineTruncated = healTrunc;
					(List<TimelineRow> ccTl, bool ccTrunc) = MergeCcTimeline(value2, num, taken: false);
					actorRow.CcTimeline = ccTl;
					actorRow.CcTimelineTruncated = ccTrunc;
					(List<TimelineRow> ccTakenTl, bool ccTakenTrunc) = MergeCcTimeline(value2, num, taken: true);
					actorRow.CcTakenTimeline = ccTakenTl;
					actorRow.CcTakenTimelineTruncated = ccTakenTrunc;
				}
				actorRow.Dps = (double)actorRow.Damage / ((double)durMs / 1000.0);
				total += actorRow.Damage;
				list2.Add(actorRow);
			}
		}
		list2.Sort((ActorRow x, ActorRow y) => y.Damage.CompareTo(x.Damage));
		long num3 = total;
		foreach (ActorRow item6 in list2)
		{
			item6.Share = ((num3 > 0) ? (100.0 * (double)item6.Damage / (double)num3) : 0.0);
		}
		return list2;
		void Merge(IReadOnlyList<ActorRow> readOnlyList3)
		{
			foreach (ActorRow item7 in readOnlyList3)
			{
				if (!rowOf.TryGetValue(item7.Id, out ActorRow value3))
				{
					value3 = new ActorRow
					{
						Id = item7.Id,
						Name = item7.Name,
						Kind = item7.Kind,
						Class = item7.Class,
						Level = item7.Level,
						OwnerId = item7.OwnerId,
						IsSelf = item7.IsSelf,
						InParty = item7.InParty,
						InAlliance = item7.InAlliance,
						Damage = item7.Damage,
						EstimatedDamage = item7.EstimatedDamage,
						Healing = item7.Healing,
						EstimatedHealing = item7.EstimatedHealing,
						DamageTaken = item7.DamageTaken,
						CcMs = item7.CcMs,
						CcCount = item7.CcCount,
						GodstoneCcProcs = item7.GodstoneCcProcs,
						GodstoneCcMs = item7.GodstoneCcMs,
						CcTakenMs = item7.CcTakenMs,
						CcTakenCount = item7.CcTakenCount,
						GodstoneCcTakenProcs = item7.GodstoneCcTakenProcs,
						GodstoneCcTakenMs = item7.GodstoneCcTakenMs,
						HitsTaken = item7.HitsTaken,
						CritTakenPct = item7.CritTakenPct,
						AvoidedTaken = item7.AvoidedTaken,
						MaxHitTaken = item7.MaxHitTaken,
						Hits = item7.Hits,
						Avoided = item7.Avoided,
						MaxHit = item7.MaxHit,
						CritPct = item7.CritPct,
						Race = item7.Race
					};
					rowOf[item7.Id] = value3;
					skillsOf[item7.Id] = new Dictionary<(ushort, string), SkillRow>(item7.Skills.Count);
					takenSkillsOf[item7.Id] = new Dictionary<ushort, SkillRow>(item7.TakenSkills.Count);
					ccSkillsOf[item7.Id] = new Dictionary<ushort, SkillRow>(item7.CcSkills.Count);
					ccTakenSkillsOf[item7.Id] = new Dictionary<ushort, SkillRow>(item7.CcTakenSkills.Count);
					dmgTargetsOf[item7.Id] = new Dictionary<uint, CounterpartAcc>(item7.DamageTargets.Count);
					dmgSourcesOf[item7.Id] = new Dictionary<uint, CounterpartAcc>(item7.DamageSources.Count);
					healTargetsOf[item7.Id] = new Dictionary<uint, CounterpartAcc>(item7.HealTargets.Count);
					ccTargetsOf[item7.Id] = new Dictionary<uint, CounterpartAcc>(item7.CcTargets.Count);
					ccSourcesOf[item7.Id] = new Dictionary<uint, CounterpartAcc>(item7.CcSources.Count);
					logOf[item7.Id] = new List<(long, CombatantStats)>(4);
					aliveSpansOf[item7.Id] = new List<(long, long)>(4);
				}
				else
				{
					int num4 = value3.Hits + item7.Hits;
					double num5 = value3.CritPct / 100.0 * (double)value3.Hits + item7.CritPct / 100.0 * (double)item7.Hits;
					int takenHits = value3.HitsTaken + item7.HitsTaken;
					double takenCrits = value3.CritTakenPct / 100.0 * (double)value3.HitsTaken + item7.CritTakenPct / 100.0 * (double)item7.HitsTaken;
					value3.Damage += item7.Damage;
					value3.EstimatedDamage += item7.EstimatedDamage;
					value3.Healing += item7.Healing;
					value3.EstimatedHealing += item7.EstimatedHealing;
					value3.DamageTaken += item7.DamageTaken;
					value3.CcMs += item7.CcMs;
					value3.CcCount += item7.CcCount;
					value3.GodstoneCcProcs += item7.GodstoneCcProcs;
					value3.GodstoneCcMs += item7.GodstoneCcMs;
					value3.CcTakenMs += item7.CcTakenMs;
					value3.CcTakenCount += item7.CcTakenCount;
					value3.GodstoneCcTakenProcs += item7.GodstoneCcTakenProcs;
					value3.GodstoneCcTakenMs += item7.GodstoneCcTakenMs;
					value3.InParty |= item7.InParty;
					value3.InAlliance |= item7.InAlliance;
					value3.AvoidedTaken += item7.AvoidedTaken;
					value3.HitsTaken = takenHits;
					value3.CritTakenPct = ((takenHits > 0) ? (100.0 * takenCrits / (double)takenHits) : 0.0);
					if (item7.MaxHitTaken > value3.MaxHitTaken)
					{
						value3.MaxHitTaken = item7.MaxHitTaken;
					}
					value3.Avoided += item7.Avoided;
					value3.Hits = num4;
					value3.CritPct = ((num4 > 0) ? (100.0 * num5 / (double)num4) : 0.0);
					if (item7.MaxHit > value3.MaxHit)
					{
						value3.MaxHit = item7.MaxHit;
					}
				}
				if (item7.AliveSpans != null && item7.AliveSpans.Count > 0)
				{
					aliveSpansOf[item7.Id].AddRange(item7.AliveSpans);
				}
				Dictionary<(ushort, string), SkillRow> dictionary = skillsOf[item7.Id];
				foreach (SkillRow skill in item7.Skills)
				{
					(ushort, string) key2 = (skill.Id, skill.PetName);
					if (!dictionary.TryGetValue(key2, out var value4))
					{
						dictionary[key2] = new SkillRow
						{
							Id = skill.Id,
							Name = skill.Name,
							Damage = skill.Damage,
							EstimatedDamage = skill.EstimatedDamage,
							Healing = skill.Healing,
							Hits = skill.Hits,
							Avoided = skill.Avoided,
							Dodged = skill.Dodged,
							Parried = skill.Parried,
							Blocked = skill.Blocked,
							Resisted = skill.Resisted,
							CritPct = skill.CritPct,
							MaxHit = skill.MaxHit,
							PetName = skill.PetName,
							IconName = skill.IconName
						};
					}
					else
					{
						int num6 = value4.Hits + skill.Hits;
						double num7 = value4.CritPct / 100.0 * (double)value4.Hits + skill.CritPct / 100.0 * (double)skill.Hits;
						value4.Damage += skill.Damage;
						value4.EstimatedDamage += skill.EstimatedDamage;
						value4.Healing += skill.Healing;
						value4.Avoided += skill.Avoided;
						value4.Dodged += skill.Dodged;
						value4.Parried += skill.Parried;
						value4.Blocked += skill.Blocked;
						value4.Resisted += skill.Resisted;
						value4.Hits = num6;
						value4.CritPct = ((num6 > 0) ? (100.0 * num7 / (double)num6) : 0.0);
						if (skill.MaxHit > value4.MaxHit)
						{
							value4.MaxHit = skill.MaxHit;
						}
					}
				}
				Dictionary<ushort, SkillRow> takenDict = takenSkillsOf[item7.Id];
				foreach (SkillRow skill in item7.TakenSkills)
				{
					if (!takenDict.TryGetValue(skill.Id, out var existingTaken))
					{
						takenDict[skill.Id] = new SkillRow
						{
							Id = skill.Id,
							Name = skill.Name,
							Damage = skill.Damage,
							Hits = skill.Hits,
							Avoided = skill.Avoided,
							Dodged = skill.Dodged,
							Parried = skill.Parried,
							Blocked = skill.Blocked,
							Resisted = skill.Resisted,
							CritPct = skill.CritPct,
							MaxHit = skill.MaxHit,
							IconName = skill.IconName
						};
					}
					else
					{
						int th = existingTaken.Hits + skill.Hits;
						double tc = existingTaken.CritPct / 100.0 * (double)existingTaken.Hits + skill.CritPct / 100.0 * (double)skill.Hits;
						existingTaken.Damage += skill.Damage;
						existingTaken.Avoided += skill.Avoided;
						existingTaken.Dodged += skill.Dodged;
						existingTaken.Parried += skill.Parried;
						existingTaken.Blocked += skill.Blocked;
						existingTaken.Resisted += skill.Resisted;
						existingTaken.Hits = th;
						existingTaken.CritPct = ((th > 0) ? (100.0 * tc / (double)th) : 0.0);
						if (skill.MaxHit > existingTaken.MaxHit)
						{
							existingTaken.MaxHit = skill.MaxHit;
						}
					}
				}
				Dictionary<ushort, SkillRow> ccDict = ccSkillsOf[item7.Id];
				foreach (SkillRow skill in item7.CcSkills)
				{
					if (!ccDict.TryGetValue(skill.Id, out var existingCc))
					{
						ccDict[skill.Id] = new SkillRow
						{
							Id = skill.Id,
							Name = skill.Name,
							Damage = skill.Damage,
							Hits = skill.Hits,
							MaxHit = skill.MaxHit,
							IconName = skill.IconName,
							CcCategory = skill.CcCategory,
							IsGodstone = skill.IsGodstone
						};
					}
					else
					{
						existingCc.Damage += skill.Damage;
						existingCc.Hits += skill.Hits;
						if (skill.MaxHit > existingCc.MaxHit)
						{
							existingCc.MaxHit = skill.MaxHit;
						}
						if (existingCc.CcCategory == CcCategory.None && skill.CcCategory != CcCategory.None)
						{
							existingCc.CcCategory = skill.CcCategory;
						}
						existingCc.IsGodstone |= skill.IsGodstone;
					}
				}
				Dictionary<ushort, SkillRow> ccTakenDict = ccTakenSkillsOf[item7.Id];
				foreach (SkillRow skill in item7.CcTakenSkills)
				{
					if (!ccTakenDict.TryGetValue(skill.Id, out var existingCcT))
					{
						ccTakenDict[skill.Id] = new SkillRow
						{
							Id = skill.Id,
							Name = skill.Name,
							Damage = skill.Damage,
							Hits = skill.Hits,
							MaxHit = skill.MaxHit,
							IconName = skill.IconName,
							CcCategory = skill.CcCategory,
							IsGodstone = skill.IsGodstone
						};
					}
					else
					{
						existingCcT.Damage += skill.Damage;
						existingCcT.Hits += skill.Hits;
						if (skill.MaxHit > existingCcT.MaxHit)
						{
							existingCcT.MaxHit = skill.MaxHit;
						}
						if (existingCcT.CcCategory == CcCategory.None && skill.CcCategory != CcCategory.None)
						{
							existingCcT.CcCategory = skill.CcCategory;
						}
						existingCcT.IsGodstone |= skill.IsGodstone;
					}
				}
				MergeCounterpartList(dmgTargetsOf[item7.Id], item7.DamageTargets);
				MergeCounterpartList(dmgSourcesOf[item7.Id], item7.DamageSources);
				MergeCounterpartList(healTargetsOf[item7.Id], item7.HealTargets);
				MergeCounterpartList(ccTargetsOf[item7.Id], item7.CcTargets);
				MergeCounterpartList(ccSourcesOf[item7.Id], item7.CcSources);
			}
		}
		void TakeLog(Encounter c)
		{
			if (_skillFocus != 0 && c.Actors.TryGetValue(_skillFocus, out CombatantStats value3))
			{
				bool hasLog = value3.Log != null && value3.Log.Count > 0;
				bool hasTaken = value3.TakenLog != null && value3.TakenLog.Count > 0;
				bool hasItems = value3.ItemLog != null && value3.ItemLog.Count > 0;
				if (hasLog || hasTaken || hasItems)
				{
					if (!logOf.TryGetValue(_skillFocus, out List<(long, CombatantStats)> value4))
					{
						value4 = (logOf[_skillFocus] = new List<(long, CombatantStats)>(4));
					}
					value4.Add((c.StartMs, value3));
				}
			}
		}
	}

	private TimelineRow ToTimelineRow(HitRecord h, int at)
	{
		TimelineRow timelineRow = new TimelineRow();
		timelineRow.OffsetMs = at;
		timelineRow.Time = Num.Offset(at);
		timelineRow.SkillId = h.SkillId;
		timelineRow.Name = ((h.SkillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(h.SkillId) ?? MeterMeasure.Format("SkillFallback", h.SkillId)));
		timelineRow.IconName = ((h.SkillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(h.SkillId) ?? ""));
		timelineRow.Damage = h.Damage;
		timelineRow.Crit = (h.Status & AttackStatus.Critical) != 0;
		timelineRow.IsCast = (h.Status & AttackStatus.Cast) != 0;
		timelineRow.Miss = (h.Status & AttackStatus.Cast) == 0 && h.Damage <= 0 && (AttackStatusCodec.IsAvoided(h.Status) || (h.Status & AttackStatus.Block) != 0);
		timelineRow.Outcome = (h.Status & AttackStatus.Cast) != 0 ? "" : ((h.Status & AttackStatus.Dodge) != 0 ? "Dodge" : ((h.Status & AttackStatus.Resist) != 0 ? "Resist" : ((h.Status & AttackStatus.Block) != 0 ? "Block" : ((h.Status & AttackStatus.Parry) != 0 ? "Parry" : ""))));
		ref string petName = ref timelineRow.PetName;
		string text;
		if (h.ViaSummon != 0)
		{
			text = ((h.ViaSummon == 4294967294u) ? MeterMeasure.Text("Pet") : (_names?.ResolveNpc(h.ViaSummon) ?? MeterMeasure.Text("Pet")));
		}
		else
		{
			text = "";
		}
		petName = text;
		timelineRow.Target = ((h.TargetId == 0) ? "" : _entities.Display(h.TargetId));
		return timelineRow;
	}

	private (List<TimelineRow>, bool) MergeTimeline(List<(long Start, CombatantStats Stats)> buckets, long axis, List<ItemUseRecord>? extraItems = null, long extraItemsBase = 0L, int maxItemOffset = int.MaxValue)
	{
		List<(int At, HitRecord? H, ItemUseRecord? Item)> list = new List<(int, HitRecord?, ItemUseRecord?)>();
		List<(int At, string Name)> seenItems = new List<(int, string)>();
		bool item = false;
		foreach (var (num, combatantStats) in buckets)
		{
			if (combatantStats.LogTruncated)
			{
				item = true;
			}
			long num2 = num - axis;
			if (combatantStats.Log != null)
			{
				for (int i = 0; i < combatantStats.Log.Count; i++)
				{
					if (!IsEchoedCast(combatantStats.Log, i))
					{
						int at = Math.Max(0, (int)(num2 + combatantStats.Log[i].OffsetMs));
						list.Add((at, combatantStats.Log[i], null));
					}
				}
			}
			if (extraItems == null && combatantStats.ItemLog != null)
			{
				for (int i = 0; i < combatantStats.ItemLog.Count; i++)
				{
					ItemUseRecord ir = combatantStats.ItemLog[i];
					int at = (int)(num2 + ir.OffsetMs);
					if (at < 0 || at > maxItemOffset)
					{
						continue;
					}
					if (!HasNearbyItem(seenItems, at, ir.Name))
					{
						seenItems.Add((at, ir.Name));
						list.Add((at, null, ir));
					}
				}
			}
		}
		if (extraItems != null)
		{
			long extraOff = extraItemsBase - axis;
			for (int i = 0; i < extraItems.Count; i++)
			{
				ItemUseRecord ir = extraItems[i];
				int at = (int)(extraOff + ir.OffsetMs);
				if (at < 0 || at > maxItemOffset)
				{
					continue;
				}
				if (!HasNearbyItem(seenItems, at, ir.Name))
				{
					seenItems.Add((at, ir.Name));
					list.Add((at, null, ir));
				}
			}
		}
		list.Sort(((int At, HitRecord? H, ItemUseRecord? Item) x, (int At, HitRecord? H, ItemUseRecord? Item) y) => x.At.CompareTo(y.At));
		List<TimelineRow> list2 = new List<TimelineRow>(list.Count);
		foreach (var (at, h, ir) in list)
		{
			if (h.HasValue)
			{
				list2.Add(ToTimelineRow(h.Value, at));
			}
			else if (ir.HasValue)
			{
				list2.Add(new TimelineRow
				{
					OffsetMs = at,
					Time = Num.Offset(at),
					SkillId = 0,
					Name = ir.Value.Name,
					IconName = ir.Value.IconName,
					Damage = 0,
					IsCast = true,
					Outcome = "Item",
					Target = ""
				});
			}
		}
		return (list2, item);
	}

	private static bool HasNearbyItem(List<(int At, string Name)> seen, int at, string name)
	{
		for (int i = 0; i < seen.Count; i++)
		{
			if (Math.Abs(seen[i].At - at) <= 1500 && string.Equals(seen[i].Name, name, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	private TimelineRow ToHealTimelineRow(HitRecord h, int at)
	{
		TimelineRow row = ToTimelineRow(h, at);
		if ((h.Status & AttackStatus.Estimated) != 0 && string.IsNullOrEmpty(row.Outcome))
		{
			row.Outcome = "Est";
		}
		return row;
	}

	private TimelineRow ToCcTimelineRow(HitRecord h, int at)
	{
		return new TimelineRow
		{
			OffsetMs = at,
			Time = Num.Offset(at),
			SkillId = h.SkillId,
			Name = ((h.SkillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(h.SkillId) ?? MeterMeasure.Format("SkillFallback", h.SkillId))),
			IconName = ((h.SkillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(h.SkillId) ?? "")),
			Damage = h.Damage,
			Crit = (h.Status & AttackStatus.Critical) != 0,
			Outcome = CcRules.CategoryLabel((CcCategory)h.ViaSummon),
			Target = ((h.TargetId == 0) ? "" : _entities.Display(h.TargetId))
		};
	}

	private (List<TimelineRow>, bool) MergeHealTimeline(List<(long Start, CombatantStats Stats)> buckets, long axis)
	{
		List<(int, HitRecord)> list = new List<(int, HitRecord)>();
		bool trunc = false;
		foreach (var (start, combatantStats) in buckets)
		{
			if (combatantStats.HealLogTruncated)
			{
				trunc = true;
			}
			if (combatantStats.HealLog == null)
			{
				continue;
			}
			long shift = start - axis;
			for (int i = 0; i < combatantStats.HealLog.Count; i++)
			{
				list.Add(((int)(shift + combatantStats.HealLog[i].OffsetMs), combatantStats.HealLog[i]));
			}
		}
		list.Sort(((int At, HitRecord H) x, (int At, HitRecord H) y) => x.At.CompareTo(y.At));
		List<TimelineRow> rows = new List<TimelineRow>(list.Count);
		foreach (var (at, h) in list)
		{
			rows.Add(ToHealTimelineRow(h, at));
		}
		return (rows, trunc);
	}

	private (List<TimelineRow>, bool) MergeCcTimeline(List<(long Start, CombatantStats Stats)> buckets, long axis, bool taken)
	{
		List<(int, HitRecord)> list = new List<(int, HitRecord)>();
		bool trunc = false;
		foreach (var (start, combatantStats) in buckets)
		{
			List<HitRecord>? src = taken ? combatantStats.CcTakenLog : combatantStats.CcLog;
			if (taken ? combatantStats.CcTakenLogTruncated : combatantStats.CcLogTruncated)
			{
				trunc = true;
			}
			if (src == null)
			{
				continue;
			}
			long shift = start - axis;
			for (int i = 0; i < src.Count; i++)
			{
				list.Add(((int)(shift + src[i].OffsetMs), src[i]));
			}
		}
		list.Sort(((int At, HitRecord H) x, (int At, HitRecord H) y) => x.At.CompareTo(y.At));
		List<TimelineRow> rows = new List<TimelineRow>(list.Count);
		foreach (var (at, h) in list)
		{
			rows.Add(ToCcTimelineRow(h, at));
		}
		return (rows, trunc);
	}

	private (List<TimelineRow>, bool) MergeTakenTimeline(List<(long Start, CombatantStats Stats)> buckets, long axis)
	{
		List<(int, HitRecord)> list = new List<(int, HitRecord)>();
		bool trunc = false;
		foreach (var (start, combatantStats) in buckets)
		{
			if (combatantStats.TakenLogTruncated)
			{
				trunc = true;
			}
			if (combatantStats.TakenLog == null)
			{
				continue;
			}
			long shift = start - axis;
			for (int i = 0; i < combatantStats.TakenLog.Count; i++)
			{
				list.Add(((int)(shift + combatantStats.TakenLog[i].OffsetMs), combatantStats.TakenLog[i]));
			}
		}
		list.Sort(((int At, HitRecord H) x, (int At, HitRecord H) y) => x.At.CompareTo(y.At));
		List<TimelineRow> rows = new List<TimelineRow>(list.Count);
		foreach (var (at, h) in list)
		{
			rows.Add(ToTimelineRow(h, at));
		}
		return (rows, trunc);
	}

	private static long UnionMs(List<(long A, long B)> spans)
	{
		if (spans.Count == 0)
		{
			return 0L;
		}
		spans.Sort(((long A, long B) x, (long A, long B) y) => x.A.CompareTo(y.A));
		long num = 0L;
		long num2 = spans[0].A;
		long num3 = spans[0].B;
		for (int num4 = 1; num4 < spans.Count; num4++)
		{
			var (num5, num6) = spans[num4];
			if (num5 > num3)
			{
				num += num3 - num2;
				num2 = num5;
				num3 = num6;
			}
			else if (num6 > num3)
			{
				num3 = num6;
			}
		}
		return num + (num3 - num2);
	}

	private List<ActorRow> BuildRows(Encounter enc, uint filter, long now, out long total, bool allSkills = false, bool scoped = true)
	{
		double num = (double)Math.Max(1L, enc.DurationMs(now)) / 1000.0;
		List<ActorRow> list = new List<ActorRow>(enc.Actors.Count);
		total = 0L;
		foreach (var (num3, combatantStats2) in enc.Actors)
		{
			long num4 = ((filter == 0) ? combatantStats2.TotalDamage : combatantStats2.ByTarget.GetValueOrDefault(filter));
			Entity entity = _entities.Get(num3);
			bool hasTaken = filter == 0 && combatantStats2.DamageTaken > 0 && (num3 == _entities.SelfId || entity == null || (entity.Kind != EntityKind.Npc && entity.Kind != EntityKind.Summon) || entity.LooksLikePet);
			bool hasCc = filter == 0 && (combatantStats2.CcMs > 0 || (combatantStats2.CcTakenMs > 0 && (num3 == _entities.SelfId || entity == null || (entity.Kind != EntityKind.Npc && entity.Kind != EntityKind.Summon) || entity.LooksLikePet)));
			if (num4 <= 0 && combatantStats2.Healing <= 0 && !hasTaken && !hasCc)
			{
				continue;
			}
			if (scoped && !InScope(num3))
			{
				continue;
			}
			if (_opt.PlayersOnly && num3 != _entities.SelfId && entity != null && entity.Kind == EntityKind.Npc && !entity.LooksLikePet)
			{
				if (filter == 0 && num4 > 0)
				{
					_npcDamageHidden = Math.Max(_npcDamageHidden, num4);
					if (!_hidden.TryGetValue(num3, out ActorRow value) || num4 > value.Damage)
					{
						_hidden[num3] = new ActorRow
						{
							Id = num3,
							Name = _entities.Display(num3),
							Kind = "Npc",
							Damage = num4,
							OwnerId = entity.OwnerId
						};
					}
				}
				continue;
			}
			total += num4;
			bool flag = allSkills || num3 == _skillFocus;
			int fHits = 0;
			int fCrits = 0;
			int fMax = 0;
			List<SkillRow> skills = (flag ? BuildSkills(combatantStats2, filter, out fHits, out fCrits, out fMax) : EmptySkills);
			List<SkillRow> takenSkills = ((flag && filter == 0) ? BuildTakenSkills(combatantStats2) : EmptySkills);
			List<SkillRow> ccSkills = ((flag && filter == 0) ? BuildCcSkills(combatantStats2) : EmptySkills);
			List<SkillRow> ccTakenSkills = ((flag && filter == 0) ? BuildCcTakenSkills(combatantStats2) : EmptySkills);
			IReadOnlyList<CounterpartRow> damageTargets = (flag ? BuildDamageTargets(combatantStats2, filter) : Array.Empty<CounterpartRow>());
			IReadOnlyList<CounterpartRow> damageSources = ((flag && filter == 0) ? BuildDamageSources(combatantStats2) : Array.Empty<CounterpartRow>());
			IReadOnlyList<CounterpartRow> healTargets = ((flag && filter == 0) ? BuildHealTargets(combatantStats2) : Array.Empty<CounterpartRow>());
			IReadOnlyList<CounterpartRow> ccTargets = ((flag && filter == 0) ? BuildCcTargets(combatantStats2) : Array.Empty<CounterpartRow>());
			IReadOnlyList<CounterpartRow> ccSources = ((flag && filter == 0) ? BuildCcSources(combatantStats2) : Array.Empty<CounterpartRow>());
			ActorRow actorRow = new ActorRow();
			IReadOnlyList<TimelineRow> timeline;
			if (!flag)
			{
				IReadOnlyList<TimelineRow> readOnlyList = Array.Empty<TimelineRow>();
				timeline = readOnlyList;
			}
			else
			{
				IReadOnlyList<TimelineRow> readOnlyList = BuildTimeline(combatantStats2, enc);
				timeline = readOnlyList;
			}
			actorRow.Timeline = timeline;
			actorRow.TimelineTruncated = flag && combatantStats2.LogTruncated;
			actorRow.TakenTimeline = ((flag && filter == 0) ? (IReadOnlyList<TimelineRow>)BuildTakenTimeline(combatantStats2) : Array.Empty<TimelineRow>());
			actorRow.TakenTimelineTruncated = flag && filter == 0 && combatantStats2.TakenLogTruncated;
			actorRow.HealTimeline = ((flag && filter == 0) ? (IReadOnlyList<TimelineRow>)BuildHealTimeline(combatantStats2) : Array.Empty<TimelineRow>());
			actorRow.HealTimelineTruncated = flag && filter == 0 && combatantStats2.HealLogTruncated;
			actorRow.CcTimeline = ((flag && filter == 0) ? (IReadOnlyList<TimelineRow>)BuildCcTimeline(combatantStats2, taken: false) : Array.Empty<TimelineRow>());
			actorRow.CcTimelineTruncated = flag && filter == 0 && combatantStats2.CcLogTruncated;
			actorRow.CcTakenTimeline = ((flag && filter == 0) ? (IReadOnlyList<TimelineRow>)BuildCcTimeline(combatantStats2, taken: true) : Array.Empty<TimelineRow>());
			actorRow.CcTakenTimelineTruncated = flag && filter == 0 && combatantStats2.CcTakenLogTruncated;
			actorRow.Id = num3;
			actorRow.Name = _entities.Display(num3);
			actorRow.Kind = entity?.Kind.ToString() ?? "Unknown";
			actorRow.Class = entity?.Class ?? PlayerClass.Unknown;
			actorRow.Level = entity?.Level ?? 0;
			actorRow.Damage = num4;
			actorRow.Healing = combatantStats2.Healing;
			actorRow.EstimatedHealing = combatantStats2.EstimatedHealing;
			actorRow.EstimatedDamage = ((filter == 0) ? combatantStats2.EstimatedDamage : combatantStats2.Skills.Values.Sum((SkillStats s) => s.ByTarget.GetValueOrDefault(filter).EstimatedDamage));
			actorRow.DamageTaken = combatantStats2.DamageTaken;
			actorRow.CcMs = combatantStats2.CcMs;
			actorRow.CcCount = combatantStats2.CcCount;
			actorRow.GodstoneCcProcs = combatantStats2.GodstoneCcProcs;
			actorRow.GodstoneCcMs = combatantStats2.GodstoneCcMs;
			actorRow.CcTakenMs = combatantStats2.CcTakenMs;
			actorRow.CcTakenCount = combatantStats2.CcTakenCount;
			actorRow.GodstoneCcTakenProcs = combatantStats2.GodstoneCcTakenProcs;
			actorRow.GodstoneCcTakenMs = combatantStats2.GodstoneCcTakenMs;
			actorRow.HitsTaken = combatantStats2.HitsTaken;
			actorRow.CritTakenPct = combatantStats2.CritTakenPct;
			actorRow.AvoidedTaken = combatantStats2.AvoidedTaken;
			actorRow.MaxHitTaken = combatantStats2.MaxHitTaken;
			actorRow.Dps = (double)num4 / num;
			ref double critPct = ref actorRow.CritPct;
			double num5;
			if (filter != 0)
			{
				num5 = ((fHits > 0) ? (100.0 * (double)fCrits / (double)fHits) : 0.0);
			}
			else
			{
				num5 = combatantStats2.CritPct;
			}
			critPct = num5;
			actorRow.Hits = ((filter == 0) ? combatantStats2.Hits : fHits);
			actorRow.Avoided = ((filter == 0) ? combatantStats2.Avoided : 0);
			actorRow.MaxHit = ((filter == 0) ? combatantStats2.MaxHit : fMax);
			actorRow.OwnerId = entity?.OwnerId ?? 0;
			actorRow.IsSelf = num3 == _entities.SelfId;
			byte selfRaceForRow = (_entities.SelfId != 0u) ? (_entities.Get(_entities.SelfId)?.Race ?? byte.MaxValue) : byte.MaxValue;
			byte rowRace = entity?.Race ?? byte.MaxValue;
			if (rowRace > 1 && actorRow.OwnerId != 0u)
			{
				rowRace = _entities.Get(actorRow.OwnerId)?.Race ?? byte.MaxValue;
			}
			bool oppositeRaceBattlefield = IsCrossRaceBattlefield(_currentMap) && selfRaceForRow <= 1 && rowRace <= 1 && rowRace != selfRaceForRow;
			bool sameRaceBattlefield = IsCrossRaceBattlefield(_currentMap) && selfRaceForRow <= 1 && rowRace <= 1 && rowRace == selfRaceForRow;
			actorRow.InParty = !oppositeRaceBattlefield && (actorRow.IsSelf || _group.Contains(num3) || (actorRow.OwnerId != 0 && (actorRow.OwnerId == _entities.SelfId || _group.Contains(actorRow.OwnerId))));
			actorRow.InAlliance = !oppositeRaceBattlefield && (actorRow.InParty || _alliance.Contains(num3) || sameRaceBattlefield || (actorRow.OwnerId != 0 && _alliance.Contains(actorRow.OwnerId)));
			actorRow.Race = entity?.Race ?? byte.MaxValue;
			actorRow.Skills = skills;
			actorRow.TakenSkills = takenSkills;
			actorRow.CcSkills = ccSkills;
			actorRow.CcTakenSkills = ccTakenSkills;
			actorRow.DamageTargets = damageTargets;
			actorRow.DamageSources = damageSources;
			actorRow.HealTargets = healTargets;
			actorRow.CcTargets = ccTargets;
			actorRow.CcSources = ccSources;
			list.Add(actorRow);
		}
		list.Sort((ActorRow x, ActorRow y) => y.Damage.CompareTo(x.Damage));
		foreach (ActorRow item in list)
		{
			item.Share = ((total > 0) ? (100.0 * (double)item.Damage / (double)total) : 0.0);
		}
		return list;
	}

	private List<SkillRow> BuildSkills(CombatantStats a, uint filter, out int fHits, out int fCrits, out int fMax)
	{
		List<SkillRow> list = new List<SkillRow>(a.Skills.Count);
		fHits = 0;
		fCrits = 0;
		fMax = 0;
		foreach (var (_, skillStats2) in a.Skills)
		{
			ushort skillId = skillStats2.SkillId;
			long num2;
			int hits;
			int crits;
			int max;
			if (filter == 0)
			{
				num2 = skillStats2.Total;
				hits = skillStats2.Hits;
				crits = skillStats2.Crits;
				max = skillStats2.Max;
			}
			else
			{
				skillStats2.ByTarget.TryGetValue(filter, out var value);
				num2 = value.Damage;
				hits = value.Hits;
				crits = value.Crits;
				max = value.Max;
				fHits += value.Hits;
				fCrits += value.Crits;
				if (value.Max > fMax)
				{
					fMax = value.Max;
				}
			}
			bool flag = filter == 0 && skillStats2.Healing > 0;
			if (num2 > 0 || flag || (filter == 0 && skillStats2.Avoided != 0))
			{
				list.Add(new SkillRow
				{
					Id = skillId,
					Name = ((skillId == 0) ? MeterMeasure.Text("AutoAttack") : ((_names?.ResolveSkill(skillId) ?? MeterMeasure.Format("SkillFallback", skillId)) + (skillStats2.Shared ? MeterMeasure.Text("SharedSuffix") : ((skillStats2.EstimatedDamage > 0) ? MeterMeasure.Text("EstimatedSuffix") : "")))),
					Damage = num2,
					EstimatedDamage = ((filter == 0) ? skillStats2.EstimatedDamage : skillStats2.ByTarget.GetValueOrDefault(filter).EstimatedDamage),
					Healing = (flag ? skillStats2.Healing : 0),
					Hits = hits,
					Avoided = ((filter == 0) ? skillStats2.Avoided : skillStats2.ByTarget.GetValueOrDefault(filter).Avoided),
					Dodged = ((filter == 0) ? skillStats2.Dodged : skillStats2.ByTarget.GetValueOrDefault(filter).Dodged),
					Parried = ((filter == 0) ? skillStats2.Parried : skillStats2.ByTarget.GetValueOrDefault(filter).Parried),
					Blocked = ((filter == 0) ? skillStats2.Blocked : skillStats2.ByTarget.GetValueOrDefault(filter).Blocked),
					Resisted = ((filter == 0) ? skillStats2.Resisted : skillStats2.ByTarget.GetValueOrDefault(filter).Resisted),
					CritPct = ((hits > 0) ? (100.0 * (double)crits / (double)hits) : 0.0),
					MaxHit = max,
					IconName = ((skillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(skillId) ?? "")),
					PetName = ((skillStats2.SummonId == 0) ? "" : ((skillStats2.SummonId == 4294967294u) ? MeterMeasure.Text("Pet") : (_names?.ResolveNpc(skillStats2.SummonId) ?? MeterMeasure.Text("Pet"))))
				});
			}
		}
		list.Sort((SkillRow x, SkillRow y) => (y.Damage + y.Healing).CompareTo(x.Damage + x.Healing));
		return list;
	}

	private List<SkillRow> BuildTakenSkills(CombatantStats a)
	{
		if (a.TakenSkills.Count == 0)
		{
			return EmptySkills;
		}
		List<SkillRow> list = new List<SkillRow>(a.TakenSkills.Count);
		foreach (var (_, skillStats) in a.TakenSkills)
		{
			if (skillStats.Total > 0 || skillStats.Avoided != 0)
			{
				ushort skillId = skillStats.SkillId;
				list.Add(new SkillRow
				{
					Id = skillId,
					Name = ((skillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(skillId) ?? MeterMeasure.Format("SkillFallback", skillId))),
					Damage = skillStats.Total,
					Hits = skillStats.Hits,
					Avoided = skillStats.Avoided,
					Dodged = skillStats.Dodged,
					Parried = skillStats.Parried,
					Blocked = skillStats.Blocked,
					Resisted = skillStats.Resisted,
					CritPct = ((skillStats.Hits > 0) ? (100.0 * (double)skillStats.Crits / (double)skillStats.Hits) : 0.0),
					MaxHit = skillStats.Max,
					IconName = ((skillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(skillId) ?? ""))
				});
			}
		}
		list.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
		return list;
	}

	private List<SkillRow> BuildCcSkills(CombatantStats a)
	{
		return BuildCcSkillRows(a.CcSkills);
	}

	private List<SkillRow> BuildCcTakenSkills(CombatantStats a)
	{
		return BuildCcSkillRows(a.CcTakenSkills);
	}

	private List<SkillRow> BuildCcSkillRows(Dictionary<ushort, CcSkillStats> dict)
	{
		if (dict.Count == 0)
		{
			return EmptySkills;
		}
		List<SkillRow> list = new List<SkillRow>(dict.Count);
		foreach (CcSkillStats cc in dict.Values)
		{
			if (cc.TotalMs <= 0)
			{
				continue;
			}
			string name = (cc.SkillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(cc.SkillId) ?? MeterMeasure.Format("SkillFallback", cc.SkillId));
			string icon = (cc.SkillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(cc.SkillId) ?? "");
			list.Add(new SkillRow
			{
				Id = cc.SkillId,
				Name = name,
				IconName = icon,
				Damage = cc.TotalMs,
				Hits = cc.Count,
				MaxHit = (int)Math.Min(int.MaxValue, cc.MaxMs),
				CcCategory = cc.Category,
				IsGodstone = cc.IsGodstone
			});
		}
		list.Sort((SkillRow x, SkillRow y) => y.Damage.CompareTo(x.Damage));
		return list;
	}

	private List<CounterpartRow> BuildCcTargets(CombatantStats a)
	{
		return BuildCcCounterparts(a.CcSkills);
	}

	private List<CounterpartRow> BuildCcSources(CombatantStats a)
	{
		return BuildCcCounterparts(a.CcTakenSkills);
	}

	private List<CounterpartRow> BuildCcCounterparts(Dictionary<ushort, CcSkillStats> dict)
	{
		if (dict.Count == 0)
		{
			return new List<CounterpartRow>();
		}
		Dictionary<uint, CounterpartAcc> map = new Dictionary<uint, CounterpartAcc>(8);
		foreach (CcSkillStats cc in dict.Values)
		{
			if (cc.ByTarget.Count == 0)
			{
				continue;
			}
			string name = (cc.SkillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(cc.SkillId) ?? MeterMeasure.Format("SkillFallback", cc.SkillId));
			string icon = (cc.SkillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(cc.SkillId) ?? "");
			foreach (var (otherId, st) in cc.ByTarget)
			{
				if (otherId == 0 || st.TotalMs <= 0)
				{
					continue;
				}
				if (!map.TryGetValue(otherId, out CounterpartAcc? acc))
				{
					acc = CreateCounterpartAcc(otherId);
					map[otherId] = acc;
				}
				acc.Amount += st.TotalMs;
				acc.Hits += st.Count;
				if (cc.IsGodstone)
				{
					acc.GodstoneProcs += st.Count;
				}
				if (st.MaxMs > acc.MaxHit)
				{
					acc.MaxHit = (int)Math.Min(int.MaxValue, st.MaxMs);
				}
				MergeSkillInto(acc.Skills, new SkillRow
				{
					Id = cc.SkillId,
					Name = name,
					IconName = icon,
					Damage = st.TotalMs,
					Hits = st.Count,
					MaxHit = (int)Math.Min(int.MaxValue, st.MaxMs),
					CcCategory = cc.Category,
					IsGodstone = cc.IsGodstone
				});
			}
		}
		return FinalizeCounterparts(map);
	}

	private IReadOnlyList<ActorRow> WithFocusedSkills(Encounter enc, IReadOnlyList<ActorRow> frozen)
	{
		uint skillFocus = _skillFocus;
		if (skillFocus == 0 || !enc.Actors.TryGetValue(skillFocus, out CombatantStats value))
		{
			return frozen;
		}
		for (int i = 0; i < frozen.Count; i++)
		{
			if (frozen[i].Id == skillFocus)
			{
				bool needSkills = frozen[i].Skills.Count == 0 && value.Skills.Count > 0;
				bool needTaken = frozen[i].TakenSkills.Count == 0 && value.TakenSkills.Count > 0;
				bool needCc = frozen[i].CcSkills.Count == 0 && value.CcSkills.Count > 0;
				bool needCcTaken = frozen[i].CcTakenSkills.Count == 0 && value.CcTakenSkills.Count > 0;
				bool needTargets = frozen[i].DamageTargets.Count == 0 && value.Skills.Count > 0;
				bool needSources = frozen[i].DamageSources.Count == 0 && value.TakenSkills.Count > 0;
				bool needHeals = frozen[i].HealTargets.Count == 0 && value.Healing > 0;
				bool needCcTargets = frozen[i].CcTargets.Count == 0 && value.CcSkills.Count > 0;
				bool needCcSources = frozen[i].CcSources.Count == 0 && value.CcTakenSkills.Count > 0;
				bool needTl = frozen[i].Timeline.Count == 0 && value.Log != null && value.Log.Count > 0;
				bool needTakenTl = frozen[i].TakenTimeline.Count == 0 && value.TakenLog != null && value.TakenLog.Count > 0;
				bool needHealTl = frozen[i].HealTimeline.Count == 0 && value.HealLog != null && value.HealLog.Count > 0;
				bool needCcTl = frozen[i].CcTimeline.Count == 0 && value.CcLog != null && value.CcLog.Count > 0;
				bool needCcTakenTl = frozen[i].CcTakenTimeline.Count == 0 && value.CcTakenLog != null && value.CcTakenLog.Count > 0;
				if (!needSkills && !needTaken && !needCc && !needCcTaken && !needTargets && !needSources && !needHeals && !needCcTargets && !needCcSources && !needTl && !needTakenTl && !needHealTl && !needCcTl && !needCcTakenTl)
				{
					return frozen;
				}
				List<ActorRow> list = new List<ActorRow>(frozen);
				ActorRow actorRow = frozen[i].CloneWithShare(frozen[i].Share);
				if (needSkills)
				{
					actorRow.Skills = BuildSkills(value, 0u, out var _, out var _, out var _);
				}
				if (needTaken)
				{
					actorRow.TakenSkills = BuildTakenSkills(value);
				}
				if (needCc)
				{
					actorRow.CcSkills = BuildCcSkills(value);
				}
				if (needCcTaken)
				{
					actorRow.CcTakenSkills = BuildCcTakenSkills(value);
				}
				if (needTargets)
				{
					actorRow.DamageTargets = BuildDamageTargets(value, 0u);
				}
				if (needSources)
				{
					actorRow.DamageSources = BuildDamageSources(value);
				}
				if (needHeals)
				{
					actorRow.HealTargets = BuildHealTargets(value);
				}
				if (needCcTargets)
				{
					actorRow.CcTargets = BuildCcTargets(value);
				}
				if (needCcSources)
				{
					actorRow.CcSources = BuildCcSources(value);
				}
				if (needTl)
				{
					actorRow.Timeline = BuildTimeline(value, enc);
					actorRow.TimelineTruncated = value.LogTruncated;
				}
				if (needTakenTl)
				{
					actorRow.TakenTimeline = BuildTakenTimeline(value);
					actorRow.TakenTimelineTruncated = value.TakenLogTruncated;
				}
				if (needHealTl)
				{
					actorRow.HealTimeline = BuildHealTimeline(value);
					actorRow.HealTimelineTruncated = value.HealLogTruncated;
				}
				if (needCcTl)
				{
					actorRow.CcTimeline = BuildCcTimeline(value, taken: false);
					actorRow.CcTimelineTruncated = value.CcLogTruncated;
				}
				if (needCcTakenTl)
				{
					actorRow.CcTakenTimeline = BuildCcTimeline(value, taken: true);
					actorRow.CcTakenTimelineTruncated = value.CcTakenLogTruncated;
				}
				list[i] = actorRow;
				return list;
			}
		}
		return frozen;
	}

	private List<TimelineRow> BuildTimeline(CombatantStats a, Encounter enc)
	{
		if (a.Log == null || a.Log.Count == 0)
		{
			return new List<TimelineRow>();
		}
		List<TimelineRow> list = new List<TimelineRow>(a.Log.Count);
		for (int i = 0; i < a.Log.Count; i++)
		{
			if ((a.Log[i].Status & (AttackStatus.Heal | AttackStatus.Buff | AttackStatus.Debuff)) == 0 && !IsEchoedCast(a.Log, i))
			{
				list.Add(ToTimelineRow(a.Log[i], a.Log[i].OffsetMs));
			}
		}
		if (list.Count == 0)
		{
			for (int i = 0; i < a.Log.Count; i++)
			{
				if ((a.Log[i].Status & AttackStatus.Heal) != 0)
				{
					list.Add(ToTimelineRow(a.Log[i], a.Log[i].OffsetMs));
				}
			}
		}
		return list;
	}

	private List<TimelineRow> BuildTakenTimeline(CombatantStats a)
	{
		if (a.TakenLog == null || a.TakenLog.Count == 0)
		{
			return new List<TimelineRow>();
		}
		List<TimelineRow> list = new List<TimelineRow>(a.TakenLog.Count);
		for (int i = 0; i < a.TakenLog.Count; i++)
		{
			list.Add(ToTimelineRow(a.TakenLog[i], a.TakenLog[i].OffsetMs));
		}
		return list;
	}

	private List<TimelineRow> BuildHealTimeline(CombatantStats a)
	{
		if (a.HealLog == null || a.HealLog.Count == 0)
		{
			return new List<TimelineRow>();
		}
		List<TimelineRow> list = new List<TimelineRow>(a.HealLog.Count);
		for (int i = 0; i < a.HealLog.Count; i++)
		{
			list.Add(ToHealTimelineRow(a.HealLog[i], a.HealLog[i].OffsetMs));
		}
		return list;
	}

	private List<TimelineRow> BuildCcTimeline(CombatantStats a, bool taken)
	{
		List<HitRecord>? src = taken ? a.CcTakenLog : a.CcLog;
		if (src == null || src.Count == 0)
		{
			return new List<TimelineRow>();
		}
		List<TimelineRow> list = new List<TimelineRow>(src.Count);
		for (int i = 0; i < src.Count; i++)
		{
			list.Add(ToCcTimelineRow(src[i], src[i].OffsetMs));
		}
		return list;
	}

	private sealed class CounterpartAcc
	{
		public uint Id;
		public string Name = "";
		public string Kind = "";
		public PlayerClass Class = PlayerClass.Unknown;
		public bool IsSelf;
		public bool InParty;
		public bool InAlliance;
		public byte Race = byte.MaxValue;
		public long Amount;
		public int Hits;
		public double CritHits;
		public int MaxHit;
		public int Avoided;
		public int Dodged;
		public int Parried;
		public int Blocked;
		public int Resisted;
		public int GodstoneProcs;
		public Dictionary<(ushort, string), SkillRow> Skills = new Dictionary<(ushort, string), SkillRow>();
	}

	private CounterpartAcc CreateCounterpartAcc(uint id)
	{
		Entity? entity = _entities.Get(id);
		uint ownerId = entity?.OwnerId ?? 0u;
		bool isSelf = id == _entities.SelfId;
		byte selfRace = (_entities.SelfId != 0u) ? (_entities.Get(_entities.SelfId)?.Race ?? byte.MaxValue) : byte.MaxValue;
		byte entRace = entity?.Race ?? byte.MaxValue;
		if (entRace > 1 && ownerId != 0u)
		{
			entRace = _entities.Get(ownerId)?.Race ?? byte.MaxValue;
		}
		bool oppRaceBf = IsCrossRaceBattlefield(_currentMap) && selfRace <= 1 && entRace <= 1 && entRace != selfRace;
		bool sameRaceBf = IsCrossRaceBattlefield(_currentMap) && selfRace <= 1 && entRace <= 1 && entRace == selfRace;
		bool inParty = !oppRaceBf && (isSelf || _group.Contains(id) || (ownerId != 0 && (ownerId == _entities.SelfId || _group.Contains(ownerId))));
		bool inAlliance = !oppRaceBf && (inParty || _alliance.Contains(id) || sameRaceBf || (ownerId != 0 && _alliance.Contains(ownerId)));
		return new CounterpartAcc
		{
			Id = id,
			Name = _entities.Display(id),
			Kind = entity?.Kind.ToString() ?? "Unknown",
			Class = entity?.Class ?? PlayerClass.Unknown,
			IsSelf = isSelf,
			InParty = inParty,
			InAlliance = inAlliance,
			Race = entity?.Race ?? byte.MaxValue
		};
	}

	private static void MergeSkillInto(Dictionary<(ushort, string), SkillRow> dict, SkillRow skill)
	{
		(ushort, string) key = (skill.Id, skill.PetName ?? "");
		if (!dict.TryGetValue(key, out SkillRow? existing))
		{
			dict[key] = new SkillRow
			{
				Id = skill.Id,
				Name = skill.Name,
				PetName = skill.PetName ?? "",
				IconName = skill.IconName ?? "",
				Damage = skill.Damage,
				EstimatedDamage = skill.EstimatedDamage,
				Healing = skill.Healing,
				Hits = skill.Hits,
				Avoided = skill.Avoided,
				Dodged = skill.Dodged,
				Parried = skill.Parried,
				Blocked = skill.Blocked,
				Resisted = skill.Resisted,
				CritPct = skill.CritPct,
				MaxHit = skill.MaxHit,
				CcCategory = skill.CcCategory,
				IsGodstone = skill.IsGodstone
			};
			return;
		}
		int hits = existing.Hits + skill.Hits;
		double crits = existing.CritPct / 100.0 * (double)existing.Hits + skill.CritPct / 100.0 * (double)skill.Hits;
		existing.Damage += skill.Damage;
		existing.EstimatedDamage += skill.EstimatedDamage;
		existing.Healing += skill.Healing;
		existing.Avoided += skill.Avoided;
		existing.Dodged += skill.Dodged;
		existing.Parried += skill.Parried;
		existing.Blocked += skill.Blocked;
		existing.Resisted += skill.Resisted;
		existing.Hits = hits;
		existing.CritPct = (hits > 0) ? (100.0 * crits / (double)hits) : 0.0;
		if (existing.CcCategory == CcCategory.None && skill.CcCategory != CcCategory.None)
		{
			existing.CcCategory = skill.CcCategory;
		}
		existing.IsGodstone |= skill.IsGodstone;
		if (skill.MaxHit > existing.MaxHit)
		{
			existing.MaxHit = skill.MaxHit;
		}
		if (string.IsNullOrEmpty(existing.IconName) && !string.IsNullOrEmpty(skill.IconName))
		{
			existing.IconName = skill.IconName;
		}
	}

	private static void MergeCounterpartList(Dictionary<uint, CounterpartAcc> dest, IReadOnlyList<CounterpartRow> src)
	{
		foreach (CounterpartRow cp in src)
		{
			if (!dest.TryGetValue(cp.Id, out CounterpartAcc? acc))
			{
				acc = new CounterpartAcc
				{
					Id = cp.Id,
					Name = cp.Name,
					Kind = cp.Kind,
					Class = cp.Class,
					IsSelf = cp.IsSelf,
					InParty = cp.InParty,
					InAlliance = cp.InAlliance,
					Race = cp.Race
				};
				dest[cp.Id] = acc;
			}
			else
			{
				if (string.IsNullOrWhiteSpace(acc.Name) && !string.IsNullOrWhiteSpace(cp.Name))
				{
					acc.Name = cp.Name;
				}
				if (acc.Class == PlayerClass.Unknown && cp.Class != PlayerClass.Unknown)
				{
					acc.Class = cp.Class;
				}
				acc.IsSelf |= cp.IsSelf;
				acc.InParty |= cp.InParty;
				acc.InAlliance |= cp.InAlliance;
				if (acc.Race == byte.MaxValue && cp.Race != byte.MaxValue)
				{
					acc.Race = cp.Race;
				}
			}
			acc.Amount += cp.Amount;
			acc.Hits += cp.Hits;
			acc.CritHits += cp.CritPct / 100.0 * (double)cp.Hits;
			acc.Avoided += cp.Avoided;
			acc.Dodged += cp.Dodged;
			acc.Parried += cp.Parried;
			acc.Blocked += cp.Blocked;
			acc.Resisted += cp.Resisted;
			acc.GodstoneProcs += cp.GodstoneProcs;
			if (cp.MaxHit > acc.MaxHit)
			{
				acc.MaxHit = cp.MaxHit;
			}
			foreach (SkillRow sk in cp.Skills)
			{
				MergeSkillInto(acc.Skills, sk);
			}
		}
	}

	private static List<CounterpartRow> FinalizeCounterparts(Dictionary<uint, CounterpartAcc> map)
	{
		if (map.Count == 0)
		{
			return new List<CounterpartRow>();
		}
		List<CounterpartRow> rows = new List<CounterpartRow>(map.Count);
		foreach (CounterpartAcc acc in map.Values)
		{
			if (acc.Amount <= 0 && acc.Avoided <= 0)
			{
				continue;
			}
			List<SkillRow> skills = new List<SkillRow>(acc.Skills.Values);
			skills.Sort((SkillRow x, SkillRow y) => (y.Damage + y.Healing).CompareTo(x.Damage + x.Healing));
			rows.Add(new CounterpartRow
			{
				Id = acc.Id,
				Name = acc.Name,
				Kind = acc.Kind,
				Class = acc.Class,
				IsSelf = acc.IsSelf,
				InParty = acc.InParty,
				InAlliance = acc.InAlliance,
				Race = acc.Race,
				Amount = acc.Amount,
				Hits = acc.Hits,
				CritPct = (acc.Hits > 0) ? (100.0 * acc.CritHits / (double)acc.Hits) : 0.0,
				MaxHit = acc.MaxHit,
				Avoided = acc.Avoided,
				Dodged = acc.Dodged,
				Parried = acc.Parried,
				Blocked = acc.Blocked,
				Resisted = acc.Resisted,
				GodstoneProcs = acc.GodstoneProcs,
				Skills = skills
			});
		}
		rows.Sort((CounterpartRow x, CounterpartRow y) => y.Amount.CompareTo(x.Amount));
		return rows;
	}

	private List<CounterpartRow> BuildDamageTargets(CombatantStats a, uint filter)
	{
		if (a.Skills.Count == 0)
		{
			return new List<CounterpartRow>();
		}
		Dictionary<uint, CounterpartAcc> map = new Dictionary<uint, CounterpartAcc>(8);
		foreach (var (_, skillStats) in a.Skills)
		{
			if (skillStats.ByTarget.Count == 0)
			{
				continue;
			}
			ushort skillId = skillStats.SkillId;
			string skillName = (skillId == 0) ? MeterMeasure.Text("AutoAttack") : ((_names?.ResolveSkill(skillId) ?? MeterMeasure.Format("SkillFallback", skillId)) + (skillStats.Shared ? MeterMeasure.Text("SharedSuffix") : ((skillStats.EstimatedDamage > 0) ? MeterMeasure.Text("EstimatedSuffix") : "")));
			string iconName = (skillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(skillId) ?? "");
			string petName = (skillStats.SummonId == 0) ? "" : ((skillStats.SummonId == 4294967294u) ? MeterMeasure.Text("Pet") : (_names?.ResolveNpc(skillStats.SummonId) ?? MeterMeasure.Text("Pet")));
			foreach (var (tgtId, st) in skillStats.ByTarget)
			{
				if (tgtId == 0 || (st.Damage <= 0 && st.Avoided <= 0) || (filter != 0 && tgtId != filter))
				{
					continue;
				}
				if (!map.TryGetValue(tgtId, out CounterpartAcc? acc))
				{
					acc = CreateCounterpartAcc(tgtId);
					map[tgtId] = acc;
				}
				acc.Amount += st.Damage;
				acc.Hits += st.Hits;
				acc.CritHits += st.Crits;
				acc.Avoided += st.Avoided;
				acc.Dodged += st.Dodged;
				acc.Parried += st.Parried;
				acc.Blocked += st.Blocked;
				acc.Resisted += st.Resisted;
				if (st.Max > acc.MaxHit)
				{
					acc.MaxHit = st.Max;
				}
				MergeSkillInto(acc.Skills, new SkillRow
				{
					Id = skillId,
					Name = skillName,
					PetName = petName,
					IconName = iconName,
					Damage = st.Damage,
					EstimatedDamage = st.EstimatedDamage,
					Hits = st.Hits,
					Avoided = st.Avoided,
					Dodged = st.Dodged,
					Parried = st.Parried,
					Blocked = st.Blocked,
					Resisted = st.Resisted,
					CritPct = (st.Hits > 0) ? (100.0 * (double)st.Crits / (double)st.Hits) : 0.0,
					MaxHit = st.Max
				});
			}
		}
		return FinalizeCounterparts(map);
	}

	private List<CounterpartRow> BuildDamageSources(CombatantStats a)
	{
		if (a.TakenSkills.Count == 0)
		{
			return new List<CounterpartRow>();
		}
		Dictionary<uint, CounterpartAcc> map = new Dictionary<uint, CounterpartAcc>(8);
		foreach (var (_, skillStats) in a.TakenSkills)
		{
			if (skillStats.ByTarget.Count == 0)
			{
				continue;
			}
			ushort skillId = skillStats.SkillId;
			string skillName = (skillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(skillId) ?? MeterMeasure.Format("SkillFallback", skillId));
			string iconName = (skillId == 0) ? "icon_action_operation" : (_names?.SkillIcon(skillId) ?? "");
			foreach (var (attId, st) in skillStats.ByTarget)
			{
				if (attId == 0 || (st.Damage <= 0 && st.Avoided <= 0))
				{
					continue;
				}
				if (!map.TryGetValue(attId, out CounterpartAcc? acc))
				{
					acc = CreateCounterpartAcc(attId);
					map[attId] = acc;
				}
				acc.Amount += st.Damage;
				acc.Hits += st.Hits;
				acc.CritHits += st.Crits;
				acc.Avoided += st.Avoided;
				acc.Dodged += st.Dodged;
				acc.Parried += st.Parried;
				acc.Blocked += st.Blocked;
				acc.Resisted += st.Resisted;
				if (st.Max > acc.MaxHit)
				{
					acc.MaxHit = st.Max;
				}
				MergeSkillInto(acc.Skills, new SkillRow
				{
					Id = skillId,
					Name = skillName,
					IconName = iconName,
					Damage = st.Damage,
					Hits = st.Hits,
					Avoided = st.Avoided,
					Dodged = st.Dodged,
					Parried = st.Parried,
					Blocked = st.Blocked,
					Resisted = st.Resisted,
					CritPct = (st.Hits > 0) ? (100.0 * (double)st.Crits / (double)st.Hits) : 0.0,
					MaxHit = st.Max
				});
			}
		}
		return FinalizeCounterparts(map);
	}

	private List<CounterpartRow> BuildHealTargets(CombatantStats a)
	{
		if (a.Skills.Count == 0)
		{
			return new List<CounterpartRow>();
		}
		Dictionary<uint, CounterpartAcc> map = new Dictionary<uint, CounterpartAcc>(8);
		foreach (var (_, skillStats) in a.Skills)
		{
			if (skillStats.HealByTarget.Count == 0)
			{
				continue;
			}
			ushort skillId = skillStats.SkillId;
			string skillName = (skillId == 0) ? MeterMeasure.Text("AutoAttack") : (_names?.ResolveSkill(skillId) ?? MeterMeasure.Format("SkillFallback", skillId));
			string iconName = _names?.SkillIcon(skillId) ?? "";
			foreach (var (tgtId, st) in skillStats.HealByTarget)
			{
				if (tgtId == 0 || st.Damage <= 0)
				{
					continue;
				}
				if (!map.TryGetValue(tgtId, out CounterpartAcc? acc))
				{
					acc = CreateCounterpartAcc(tgtId);
					map[tgtId] = acc;
				}
				acc.Amount += st.Damage;
				acc.Hits += st.Hits;
				if (st.Max > acc.MaxHit)
				{
					acc.MaxHit = st.Max;
				}
				MergeSkillInto(acc.Skills, new SkillRow
				{
					Id = skillId,
					Name = skillName,
					IconName = iconName,
					Healing = st.Damage,
					Hits = st.Hits,
					MaxHit = st.Max
				});
			}
		}
		return FinalizeCounterparts(map);
	}

	private MeterSnapshot BuildSnapshot(long now)
	{
		_hidden.Clear();
		_npcDamageHidden = 0L;
		Encounter encounter = Selected(out var mergeLive, out var pvpOnly);
		MeterSnapshot meterSnapshot = new MeterSnapshot
		{
			UnassignedHealing = Viewed().UnassignedHealing,
			UnassignedHeals = Viewed().UnassignedHeals.ToArray(),
			SourceName = _source.Name,
			Attached = _source.Attached,
			ModuleRejected = (_source is SharedMemorySource sharedMemorySource && sharedMemorySource.ModuleRejected),
			PacketsRead = _source.Read,
			PacketsLost = _source.Lost + Interlocked.Read(in _channelDrops),
			EventsParsed = _parser.Parsed,
			EventsUnparsed = _parser.Unparsed,
			UnparsedByOpcode = _parser.UnparsedByOpcode,
			ParserBranches = _parser.BranchCounts(),
			PacketsTruncated = _parser.Truncated,
			KnownEntities = _entities.Count,
			HistoryCount = Viewed().Fights.Count,
			TargetFilter = (encounter?.TargetId ?? 0),
			SelfId = _entities.SelfId,
			SelfName = ((_entities.SelfId != 0) ? _entities.Display(_entities.SelfId) : ""),
			SelfClass = ((_entities.SelfId == 0) ? PlayerClass.Unknown : (_entities.Get(_entities.SelfId)?.Class ?? PlayerClass.Unknown)),
			SelfRace = ((_entities.SelfId == 0) ? byte.MaxValue : (_entities.Get(_entities.SelfId)?.Race ?? byte.MaxValue)),
			SelfAuthoritative = (_authSelfId != 0 && _entities.SelfId == _authSelfId),
			MapId = _currentMap,
			MapName = MapCatalog.Resolve(_currentMap),
			MapPersonal = _currentMapPersonal,
			DotsAttributed = _dotsAttributed,
			DotsUnattributed = _dotsUnattributed,
			DotsOwnerless = _dotsOwnerless,
			DotsShared = _dotsShared,
			MemberScope = _memberScope,
			ClassFilter = ((_classFilter == PlayerClass.Unknown) ? ((PlayerClass?)null) : new PlayerClass?(_classFilter)),
			SessionKills = _session.Kills,
			SessionDeaths = _session.Deaths,
			FriendlyKills = ComputeTeamKills(Viewed()).Friendly,
			EnemyKills = ComputeTeamKills(Viewed()).Enemy,
			SessionOutcome = Viewed().Outcome,
			SessionApGained = _session.ApGained,
			SessionGpGained = Viewed().GpGained,
			SessionApLost = _session.ApLost,
			DropKinah = _dropKinah,
			DropExp = _dropExp,
			DropAp = _dropAp,
			DropApLost = _dropApLost,
			DropMobs = _dropMobs,
			DropShards = _dropShards,
			DropSinceUtc = _dropSince,
			Loot = LootRows(),
			LootVersion = _lootVersion,
			GroupCount = _group.Count,
			AllianceCount = _alliance.Count,
			UnresolvedSkills = BuildUnresolved(),
			SummonsAdopted = _summonsAdopted,
			NpcDamageHidden = _npcDamageHidden,
			HiddenNpcs = TopHidden(),
			History = BuildFights(now, encounter?.Index ?? int.MinValue),
			Selection = _selection,
			Sessions = BuildSessions(now),
			SelectedBattle = _selectedBattle,
			Battles = BuildBattles(Viewed(), pvpOnly, now),
			SelectedBossEncounter = _selectedBossEncounter,
			BossFights = BuildBossFights(Viewed(), pvpOnly, now),
			DummyState = _dummyState,
			DummyTargetMs = _dummyTargetMs
		};
		if (_dummyState != 0 && _dummyEncounter != null)
		{
			if (_dummyState == 2 && _dummyStartMs > 0L && now - _dummyStartMs >= _dummyTargetMs)
			{
				FinishDummyParse();
			}
			long dummyElapsed = _dummyState switch
			{
				2 => Math.Clamp(now - _dummyStartMs, 1L, _dummyTargetMs),
				3 => _dummyTargetMs,
				_ => 0L,
			};
			long durForRate = Math.Max(1L, dummyElapsed);
			long evalNow = (_dummyState == 3) ? _dummyEncounter.EndMs : now;
			List<ActorRow> allDummyRows = BuildRows(_dummyEncounter, 0u, evalNow, out _, allSkills: true, scoped: false);
			uint selfId = _entities.SelfId;
			List<ActorRow> selfOnly = allDummyRows.Where((ActorRow r) => selfId != 0 && r.Id == selfId && r.Damage > 0).ToList();
			long dummyTotal = selfOnly.Sum((ActorRow r) => r.Damage);
			double dummyDps = (dummyElapsed > 0L) ? ((double)dummyTotal * 1000.0 / (double)durForRate) : 0.0;
			foreach (ActorRow r in selfOnly)
			{
				r.Dps = (dummyElapsed > 0L) ? ((double)r.Damage * 1000.0 / (double)durForRate) : 0.0;
				r.Share = 1.0;
			}
			int mins = Math.Max(1, (int)Math.Round(_dummyTargetMs / 60000.0));
			meterSnapshot.DummyState = _dummyState;
			meterSnapshot.DummyTargetMs = _dummyTargetMs;
			meterSnapshot.DummyElapsedMs = dummyElapsed;
			meterSnapshot.EncounterIndex = -1;
			meterSnapshot.EncounterTitle = $"Training Dummy ({mins}m)";
			meterSnapshot.DurationMs = dummyElapsed;
			meterSnapshot.TotalDamage = dummyTotal;
			meterSnapshot.TotalHealing = 0L;
			meterSnapshot.TotalDamageTaken = 0L;
			meterSnapshot.TotalCcMs = 0L;
			meterSnapshot.TotalCcTakenMs = 0L;
			meterSnapshot.RaidDps = dummyDps;
			meterSnapshot.InCombat = _dummyState == 2;
			meterSnapshot.TargetHpPct = (_autoTarget != 0u) ? (_entities.Get(_autoTarget)?.LastHpPct ?? byte.MaxValue) : byte.MaxValue;
			meterSnapshot.DamageQuality = _dummyEncounter.Quality;
			meterSnapshot.FriendlyKills = 0;
			meterSnapshot.EnemyKills = 0;
			meterSnapshot.SessionOutcome = SessionOutcome.Unknown;
			meterSnapshot.Actors = selfOnly;
			meterSnapshot.Targets = Array.Empty<TargetRow>();
			return meterSnapshot;
		}
		if (mergeLive)
		{
			Session session = Viewed();
			int bossFilter = _selectedBossEncounter;
			if (bossFilter > 0)
			{
				BossFightSummary? bossSummary = meterSnapshot.BossFights.FirstOrDefault((BossFightSummary bf) => bf.EncounterIndex == bossFilter);
				Encounter? bossEnc = (bossSummary != null) ? ViewedFights().FirstOrDefault((Encounter e) => e.Index == bossFilter) : null;
				if (bossSummary != null && bossEnc != null)
				{
					bool bossLive = !bossEnc.Closed;
					long bossDur = bossLive
						? Math.Max(1L, bossEnc.DurationMs(now))
						: Math.Max(1L, (bossEnc.FirstDamageMs > 0L) ? (bossEnc.EndMs - bossEnc.FirstDamageMs) : (bossEnc.EndMs - bossEnc.StartMs));
					List<ActorRow> bossRows = bossLive
						? BuildRows(bossEnc, 0u, now, out _, allSkills: false, scoped: false)
						: new List<ActorRow>(WithFocusedSkills(bossEnc, bossEnc.ClosedRows ?? Array.Empty<ActorRow>()));
					bossRows = Scoped(bossRows, out long bossTotal);
					meterSnapshot.SelectedBossName = (bossSummary.Attempt > 0) ? $"{bossSummary.Name} #{bossSummary.Attempt}" : bossSummary.Name;
					meterSnapshot.DamageQuality = bossEnc.Quality;
					meterSnapshot.EncounterIndex = -1;
					meterSnapshot.EncounterTitle = meterSnapshot.SelectedBossName;
					meterSnapshot.DurationMs = bossDur;
					meterSnapshot.TotalDamage = bossTotal;
					meterSnapshot.TotalHealing = bossRows.Sum((ActorRow row) => row.Healing);
					meterSnapshot.TotalDamageTaken = bossRows.Where((ActorRow row) => row.Kind != "Npc" || row.OwnerId != 0).Sum((ActorRow row) => row.DamageTaken);
					meterSnapshot.TotalCcMs = bossRows.Where((ActorRow row) => row.Kind != "Npc" || row.OwnerId != 0).Sum((ActorRow row) => row.CcMs);
					meterSnapshot.TotalCcTakenMs = bossRows.Where((ActorRow row) => row.Kind != "Npc" || row.OwnerId != 0).Sum((ActorRow row) => row.CcTakenMs);
					meterSnapshot.InCombat = bossLive && now - bossEnc.LastDamageMs <= _opt.IdleGapMs;
					meterSnapshot.TargetHpPct = ResolveEncounterTargetHp(bossEnc);
					PopulateBossTimers(meterSnapshot, bossEnc, now);
					meterSnapshot.RaidDps = (double)bossTotal / ((double)bossDur / 1000.0);
					meterSnapshot.Actors = StampScore(bossRows);
					meterSnapshot.Targets = LiveTargets();
					return meterSnapshot;
				}
				_selectedBossEncounter = 0;
				meterSnapshot.SelectedBossEncounter = 0;
			}
			int battleFilter = _selectedBattle;
			if (battleFilter > 0 && !meterSnapshot.Battles.Any((BattleSummary b) => b.Index == battleFilter))
			{
				battleFilter = 0;
				_selectedBattle = 0;
				meterSnapshot.SelectedBattle = 0;
			}
			meterSnapshot.DamageQuality = (pvpOnly ? session.PvpTotals : session.Totals).Quality;
			if (!pvpOnly)
			{
				meterSnapshot.DamageQuality += new DamageQuality(0L, 0L, session.DetachedDamage);
			}
			if (session == _session)
			{
				foreach (Encounter value in _live.Values)
				{
					if (!pvpOnly || IsPvpEncounter(value))
					{
						meterSnapshot.DamageQuality += value.Quality;
					}
				}
			}
			List<ActorRow> list = MergeAll(now, pvpOnly, battleFilter, out var total, out var durMs);
			meterSnapshot.EncounterIndex = (pvpOnly ? (-2) : (-1));
			meterSnapshot.EncounterTitle = (pvpOnly ? MeterMeasure.Text("PvpOnly") : MeterMeasure.Text("Everything"));
			meterSnapshot.DurationMs = durMs;
			meterSnapshot.TotalDamage = total;
			Encounter encounter2 = MostRecentLive();
			meterSnapshot.InCombat = encounter2 != null && now - encounter2.LastDamageMs <= _opt.IdleGapMs;
			Encounter? hpTargetEnc = null;
			if (!pvpOnly && _autoTarget != 0u && _live.TryGetValue(_autoTarget, out Encounter? autoTargetEnc) && !autoTargetEnc.Closed && now - autoTargetEnc.LastDamageMs <= _opt.IdleGapMs)
			{
				hpTargetEnc = autoTargetEnc;
			}
			else if (encounter2 != null && (!pvpOnly || IsPvpEncounter(encounter2)))
			{
				hpTargetEnc = encounter2;
			}
			else if (session.Fights.Count > 0)
			{
				hpTargetEnc = pvpOnly ? session.Fights.FirstOrDefault(IsPvpEncounter) : session.Fights[0];
			}
			meterSnapshot.TargetHpPct = ResolveEncounterTargetHp(hpTargetEnc);
			meterSnapshot.RaidDps = (double)total / ((double)durMs / 1000.0);
			meterSnapshot.Actors = StampScore(list);
			meterSnapshot.TotalHealing = list.Sum((ActorRow a) => a.Healing);
			meterSnapshot.TotalDamageTaken = list.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.DamageTaken);
			meterSnapshot.TotalCcMs = list.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.CcMs);
			meterSnapshot.TotalCcTakenMs = list.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.CcTakenMs);
			meterSnapshot.Targets = LiveTargets();
			return meterSnapshot;
		}
		if (encounter == null)
		{
			meterSnapshot.Targets = LiveTargets();
			return meterSnapshot;
		}
		meterSnapshot.DamageQuality = encounter.Quality;
		bool flag = !encounter.Closed;
		long num = (flag ? Math.Max(1L, encounter.DurationMs(now)) : Math.Max(1L, encounter.EndMs - encounter.StartMs));
		List<ActorRow> rows = (flag ? BuildRows(encounter, 0u, now, out var _, allSkills: false, scoped: false) : new List<ActorRow>(WithFocusedSkills(encounter, encounter.ClosedRows ?? Array.Empty<ActorRow>())));
		rows = Scoped(rows, out var total3);
		meterSnapshot.EncounterIndex = encounter.Index;
		meterSnapshot.EncounterTitle = encounter.Title ?? _entities.Display((encounter.TargetId != 0) ? encounter.TargetId : encounter.PrimaryTarget());
		meterSnapshot.DurationMs = num;
		meterSnapshot.TotalDamage = total3;
		meterSnapshot.TotalHealing = rows.Sum((ActorRow row) => row.Healing);
		meterSnapshot.TotalDamageTaken = rows.Where((ActorRow row) => row.Kind != "Npc" || row.OwnerId != 0).Sum((ActorRow row) => row.DamageTaken);
		meterSnapshot.TotalCcMs = rows.Where((ActorRow row) => row.Kind != "Npc" || row.OwnerId != 0).Sum((ActorRow row) => row.CcMs);
		meterSnapshot.TotalCcTakenMs = rows.Where((ActorRow row) => row.Kind != "Npc" || row.OwnerId != 0).Sum((ActorRow row) => row.CcTakenMs);
		meterSnapshot.InCombat = flag && now - encounter.LastDamageMs <= _opt.IdleGapMs;
		meterSnapshot.TargetHpPct = ResolveEncounterTargetHp(encounter);
		PopulateBossTimers(meterSnapshot, encounter, now);
		meterSnapshot.RaidDps = (double)total3 / ((double)num / 1000.0);
		meterSnapshot.Actors = StampScore(rows);
		meterSnapshot.Targets = LiveTargets();
		return meterSnapshot;
	}

	private void FinishDummyParse()
	{
		_dummyState = 3;
		if (_dummyEncounter == null || _dummyStartMs <= 0L || _dummyTargetMs <= 0L)
		{
			return;
		}
		_dummyEncounter.EndMs = _dummyStartMs + _dummyTargetMs;
		List<ActorRow> allDummyRows = BuildRows(_dummyEncounter, 0u, _dummyEncounter.EndMs, out _, allSkills: true, scoped: false);
		uint selfId = _entities.SelfId;
		List<ActorRow> selfOnly = allDummyRows.Where((ActorRow r) => selfId != 0u && r.Id == selfId && r.Damage > 0L).ToList();
		long dummyTotal = selfOnly.Sum((ActorRow r) => r.Damage);
		if (dummyTotal <= 0L || selfOnly.Count == 0)
		{
			Volatile.Write(ref _lastDummyRecord, null);
			return;
		}
		long durMs = Math.Max(1L, _dummyTargetMs);
		foreach (ActorRow r in selfOnly)
		{
			r.Dps = (double)r.Damage * 1000.0 / (double)durMs;
			r.Share = 1.0;
			if (_dummyEncounter.Actors.TryGetValue(r.Id, out CombatantStats? st))
			{
				List<(long Start, CombatantStats Stats)> bucket = new List<(long, CombatantStats)>(1) { (_dummyEncounter.StartMs, st) };
				(List<TimelineRow> tl, bool tlTrunc) = MergeTimeline(bucket, _dummyEncounter.StartMs);
				r.Timeline = tl;
				r.TimelineTruncated = tlTrunc;
			}
		}
		int mins = Math.Max(1, (int)Math.Round(_dummyTargetMs / 60000.0));
		string title = $"Training Dummy ({mins}m)";
		string selfName = (selfId != 0u) ? _entities.Display(selfId) : "";
		byte selfRace = (selfId != 0u) ? (_entities.Get(selfId)?.Race ?? byte.MaxValue) : byte.MaxValue;
		HashSet<uint> actorIds = new HashSet<uint>(selfOnly.Select((ActorRow a) => a.Id));
		long chartBase = (_dummyEncounter.Chart.BaseMs > 0L) ? _dummyEncounter.Chart.BaseMs : _dummyEncounter.StartMs;
		SavedChartData? chart = SavedChartData.BuildFromTracker(_dummyEncounter.Chart, chartBase, durMs, "", actorIds);
		List<SavedActor> savedActors = selfOnly.Select((ActorRow a) => SavedActor.FromActorRow(a, 24)).ToList();
		List<SavedFight> savedFights = new List<SavedFight>(1)
		{
			new SavedFight
			{
				Index = 1,
				BattleIndex = 1,
				Title = title,
				IsPvp = false,
				IsBoss = false,
				StartOffsetMs = 0L,
				DurationMs = durMs,
				TotalDamage = dummyTotal,
				Actors = selfOnly.Select((ActorRow a) => SavedActor.FromActorRow(a, 16)).ToList(),
				Chart = chart
			}
		};
		DateTimeOffset endedUtc = DateTimeOffset.UtcNow;
		SavedSessionRecord rec = new SavedSessionRecord
		{
			Id = Guid.NewGuid().ToString("N"),
			StartedUtc = endedUtc.AddMilliseconds(-durMs),
			EndedUtc = endedUtc,
			DurationMs = durMs,
			MapId = 0u,
			MapName = title,
			SelfName = selfName,
			SelfRace = selfRace,
			FightCount = 1,
			PvpFightCount = 0,
			PveFightCount = 1,
			TotalDamage = dummyTotal,
			PlayerNames = string.IsNullOrWhiteSpace(selfName) ? new List<string>() : new List<string> { selfName },
			Actors = savedActors,
			Fights = savedFights,
			Chart = chart
		};
		Volatile.Write(ref _lastDummyRecord, rec);
	}

	private byte ResolveEncounterTargetHp(Encounter? enc)
	{
		if (enc == null)
		{
			return byte.MaxValue;
		}
		if (enc.CurrentHp <= 100)
		{
			return enc.CurrentHp;
		}
		if (enc.DeathMs != 0L)
		{
			return 0;
		}
		uint tid = (enc.TargetId != 0u) ? enc.TargetId : enc.PrimaryTarget();
		if (tid != 0u)
		{
			Entity? e = _entities.Get(tid);
			if (e != null && e.LastHpPct <= 100)
			{
				return e.LastHpPct;
			}
		}
		return byte.MaxValue;
	}

	private void PopulateBossTimers(MeterSnapshot snap, Encounter? bossEnc, long now)
	{
		if (bossEnc == null || bossEnc.Closed || bossEnc.DeathMs != 0L)
		{
			return;
		}
		uint tpl = BossTemplate(bossEnc.TargetId);
		if (tpl == 0u)
		{
			return;
		}
		snap.ActiveBossTemplateId = tpl;
		snap.ShowBossTimers = true;
		BossEnrageCatalog.TryGet(tpl, out BossEnrageInfo info);
		if (info.EnrageMs > 0L)
		{
			long startMs = (bossEnc.FirstDamageMs > 0L) ? bossEnc.FirstDamageMs : bossEnc.StartMs;
			if (!string.IsNullOrEmpty(info.SharedGroup))
			{
				List<Encounter> ordered = ViewedFights()
					.OrderBy((Encounter e) => (e.FirstDamageMs > 0L) ? e.FirstDamageMs : e.StartMs)
					.ToList();
				long groupStart = 0L;
				foreach (Encounter e in ordered)
				{
					uint eTpl = BossTemplate(e.TargetId);
					if (eTpl == 0u || !BossEnrageCatalog.TryGet(eTpl, out BossEnrageInfo eInfo) || !string.Equals(eInfo.SharedGroup, info.SharedGroup, StringComparison.Ordinal))
					{
						continue;
					}
					long eStart = (e.FirstDamageMs > 0L) ? e.FirstDamageMs : e.StartMs;
					if (now - eStart > info.EnrageMs + 120_000L)
					{
						groupStart = 0L;
						continue;
					}
					if (e != bossEnc && BossEnrageCatalog.IsFinalPhaseOfGroup(eTpl) && e.DeathMs != 0L)
					{
						groupStart = 0L;
						continue;
					}
					if (groupStart == 0L || eStart < groupStart)
					{
						groupStart = eStart;
					}
				}
				if (groupStart > 0L && groupStart < startMs)
				{
					startMs = groupStart;
				}
			}
			long elapsedMs = Math.Max(0L, now - startMs);
			snap.HasBossEnrage = true;
			snap.BossEnrageTotalMs = info.EnrageMs;
			snap.BossEnrageRemainingMs = info.EnrageMs - elapsedMs;
		}
		long totalDmg = bossEnc.TotalDamage;
		long durMs = Math.Max(1L, bossEnc.DurationMs(now));
		double groupDps = (totalDmg > 0L) ? ((double)totalDmg * 1000.0 / (double)durMs) : 0.0;
		snap.BossGroupDps = groupDps;
		byte hpPct = snap.TargetHpPct;
		if (hpPct == 0)
		{
			snap.BossKillingInMs = 0L;
		}
		else if (hpPct <= 100 && groupDps >= 1.0)
		{
			double remainingHp = -1.0;
			if (hpPct == 100)
			{
				remainingHp = (info.MaxHp > 0L) ? Math.Max(0.0, (double)info.MaxHp - (double)totalDmg) : -1.0;
			}
			else
			{
				double inferredMaxHp = (double)totalDmg * 100.0 / (double)(100 - hpPct);
				if (info.MaxHp > 0L && (hpPct >= 95 || (inferredMaxHp >= (double)info.MaxHp * 0.65 && inferredMaxHp <= (double)info.MaxHp * 1.35)))
				{
					remainingHp = (double)info.MaxHp * ((double)hpPct / 100.0);
				}
				else
				{
					remainingHp = (double)totalDmg * ((double)hpPct / (double)(100 - hpPct));
				}
			}
			snap.BossKillingInMs = (remainingHp >= 0.0)
				? (long)Math.Clamp((remainingHp / groupDps) * 1000.0, 0.0, 32_400_000.0)
				: -1L;
		}
		else
		{
			snap.BossKillingInMs = -1L;
		}
	}

	private IReadOnlyList<ActorRow> StampScore(IReadOnlyList<ActorRow> rows)
	{
		Session session = Viewed();
		uint skillFocus = _skillFocus;
		if (session.Score.Count == 0 && skillFocus == 0)
		{
			return rows;
		}
		foreach (ActorRow row in rows)
		{
			if (session.Score.TryGetValue(row.Id, out Session.PvpScore value))
			{
				row.Kills = value.Kills;
				row.Deaths = value.Deaths;
			}
			if (skillFocus != 0 && row.Id == skillFocus)
			{
				row.PvpHistory = BuildPvpHistory(session, row.Id);
			}
		}
		return rows;
	}

	private static IReadOnlyList<PvpEventRow> BuildPvpHistory(Session sess, uint id)
	{
		List<Session.PvpEvent> pvpLog = sess.PvpLog;
		if (pvpLog.Count == 0)
		{
			return Array.Empty<PvpEventRow>();
		}
		List<PvpEventRow> list = new List<PvpEventRow>(32);
		long startMs = sess.StartMs;
		int num = pvpLog.Count - 1;
		while (num >= 0 && list.Count < 200)
		{
			Session.PvpEvent pvpEvent = pvpLog[num];
			if (pvpEvent.KillerId == id && pvpEvent.VictimId != id)
			{
				list.Add(new PvpEventRow
				{
					Time = Num.Clock(Math.Max(0L, pvpEvent.Ms - startMs)),
					IsKill = true,
					Other = pvpEvent.Victim,
					OtherClass = pvpEvent.VictimClass
				});
			}
			else if (pvpEvent.VictimId == id)
			{
				list.Add(new PvpEventRow
				{
					Time = Num.Clock(Math.Max(0L, pvpEvent.Ms - startMs)),
					IsKill = false,
					Other = ((pvpEvent.Killer.Length > 0) ? pvpEvent.Killer : MeterMeasure.Text("Unknown")),
					OtherClass = pvpEvent.KillerClass
				});
			}
			num--;
		}
		return list;
	}

	private List<ActorRow> TopHidden()
	{
		List<ActorRow> list = new List<ActorRow>(_hidden.Values);
		list.Sort((ActorRow a, ActorRow b) => b.Damage.CompareTo(a.Damage));
		if (list.Count > 8)
		{
			list.RemoveRange(8, list.Count - 8);
		}
		return list;
	}

	private List<SessionRow> BuildSessions(long now)
	{
		List<SessionRow> list = new List<SessionRow>(_sessions.Count + 1);
		int viewSession = _viewSession;
		if (_session.FightCount > 0 || _live.Count > 0)
		{
			long num = _session.TotalDamage;
			foreach (Encounter value in _live.Values)
			{
				num += value.TotalDamage;
			}
			long startMs = _session.StartMs;
			foreach (Encounter value2 in _live.Values)
			{
				if (value2.StartMs < startMs || startMs == 0L)
				{
					startMs = value2.StartMs;
				}
			}
			list.Add(new SessionRow
			{
				Index = _session.Index,
				DurationMs = Math.Max(1L, now - ((startMs == 0L) ? now : startMs)),
				Damage = num,
				FightCount = _session.FightCount + _live.Count,
				IsCurrent = (viewSession == 0 || viewSession == _session.Index),
				MapId = ((_session.MapId != 0) ? _session.MapId : _currentMap),
				MapName = (!string.IsNullOrEmpty(_session.MapName) ? _session.MapName : MapCatalog.Resolve(_currentMap)),
				StartedUtc = _session.StartedUtc
			});
		}
		foreach (Session session in _sessions)
		{
			list.Add(new SessionRow
			{
				Index = session.Index,
				DurationMs = Math.Max(1L, session.EndMs - session.StartMs),
				Damage = session.TotalDamage,
				FightCount = session.FightCount,
				IsCurrent = (viewSession == session.Index),
				MapId = session.MapId,
				MapName = session.MapName,
				StartedUtc = session.StartedUtc
			});
		}
		return list;
	}

	private void EmitSessionSaved(SavedSessionRecord record)
	{
#if !PUBLIC_RELEASE
		_packetRecorder?.OnSessionSaved(record);
#endif
		Action<SavedSessionRecord>? handler = SessionSaved;
		if (handler == null)
		{
			return;
		}
		System.Threading.Tasks.Task.Run(() =>
		{
			try
			{
				handler(record);
			}
			catch
			{
			}
		});
	}

	private (int Friendly, int Enemy) ComputeTeamKills(Session session)
	{
		if (session.IsDuelSession)
		{
			return (session.DuelWins, session.DuelLosses);
		}
		int friendly = 0;
		int enemy = 0;
		uint selfId = _entities.SelfId;
		byte selfRace = (selfId != 0u) ? (_entities.Get(selfId)?.Race ?? byte.MaxValue) : byte.MaxValue;
		bool hasTeam = _group.Count > 0 || _alliance.Count > 0;
		foreach (var (playerId, sc) in session.Score)
		{
			if (sc.Kills <= 0)
			{
				continue;
			}
			bool isFriendly;
			Entity? ent = _entities.Get(playerId);
			byte entRace = ent?.Race ?? byte.MaxValue;
			if (IsCrossRaceBattlefield(_currentMap) && selfRace <= 1 && entRace <= 1)
			{
				isFriendly = entRace == selfRace;
			}
			else
			{
				isFriendly = playerId == selfId || _group.Contains(playerId) || _alliance.Contains(playerId);
				if (!isFriendly && selfRace <= 1 && !hasTeam && entRace == selfRace)
				{
					isFriendly = true;
				}
			}
			if (isFriendly)
			{
				friendly += sc.Kills;
			}
			else
			{
				enemy += sc.Kills;
			}
		}
		return (friendly, enemy);
	}

	private SavedSessionRecord? BuildSavedSessionRecord(Session s, long now)
	{
		uint checkMapId = (s.MapId != 0) ? s.MapId : _currentMap;
		if (_opt.SaveInstanceSessionsOnly && !s.IsDuelSession && !(checkMapId >= 300000000u && checkMapId < 400000000u) && !_currentMapPersonal)
		{
			return null;
		}
		bool pvpOnly = _opt.PvpSessionsOnly;
		bool hasDamage = pvpOnly
			? (s.PvpTotals.TotalDamage > 0L || s.PvpTotals.Actors.Values.Any((CombatantStats st) => st.TotalDamage > 0L || st.DamageTaken > 0L) || s.Fights.Any((Encounter f) => IsPvpEncounter(f) && f.TotalDamage > 0L))
			: (s.TotalDamage > 0L || s.DetachedDamage > 0L || s.Totals.Actors.Values.Any((CombatantStats st) => st.TotalDamage > 0L || st.DamageTaken > 0L));
		bool hasDuelResult = s.IsDuelSession && (s.DuelWins + s.DuelLosses + s.DuelDraws > 0);
		if (!hasDamage && !hasDuelResult)
		{
			return null;
		}
		List<Encounter> sourceFights = pvpOnly ? s.Fights.Where(IsPvpEncounter).ToList() : s.Fights;
		Encounter sourceTotals = pvpOnly ? s.PvpTotals : s.Totals;
		List<(long A, long B)> sourceSpans = pvpOnly ? s.PvpSpans : s.ActiveSpans;
		long durMs = Math.Max(1L, UnionMs(sourceSpans));
		if (durMs <= 1L && s.EndMs > s.StartMs)
		{
			durMs = s.EndMs - s.StartMs;
		}
		List<ActorRow> actorRows = BuildRows(sourceTotals, 0u, now, out _, allSkills: true, scoped: false);
		long sessionAxis = long.MaxValue;
		long sessionMaxEnd = 0L;
		foreach (Encounter f in sourceFights)
		{
			if (f.StartMs < sessionAxis)
			{
				sessionAxis = f.StartMs;
			}
			long fEnd = Math.Max(f.EndMs, f.LastDamageMs);
			if (fEnd > sessionMaxEnd)
			{
				sessionMaxEnd = fEnd;
			}
		}
		if (sessionAxis == long.MaxValue)
		{
			sessionAxis = s.StartMs;
		}
		int maxItemOffset = (pvpOnly && sessionMaxEnd > sessionAxis)
			? (int)Math.Min(int.MaxValue, (sessionMaxEnd - sessionAxis) + 2000L)
			: int.MaxValue;
		Dictionary<uint, List<(long Start, CombatantStats Stats)>> sessionLogs = new Dictionary<uint, List<(long, CombatantStats)>>();
		foreach (Encounter f in sourceFights)
		{
			foreach (var (aid, st) in f.Actors)
			{
				if ((st.Log != null && st.Log.Count > 0) || (st.TakenLog != null && st.TakenLog.Count > 0) || (st.ItemLog != null && st.ItemLog.Count > 0))
				{
					if (!sessionLogs.TryGetValue(aid, out List<(long, CombatantStats)>? bucket))
					{
						bucket = new List<(long, CombatantStats)>(4);
						sessionLogs[aid] = bucket;
					}
					bucket.Add((f.StartMs, st));
				}
			}
		}
		foreach (ActorRow row in actorRows)
		{
			if (s.Score.TryGetValue(row.Id, out Session.PvpScore? sc))
			{
				row.Kills = sc.Kills;
				row.Deaths = sc.Deaths;
			}
			List<ItemUseRecord>? totItems = null;
			long totItemsBase = s.StartMs;
			if (sourceTotals.Actors.TryGetValue(row.Id, out CombatantStats? totSt) && totSt.ItemLog != null && totSt.ItemLog.Count > 0)
			{
				totItems = totSt.ItemLog;
			}
			if (sessionLogs.TryGetValue(row.Id, out List<(long, CombatantStats)>? bucket))
			{
				(List<TimelineRow> tl, bool tlTrunc) = MergeTimeline(bucket, sessionAxis, totItems, totItemsBase, maxItemOffset);
				row.Timeline = tl;
				row.TimelineTruncated = tlTrunc;
				(List<TimelineRow> ttl, bool ttlTrunc) = MergeTakenTimeline(bucket, sessionAxis);
				row.TakenTimeline = ttl;
				row.TakenTimelineTruncated = ttlTrunc;
				(List<TimelineRow> htl, bool htlTrunc) = MergeHealTimeline(bucket, sessionAxis);
				row.HealTimeline = htl;
				row.HealTimelineTruncated = htlTrunc;
				(List<TimelineRow> ctl, bool ctlTrunc) = MergeCcTimeline(bucket, sessionAxis, taken: false);
				row.CcTimeline = ctl;
				row.CcTimelineTruncated = ctlTrunc;
				(List<TimelineRow> cttl, bool cttlTrunc) = MergeCcTimeline(bucket, sessionAxis, taken: true);
				row.CcTakenTimeline = cttl;
				row.CcTakenTimelineTruncated = cttlTrunc;
			}
			else if (totItems != null)
			{
				(List<TimelineRow> tl, bool tlTrunc) = MergeTimeline(new List<(long, CombatantStats)>(), sessionAxis, totItems, totItemsBase, maxItemOffset);
				row.Timeline = tl;
				row.TimelineTruncated = tlTrunc;
			}
		}
		uint mapId = (s.MapId != 0) ? s.MapId : _currentMap;
		string mapName = !string.IsNullOrWhiteSpace(s.MapName) ? s.MapName : MapCatalog.Resolve(mapId);
		string selfName = !string.IsNullOrWhiteSpace(s.SelfName) ? s.SelfName : ((_entities.SelfId != 0) ? _entities.Display(_entities.SelfId) : "");
		List<string> playerNames = actorRows
			.Where((ActorRow a) => a.Id != 4294901761u && a.Kind != "Npc" && !string.IsNullOrWhiteSpace(a.Name))
			.Select((ActorRow a) => a.Name)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (!string.IsNullOrWhiteSpace(selfName) && !playerNames.Contains(selfName, StringComparer.OrdinalIgnoreCase))
		{
			playerNames.Insert(0, selfName);
		}
		long totalTaken = actorRows.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.DamageTaken);
		int pvpCount = 0;
		int pveCount = 0;
		List<SavedFight> savedFights = new List<SavedFight>(Math.Min(sourceFights.Count, 500));
		foreach (Encounter f in sourceFights.Take(500))
		{
			IReadOnlyList<ActorRow> fRows = f.ClosedRows ?? (IReadOnlyList<ActorRow>)BuildRows(f, 0u, f.EndMs, out _, allSkills: false, scoped: false);
			long fDur = Math.Max(1L, (f.FirstDamageMs > 0L) ? (f.EndMs - f.FirstDamageMs) : (f.EndMs - f.StartMs));
			bool isPvp = IsPvpEncounter(f);
			bool isBoss = !isPvp && BossTemplate(f.TargetId) != 0u;
			uint targetTpl = _entities.Get(f.TargetId)?.TemplateId ?? 0u;
			if (isPvp)
			{
				pvpCount++;
			}
			else
			{
				pveCount++;
			}
			string fightTitle = f.Title ?? _entities.Display((f.TargetId != 0) ? f.TargetId : f.PrimaryTarget());
			long fightBase = (f.Chart.BaseMs > 0L) ? f.Chart.BaseMs : f.StartMs;
			// Use active combat end (fightBase + fDur), NEVER f.EndMs (which includes 15-30s idle timeout
			// and caused later PvP kills to be clamped backwards onto earlier fights and cloned!).
			long fightActiveEnd = fightBase + fDur;
			HashSet<uint> fightActorIds = new HashSet<uint>(fRows.Take(60).Select((ActorRow a) => a.Id));
			List<ChartDeathEvent>? fightPvpDeaths = null;
			if (s.PvpLog.Count > 0)
			{
				for (int pi = 0; pi < s.PvpLog.Count; pi++)
				{
					Session.PvpEvent pe = s.PvpLog[pi];
					bool involved = pe.VictimId == f.TargetId
						|| fightActorIds.Contains(pe.VictimId)
						|| (pe.KillerId != 0 && fightActorIds.Contains(pe.KillerId));
					if (involved && pe.Ms >= fightBase - 500L && pe.Ms <= fightActiveEnd + 1500L)
					{
						fightPvpDeaths ??= new List<ChartDeathEvent>(4);
						bool vFriendly = pe.VictimId == _entities.SelfId || _group.Contains(pe.VictimId) || _alliance.Contains(pe.VictimId);
						fightPvpDeaths.Add(new ChartDeathEvent
						{
							OffsetMs = (int)Math.Clamp(pe.Ms - fightBase, 0L, Math.Max(1000L, fDur)),
							ActorId = pe.VictimId,
							ActorName = pe.Victim,
							ActorClass = pe.VictimClass,
							KillerName = pe.Killer,
							IsFriendly = vFriendly
						});
					}
				}
			}
			SavedChartData? fightChart = SavedChartData.BuildFromTracker(
				f.Chart,
				fightBase,
				fDur,
				isBoss ? fightTitle : "",
				fightActorIds,
				fightPvpDeaths);
			savedFights.Add(new SavedFight
			{
				Index = f.Index,
				BattleIndex = (f.BattleIndex > 0) ? f.BattleIndex : 1,
				Title = fightTitle,
				IsPvp = isPvp,
				IsBoss = isBoss,
				TargetTemplateId = targetTpl,
				StartOffsetMs = Math.Max(0L, fightBase - sessionAxis),
				DurationMs = fDur,
				TotalDamage = f.TotalDamage,
				TotalHealing = f.TotalHealing,
				TotalDamageTaken = fRows.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.DamageTaken),
				TotalCcMs = fRows.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.CcMs),
				TotalCcTakenMs = fRows.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.CcTakenMs),
				Actors = fRows.Take(60).Select((ActorRow a) => SavedActor.FromActorRow(a, 16)).ToList(),
				Chart = fightChart
			});
		}
		SavedChartData? sessionChart = SavedChartData.MergeFights(savedFights);
		if (sessionChart == null)
		{
			HashSet<uint> sessActorIds = new HashSet<uint>(actorRows.Take(150).Select((ActorRow a) => a.Id));
			long sessBase = (sourceTotals.Chart.BaseMs > 0L) ? sourceTotals.Chart.BaseMs : sessionAxis;
			sessionChart = SavedChartData.BuildFromTracker(sourceTotals.Chart, sessBase, durMs, "", sessActorIds);
		}
		bool chartEndedOnBossDeath = sessionChart != null && sessionChart.BossHp.Count > 0 && sessionChart.BossHp[sessionChart.BossHp.Count - 1].HpPct == 0;
		long maxSessionChartEventOff = chartEndedOnBossDeath ? (sessionChart!.DurationMs + 1500L) : long.MaxValue;
		// Authoritative session-level deaths & resurrections: populate directly from unclamped
		// s.PvpLog + sourceTotals.Chart so overlapping per-fight charts can NEVER clone/shift deaths!
		if (sessionChart != null && (pvpOnly || s.PvpLog.Count > 0 || sourceTotals.Chart.Deaths.Count > 0))
		{
			sessionChart.Deaths.Clear();
			for (int pi = 0; pi < s.PvpLog.Count; pi++)
			{
				Session.PvpEvent pe = s.PvpLog[pi];
				int off = (int)Math.Clamp(pe.Ms - sessionAxis, 0L, Math.Max(1000L, sessionChart.DurationMs));
				bool dup = false;
				for (int di = 0; di < sessionChart.Deaths.Count; di++)
				{
					ChartDeathEvent ex = sessionChart.Deaths[di];
					if (string.Equals(ex.ActorName, pe.Victim, StringComparison.OrdinalIgnoreCase) && Math.Abs(ex.OffsetMs - off) <= 3500)
					{
						if (string.IsNullOrEmpty(ex.KillerName) && !string.IsNullOrEmpty(pe.Killer))
						{
							ex.KillerName = pe.Killer;
						}
						dup = true;
						break;
					}
				}
				if (!dup)
				{
					bool vFriendly = pe.VictimId == _entities.SelfId || _group.Contains(pe.VictimId) || _alliance.Contains(pe.VictimId);
					sessionChart.Deaths.Add(new ChartDeathEvent
					{
						OffsetMs = off,
						ActorId = pe.VictimId,
						ActorName = pe.Victim,
						ActorClass = pe.VictimClass,
						KillerName = pe.Killer,
						IsFriendly = vFriendly
					});
				}
			}
			if (!pvpOnly)
			{
				long totBase = (sourceTotals.Chart.BaseMs > 0L) ? sourceTotals.Chart.BaseMs : sessionAxis;
				foreach (ChartDeathEvent td in sourceTotals.Chart.Deaths)
				{
					long absMs = totBase + td.OffsetMs;
					if (absMs < sessionAxis - 2000L || absMs - sessionAxis > maxSessionChartEventOff)
					{
						continue;
					}
					int off = (int)Math.Clamp(absMs - sessionAxis, 0L, Math.Max(1000L, sessionChart.DurationMs));
					bool dup = false;
					for (int di = 0; di < sessionChart.Deaths.Count; di++)
					{
						ChartDeathEvent ex = sessionChart.Deaths[di];
						if (string.Equals(ex.ActorName, td.ActorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(ex.OffsetMs - off) <= 4000)
						{
							if (string.IsNullOrEmpty(ex.KillerName) && !string.IsNullOrEmpty(td.KillerName))
							{
								ex.KillerName = td.KillerName;
							}
							dup = true;
							break;
						}
					}
					if (!dup)
					{
						sessionChart.Deaths.Add(new ChartDeathEvent
						{
							OffsetMs = off,
							ActorId = td.ActorId,
							ActorName = td.ActorName,
							ActorClass = td.ActorClass,
							KillerName = td.KillerName,
							IsFriendly = td.IsFriendly
						});
					}
				}
			}
			sessionChart.Deaths.Sort((ChartDeathEvent a, ChartDeathEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		}
		if (sessionChart != null && sourceTotals.Chart.Resurrections.Count > 0)
		{
			sessionChart.Resurrections.Clear();
			Dictionary<string, List<int>>? unmatchedDeaths = null;
			if (pvpOnly)
			{
				unmatchedDeaths = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
				foreach (ChartDeathEvent d in sessionChart.Deaths)
				{
					if (string.IsNullOrEmpty(d.ActorName))
					{
						continue;
					}
					if (!unmatchedDeaths.TryGetValue(d.ActorName, out List<int>? list))
					{
						list = new List<int>(2);
						unmatchedDeaths[d.ActorName] = list;
					}
					list.Add(d.OffsetMs);
				}
			}
			long totBase = (sourceTotals.Chart.BaseMs > 0L) ? sourceTotals.Chart.BaseMs : sessionAxis;
			foreach (ChartResEvent tr in sourceTotals.Chart.Resurrections)
			{
				long absMs = totBase + tr.OffsetMs;
				if (absMs < sessionAxis || absMs - sessionAxis > maxSessionChartEventOff)
				{
					continue;
				}
				int off = (int)Math.Clamp(absMs - sessionAxis, 0L, Math.Max(1000L, sessionChart.DurationMs));
				bool dup = false;
				for (int ri = 0; ri < sessionChart.Resurrections.Count; ri++)
				{
					ChartResEvent ex = sessionChart.Resurrections[ri];
					if (string.Equals(ex.ActorName, tr.ActorName, StringComparison.OrdinalIgnoreCase) && Math.Abs(ex.OffsetMs - off) <= 3500)
					{
						if (string.IsNullOrEmpty(ex.ResurrectorName) && !string.IsNullOrEmpty(tr.ResurrectorName))
						{
							ex.ResurrectorName = tr.ResurrectorName;
						}
						dup = true;
						break;
					}
				}
				if (dup)
				{
					continue;
				}
				if (unmatchedDeaths != null)
				{
					if (string.IsNullOrEmpty(tr.ActorName) || !unmatchedDeaths.TryGetValue(tr.ActorName, out List<int>? dList))
					{
						continue;
					}
					int matchIdx = -1;
					for (int di = 0; di < dList.Count; di++)
					{
						if (dList[di] <= off)
						{
							matchIdx = di;
							break;
						}
					}
					if (matchIdx < 0)
					{
						continue;
					}
					dList.RemoveAt(matchIdx);
				}
				sessionChart.Resurrections.Add(new ChartResEvent
				{
					OffsetMs = off,
					ActorId = tr.ActorId,
					ActorName = tr.ActorName,
					ActorClass = tr.ActorClass,
					ResurrectorName = tr.ResurrectorName,
					IsFriendly = tr.IsFriendly
				});
			}
			sessionChart.Resurrections.Sort((ChartResEvent a, ChartResEvent b) => a.OffsetMs.CompareTo(b.OffsetMs));
		}
		(int fk, int ek) = ComputeTeamKills(s);
		byte selfRace = (_entities.SelfId != 0) ? (_entities.Get(_entities.SelfId)?.Race ?? byte.MaxValue) : byte.MaxValue;
		return new SavedSessionRecord
		{
			Id = s.Guid,
			StartedUtc = s.StartedUtc,
			EndedUtc = ((s.EndedUtc != default) ? s.EndedUtc : DateTimeOffset.UtcNow),
			DurationMs = durMs,
			MapId = mapId,
			MapName = mapName,
			SelfName = selfName,
			SelfRace = selfRace,
			FightCount = pvpOnly ? pvpCount : s.FightCount,
			PvpFightCount = pvpOnly ? pvpCount : Math.Max(s.PvpFightCount, pvpCount),
			PveFightCount = pvpOnly ? 0 : Math.Max(0, Math.Max(s.FightCount - s.PvpFightCount, pveCount)),
			TotalDamage = pvpOnly ? sourceTotals.TotalDamage : s.TotalDamage,
			TotalHealing = pvpOnly ? sourceTotals.TotalHealing : s.TotalHealing,
			TotalDamageTaken = totalTaken,
			TotalCcMs = actorRows.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.CcMs),
			TotalCcTakenMs = actorRows.Where((ActorRow a) => a.Kind != "Npc" || a.OwnerId != 0).Sum((ActorRow a) => a.CcTakenMs),
			Kills = s.Kills,
			Deaths = s.Deaths,
			FriendlyKills = fk,
			EnemyKills = ek,
			IsDuel = s.IsDuelSession,
			DuelOpponent = s.DuelOpponentName,
			DuelWins = s.DuelWins,
			DuelLosses = s.DuelLosses,
			DuelDraws = s.DuelDraws,
			Outcome = (s.Outcome != SessionOutcome.Unknown) ? s.Outcome : PvpOutcomeDetector.Infer(mapId, s.ApGained, s.MaxSingleApGain, s.GpGained, _opt.ApMultiplier),
			ApGained = s.ApGained,
			GpGained = s.GpGained,
			ApMultiplier = PvpOutcomeDetector.ClampMultiplier(_opt.ApMultiplier),
			ApLost = s.ApLost,
			Kinah = s.Kinah,
			Loot = s.Loot.Values
				.OrderByDescending((Session.SessionLootItem l) => l.Quality)
				.ThenByDescending((Session.SessionLootItem l) => l.Count)
				.ThenBy((Session.SessionLootItem l) => l.Name, StringComparer.OrdinalIgnoreCase)
				.Select(SavedLootItem.FromSessionLoot)
				.ToList(),
			PlayerNames = playerNames,
			Actors = actorRows.Take(150).Select((ActorRow a) => SavedActor.FromActorRow(a, 24)).ToList(),
			Fights = savedFights,
			Chart = sessionChart
		};
	}

	private static long Shown(List<Encounter> fights)
	{
		long num = 0L;
		foreach (Encounter fight in fights)
		{
			if (fight.ClosedRows == null)
			{
				num += fight.TotalDamage;
				continue;
			}
			foreach (ActorRow closedRow in fight.ClosedRows)
			{
				num += closedRow.Damage;
			}
		}
		return num;
	}

	private List<TargetRow> LiveTargets()
	{
		List<TargetRow> list = new List<TargetRow>(_live.Count);
		foreach (Encounter value in _live.Values)
		{
			if (value.TotalDamage > 0)
			{
				list.Add(new TargetRow
				{
					Id = value.TargetId,
					Name = _entities.Display(value.TargetId),
					Damage = value.TotalDamage
				});
			}
		}
		list.Sort((TargetRow x, TargetRow y) => y.Damage.CompareTo(x.Damage));
		return list;
	}

}
