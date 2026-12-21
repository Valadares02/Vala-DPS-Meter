using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using AionDps.Core.Engine;

namespace AionDps.Core.Ranking;

public sealed class RankingKill
{
	[JsonIgnore]
	public DamageQuality Quality { get; set; }

	[JsonIgnore]
	public bool HasEstimatedHealing { get; set; }

	[JsonIgnore]
	public bool CaptureIncomplete { get; set; }

	internal CaptureFault CaptureFaults { get; init; }

	internal int[] CaptureOpcodes { get; init; } = Array.Empty<int>();

	internal int TruncatedPacketCount { get; init; }

	internal int PacketFaultCount { get; init; }

	[JsonPropertyName("schema")]
	public int Schema { get; set; } = 1;

	[JsonPropertyName("meterVersion")]
	public string MeterVersion { get; set; } = "";

	[JsonPropertyName("server")]
	public string Server { get; set; } = "";

	[JsonPropertyName("killId")]
	public string KillId { get; set; } = "";

	[JsonPropertyName("partial")]
	public bool Partial { get; set; }

	[JsonPropertyName("reporterId")]
	public long ReporterId { get; set; }

	[JsonPropertyName("mapId")]
	public long MapId { get; set; }

	[JsonPropertyName("personalMap")]
	public bool PersonalMap { get; set; }

	[JsonPropertyName("boss")]
	public RankingBoss Boss { get; set; } = new RankingBoss();

	[JsonPropertyName("kill")]
	public RankingTiming Kill { get; set; } = new RankingTiming();

	[JsonPropertyName("totals")]
	public RankingTotals Totals { get; set; } = new RankingTotals();

	[JsonPropertyName("participants")]
	public List<RankingParticipant> Participants { get; set; } = new List<RankingParticipant>();

	[JsonPropertyName("reporterRotation")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<RankingEvent>? ReporterRotation { get; set; }

	[JsonPropertyName("rotationTruncated")]
	public bool RotationTruncated { get; set; }
}
