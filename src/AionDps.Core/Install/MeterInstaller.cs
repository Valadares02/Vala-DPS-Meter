using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AionDps.Core.Install;

public static class MeterInstaller
{
	public sealed class Status
	{
		public bool DllPresent;

		public bool DllIsOurs;

		public bool GameRunning;

		public bool DllIsOldRelease;

		public string? DllSha;

		public string? ExpectedSha;

		public long DllSize;

		public List<string> Problems { get; } = new List<string>();

		public bool DllIsExactlyOurs
		{
			get
			{
				if (DllSha != null)
				{
					return DllSha == ExpectedSha;
				}
				return false;
			}
		}

		public bool Installed => DllIsOurs;
	}

	public const string DllName = "dinput8.dll";

	private const string AttachName = "Local\\AionDpsAttach.v1";

	private static bool CarriesTransport(byte[] dll)
	{
		if (Contains(dll, "Local\\AionDpsRing.v1"))
		{
			return Contains(dll, "Local\\AionDpsAttach.v1");
		}
		return false;
	}

	private static bool Contains(byte[] hay, string needle)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(needle);
		for (int i = 0; i + bytes.Length <= hay.Length; i++)
		{
			int j;
			for (j = 0; j < bytes.Length && hay[i + j] == bytes[j]; j++)
			{
			}
			if (j == bytes.Length)
			{
				return true;
			}
		}
		return false;
	}

	public static Status Check(ClientFolder c, byte[] expectedDll)
	{
		Status status = new Status
		{
			ExpectedSha = Sha256(expectedDll),
			GameRunning = c.IsGameRunning()
		};
		if (File.Exists(c.DllPath))
		{
			status.DllPresent = true;
			try
			{
				byte[] array = File.ReadAllBytes(c.DllPath);
				status.DllSize = array.LongLength;
				status.DllSha = Sha256(array);
				status.DllIsOurs = status.DllSha == status.ExpectedSha;
				status.DllIsOldRelease = status.DllSha != status.ExpectedSha && CarriesTransport(array);
			}
			catch (Exception)
			{
				status.Problems.Add("Could not read the Vala DPS module.");
			}
		}
		return status;
	}

	public static InstallResult Install(ClientFolder c, byte[] dll)
	{
		List<Step> steps = new List<Step>();
		steps.Add(new Step(StepKind.Info, "client folder : " + c.Root));
		steps.Add(new Step(StepKind.Info, "target        : " + c.Bin64));
		if (!File.Exists(c.AionBin))
		{
			return Fail("Not an Aion client folder.");
		}
		steps.Add(new Step(StepKind.Ok, "found bin64\\aion.bin"));
		if (c.IsOrigin)
		{
			steps.Add(new Step(StepKind.Ok, "found OriginLauncher.cmd - this is the Origin client"));
		}
		else
		{
			steps.Add(new Step(StepKind.Warn, "no OriginLauncher.cmd here - is this really the Origin client?"));
		}
		if (!IsWritable(c.Bin64, out string _))
		{
			return Fail("Cannot write to " + c.Bin64 + ". Close the game or run as administrator.");
		}
		steps.Add(new Step(StepKind.Ok, "bin64 is writable"));
		string text = Sha256(dll);
		bool flag = false;
		try
		{
			if (File.Exists(c.DllPath))
			{
				if (Sha256(File.ReadAllBytes(c.DllPath)) == text)
				{
					flag = true;
					steps.Add(new Step(StepKind.Skip, "Vala DPS module is already this build - left alone"));
				}
				else
				{
					steps.Add(new Step(StepKind.Info, "a different Vala DPS module is here - replacing it"));
				}
			}
			else
			{
				steps.Add(new Step(StepKind.Info, "no Vala DPS module in bin64 yet - the normal case"));
			}
		}
		catch (Exception)
		{
			return Fail("Could not read Vala DPS module.");
		}
		if (!flag)
		{
			if (c.IsGameRunning())
			{
				return Fail("Aion is running. Close the game, then click Install.");
			}
			try
			{
				string text2 = c.DllPath + ".new";
				File.WriteAllBytes(text2, dll);
				File.Move(text2, c.DllPath, overwrite: true);
				steps.Add(new Step(StepKind.Ok, $"wrote Vala DPS module ({dll.Length:N0} bytes)"));
			}
			catch (Exception)
			{
				return Fail("Could not write Vala DPS module. Close the game.");
			}
		}
		Status status = Check(c, dll);
		if (!status.Installed)
		{
			return Fail("Vala DPS module does not match.");
		}
		steps.Add(new Step(StepKind.Ok, "verified Vala DPS module sha256 " + Short(status.DllSha)));
		return Build(ok: true, flag ? "Already installed." : "Installed.", flag);
		InstallResult Build(bool ok, string summary, bool current = false)
		{
			InstallResult installResult = new InstallResult
			{
				Success = ok,
				Summary = summary,
				AlreadyCurrent = current
			};
			installResult.Steps.AddRange(steps);
			return installResult;
		}
		InstallResult Fail(string msg)
		{
			steps.Add(new Step(StepKind.Fail, msg));
			return Build(ok: false, msg);
		}
	}

	public static InstallResult Uninstall(ClientFolder c, byte[] dll)
	{
		List<Step> steps = new List<Step>();
		if (c.IsGameRunning())
		{
			steps.Add(new Step(StepKind.Fail, "Aion is running from this folder - close it first."));
			return Done(ok: false, "Aion is running. Close the game first.");
		}
		string text = Sha256(dll);
		try
		{
			if (File.Exists(c.DllPath))
			{
				if (!(Sha256(File.ReadAllBytes(c.DllPath)) == text))
				{
					steps.Add(new Step(StepKind.Skip, "Vala DPS module is not ours - left alone"));
					return Done(ok: true, "Vala DPS module is not the meter's.");
				}
				File.Delete(c.DllPath);
				steps.Add(new Step(StepKind.Ok, "removed the meter's Vala DPS module"));
			}
			else
			{
				steps.Add(new Step(StepKind.Skip, "no Vala DPS module to remove"));
			}
		}
		catch (Exception)
		{
			steps.Add(new Step(StepKind.Fail, "Could not remove the Vala DPS module."));
			return Done(ok: false, "Removal failed.");
		}
		return Done(ok: true, "Removed.");
		InstallResult Done(bool ok, string s)
		{
			InstallResult installResult = new InstallResult
			{
				Success = ok,
				Summary = s
			};
			installResult.Steps.AddRange(steps);
			return installResult;
		}
	}

	public static bool VerifyClientModule(uint pid, string expectedHash)
	{
		if (pid == 0 || pid > int.MaxValue)
		{
			return false;
		}
		string text = ClientFolder.ImagePath((int)pid);
		if (text == null || !Path.GetFileName(text).Equals("aion.bin", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string path = Path.Combine(Path.GetDirectoryName(text), "dinput8.dll");
		try
		{
			using FileStream source = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
			return Convert.ToHexString(SHA256.HashData(source)) == expectedHash;
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	public static string Sha256(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b));
	}

	public static string Short(string? sha)
	{
		if (sha != null)
		{
			return sha.Substring(0, 16).ToLowerInvariant() + "...";
		}
		return "?";
	}

	private static bool IsWritable(string dir, out string why)
	{
		why = "";
		try
		{
			using (FileStream fileStream = new FileStream(Path.Combine(dir, ".origindpsmeter-install-probe.tmp"), FileMode.Create, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
			{
				fileStream.WriteByte(0);
			}
			return true;
		}
		catch (Exception ex)
		{
			why = ex.GetType().Name;
			return false;
		}
	}
}
