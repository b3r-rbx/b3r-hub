using System;

namespace B3RHub.Core;

public sealed record RhythmStatus
{
	public string Title { get; init; } = "";

	public string Mood { get; init; } = "";

	public string Hint { get; init; } = "";

	public bool Running { get; init; }

	public bool Recording { get; init; }

	public bool Focused { get; init; }

	public double? Accuracy { get; init; }

	public string AccuracyName { get; init; } = "";

	public RhythmHits Hits { get; init; } = new RhythmHits();

	public string Board { get; init; } = "";

	public string Message { get; init; } = "";

	public RhythmPlan Plan { get; init; } = new RhythmPlan();

	public double[][] KeepClear { get; init; } = Array.Empty<double[]>();

	public RhythmMarks Marks { get; init; } = new RhythmMarks();

	public RhythmSettings Settings { get; init; } = new RhythmSettings();
}
