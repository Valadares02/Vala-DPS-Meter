using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace AionDps.Core.Ranking;

internal sealed record UploadResponseMetadata(string? ReportId = null, string? Status = null, string? ErrorCode = null, IReadOnlyList<UploadValidationIssue>? ValidationErrors = null, int? ValidationErrorCount = null)
{
	private const int MaxBytes = 16384;

	private const int MaxIssues = 20;

	private const int MaxLocationDepth = 8;

	private static readonly HashSet<string> Fields = (from property in new Type[6]
		{
			typeof(RankingKill),
			typeof(RankingBoss),
			typeof(RankingTiming),
			typeof(RankingTotals),
			typeof(RankingParticipant),
			typeof(RankingEvent)
		}.SelectMany((Type type) => type.GetProperties())
		select property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name).OfType<string>().ToHashSet(StringComparer.Ordinal);

	public static async Task<UploadResponseMetadata> Read(HttpResponseMessage response, bool accepted, TimeSpan timeout)
	{
		long? contentLength = response.Content.Headers.ContentLength;
		if (contentLength.HasValue && contentLength.GetValueOrDefault() > 16384)
		{
			return new UploadResponseMetadata();
		}
		try
		{
			using CancellationTokenSource deadline = new CancellationTokenSource(timeout);
			using Stream stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(continueOnCapturedContext: false);
			byte[] buffer = new byte[16385];
			int length = 0;
			int num;
			while ((num = await stream.ReadAsync(buffer.AsMemory(length), deadline.Token).ConfigureAwait(continueOnCapturedContext: false)) > 0)
			{
				length += num;
				if (length > 16384)
				{
					return new UploadResponseMetadata();
				}
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(buffer.AsMemory(0, length));
			JsonElement rootElement = jsonDocument.RootElement;
			if (accepted)
			{
				return new UploadResponseMetadata(Code(rootElement, "reportId"), Code(rootElement, "status"));
			}
			if (!rootElement.TryGetProperty("detail", out var value) || value.ValueKind != JsonValueKind.Object)
			{
				return new UploadResponseMetadata();
			}
			List<UploadValidationIssue> list = new List<UploadValidationIssue>();
			if (value.TryGetProperty("validationErrors", out var value2) && value2.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in value2.EnumerateArray().Take(20))
				{
					if (item.ValueKind != JsonValueKind.Object)
					{
						continue;
					}
					string text = Code(item, "type");
					if (text == null || !item.TryGetProperty("location", out var value3) || value3.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					List<object> list2 = new List<object>();
					foreach (JsonElement item2 in value3.EnumerateArray().Take(8))
					{
						if (TryNumber(item2, out var number) && number >= 0)
						{
							list2.Add(number);
							continue;
						}
						if (item2.ValueKind == JsonValueKind.String)
						{
							string text2 = item2.GetString();
							if (text2 != null && Fields.Contains(text2))
							{
								list2.Add(text2);
								continue;
							}
						}
						list2.Add("unknown_field");
					}
					list.Add(new UploadValidationIssue(list2, text));
				}
			}
			int? validationErrorCount = ((value.TryGetProperty("validationErrorCount", out var value4) && TryNumber(value4, out var number2) && number2 >= 0) ? new int?(number2) : ((int?)null));
			return new UploadResponseMetadata(null, null, Code(value, "code"), list, validationErrorCount);
		}
		catch (JsonException)
		{
			return new UploadResponseMetadata();
		}
		catch (InvalidOperationException)
		{
			return new UploadResponseMetadata();
		}
	}

	private static string? Code(JsonElement element, string key)
	{
		if (!element.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		string text = value.GetString();
		if (text != null)
		{
			int length = text.Length;
			if (length > 0 && length <= 80 && text.All((char c) =>
			{
				bool flag = char.IsAsciiLetterOrDigit(c);
				if (!flag)
				{
					bool flag2 = ((c == '-' || c == '_') ? true : false);
					flag = flag2;
				}
				return flag;
			}))
			{
				return text;
			}
		}
		return null;
	}

	private static bool TryNumber(JsonElement value, out int number)
	{
		number = 0;
		if (value.ValueKind == JsonValueKind.Number)
		{
			return value.TryGetInt32(out number);
		}
		return false;
	}
}
