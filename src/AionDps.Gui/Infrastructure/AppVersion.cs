using System;
using System.Linq;
using System.Reflection;

namespace AionDps.Gui.Infrastructure;

internal static class AppVersion
{
	public static string Current { get; } = typeof(App).Assembly.GetCustomAttributes<AssemblyInformationalVersionAttribute>().Single().InformationalVersion;

	public static bool IsTest => Current.EndsWith("-test", StringComparison.OrdinalIgnoreCase);
}
