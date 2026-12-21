using System;
using System.IO;

namespace AionDps.Core.Updates;

public static class UpdateFiles
{
	public static void CleanupCompleted(string root)
	{
		if (!Directory.Exists(root))
		{
			return;
		}
		foreach (string item in Directory.EnumerateDirectories(root))
		{
			try
			{
				if (!Guid.TryParseExact(Path.GetFileName(item), "N", out var _) || !File.Exists(Path.Combine(item, "finished")) || File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint))
				{
					continue;
				}
				string path = Path.Combine(item, "helper.exe");
				if (File.Exists(path))
				{
					using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
					{
					}
				}
				string[] array = new string[7] { "download.exe", "helper.exe", "manifest.json", "job.json", "ready", "started", "finished" };
				foreach (string path2 in array)
				{
					File.Delete(Path.Combine(item, path2));
				}
				Directory.Delete(item);
			}
			catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
			{
			}
		}
	}

	public static void Install(string candidate, string target, string backup)
	{
		File.Replace(candidate, target, backup);
	}

	public static void Rollback(string target, string backup)
	{
		if (!File.Exists(backup))
		{
			throw new FileNotFoundException("update_backup_missing", backup);
		}
		File.Replace(backup, target, null);
	}
}
