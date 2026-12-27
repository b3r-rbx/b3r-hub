using System.Collections.Generic;

namespace B3RHub.Core;

/// <summary>Knows which notes of the plan are down at a moment, so that the overlay can light their keys.</summary>
public sealed class HeldKeys
{
	private readonly List<(double Start, double End, int Pitch)> _notes = new List<(double, double, int)>();

	public HeldKeys(IEnumerable<PlayEvent> events)
	{
		Dictionary<int, double> starts = new Dictionary<int, double>();
		foreach (PlayEvent e in events)
		{
			if (e.Kind == EventKind.NoteOn)
			{
				starts[e.NoteId] = e.Time;
			}
			else if (e.Kind == EventKind.NoteOff && starts.Remove(e.NoteId, out double start) && KeyMap.PitchOf(e.Key) is int pitch)
			{
				_notes.Add((start, e.Time, pitch));
			}
		}
	}

	public HashSet<int> Between(double from, double to)
	{
		HashSet<int> held = new HashSet<int>();
		foreach ((double start, double end, int pitch) in _notes)
		{
			if (start <= to && end > from)
			{
				held.Add(pitch);
			}
		}
		return held;
	}
}
