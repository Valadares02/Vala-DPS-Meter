using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace AionDps.Core.Updates;

public sealed class UpdateClient(HttpClient http, Uri releaseApiUrl, int maximumManifestBytes, long maximumDownloadBytes, string userAgent = "Vala-DPS")
{
	public async Task<VerifiedUpdate?> CheckAsync(Version current, CancellationToken token)
	{
		HttpResponseMessage? response = null;
		try
		{
			Uri currentUri = releaseApiUrl;
			for (int hop = 0; hop <= 5; hop++)
			{
				if (!UpdateManifest.IsTrustedDownloadUri(currentUri))
				{
					throw new InvalidDataException("update_untrusted_redirect");
				}
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, currentUri);
				request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
				request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
				request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
				request.Headers.CacheControl = new CacheControlHeaderValue
				{
					NoCache = true
				};
				response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
				if (IsRedirect(response.StatusCode) && response.Headers.Location != null)
				{
					Uri next = response.Headers.Location.IsAbsoluteUri
						? response.Headers.Location
						: new Uri(currentUri, response.Headers.Location);
					response.Dispose();
					response = null;
					currentUri = next;
					if (hop == 5)
					{
						throw new InvalidDataException("update_too_many_redirects");
					}
					continue;
				}
				break;
			}
			if (response == null)
			{
				throw new InvalidDataException("update_too_many_redirects");
			}
			if (response.StatusCode == HttpStatusCode.NotFound)
			{
				return null;
			}
			response.EnsureSuccessStatusCode();
			if (response.Content.Headers.ContentLength > maximumManifestBytes)
			{
				throw new InvalidDataException("update_manifest_too_large");
			}
			await using Stream stream = await response.Content.ReadAsStreamAsync(token);
			using MemoryStream data = new MemoryStream();
			byte[] buffer = new byte[4096];
			int num;
			while ((num = await stream.ReadAsync(buffer, token)) > 0)
			{
				if (data.Length + num > maximumManifestBytes)
				{
					throw new InvalidDataException("update_manifest_too_large");
				}
				data.Write(buffer, 0, num);
			}
			VerifiedUpdate? release = UpdateManifest.ParseGitHubRelease(data.ToArray(), maximumDownloadBytes);
			if (release == null)
			{
				return null;
			}
			Version latest = UpdateManifest.ParseVersion(release.Payload.Version);
			Version normalizedCurrent = UpdateManifest.ParseVersion(current.ToString());
			return (latest > normalizedCurrent) ? release : null;
		}
		finally
		{
			response?.Dispose();
		}
	}

	public async Task DownloadAsync(VerifiedUpdate update, string destination, IProgress<double>? progress, CancellationToken token)
	{
		VerifiedUpdate verified = UpdateManifest.VerifyEnvelope(update.Envelope, maximumDownloadBytes);
		if (verified.Payload != update.Payload)
		{
			throw new InvalidDataException("update_payload_changed");
		}
		bool created = false;
		HttpResponseMessage? response = null;
		try
		{
			Uri currentUri = new Uri(verified.Payload.Url);
			for (int hop = 0; hop <= 5; hop++)
			{
				if (!UpdateManifest.IsTrustedDownloadUri(currentUri))
				{
					throw new InvalidDataException("update_untrusted_redirect");
				}
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, currentUri);
				request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
				request.Headers.TryAddWithoutValidation("Accept", "application/octet-stream");
				response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
				if (IsRedirect(response.StatusCode) && response.Headers.Location != null)
				{
					Uri next = response.Headers.Location.IsAbsoluteUri
						? response.Headers.Location
						: new Uri(currentUri, response.Headers.Location);
					response.Dispose();
					response = null;
					currentUri = next;
					if (hop == 5)
					{
						throw new InvalidDataException("update_too_many_redirects");
					}
					continue;
				}
				break;
			}
			if (response == null)
			{
				throw new InvalidDataException("update_too_many_redirects");
			}
			response.EnsureSuccessStatusCode();
			long? contentLength = response.Content.Headers.ContentLength;
			if (contentLength.HasValue && contentLength.GetValueOrDefault() != verified.Payload.Size)
			{
				throw new InvalidDataException("update_size_mismatch");
			}
			await using (Stream input = await response.Content.ReadAsStreamAsync(token))
			{
				await using FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
				created = true;
				byte[] buffer = new byte[81920];
				long total = 0L;
				int num;
				while ((num = await input.ReadAsync(buffer, token)) > 0)
				{
					total += num;
					if (total > verified.Payload.Size)
					{
						throw new InvalidDataException("update_size_mismatch");
					}
					await output.WriteAsync(buffer.AsMemory(0, num), token);
					progress?.Report((double)total / (double)verified.Payload.Size);
				}
				await output.FlushAsync(token);
			}
			await UpdateManifest.VerifyFileAsync(destination, verified.Payload, token);
		}
		catch
		{
			if (created && File.Exists(destination))
			{
				File.Delete(destination);
			}
			throw;
		}
		finally
		{
			response?.Dispose();
		}
	}

	private static bool IsRedirect(HttpStatusCode code)
	{
		return code is HttpStatusCode.MovedPermanently
			or HttpStatusCode.Found
			or HttpStatusCode.SeeOther
			or HttpStatusCode.TemporaryRedirect
			or HttpStatusCode.PermanentRedirect;
	}
}
