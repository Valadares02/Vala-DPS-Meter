namespace AionDps.Core.Updates;

public sealed record VerifiedUpdate(UpdatePayload Payload, byte[] Envelope);
