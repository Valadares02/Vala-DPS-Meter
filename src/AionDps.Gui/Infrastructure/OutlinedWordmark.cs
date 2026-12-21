using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace AionDps.Gui.Infrastructure;

public sealed class OutlinedWordmark : Control
{
	public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(OutlinedWordmark), (PropertyMetadata)(object)new FrameworkPropertyMetadata((object)string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

	private Geometry? _outline;

	public string Text
	{
		get
		{
			return (string)((DependencyObject)this).GetValue(TextProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(TextProperty, (object)value);
		}
	}

	public OutlinedWordmark()
	{
		Focusable = false;
	}

	protected override Size MeasureOverride(Size constraint)
	{
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		FormattedText formattedText = new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
		_outline = formattedText.BuildGeometry(new Point(Padding.Left, Padding.Top));
		((Freezable)_outline).Freeze();
		return new Size(formattedText.WidthIncludingTrailingWhitespace + Padding.Left + Padding.Right, formattedText.Height + Padding.Top + Padding.Bottom);
	}

	protected override void OnRender(DrawingContext drawingContext)
	{
		if (_outline != null)
		{
			drawingContext.DrawGeometry(Foreground, null, _outline);
		}
	}

	protected override AutomationPeer OnCreateAutomationPeer()
	{
		return new FrameworkElementAutomationPeer(this);
	}
}
