namespace B3RHub.Core;

public sealed record RhythmPlan
{
	public double Great { get; init; }

	public double Good { get; init; }

	public double Miss { get; init; }

	public double Accuracy { get; init; } = 100.0;
}
