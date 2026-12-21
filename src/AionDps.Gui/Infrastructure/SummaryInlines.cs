using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AionDps.Gui.Infrastructure;

public static class SummaryInlines
{
	public static readonly DependencyProperty RunsProperty = DependencyProperty.RegisterAttached("Runs", typeof(IEnumerable<SummaryRun>), typeof(SummaryInlines), new PropertyMetadata((object)null, (PropertyChangedCallback)OnRunsChanged));

	public static void SetRuns(DependencyObject o, IEnumerable<SummaryRun> v)
	{
		o.SetValue(RunsProperty, (object)v);
	}

	public static IEnumerable<SummaryRun> GetRuns(DependencyObject o)
	{
		return (IEnumerable<SummaryRun>)o.GetValue(RunsProperty);
	}

	private static void OnRunsChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
	{
		if (!(o is TextBlock textBlock))
		{
			return;
		}
		textBlock.Inlines.Clear();
		if (!(e.NewValue is IEnumerable<SummaryRun> enumerable))
		{
			return;
		}
		ResourceDictionary resourceDictionary = Application.Current?.Resources;
		Brush brush = (resourceDictionary?["FgDim"] as Brush) ?? Brushes.Gainsboro;
		Brush brush2 = (resourceDictionary?["FgFaint"] as Brush) ?? Brushes.Gray;
		foreach (SummaryRun item in enumerable)
		{
			textBlock.Inlines.Add(new Run(item.Text)
			{
				Foreground = (item.Strong ? brush : brush2)
			});
		}
	}

	static SummaryInlines()
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Expected Obj, but got Unknown
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Expected Obj, but got Unknown
	}
}
