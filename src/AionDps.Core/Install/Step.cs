namespace AionDps.Core.Install;

public readonly record struct Step(StepKind Kind, string Text)
{
	public override string ToString()
	{
		return Kind switch
		{
			StepKind.Ok => "  [ok]   " + Text, 
			StepKind.Skip => "  [skip] " + Text, 
			StepKind.Warn => "  [warn] " + Text, 
			StepKind.Fail => "  [FAIL] " + Text, 
			_ => "         " + Text, 
		};
	}
}
