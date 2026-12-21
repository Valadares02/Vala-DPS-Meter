using System;
using System.Windows.Markup;

namespace AionDps.Gui.Resources;

[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension : MarkupExtension
{
	[ConstructorArgument("key")]
	public string Key { get; set; } = "";

	public TextExtension()
	{
	}

	public TextExtension(string key)
	{
		Key = key;
	}

	public override object ProvideValue(IServiceProvider serviceProvider)
	{
		return UiMessages.Get(Key);
	}
}
