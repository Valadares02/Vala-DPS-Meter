using System.Collections.Generic;
using AionDps.Core.Protocol;

namespace AionDps.Core.Model;

public sealed class EntityRegistry
{
	private readonly Dictionary<uint, Entity> _map = new Dictionary<uint, Entity>(512);

	private readonly INameResolver? _names;

	public uint SelfId { get; private set; }

	public int Count => _map.Count;

	public EntityRegistry(INameResolver? names = null)
	{
		_names = names;
	}

	public Entity Touch(uint id, long timeMs)
	{
		if (!_map.TryGetValue(id, out Entity value))
		{
			value = new Entity
			{
				Id = id,
				FirstSeenMs = timeMs,
				Kind = (ObjectId.LooksLikeNpc(id) ? EntityKind.Npc : (ObjectId.LooksLikePlayer(id) ? EntityKind.Player : EntityKind.Unknown))
			};
			_map[id] = value;
		}
		value.LastSeenMs = timeMs;
		return value;
	}

	public void OnPlayerSpawn(uint id, string? name, long timeMs, PlayerClass cls = PlayerClass.Unknown, ushort level = 0, byte godstoneMask = 0, byte race = byte.MaxValue)
	{
		Entity entity = Touch(id, timeMs);
		entity.Kind = EntityKind.Player;
		entity.Removed = false;
		if (!string.IsNullOrEmpty(name))
		{
			entity.Name = name;
		}
		if (cls != PlayerClass.Unknown)
		{
			entity.Class = cls;
		}
		if (level > 0)
		{
			entity.Level = level;
		}
		if (godstoneMask != 0)
		{
			entity.GodstoneMask = godstoneMask;
		}
		if (race != byte.MaxValue)
		{
			entity.Race = race;
		}
	}

	public void OnNpcSpawn(uint id, uint templateId, long timeMs)
	{
		Entity entity = Touch(id, timeMs);
		if (entity.Removed || entity.TemplateId != templateId || !entity.SpawnedAtMs.HasValue)
		{
			entity.SpawnedAtMs = timeMs;
		}
		if (entity.Kind != EntityKind.Summon)
		{
			entity.Kind = EntityKind.Npc;
		}
		entity.TemplateId = templateId;
		entity.Removed = false;
		Entity entity2 = entity;
		if (entity2.Name == null)
		{
			entity2.Name = _names?.ResolveNpc(templateId);
		}
	}

	public void OnDespawn(uint id, long timeMs)
	{
		if (_map.TryGetValue(id, out Entity value))
		{
			value.Removed = true;
			value.LastSeenMs = timeMs;
		}
	}

	public void OnWorldEnter(uint id, long timeMs)
	{
		SelfId = id;
		Touch(id, timeMs).Kind = EntityKind.Player;
	}

	public void AttributeSummon(uint summonId, uint ownerId, long timeMs)
	{
		Entity entity = Touch(summonId, timeMs);
		entity.Kind = EntityKind.Summon;
		entity.OwnerId = ownerId;
	}

	public uint ResolveOwner(uint id)
	{
		for (int i = 0; i < 4; i++)
		{
			if (!_map.TryGetValue(id, out Entity value) || value.OwnerId == 0)
			{
				return id;
			}
			id = value.OwnerId;
		}
		return id;
	}

	public Entity? FindPlayer(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}
		foreach (Entity value in _map.Values)
		{
			if (value.Kind == EntityKind.Player && value.Name == name)
			{
				return value;
			}
		}
		return null;
	}

	public Entity? Get(uint id)
	{
		return _map.GetValueOrDefault(id);
	}

	public string Display(uint id)
	{
		if (_map.TryGetValue(id, out Entity value))
		{
			string text = value.Name;
			if (text == null)
			{
				if (id != SelfId)
				{
					return value.Display;
				}
				text = "You";
			}
			return text;
		}
		if (id != SelfId)
		{
			return "Unnamed";
		}
		return "You";
	}

	public void Clear()
	{
		_map.Clear();
		SelfId = 0u;
	}
}
