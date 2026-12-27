using System;

namespace B3RHub.Core;

public sealed record BladeCurve
{
	public bool SendParry { get; init; } = true;

	public bool UseRmbCamera { get; init; } = true;

	public double RmbLockDelayMsMin { get; init; } = 10.0;

	public double RmbLockDelayMsMax { get; init; } = 15.0;

	public double RmbReleaseDelayMsMin { get; init; } = 5.0;

	public double RmbReleaseDelayMsMax { get; init; } = 9.0;

	public bool NoRepeat { get; init; } = true;

	public double AngleVariationPct { get; init; } = 0.18;

	public int PreFlickStepsMin { get; init; } = 6;

	public int PreFlickStepsMax { get; init; } = 9;

	public double PreFlickDurationMsMin { get; init; } = 18.0;

	public double PreFlickDurationMsMax { get; init; } = 28.0;

	public double DelayBeforeParryMsMin { get; init; } = 6.0;

	public double DelayBeforeParryMsMax { get; init; } = 12.0;

	public double ParryHoldMsMin { get; init; } = 10.0;

	public double ParryHoldMsMax { get; init; } = 16.0;

	public double DelayBeforeSnapbackMsMin { get; init; } = 14.0;

	public double DelayBeforeSnapbackMsMax { get; init; } = 24.0;

	public double SnapbackYScale { get; init; } = 1.0;

	public int JitterPx { get; init; } = 2;

	public BladePreset[] Presets { get; init; } = Array.Empty<BladePreset>();
}
