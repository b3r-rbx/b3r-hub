namespace B3RHub.Core;

public sealed record RhythmSettings
{
	public double GreatPercent { get; init; }

	public double GoodPercent { get; init; }

	public double MissPercent { get; init; }

	public double TargetAccuracy { get; init; }

	public double TimingOffsetMs { get; init; }

	public bool AutoTiming { get; init; }

	public bool StarPower { get; init; }

	public bool Vibrato { get; init; }

	public bool ShowOverlay { get; init; }

	public bool RequireRobloxFocus { get; init; } = true;
}
