using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace B3RHub.Core;

public static class MidiFile
{
	private readonly record struct RawEvent(long Tick, int Order, int Track, byte Status, byte A, byte B);

	private sealed class TempoMap
	{
		private readonly List<(long Tick, double Seconds, double SecondsPerTick)> _points = new List<(long, double, double)>();

		public int TicksPerBeat { get; }

		public TempoMap(int division, List<(long Tick, int MicrosPerBeat)> tempos)
		{
			if ((division & 0x8000) != 0)
			{
				int num = 256 - (division >> 8);
				int num2 = Math.Max(1, division & 0xFF);
				_points.Add((0L, 0.0, 1.0 / (double)(num * num2)));
				return;
			}
			TicksPerBeat = division;
			_points.Add((0L, 0.0, 0.5 / (double)division));
			foreach (var item4 in tempos.OrderBy(((long Tick, int MicrosPerBeat) t) => t.Tick))
			{
				long item = item4.Tick;
				int item2 = item4.MicrosPerBeat;
				List<(long Tick, double Seconds, double SecondsPerTick)> points = _points;
				(long, double, double) tuple = points[points.Count - 1];
				double item3 = tuple.Item2 + (double)(item - tuple.Item1) * tuple.Item3;
				_points.Add((item, item3, (double)item2 / 1000000.0 / (double)division));
			}
		}

		public double ToSeconds(long tick)
		{
			int num = 0;
			int num2 = _points.Count - 1;
			while (num < num2)
			{
				int num3 = (num + num2 + 1) / 2;
				if (_points[num3].Tick <= tick)
				{
					num = num3;
				}
				else
				{
					num2 = num3 - 1;
				}
			}
			(long, double, double) tuple = _points[num];
			return tuple.Item2 + (double)(tick - tuple.Item1) * tuple.Item3;
		}
	}

	public static Song Load(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		if (array.Length < 14 || Tag(array, 0) != "MThd")
		{
			throw new InvalidDataException("This is not a MIDI file.");
		}
		int num = (int)ReadUInt32(array, 4);
		int num2 = (array[12] << 8) | array[13];
		if (num2 == 0)
		{
			throw new InvalidDataException("The MIDI file has no timing information.");
		}
		List<RawEvent> list = new List<RawEvent>();
		List<(long, int)> tempos = new List<(long, int)>();
		List<string> trackNames = new List<string>();
		List<(long, int, int)> meters = new List<(long, int, int)>();
		long num3 = 8L + (long)num;
		while (num3 + 8 <= array.Length)
		{
			string text = Tag(array, (int)num3);
			long num4 = ReadUInt32(array, (int)num3 + 4);
			int num5 = (int)num3 + 8;
			int end = (int)Math.Min(array.Length, num5 + num4);
			if (text == "MTrk")
			{
				ReadTrack(array, num5, end, list, tempos, trackNames, meters);
			}
			num3 = num5 + num4;
		}
		list.Sort((RawEvent x, RawEvent y) => (x.Tick == y.Tick) ? x.Order.CompareTo(y.Order) : x.Tick.CompareTo(y.Tick));
		return Build(path, list, new TempoMap(num2, tempos), trackNames, meters);
	}

	private static void ReadTrack(byte[] d, int p, int end, List<RawEvent> events, List<(long, int)> tempos, List<string> trackNames, List<(long, int, int)> meters)
	{
		int count = trackNames.Count;
		trackNames.Add("");
		long num = 0L;
		byte b = 0;
		int value;
		while (p < end && TryReadVar(d, ref p, end, out value) && p < end)
		{
			num += value;
			byte b2 = d[p];
			if (b2 >= 128)
			{
				p++;
			}
			else
			{
				if (b == 0)
				{
					break;
				}
				b2 = b;
			}
			if (b2 == byte.MaxValue)
			{
				if (p >= end)
				{
					break;
				}
				byte b3 = d[p++];
				if (!TryReadVar(d, ref p, end, out var value2) || p + value2 > end)
				{
					break;
				}
				if (b3 == 81 && value2 == 3)
				{
					tempos.Add((num, (d[p] << 16) | (d[p + 1] << 8) | d[p + 2]));
				}
				if (b3 == 88 && value2 >= 2 && d[p] > 0 && d[p + 1] <= 6)
				{
					meters.Add((num, d[p], 1 << (int)d[p + 1]));
				}
				if (b3 == 3 && trackNames[count].Length == 0)
				{
					trackNames[count] = ReadText(d, p, value2);
				}
				p += value2;
				if (b3 == 47)
				{
					break;
				}
			}
			else if (b2 >= 240)
			{
				if (!TryReadVar(d, ref p, end, out var value3))
				{
					break;
				}
				p += value3;
				b = 0;
			}
			else
			{
				b = b2;
				int num2 = b2 & 0xF0;
				bool flag = ((num2 == 192 || num2 == 208) ? true : false);
				int num3 = (flag ? 1 : 2);
				if (p + num3 > end)
				{
					break;
				}
				byte b4 = d[p];
				byte b5 = (byte)((num3 == 2) ? d[p + 1] : 0);
				p += num3;
				flag = ((num2 == 128 || num2 == 144 || num2 == 192) ? true : false);
				if (flag || (num2 == 176 && b4 == 64))
				{
					events.Add(new RawEvent(num, events.Count, count, b2, b4, b5));
				}
			}
		}
	}

	private static Song Build(string path, List<RawEvent> events, TempoMap tempo, List<string> trackNames, List<(long Tick, int Beats, int Unit)> meters)
	{
		List<Note> list = new List<Note>();
		List<PedalChange> list2 = new List<PedalChange>();
		Dictionary<int, Queue<(double, int)>> dictionary = new Dictionary<int, Queue<(double, int)>>();
		bool[] array = new bool[16];
		int[] array2 = new int[16];
		Dictionary<(int, int), int> dictionary2 = new Dictionary<(int, int), int>();
		List<(int, int, int)> list3 = new List<(int, int, int)>();
		double num = 0.0;
		foreach (RawEvent @event in events)
		{
			double num2 = tempo.ToSeconds(@event.Tick);
			int num3 = @event.Status & 0xF;
			int num4 = @event.Status & 0xF0;
			num = Math.Max(num, num2);
			switch (num4)
			{
			case 192:
				array2[num3] = @event.A;
				continue;
			case 176:
			{
				bool flag = @event.B >= 64;
				if (flag != array[num3])
				{
					list2.Add(new PedalChange(num2, flag, num3));
				}
				array[num3] = flag;
				continue;
			}
			}
			if (!dictionary2.TryGetValue((@event.Track, num3), out var value))
			{
				if (num4 != 144 || @event.B == 0)
				{
					continue;
				}
				value = list3.Count;
				dictionary2[(@event.Track, num3)] = value;
				list3.Add((@event.Track, num3, array2[num3]));
			}
			int key = (value << 8) | @event.A;
			if (!dictionary.TryGetValue(key, out var value2))
			{
				value2 = (dictionary[key] = new Queue<(double, int)>());
			}
			if (num4 == 144 && @event.B > 0)
			{
				value2.Enqueue((num2, @event.B));
			}
			else if (value2.Count > 0)
			{
				var (start, velocity) = value2.Dequeue();
				list.Add(new Note(start, num2, @event.A, velocity, value));
			}
		}
		foreach (var (num6, queue3) in dictionary)
		{
			foreach (var (num7, velocity2) in queue3)
			{
				list.Add(new Note(num7, Math.Max(num, num7), num6 & 0xFF, velocity2, num6 >> 8));
			}
		}
		for (int i = 0; i < 16; i++)
		{
			if (array[i])
			{
				list2.Add(new PedalChange(num, Down: false, i));
			}
		}
		list.Sort((Note x, Note y) => (x.Start == y.Start) ? x.Pitch.CompareTo(y.Pitch) : x.Start.CompareTo(y.Start));
		double duration = ((list.Count == 0) ? 0.0 : list.Max((Note n) => n.End));
		int[] counts = new int[list3.Count];
		foreach (Note item in list)
		{
			counts[item.Part]++;
		}
		List<SongPart> parts = list3.Select(((int Track, int Channel, int Program) p, int num9) => new SongPart
		{
			Number = num9 + 1,
			Name = ((trackNames[p.Track].Length > 0) ? trackNames[p.Track] : $"Track {num9 + 1}"),
			Channel = p.Channel,
			Instrument = Instruments.Name(p.Program, p.Channel),
			NoteCount = counts[num9]
		}).ToList();
		long num8;
		if (events.Count != 0)
		{
			num8 = events[events.Count - 1].Tick;
		}
		else
		{
			num8 = 0L;
		}
		long lastTick = num8;
		return new Song
		{
			Path = path,
			Parts = parts,
			Notes = list,
			Pedal = list2,
			Duration = duration,
			Bars = FindBars(tempo, meters, lastTick)
		};
	}

	private static List<double> FindBars(TempoMap tempo, List<(long Tick, int Beats, int Unit)> meters, long lastTick)
	{
		List<double> bars = new List<double>();
		if (tempo.TicksPerBeat == 0)
		{
			for (double num = 0.0; num <= tempo.ToSeconds(lastTick); num += 2.0)
			{
				if (bars.Count >= 20000)
				{
					break;
				}
				Add(num);
			}
			return bars;
		}
		List<(long, int, int)> list = meters.OrderBy(((long Tick, int Beats, int Unit) m) => m.Tick).ToList();
		long num2 = (long)tempo.TicksPerBeat * 4L;
		int num3 = 0;
		long num4 = 0L;
		int num5 = 0;
		while (num4 <= lastTick && num5 < 20000)
		{
			for (; num3 < list.Count && list[num3].Item1 <= num4; num3++)
			{
				num2 = Math.Max(1L, (long)tempo.TicksPerBeat * 4L * list[num3].Item2 / list[num3].Item3);
			}
			Add(tempo.ToSeconds(num4));
			num4 += num2;
			num5++;
		}
		return bars;
		void Add(double seconds)
		{
			if (bars.Count != 0)
			{
				List<double> list2 = bars;
				if (!(seconds - list2[list2.Count - 1] >= 1.0))
				{
					return;
				}
			}
			bars.Add(seconds);
		}
	}

	private static bool TryReadVar(byte[] d, ref int p, int end, out int value)
	{
		value = 0;
		for (int i = 0; i < 4; i++)
		{
			if (p >= end)
			{
				break;
			}
			byte b = d[p++];
			value = (value << 7) | (b & 0x7F);
			if (b < 128)
			{
				return true;
			}
		}
		return false;
	}

	private static string ReadText(byte[] d, int p, int length)
	{
		string text = Encoding.UTF8.GetString(d, p, length);
		if (text.Contains('\ufffd'))
		{
			text = Encoding.Latin1.GetString(d, p, length);
		}
		return new string(text.Where((char c) => !char.IsControl(c)).ToArray()).Trim();
	}

	private static string Tag(byte[] d, int p)
	{
		return Encoding.ASCII.GetString(d, p, 4);
	}

	private static uint ReadUInt32(byte[] d, int p)
	{
		return (uint)((d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3]);
	}
}
