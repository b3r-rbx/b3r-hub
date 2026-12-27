using System;
using System.Collections.Generic;
using System.Linq;

namespace B3RHub.Core;

public sealed class Performance
{
	private readonly record struct Segment(double At, double From, double To, double Speed, bool Joined)
	{
		public double End => At + (To - From) / Speed;

		public double Map(double songTime)
		{
			return At + (songTime - From) / Speed;
		}
	}

	private const double SameChord = 0.005;

	private const double ShortestSong = 20.0;

	private const double PracticeLength = 3.0;

	private const double FirstTrySpeed = 0.7;

	private const double SecondTrySpeed = 0.85;

	private readonly List<Segment> _segments = new List<Segment>();

	private readonly List<(double SongTime, double At, bool Practice)> _stumbles = new List<(double, double, bool)>();

	private readonly List<(double Start, double End, int Pitch)> _warmUp = new List<(double, double, int)>();

	private readonly List<(double Time, int Bar)> _breaths = new List<(double, int)>();

	private readonly double[] _starts;

	private readonly double _breath;

	private readonly Random _random;

	public double Duration { get; private set; }

	public double WarmUpEnd { get; }

	public double SongStart { get; }

	public IEnumerable<double> StumbleTimes => from s in _stumbles
		where !s.Practice
		select s.At;

	public List<Cue> Cues { get; } = new List<Cue>();

	public Performance(Song song, PlaySettings settings)
	{
		_random = new Random(settings.HumanSeed);
		_starts = (from n in song.Notes
			where !song.Parts[n.Part].IsDrums
			select n.Start).ToArray();
		_breath = settings.Human switch
		{
			HumanFeel.Light => 0.05, 
			HumanFeel.Natural => 0.11, 
			HumanFeel.Sloppy => 0.18, 
			_ => 0.0, 
		};
		if (_breath > 0.0)
		{
			FindBreaths(song);
		}
		double num = 0.0;
		if (settings.WarmUp)
		{
			num = AddWarmUp(song, settings.Transpose) + Between(1.2, 2.2);
		}
		WarmUpEnd = num;
		if (settings.Practice && song.Duration > 20.0)
		{
			num = AddPractice(song, num);
		}
		SongStart = num;
		Duration = AddSong(song, num, settings.Fumble && song.Duration > 20.0);
	}

	private double AddPractice(Song song, double at)
	{
		IReadOnlyList<double> bars = song.Bars;
		List<(int, int, double)> list = new List<(int, int, double)>();
		for (int i = 0; i < bars.Count * 3 / 4; i++)
		{
			int j;
			for (j = i + 1; j < bars.Count && bars[j] - bars[i] < 3.0; j++)
			{
			}
			if (j >= bars.Count)
			{
				break;
			}
			double num = NotesPerSecond(bars[i], bars[j]);
			if (bars[j] - bars[i] > 6.0)
			{
				num *= 0.5;
			}
			if (num > 0.0)
			{
				list.Add((i, j, num));
			}
		}
		if (list.Count == 0)
		{
			return at;
		}
		List<(int, int, double)> list2 = list.OrderByDescending(((int Start, int End, double Busy) s) => s.Busy).Take(3).ToList();
		(int, int, double) tuple = list2[_random.Next(list2.Count)];
		double num2 = bars[tuple.Item1];
		double num3 = bars[tuple.Item2];
		string value = ((tuple.Item2 - tuple.Item1 == 1) ? $"bar {tuple.Item2}" : $"bars {tuple.Item1 + 1} to {tuple.Item2}");
		double num4 = FirstNoteFrom(num2 + (num3 - num2) * 0.55);
		if (num4 < num3)
		{
			Cues.Add(new Cue(at, $"Practice: tries {value}, one of the busiest spots, at {70.0:0}% speed"));
			at = Add(at, num2, num4, 0.7, joined: false);
			_stumbles.Add((num4, at, true));
			at += Between(0.6, 1.0);
		}
		Cues.Add(new Cue(at, $"Practice: plays {value} through at {85.0:0}% speed"));
		at = Add(at, num2, num3, 0.85, joined: false) + Between(1.0, 1.5);
		Cues.Add(new Cue(at, "Practice done: now the whole song"));
		return at;
	}

	private double AddSong(Song song, double at, bool stumble)
	{
		double num = 0.0;
		bool joined = false;
		if (stumble)
		{
			IReadOnlyList<double> bars = song.Bars;
			int num2 = 2;
			int num3 = bars.Count - 3;
			int num4 = Math.Clamp((int)Math.Round(song.Duration / 60.0), 1, 6);
			for (int i = 0; i < num4; i++)
			{
				if (num3 <= num2)
				{
					break;
				}
				int num5 = num2;
				double num6 = -1.0;
				for (int j = 0; j < 3; j++)
				{
					int num7 = num2 + (int)((double)(num3 - num2) * ((double)i + _random.NextDouble()) / (double)num4);
					double num8 = NotesPerSecond(bars[num7], bars[num7 + 1]);
					if (num8 > num6)
					{
						num6 = num8;
						num5 = num7;
					}
				}
				double num9 = Between(0.6, 1.3);
				double num10 = bars[num5];
				double num11 = bars[num5 + 1];
				if (!(num10 <= num))
				{
					double num12 = FirstNoteFrom((num10 + num11) / 2.0);
					if (!(num12 >= num11))
					{
						at = AddWithBreaths(at, num, num12, joined);
						_stumbles.Add((num12, at, false));
						Cues.Add(new Cue(at, $"Fumble: stops in bar {num5 + 1} for {num9:0.0} s"));
						Cues.Add(new Cue(at + num9, $"Fumble: plays bar {num5 + 1} again, a little slower"));
						at = Add(at + num9, num10, num11, 0.92, joined: false);
						num = num11;
						joined = true;
					}
				}
			}
		}
		return AddWithBreaths(at, num, song.Duration + 0.01, joined);
	}

	private double AddWithBreaths(double at, double from, double to, bool joined)
	{
		foreach (var (num, num2) in _breaths)
		{
			if (!(num <= from))
			{
				if (num >= to)
				{
					break;
				}
				at = Add(at, from, num, 1.0, joined);
				double num3 = _breath * Between(0.6, 1.4);
				Cues.Add(new Cue(at, $"Breath: {num3 * 1000.0:0} ms before bar {num2 + 1}"));
				at += num3;
				from = num;
				joined = true;
			}
		}
		return Add(at, from, to, 1.0, joined);
	}

	private void FindBreaths(Song song)
	{
		List<double> list = (from g in _starts.Zip(_starts.Skip(1), (double x, double y) => y - x)
			where g > 0.02
			orderby g
			select g).ToList();
		if (list.Count == 0)
		{
			return;
		}
		double num = list[list.Count / 2];
		int num2 = 0;
		for (int num3 = 1; num3 < song.Bars.Count; num3++)
		{
			num2++;
			int num4 = FirstIndexFrom(song.Bars[num3]);
			if (num4 == 0)
			{
				num2 = 0;
				continue;
			}
			if (num4 < _starts.Length)
			{
				double num5 = _starts[num4] - _starts[num4 - 1];
				if ((num2 >= 2 && num5 > 0.25 && num5 >= num * 1.8) || num2 >= 4)
				{
					_breaths.Add((song.Bars[num3], num3));
					num2 = 0;
				}
				continue;
			}
			break;
		}
	}

	private int FirstIndexFrom(double time)
	{
		int num = 0;
		int num2 = _starts.Length;
		while (num < num2)
		{
			int num3 = (num + num2) / 2;
			if (_starts[num3] < time)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3;
			}
		}
		return num;
	}

	private double FirstNoteFrom(double time)
	{
		int num = FirstIndexFrom(time);
		if (num >= _starts.Length)
		{
			return double.MaxValue;
		}
		return _starts[num];
	}

	private double NotesPerSecond(double from, double to)
	{
		return (double)(FirstIndexFrom(to) - FirstIndexFrom(from)) / Math.Max(to - from, 0.1);
	}

	private double Add(double at, double from, double to, double speed, bool joined)
	{
		Segment item = new Segment(at, from, to, speed, joined);
		_segments.Add(item);
		return item.End;
	}

	private double AddWarmUp(Song song, int transpose)
	{
		(int Key, bool Minor) tuple = FindKey(song);
		int item = tuple.Key;
		bool item2 = tuple.Minor;
		int tonic = 55 + ((item + transpose - 7) % 12 + 12) % 12;
		int num = (item2 ? 3 : 4);
		int[] array = ((!item2) ? new int[8] { 0, 2, 4, 5, 7, 9, 11, 12 } : new int[8] { 0, 2, 3, 5, 7, 8, 10, 12 });
		int[][] array2 = new int[4][]
		{
			new int[4] { 0, num, 7, 12 },
			new int[4]
			{
				5,
				5 + num,
				12,
				17
			},
			new int[4] { 7, 11, 14, 19 },
			new int[4] { 0, num, 7, 12 }
		};
		double num2 = 0.0;
		string text = KeyMap.NoteName(tonic);
		string text2 = text.Substring(0, text.Length - 1) + " " + (item2 ? "minor" : "major");
		int num3 = _random.Next(3);
		string[] array3 = new string[3] { "scale", "broken chords", "plain chords" };
		Cues.Add(new Cue(0.0, "Warm-up: " + array3[num3] + " in " + text2));
		switch (num3)
		{
		case 0:
		{
			foreach (int item3 in array.Concat(array.Reverse().Skip(1)))
			{
				Play(item3, num2, 0.2);
				num2 += 0.2;
			}
			num2 += 0.2;
			int[] array6 = array2[0];
			foreach (int step in array6)
			{
				Play(step, num2, 1.2);
			}
			return num2 + 1.2;
		}
		case 1:
		{
			int[][] array4 = array2;
			foreach (int[] array5 in array4)
			{
				for (int j = 0; j < array5.Length; j++)
				{
					Play(array5[j], num2 + (double)j * 0.2, 1.0 - (double)j * 0.2);
				}
				num2++;
			}
			return num2 + 0.4;
		}
		default:
		{
			int[][] array4 = array2;
			for (int i = 0; i < array4.Length; i++)
			{
				foreach (int item4 in array4[i].Take(3))
				{
					Play(item4, num2, 0.85);
				}
				num2 += 0.95;
			}
			return num2;
		}
		}
		void Play(int num4, double start, double length)
		{
			_warmUp.Add((start, start + length, tonic + num4));
		}
	}

	private static (int Key, bool Minor) FindKey(Song song)
	{
		double[] weight = new double[12];
		foreach (Note note in song.Notes)
		{
			if (!song.Parts[note.Part].IsDrums)
			{
				weight[note.Pitch % 12] += Math.Min(note.End - note.Start, 2.0) + 0.05;
			}
		}
		(double, int, bool) tuple = (double.MinValue, 0, false);
		int key;
		for (key = 0; key < 12; key++)
		{
			bool[] array = new bool[2] { false, true };
			foreach (bool flag in array)
			{
				double num = ((!flag) ? new int[7] { 0, 2, 4, 5, 7, 9, 11 } : new int[7] { 0, 2, 3, 5, 7, 8, 10 }).Sum((int step) => At(step)) + 0.6 * At(0) + 0.3 * At(flag ? 3 : 4) + 0.3 * At(7);
				if (num > tuple.Item1)
				{
					tuple = (num, key, flag);
				}
			}
		}
		return (Key: tuple.Item2, Minor: tuple.Item3);
		double At(int step)
		{
			return weight[(key + step) % 12];
		}
	}

	private double Between(double low, double high)
	{
		return low + _random.NextDouble() * (high - low);
	}

	public List<(double Start, double End, int Pitch)> Expand(List<(double Start, double End, int Pitch)> notes, int low, int high)
	{
		List<(double, double, int)> list = new List<(double, double, int)>(notes.Count + 64);
		list.AddRange(_warmUp);
		for (int i = 0; i < _segments.Count; i++)
		{
			Segment segment = _segments[i];
			bool flag = StopsAfter(i);
			foreach (var note in notes)
			{
				if (!(note.Start < segment.From))
				{
					if (note.Start >= segment.To)
					{
						break;
					}
					double num = segment.Map(note.End);
					if (flag)
					{
						num = Math.Min(num, segment.End + 0.1);
					}
					list.Add((segment.Map(note.Start), num, note.Pitch));
				}
			}
		}
		foreach (var stumble in _stumbles)
		{
			double songTime = stumble.SongTime;
			double item = stumble.At;
			bool item2 = stumble.Practice;
			List<int> list2 = (from n in notes
				where Math.Abs(n.Start - songTime) < 0.005
				select n.Pitch).ToList();
			if (list2.Count == 0)
			{
				continue;
			}
			int num2 = list2.Max();
			int num3 = ((num2 + 2 <= high) ? (num2 + 2) : Math.Max(low, num2 - 2));
			Cues.Add(new Cue(item, $"{(item2 ? "Practice" : "Fumble")}: hits {KeyMap.NoteName(num3)} instead of {KeyMap.NoteName(num2)}"));
			foreach (int item3 in list2)
			{
				list.Add((item, item + 0.25, (item3 == num2) ? num3 : item3));
			}
		}
		list.Sort(((double Start, double End, int Pitch) x, (double Start, double End, int Pitch) y) => (x.Start == y.Start) ? x.Pitch.CompareTo(y.Pitch) : x.Start.CompareTo(y.Start));
		return list;
	}

	public List<(double Time, bool Down)> ExpandPedal(List<(double Time, bool Down)> changes)
	{
		List<(double, bool)> list = new List<(double, bool)>();
		for (int i = 0; i < _segments.Count; i++)
		{
			Segment s = _segments[i];
			if (!s.Joined && changes.LastOrDefault(((double Time, bool Down) c) => c.Time < s.From).Down)
			{
				list.Add((s.At, true));
			}
			foreach (var (num, item) in changes)
			{
				if (num >= s.From && num < s.To)
				{
					list.Add((s.Map(num), item));
				}
			}
			if (StopsAfter(i))
			{
				list.Add((s.End, false));
			}
		}
		return list;
	}

	public double ToSong(double time)
	{
		for (int num = _segments.Count - 1; num >= 0; num--)
		{
			if (time >= _segments[num].At)
			{
				Segment segment = _segments[num];
				return Math.Min(segment.To, segment.From + (time - segment.At) * segment.Speed);
			}
		}
		return 0.0;
	}

	public double ToPerformance(double songTime)
	{
		for (int num = _segments.Count - 1; num >= 0; num--)
		{
			if (songTime >= _segments[num].From)
			{
				return Math.Min(_segments[num].End, _segments[num].Map(songTime));
			}
		}
		return 0.0;
	}

	private bool StopsAfter(int i)
	{
		if (i + 1 < _segments.Count)
		{
			return !_segments[i + 1].Joined;
		}
		return false;
	}
}
