using System.Text.Json.Serialization;

namespace AionDps.Core.Ranking;

public sealed class RankingBoss
{
	[JsonPropertyName("templateId")]
	public long TemplateId { get; set; }

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("grade")]
	public int Grade { get; set; }
}
