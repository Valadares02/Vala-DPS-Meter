using AionDps.Core.Export;

namespace AionDps.Gui.Resources;

public static class MeterText
{
	public static string DamageMode => MeterMeasure.RateLabel(healing: false);

	public static string HealMode => MeterMeasure.Text("HealMode");

	public static string DamageTooltip => UiMessages.Get("DamageModeTooltip");

	public static string HealTooltip => UiMessages.Get("HealModeTooltip");
}
