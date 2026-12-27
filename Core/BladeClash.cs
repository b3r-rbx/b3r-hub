namespace B3RHub.Core;

public sealed record BladeClash
{
	public double IntervalMinMs { get; init; } = 45.0;

	public double IntervalMaxMs { get; init; } = 75.0;

	public double HoldMinMs { get; init; } = 10.0;

	public double HoldMaxMs { get; init; } = 18.0;
}
