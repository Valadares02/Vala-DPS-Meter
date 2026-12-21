using System.Text.Json.Serialization;

namespace AionDps.Core.Ranking;

public sealed class RankingEvent
{
	[JsonPropertyName("t")]
	public int T { get; set; }

	[JsonPropertyName("eventType")]
	public string EventType { get; set; } = "";

	[JsonPropertyName("skillId")]
	public int SkillId { get; set; }

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("effectType")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? EffectType { get; set; }

	[JsonPropertyName("amount")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public long? Amount { get; set; }

	[JsonPropertyName("outcome")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Outcome { get; set; }

	[JsonPropertyName("effectId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public long? EffectId { get; set; }

	[JsonPropertyName("expiresAt")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public int? ExpiresAt { get; set; }

	[JsonPropertyName("ended")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? Ended { get; set; }

	[JsonPropertyName("targetId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public long? TargetId { get; set; }

	[JsonPropertyName("targetType")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? TargetType { get; set; }

	[JsonPropertyName("pet")]
	public bool Pet { get; set; }
}
