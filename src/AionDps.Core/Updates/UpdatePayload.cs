namespace AionDps.Core.Updates;

public sealed record UpdatePayload(
	int Schema,
	string Version,
	string Url,
	long Size,
	string Sha256,
	string Notes = "",
	string ReleaseUrl = "");
