using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AionDps.Core.Install;

public sealed class ClientFolder
{
	private const int PROCESS_QUERY_LIMITED_INFORMATION = 4096;

	public required string Root { get; init; }

	public string Bin64 => Path.Combine(Root, "bin64");

	public string AionBin => Path.Combine(Bin64, "aion.bin");

	public string DllPath => Path.Combine(Bin64, "dinput8.dll");

	public string Source { get; init; } = "";

	public int Score { get; init; }

	public bool IsAionClient { get; init; }

	public bool IsOrigin { get; init; }

	public override string ToString()
	{
		return Root;
	}

	public static string? Normalize(string? picked)
	{
		if (string.IsNullOrWhiteSpace(picked))
		{
			return null;
		}
		string text = picked.Trim().Trim('"');
		try
		{
			if (File.Exists(text))
			{
				text = Path.GetDirectoryName(text) ?? text;
			}
			if (!Directory.Exists(text))
			{
				return null;
			}
			text = Path.GetFullPath(text).TrimEnd(Path.DirectorySeparatorChar);
			if (File.Exists(Path.Combine(text, "bin64", "aion.bin")))
			{
				return text;
			}
			string directoryName = Path.GetDirectoryName(text);
			if (directoryName != null && File.Exists(Path.Combine(directoryName, "bin64", "aion.bin")))
			{
				return directoryName;
			}
			return null;
		}
		catch
		{
			return null;
		}
	}

	public static ClientFolder? Inspect(string? path, string source)
	{
		string text = Normalize(path);
		if (text == null)
		{
			return null;
		}
		int num = 10;
		bool flag = File.Exists(Path.Combine(text, "OriginLauncher.cmd"));
		if (flag)
		{
			num += 50;
		}
		if (File.Exists(Path.Combine(text, "bin64", "aegisty64.bin")))
		{
			num += 5;
		}
		if (File.Exists(Path.Combine(text, "system.cfg")))
		{
			num += 3;
		}
		if (Directory.Exists(Path.Combine(text, "Data")))
		{
			num += 3;
		}
		return new ClientFolder
		{
			Root = text,
			Source = source,
			Score = num,
			IsAionClient = true,
			IsOrigin = flag
		};
	}

	public static List<ClientFolder> Detect(IEnumerable<string>? hints = null, int scanDepth = 4, CancellationToken ct = default(CancellationToken))
	{
		List<ClientFolder> found = new List<ClientFolder>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string item in RunningClientPaths())
		{
			Add(Inspect(item, "running game"));
		}
		if (hints != null)
		{
			foreach (string hint in hints)
			{
				Add(Inspect(hint, "remembered"));
			}
		}
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
			int num = 0;
			while (num < 6 && directoryInfo != null)
			{
				Add(Inspect(directoryInfo.FullName, "next to the meter"));
				num++;
				directoryInfo = directoryInfo.Parent;
			}
		}
		catch
		{
		}
		foreach (string item2 in ScanDrives(scanDepth, ct))
		{
			Add(Inspect(item2, "disk scan"));
		}
		found.Sort((ClientFolder a, ClientFolder b) => b.Score.CompareTo(a.Score));
		return found;
		void Add(ClientFolder? c)
		{
			if (c != null && seen.Add(c.Root))
			{
				found.Add(c);
			}
		}
	}

	public static List<string> RunningClientPaths()
	{
		List<string> list = new List<string>();
		string[] array = new string[2] { "aion", "aion.bin" };
		foreach (string processName in array)
		{
			Process[] processesByName;
			try
			{
				processesByName = Process.GetProcessesByName(processName);
			}
			catch
			{
				continue;
			}
			Process[] array2 = processesByName;
			foreach (Process process in array2)
			{
				try
				{
					string text = ImagePath(process.Id);
					if (text != null && Path.GetFileName(text).Equals("aion.bin", StringComparison.OrdinalIgnoreCase))
					{
						list.Add(Path.GetDirectoryName(text) ?? text);
					}
				}
				catch
				{
				}
				finally
				{
					process.Dispose();
				}
			}
		}
		return list;
	}

	public bool IsGameRunning()
	{
		foreach (string item in RunningClientPaths())
		{
			try
			{
				if (string.Equals(Path.GetFullPath(item).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(Bin64).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			catch
			{
			}
		}
		return false;
	}

	public static bool AnyGameRunning()
	{
		return RunningClientPaths().Count > 0;
	}

	internal static string? ImagePath(int pid)
	{
		nint num = OpenProcess(4096, inherit: false, pid);
		if (num == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(1024);
			int size = stringBuilder.Capacity;
			return QueryFullProcessImageNameW(num, 0, stringBuilder, ref size) ? stringBuilder.ToString() : null;
		}
		finally
		{
			CloseHandle(num);
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(int access, bool inherit, int pid);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool QueryFullProcessImageNameW(nint h, int flags, StringBuilder buf, ref int size);

	private static IEnumerable<string> ScanDrives(int maxDepth, CancellationToken ct)
	{
		HashSet<string> skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Windows", "$Recycle.Bin", "System Volume Information", "ProgramData", "AppData", "node_modules", ".git", "Recovery", "PerfLogs", "OneDriveTemp",
			"WindowsApps", "Config.Msi", "$WinREAgent"
		};
		DriveInfo[] drives;
		try
		{
			drives = DriveInfo.GetDrives();
		}
		catch
		{
			yield break;
		}
		DriveInfo[] array = drives;
		foreach (DriveInfo driveInfo in array)
		{
			bool flag3;
			try
			{
				bool flag = driveInfo.IsReady;
				if (flag)
				{
					DriveType driveType = driveInfo.DriveType;
					bool flag2 = (uint)(driveType - 2) <= 1u;
					flag = flag2;
				}
				flag3 = flag;
			}
			catch
			{
				flag3 = false;
			}
			if (!flag3)
			{
				continue;
			}
			Queue<(string dir, int depth)> queue = new Queue<(string, int)>();
			queue.Enqueue((driveInfo.RootDirectory.FullName, 0));
			while (queue.Count > 0)
			{
				if (ct.IsCancellationRequested)
				{
					yield break;
				}
				var (dir, depth) = queue.Dequeue();
				bool flag4;
				try
				{
					flag4 = File.Exists(Path.Combine(dir, "bin64", "aion.bin"));
				}
				catch
				{
					flag4 = false;
				}
				if (flag4)
				{
					yield return dir;
				}
				if (depth >= maxDepth)
				{
					continue;
				}
				string[] directories;
				try
				{
					directories = Directory.GetDirectories(dir);
				}
				catch
				{
					continue;
				}
				string[] array2 = directories;
				foreach (string text in array2)
				{
					string fileName = Path.GetFileName(text);
					if (fileName.Length == 0 || fileName[0] == '$' || skip.Contains(fileName))
					{
						continue;
					}
					try
					{
						if ((new DirectoryInfo(text).Attributes & FileAttributes.ReparsePoint) != 0)
						{
							continue;
						}
					}
					catch
					{
						continue;
					}
					queue.Enqueue((text, depth + 1));
				}
			}
		}
	}
}
