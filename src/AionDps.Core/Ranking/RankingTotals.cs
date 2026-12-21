using System.Text.Json.Serialization;

namespace AionDps.Core.Ranking;

public sealed class RankingTotals
{
	[JsonPropertyName("raidDamage")]
	public long RaidDamage { get; set; }

	[JsonPropertyName("raidDps")]
	public long RaidDps { get; set; }

	[JsonPropertyName("bossMaxHp")]
	public long? BossMaxHp { get; set; }
}
