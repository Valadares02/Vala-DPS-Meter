using System.Windows;

namespace AionDps.Gui.Infrastructure;

public static class OverlayLayout
{
	public const double MinimumWidth = 600.0;

	public const double DetailsListHeight = 210.0;

	public static GridLength WebsiteHeaderHeight { get; } = new GridLength(4.0);

	public static double MinimumHeight => 180.0 + WebsiteHeaderHeight.Value;
}
