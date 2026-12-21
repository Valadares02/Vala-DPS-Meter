using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AionDps.Core.Ranking;

internal sealed record UploadValidationIssue([property: JsonPropertyName("location")] IReadOnlyList<object> Location, [property: JsonPropertyName("type")] string Type);
