using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AionDps.Core.Updates;

public static class UpdateManifest
{
	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

	public static Version ParseVersion(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			throw new FormatException("update_version_invalid");
		}
		string text = raw.Trim();
		if (text.StartsWith('v') || text.StartsWith('V'))
		{
			text = text.Substring(1);
		}
		int cut = text.IndexOfAny(['+', '-']);
		if (cut >= 0)
		{
			text = text.Substring(0, cut);
		}
		if (!Version.TryParse(text, out Version? v) || v == null)
		{
			throw new FormatException("update_version_invalid");
		}
		return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
	}

	public static string FormatVersion(Version v)
	{
		return (v.Revision > 0)
			? $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}.{v.Revision}"
			: $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
	}

	public static bool IsTrustedDownloadUri(Uri uri)
	{
		if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
		{
			return false;
		}
		string host = uri.Host;
		if (host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
			host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) ||
			host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
			host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
			host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
			host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return false;
	}

	public static VerifiedUpdate? ParseGitHubRelease(byte[] releaseJson, long maximumSize)
	{
		using JsonDocument doc = JsonDocument.Parse(releaseJson);
		JsonElement root = doc.RootElement;
		if (root.ValueKind != JsonValueKind.Object)
		{
			throw new InvalidDataException("update_release_invalid");
		}
		if (root.TryGetProperty("draft", out JsonElement draftEl) && draftEl.ValueKind == JsonValueKind.True)
		{
			return null;
		}
		if (root.TryGetProperty("prerelease", out JsonElement preEl) && preEl.ValueKind == JsonValueKind.True)
		{
			return null;
		}
		if (!root.TryGetProperty("tag_name", out JsonElement tagEl) || tagEl.ValueKind != JsonValueKind.String)
		{
			throw new InvalidDataException("update_tag_missing");
		}
		Version version = ParseVersion(tagEl.GetString() ?? "");

		string notes = "";
		if (root.TryGetProperty("body", out JsonElement bodyEl) && bodyEl.ValueKind == JsonValueKind.String)
		{
			notes = (bodyEl.GetString() ?? "").Trim();
			if (notes.Length > 8192)
			{
				notes = notes.Substring(0, 8192);
			}
		}

		string releaseUrl = "";
		if (root.TryGetProperty("html_url", out JsonElement htmlEl) && htmlEl.ValueKind == JsonValueKind.String)
		{
			releaseUrl = htmlEl.GetString() ?? "";
		}

		if (!root.TryGetProperty("assets", out JsonElement assetsEl) || assetsEl.ValueKind != JsonValueKind.Array)
		{
			return null;
		}

		JsonElement? chosen = null;
		foreach (JsonElement asset in assetsEl.EnumerateArray())
		{
			if (asset.ValueKind != JsonValueKind.Object ||
				!asset.TryGetProperty("name", out JsonElement nameEl) ||
				nameEl.ValueKind != JsonValueKind.String)
			{
				continue;
			}
			string name = nameEl.GetString() ?? "";
			if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (name.Contains("vala", StringComparison.OrdinalIgnoreCase))
			{
				chosen = asset;
				break;
			}
			if (!chosen.HasValue)
			{
				chosen = asset;
			}
		}
		if (!chosen.HasValue)
		{
			return null;
		}

		JsonElement selected = chosen.Value;
		if (!selected.TryGetProperty("browser_download_url", out JsonElement urlEl) || urlEl.ValueKind != JsonValueKind.String)
		{
			throw new InvalidDataException("update_asset_url_missing");
		}
		if (!selected.TryGetProperty("size", out JsonElement sizeEl) || !sizeEl.TryGetInt64(out long size))
		{
			throw new InvalidDataException("update_asset_size_missing");
		}
		string downloadUrl = urlEl.GetString() ?? "";
		if (size <= 0 || size > maximumSize || !Uri.TryCreate(downloadUrl, UriKind.Absolute, out Uri? uri) || !IsTrustedDownloadUri(uri))
		{
			throw new InvalidDataException("update_payload_invalid");
		}

		string sha256 = "";
		if (selected.TryGetProperty("digest", out JsonElement digestEl) && digestEl.ValueKind == JsonValueKind.String)
		{
			string digest = (digestEl.GetString() ?? "").Trim();
			if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
			{
				string hex = digest.Substring("sha256:".Length);
				if (hex.Length == 64 && hex.All(Uri.IsHexDigit))
				{
					sha256 = hex.ToLowerInvariant();
				}
			}
		}

		UpdatePayload payload = new UpdatePayload(1, FormatVersion(version), uri.AbsoluteUri, size, sha256, notes, releaseUrl);
		byte[] envelope = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
		return new VerifiedUpdate(payload, envelope);
	}

	public static VerifiedUpdate VerifyEnvelope(byte[] envelope, long maximumSize)
	{
		UpdatePayload payload = JsonSerializer.Deserialize<UpdatePayload>(envelope, Json) ?? throw new InvalidDataException("update_payload_missing");
		_ = ParseVersion(payload.Version);
		if (payload.Schema != 1 ||
			payload.Size <= 0 ||
			payload.Size > maximumSize ||
			!Uri.TryCreate(payload.Url, UriKind.Absolute, out Uri? uri) ||
			!IsTrustedDownloadUri(uri) ||
			(!string.IsNullOrEmpty(payload.Sha256) && (payload.Sha256.Length != 64 || !payload.Sha256.All(Uri.IsHexDigit))))
		{
			throw new InvalidDataException("update_payload_invalid");
		}
		return new VerifiedUpdate(payload, envelope);
	}

	public static async Task VerifyFileAsync(string path, UpdatePayload release, CancellationToken token = default)
	{
		await using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
		if (input.Length != release.Size)
		{
			throw new InvalidDataException("update_size_mismatch");
		}
		byte[] header = new byte[2];
		int read = await input.ReadAsync(header.AsMemory(0, 2), token);
		if (read < 2 || header[0] != 0x4D || header[1] != 0x5A)
		{
			throw new InvalidDataException("update_not_executable");
		}
		if (!string.IsNullOrEmpty(release.Sha256))
		{
			input.Position = 0;
			if (!Convert.ToHexString(await SHA256.HashDataAsync(input, token)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
			{
				throw new CryptographicException("update_hash_mismatch");
			}
		}
	}
}
