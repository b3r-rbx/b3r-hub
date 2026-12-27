using System;
using System.Collections.Generic;
using System.Linq;

namespace B3RHub.Core;

public static class Arranger
{
	private const double MinimumLength = 0.03;

	private const double SameChord = 0.005;

	public static List<PlayEvent> Arrange(Song song, PlaySettings settings, Performance plan)
	{
		(int Low, int High) tuple = KeyMap.Range(settings.Use88Keys);
		int item = tuple.Low;
		int item2 = tuple.High;
		List<(double, double, int)> list = new List<(double, double, int)>();
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		foreach (Note note in song.Notes)
		{
			if (!song.Parts[note.Part].IsAudible)
			{
				continue;
			}
			int i = note.Pitch + settings.Transpose;
			if (i < item || i > item2)
			{
				if (!settings.FoldOutOfRange)
				{
					continue;
				}
				for (; i < item; i += 12)
				{
				}
				while (i > item2)
				{
					i -= 12;
				}
			}
			double num = Math.Max(note.End, note.Start + 0.03);
			if (dictionary.TryGetValue(i, out var value) && note.Start - list[value].Item1 < 0.005)
			{
				list[value] = (list[value].Item1, Math.Max(list[value].Item2, num), i);
				continue;
			}
			dictionary[i] = list.Count;
			list.Add((note.Start, num, i));
		}
		if (list.Count == 0)
		{
			return new List<PlayEvent>();
		}
		list = plan.Expand(list, item, item2);
		Humanizer humanizer = ((settings.Human == HumanFeel.Off) ? null : new Humanizer(settings.Human, settings.HumanSeed));
		if (humanizer != null)
		{
			list = humanizer.Apply(list, item, item2, 0.03);
			plan.Cues.AddRange(humanizer.Cues);
		}
		plan.Cues.Sort((Cue x, Cue y) => x.Time.CompareTo(y.Time));
		List<PlayEvent> list2 = new List<PlayEvent>(list.Count * 2);
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			KeyStroke? keyStroke = KeyMap.Get(list[num2].Item3);
			if (keyStroke.HasValue)
			{
				KeyStroke valueOrDefault = keyStroke.GetValueOrDefault();
				list2.Add(new PlayEvent(list[num2].Item1, EventKind.NoteOn, num2 + 1, valueOrDefault));
				list2.Add(new PlayEvent(list[num2].Item2, EventKind.NoteOff, num2 + 1, valueOrDefault));
			}
		}
		if (settings.UsePedal)
		{
			AddPedal(song, list2, plan, humanizer);
		}
		if (list2.Count > 0)
		{
			list2.Add(new PlayEvent(Math.Max(plan.Duration, list2.Max((PlayEvent e) => e.Time)), EventKind.PedalUp, 0, default));
		}
		list2.Sort((PlayEvent x, PlayEvent y) =>
		{
			int num3 = x.Time.CompareTo(y.Time);
			if (num3 != 0)
			{
				return num3;
			}
			num3 = x.Kind.CompareTo(y.Kind);
			return (num3 == 0) ? x.Key.Modifier.CompareTo(y.Key.Modifier) : num3;
		});
		return list2;
	}

	private static void AddPedal(Song song, List<PlayEvent> events, Performance plan, Humanizer? human)
	{
		HashSet<int> hashSet = (from p in song.Parts
			where p.IsAudible
			select p.Channel).ToHashSet();
		HashSet<int> hashSet2 = new HashSet<int>();
		List<(double, bool)> list = new List<(double, bool)>();
		foreach (PedalChange item in song.Pedal)
		{
			if (hashSet.Contains(item.Channel))
			{
				bool flag = hashSet2.Count > 0;
				if (item.Down)
				{
					hashSet2.Add(item.Channel);
				}
				else
				{
					hashSet2.Remove(item.Channel);
				}
				bool flag2 = hashSet2.Count > 0;
				if (flag != flag2)
				{
					list.Add((item.Time, flag2));
				}
			}
		}
		foreach (var (num, flag3) in plan.ExpandPedal(list))
		{
			events.Add(new PlayEvent(human?.Shift(num) ?? num, (!flag3) ? EventKind.PedalUp : EventKind.PedalDown, 0, default));
		}
	}

	public static int CountAudible(Song song)
	{
		return Enumerable.Count(song.Notes, (Note n) => song.Parts[n.Part].IsAudible);
	}

	public static int CountOutOfRange(Song song, bool use88, int transpose)
	{
		var (low, high) = KeyMap.Range(use88);
		return Enumerable.Count(song.Notes, (Note n) => song.Parts[n.Part].IsAudible && (n.Pitch + transpose < low || n.Pitch + transpose > high));
	}

	public static int SuggestTranspose(Song song, bool use88)
	{
		return (from t in Enumerable.Range(-12, 25)
			orderby CountOutOfRange(song, use88, t), Math.Abs(t)
			select t).First();
	}
}
