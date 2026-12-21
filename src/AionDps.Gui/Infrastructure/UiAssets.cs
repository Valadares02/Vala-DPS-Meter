using System;

namespace AionDps.Gui.Infrastructure;

internal static class UiAssets
{
	public static readonly Uri Base = new Uri("pack://application:,,,/" + typeof(UiAssets).Assembly.GetName().Name + ";component/");

	public static Uri At(string path)
	{
		return new Uri(Base, path);
	}
}
