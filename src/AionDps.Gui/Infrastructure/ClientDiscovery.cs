using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using AionDps.Core.Transport;

namespace AionDps.Gui.Infrastructure;

internal static class ClientDiscovery
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct PROCESSENTRY32W
	{
		public uint dwSize;

		public uint cntUsage;

		public uint th32ProcessID;

		public nuint th32DefaultHeapID;

		public uint th32ModuleID;

		public uint cntThreads;

		public uint th32ParentProcessID;

		public int pcPriClassBase;

		public uint dwFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
		public string szExeFile;
	}

	private const uint TH32CS_SNAPPROCESS = 2u;

	private const uint PROCESS_QUERY_LIMITED_INFORMATION = 4096u;

	public static List<GameClient> Find()
	{
		List<GameClient> list = new List<GameClient>();
		foreach (uint item in AionPids())
		{
			list.Add(new GameClient(item, LabelFor(item), HasRing(item)));
		}
		list.Sort((GameClient a, GameClient b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));
		return list;
	}

	private static bool HasRing(uint pid)
	{
		try
		{
			using (MemoryMappedFile.OpenExisting(RingContract.RingName(pid), MemoryMappedFileRights.Read))
			{
				return true;
			}
		}
		catch
		{
		}
		try
		{
			using MemoryMappedFile memoryMappedFile = MemoryMappedFile.OpenExisting("Local\\AionDpsRing.v1", MemoryMappedFileRights.Read);
			using MemoryMappedViewAccessor memoryMappedViewAccessor = memoryMappedFile.CreateViewAccessor(0L, 0L, MemoryMappedFileAccess.Read);
			memoryMappedViewAccessor.Read<uint>(56L, out var structure);
			return structure == pid;
		}
		catch
		{
			return false;
		}
	}

	private static string LabelFor(uint pid)
	{
		string text = ImagePath(pid);
		if (text == null)
		{
			return $"AION ({pid})";
		}
		try
		{
			string fileName = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(text)));
			return string.IsNullOrEmpty(fileName) ? $"AION ({pid})" : fileName;
		}
		catch
		{
			return $"AION ({pid})";
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool Process32FirstW(nint snap, ref PROCESSENTRY32W e);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool Process32NextW(nint snap, ref PROCESSENTRY32W e);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(nint h);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint OpenProcess(uint access, bool inherit, uint pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool QueryFullProcessImageNameW(nint h, uint flags, StringBuilder buf, ref uint size);

	private static IEnumerable<uint> AionPids()
	{
		List<uint> list = new List<uint>();
		nint num = CreateToolhelp32Snapshot(2u, 0u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return list;
		}
		try
		{
			PROCESSENTRY32W e = new PROCESSENTRY32W
			{
				dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>()
			};
			bool flag = Process32FirstW(num, ref e);
			while (flag)
			{
				if (string.Equals(e.szExeFile, "aion.bin", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(e.th32ProcessID);
				}
				flag = Process32NextW(num, ref e);
			}
		}
		catch
		{
		}
		finally
		{
			CloseHandle(num);
		}
		return list;
	}

	private static string? ImagePath(uint pid)
	{
		nint num = OpenProcess(4096u, inherit: false, pid);
		if (num == IntPtr.Zero)
		{
			return null;
		}
		try
		{
			StringBuilder stringBuilder = new StringBuilder(300);
			uint size = 300u;
			return QueryFullProcessImageNameW(num, 0u, stringBuilder, ref size) ? stringBuilder.ToString() : null;
		}
		finally
		{
			CloseHandle(num);
		}
	}
}
