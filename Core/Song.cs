using System.Collections.Generic;

namespace B3RHub.Core;

public sealed class Song
{
	public required string Path { get; init; }

	public required IReadOnlyList<SongPart> Parts { get; init; }

	public required IReadOnlyList<Note> Notes { get; init; }

	public required IReadOnlyList<PedalChange> Pedal { get; init; }

	public required double Duration { get; init; }

	public required IReadOnlyList<double> Bars { get; init; }
}
