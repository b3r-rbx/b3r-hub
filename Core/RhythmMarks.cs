using System;
using System.Text.Json.Serialization;

namespace B3RHub.Core;

public sealed record RhythmMarks
{
	public double Left { get; init; }

	public double Right { get; init; }

	public double[] Lanes { get; init; } = Array.Empty<double>();

	public double Y1 { get; init; }

	public double Y2 { get; init; }

	[JsonPropertyName("y_rec")]
	public double Receptor { get; init; }
}
