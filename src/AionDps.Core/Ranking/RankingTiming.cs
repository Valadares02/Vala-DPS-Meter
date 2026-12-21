using System.Text.Json.Serialization;

namespace AionDps.Core.Ranking;

public sealed class RankingTiming
{
	[JsonPropertyName("startedAt")]
	public long StartedAt { get; set; }

	[JsonPropertyName("endedAt")]
	public long EndedAt { get; set; }

	[JsonPropertyName("durationMs")]
	public long DurationMs { get; set; }
}
