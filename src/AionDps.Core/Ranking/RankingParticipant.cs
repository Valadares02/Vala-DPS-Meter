using System.Text.Json.Serialization;

namespace AionDps.Core.Ranking;

public sealed class RankingParticipant
{
	[JsonPropertyName("id")]
	public long Id { get; set; }

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("class")]
	public string Class { get; set; } = "";

	[JsonPropertyName("classId")]
	public int ClassId { get; set; }

	[JsonPropertyName("race")]
	public int Race { get; set; }

	[JsonPropertyName("level")]
	public int Level { get; set; }

	[JsonPropertyName("damage")]
	public long Damage { get; set; }

	[JsonPropertyName("dps")]
	public long Dps { get; set; }

	[JsonPropertyName("sharePct")]
	public double SharePct { get; set; }

	[JsonPropertyName("critPct")]
	public double CritPct { get; set; }

	[JsonPropertyName("hits")]
	public int Hits { get; set; }

	[JsonPropertyName("maxHit")]
	public long MaxHit { get; set; }

	[JsonPropertyName("healing")]
	public long Healing { get; set; }

	[JsonPropertyName("deaths")]
	public int Deaths { get; set; }

	[JsonPropertyName("isReporter")]
	public bool IsReporter { get; set; }
}
