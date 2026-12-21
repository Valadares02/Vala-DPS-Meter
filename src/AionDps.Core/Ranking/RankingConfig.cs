namespace AionDps.Core.Ranking;

public readonly record struct RankingConfig(bool Enabled, string Url, string Token, string Server, bool IncludeRotation);
