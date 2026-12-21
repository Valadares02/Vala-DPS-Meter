namespace AionDps.Core.Model;

public sealed class Entity
{
	public uint Id;

	public string? Name;

	public EntityKind Kind;

	public uint TemplateId;

	internal long? SpawnedAtMs;

	internal long? ObservedDeathMs;

	public uint OwnerId;

	public PlayerClass Class = PlayerClass.Unknown;

	public ushort Level;

	public byte GodstoneMask;

	public byte Race = byte.MaxValue;

	public byte LastHpPct = byte.MaxValue;

	public bool LooksLikePet;

	public long FirstSeenMs;

	public long LastSeenMs;

	public bool Removed;

	public string Display
	{
		get
		{
			string text = Name;
			if (text == null)
			{
				if (Kind != EntityKind.Npc || TemplateId == 0)
				{
					return "Unnamed";
				}
				text = $"npc#{TemplateId}";
			}
			return text;
		}
	}
}
