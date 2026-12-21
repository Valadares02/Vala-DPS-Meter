using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AionDps.Core.Configuration;
using AionDps.Core.Updates;

namespace AionDps.Gui.Infrastructure;

internal static class UpdateHandoff
{
	internal static string CacheRoot => Path.Combine(Path.GetDirectoryName(UiSettings.ResolvePath()), "updates");

	internal static Uri ManifestUrl => new Uri(MeterDefaults.Text("updates.ManifestUrl"));

	internal static string CreateDirectory()
	{
		string text = Path.Combine(CacheRoot, Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		return text;
	}

	[UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "An empty assembly Location intentionally detects the single-file bundle; this is not used as a directory.")]
	internal static async Task LaunchAsync(string directory, VerifiedUpdate release, CancellationToken token)
	{
		if (typeof(App).Assembly.Location.Length != 0)
		{
			throw new InvalidOperationException("update_requires_single_file");
		}
		string target = Environment.ProcessPath ?? throw new InvalidOperationException("update_process_path_missing");
		ProbeDirectory(Path.GetDirectoryName(target));
		using Process parent = Process.GetCurrentProcess();
		string hash;
		await using (FileStream input = File.OpenRead(target))
		{
			hash = Convert.ToHexString(await SHA256.HashDataAsync(input, token));
		}
		UpdateJob job = new UpdateJob(target, hash, parent.Id, parent.StartTime.ToUniversalTime().Ticks);
		await File.WriteAllBytesAsync(Path.Combine(directory, "manifest.json"), release.Envelope, token);
		await File.WriteAllTextAsync(Path.Combine(directory, "job.json"), JsonSerializer.Serialize(job), token);
		string text = Path.Combine(directory, "helper.exe");
		File.Copy(target, text);
		ProcessStartInfo processStartInfo = new ProcessStartInfo(text)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			WorkingDirectory = directory
		};
		processStartInfo.ArgumentList.Add("--apply-update");
		processStartInfo.ArgumentList.Add(directory);
		using Process process = Process.Start(processStartInfo) ?? throw new IOException("update_helper_not_started");
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
		timeout.CancelAfter(TimeSpan.FromSeconds(MeterDefaults.Int("updates.HelperReadyTimeoutSeconds")));
		try
		{
			while (!File.Exists(Path.Combine(directory, "ready")))
			{
				if (process.HasExited)
				{
					throw new IOException("update_helper_failed");
				}
				await Task.Delay(100, timeout.Token);
			}
		}
		catch
		{
			if (!process.HasExited)
			{
				process.Kill();
			}
			throw;
		}
	}

	internal static async Task<int> ApplyAsync(string directory)
	{
		string temporary = null;
		string backup = null;
		string target = null;
		bool replaced = false;
		Process replacement = null;
		try
		{
			directory = ValidateDirectory(directory);
			UpdateJob job = JsonSerializer.Deserialize<UpdateJob>(await File.ReadAllTextAsync(Path.Combine(directory, "job.json"))) ?? throw new InvalidDataException("update_job_missing");
			target = Path.GetFullPath(job.Target);
			using Process parent = Process.GetProcessById(job.ParentId);
			if (parent.StartTime.ToUniversalTime().Ticks != job.ParentStartTicks || !string.Equals(parent.MainModule?.FileName, target, StringComparison.OrdinalIgnoreCase) || string.Equals(Environment.ProcessPath, target, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("update_parent_mismatch");
			}
			await using (FileStream current = File.OpenRead(target))
			{
				if (Convert.ToHexString(await SHA256.HashDataAsync(current)) != job.TargetHash)
				{
					throw new InvalidDataException("update_target_changed");
				}
			}
			byte[] array = await File.ReadAllBytesAsync(Path.Combine(directory, "manifest.json"));
			if (array.Length > MeterDefaults.Int("updates.MaximumManifestBytes"))
			{
				throw new InvalidDataException("update_manifest_too_large");
			}
			VerifiedUpdate release = UpdateManifest.VerifyEnvelope(array, MeterDefaults.Int("updates.MaximumDownloadBytes"));
			if (UpdateManifest.ParseVersion(release.Payload.Version) <= UpdateManifest.ParseVersion(AppVersion.Current))
			{
				throw new InvalidDataException("update_not_newer");
			}
			string candidate = Path.Combine(directory, "download.exe");
			await UpdateManifest.VerifyFileAsync(candidate, release.Payload);
			string text = Guid.NewGuid().ToString("N");
			temporary = Path.Combine(Path.GetDirectoryName(target), ".vala-update-" + text + ".tmp");
			backup = Path.Combine(Path.GetDirectoryName(target), ".vala-previous-" + text + ".tmp");
			File.Copy(candidate, temporary);
			await UpdateManifest.VerifyFileAsync(temporary, release.Payload);
			await File.WriteAllTextAsync(Path.Combine(directory, "ready"), "ready");
			using (CancellationTokenSource exitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(MeterDefaults.Int("updates.ParentExitTimeoutSeconds"))))
			{
				await parent.WaitForExitAsync(exitTimeout.Token);
			}
			await using (FileStream current = File.OpenRead(target))
			{
				if (Convert.ToHexString(await SHA256.HashDataAsync(current)) != job.TargetHash)
				{
					throw new InvalidDataException("update_target_changed");
				}
			}
			UpdateFiles.Install(temporary, target, backup);
			replaced = true;
			ProcessStartInfo processStartInfo = new ProcessStartInfo(target)
			{
				UseShellExecute = false,
				WorkingDirectory = Path.GetDirectoryName(target)
			};
			processStartInfo.ArgumentList.Add("--update-started");
			processStartInfo.ArgumentList.Add(directory);
			replacement = Process.Start(processStartInfo) ?? throw new IOException("update_restart_failed");
			using CancellationTokenSource startupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(MeterDefaults.Int("updates.StartupTimeoutSeconds")));
			while (!File.Exists(Path.Combine(directory, "started")))
			{
				if (replacement.HasExited)
				{
					throw new IOException("update_restart_failed");
				}
				await Task.Delay(100, startupTimeout.Token);
			}
			replaced = false;
			try
			{
				File.Delete(backup);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
			return 0;
		}
		catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException || ex2 is InvalidOperationException || ex2 is Win32Exception || ex2 is CryptographicException || ex2 is JsonException || ex2 is ArgumentException || ex2 is OperationCanceledException || ex2 is FormatException) ? true : false)
		{
			if (replaced && target != null && backup != null)
			{
				if (replacement != null && !replacement.HasExited)
				{
					replacement.Kill();
					await replacement.WaitForExitAsync();
				}
				UpdateFiles.Rollback(target, backup);
				Process.Start(new ProcessStartInfo(target)
				{
					UseShellExecute = true,
					WorkingDirectory = Path.GetDirectoryName(target)
				});
			}
			return 1;
		}
		finally
		{
			replacement?.Dispose();
			if (temporary != null && File.Exists(temporary))
			{
				File.Delete(temporary);
			}
			try
			{
				File.WriteAllText(Path.Combine(ValidateDirectory(directory), "finished"), "finished");
			}
			catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException || ex3 is ArgumentException) ? true : false)
			{
			}
		}
	}

	internal static void ConfirmStartup(string directory)
	{
		File.WriteAllText(Path.Combine(ValidateDirectory(directory, allowLegacyStartup: true), "started"), "started");
	}

	private static string ValidateDirectory(string directory, bool allowLegacyStartup = false)
	{
		string fullPath = Path.GetFullPath(directory);
		string path = Path.Combine(Path.GetDirectoryName(MeterDataDirectory.Resolve()), Path.GetFileName(CacheRoot));
		if ((!string.Equals(Path.GetDirectoryName(fullPath), Path.GetFullPath(CacheRoot), StringComparison.OrdinalIgnoreCase) && (!allowLegacyStartup || !string.Equals(Path.GetDirectoryName(fullPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))) || !Guid.TryParseExact(Path.GetFileName(fullPath), "N", out var _))
		{
			throw new InvalidDataException("update_directory_invalid");
		}
		return fullPath;
	}

	private static void ProbeDirectory(string directory)
	{
		using (new FileStream(Path.Combine(directory, ".vala-write-" + Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
		{
		}
	}
}
