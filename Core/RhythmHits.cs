namespace B3RHub.Core;

public sealed record RhythmHits
{
	public int Perfect { get; init; }

	public int Great { get; init; }

	public int Good { get; init; }

	public int Miss { get; init; }
}
