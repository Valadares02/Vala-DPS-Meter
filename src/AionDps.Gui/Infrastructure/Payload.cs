using System;
using System.IO;
using System.Reflection;
using AionDps.Core.Install;

namespace AionDps.Gui.Infrastructure;

internal static class Payload
{
	public const string SkillsResource = "skills.json";

	public const string NpcsResource = "npcs.json";

	public const string DllResource = "dinput8.dll";

	public const string ItemsResource = "items.json";

	public const string IconsResource = "items.zip";

	private static readonly Lazy<string?> ProducerHash = new Lazy<string>(() =>
	{
		byte[] array = ProducerDll();
		return (array == null) ? null : MeterInstaller.Sha256(array);
	});

	private static Assembly Asm => typeof(Payload).Assembly;

	public static bool VerifyClientModule(uint pid)
	{
		string value = ProducerHash.Value;
		if (value != null)
		{
			return MeterInstaller.VerifyClientModule(pid, value);
		}
		return false;
	}

	public static Stream? OpenResource(string logicalName)
	{
		Stream manifestResourceStream = Asm.GetManifestResourceStream(logicalName);
		if (manifestResourceStream != null)
		{
			return manifestResourceStream;
		}
		string[] manifestResourceNames = Asm.GetManifestResourceNames();
		foreach (string text in manifestResourceNames)
		{
			if (text.EndsWith(logicalName, StringComparison.OrdinalIgnoreCase))
			{
				return Asm.GetManifestResourceStream(text);
			}
		}
		return null;
	}

	public static byte[]? ResourceBytes(string logicalName)
	{
		using Stream stream = OpenResource(logicalName);
		if (stream == null)
		{
			return null;
		}
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static byte[]? ProducerDll()
	{
		return ResourceBytes("dinput8.dll");
	}

	public static string? ExternalDataFile(string name)
	{
		try
		{
			DirectoryInfo directoryInfo = new DirectoryInfo(AppContext.BaseDirectory);
			int num = 0;
			while (num < 8 && directoryInfo != null)
			{
				string text = Path.Combine(directoryInfo.FullName, "data", name);
				if (File.Exists(text))
				{
					return text;
				}
				num++;
				directoryInfo = directoryInfo.Parent;
			}
		}
		catch
		{
		}
		return null;
	}

	public static Stream? OpenTable(string name, string? explicitPath, out string origin)
	{
		if (!string.IsNullOrEmpty(explicitPath) && File.Exists(explicitPath))
		{
			origin = explicitPath;
			return File.OpenRead(explicitPath);
		}
		string text = ExternalDataFile(name);
		if (text != null)
		{
			origin = text;
			return File.OpenRead(text);
		}
		Stream stream = OpenResource(name);
		origin = ((stream != null) ? "embedded" : "missing");
		return stream;
	}
}
