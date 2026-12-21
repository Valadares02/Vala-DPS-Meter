using System;
using System.IO;
using System.Text;
using AionDps.Gui.Infrastructure;

namespace AionDps.Gui;

internal static class Console2
{
	private static bool _ready;

	public static void Ensure()
	{
		if (_ready)
		{
			return;
		}
		_ready = true;
		try
		{
			if (!Console.IsOutputRedirected)
			{
				if (!Win32.AttachConsole(-1))
				{
					Win32.AllocConsole();
				}
				Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
				{
					AutoFlush = true
				});
			}
		}
		catch
		{
		}
	}

	public static void Write(string s)
	{
		Ensure();
		Console.Out.Write(s);
		Console.Out.Write(Environment.NewLine);
	}
}
