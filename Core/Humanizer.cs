using System;
using System.Collections.Generic;
using System.Linq;

namespace B3RHub.Core;

public sealed class Humanizer
{
	private readonly record struct Amount(double Drift, double Jitter, double Roll, double Length, double Missed, double Slips);

	private const double SameChord = 0.005;

	private const int Fingers = 10;

	private readonly Amount _amount;

	private readonly int _seed;

	private readonly double _phase1;

	private readonly double _phase2;

	private readonly HumanFeel _feel;

	public List<Cue> Cues { get; } = new List<Cue>();

	public Humanizer(HumanFeel feel, int seed)
	{
		_seed = seed;
		_feel = feel;
		_amount = feel switch
		{
			HumanFeel.Light => new Amount(0.015, 0.006, 0.004, 0.05, 0.0, 0.0), 
			HumanFeel.Natural => new Amount(0.035, 0.012, 0.008, 0.1, 0.003, 0.002), 
			HumanFeel.Sloppy => new Amount(0.06, 0.022, 0.014, 0.18, 0.015, 0.012), 
			_ => default, 
		};
		_phase1 = Chance(1, 0.0, 0) * (Math.PI * 2.0);
		_phase2 = Chance(2, 0.0, 0) * (Math.PI * 2.0);
	}

	public double Shift(double time)
	{
		return Math.Max(0.0, time + _amount.Drift * (0.6 * Math.Sin(time * (Math.PI * 2.0) / 7.0 + _phase1) + 0.4 * Math.Sin(time * (Math.PI * 2.0) / 17.0 + _phase2)));
	}

	public List<(double Start, double End, int Pitch)> Apply(List<(double Start, double End, int Pitch)> notes, int low, int high, double minimumLength)
	{
		List<(double, double, int)> list = new List<(double, double, int)>(notes.Count);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		double[] array = new double[2] { -10.0, -10.0 };
		double[] array2 = new double[2];
		double[] array3 = new double[2];
		string[] array4 = new string[2] { "", "" };
		int num4 = 0;
		while (num4 < notes.Count)
		{
			int i;
			for (i = num4 + 1; i < notes.Count && notes[i].Start - notes[num4].Start < 0.005; i++)
			{
			}
			List<(double, double, int)> range = notes.GetRange(num4, i - num4);
			range.Sort(((double Start, double End, int Pitch) x, (double Start, double End, int Pitch) y) => x.Pitch.CompareTo(y.Pitch));
			while (range.Count > 10)
			{
				range.RemoveAt(range.Count / 2);
				num3++;
			}
			double item = notes[num4].Start;
			int hand;
			for (hand = 0; hand < 2; hand++)
			{
				List<int> list2 = range.Where(((double Start, double End, int Pitch) n) => Hand(n.Pitch) == hand).Select(((double Start, double End, int Pitch) n) => n.Pitch).ToList();
				if (list2.Count != 0)
				{
					double num5 = list2.Average();
					double num6 = item - array[hand];
					double num7 = Math.Clamp((0.3 - num6) / 0.2, 0.0, 1.0);
					double num8 = ((num6 < 0.6) ? Math.Clamp((Math.Abs(num5 - array2[hand]) - 7.0) / 12.0, 0.0, 1.0) : 0.0);
					double num9 = Math.Clamp((double)(list2.Count - 3) / 2.0, 0.0, 1.0);
					array3[hand] = 0.25 + 1.5 * num7 + 1.5 * num8 + 0.5 * num9;
					ref string reference = ref array4[hand];
					string text;
					if (num8 > 0.2 && num8 >= num7)
					{
						text = " (big jump)";
					}
					else
					{
						text = ((num7 > 0.2) ? " (fast part)" : "");
					}
					reference = text;
					array[hand] = item;
					array2[hand] = num5;
				}
			}
			double num10 = Shift(item) + Spread(3, item, 0) * _amount.Jitter;
			for (int num11 = 0; num11 < range.Count; num11++)
			{
				(double, double, int) tuple = range[num11];
				double item2 = tuple.Item2;
				int item3 = tuple.Item3;
				int num12 = Hand(item3);
				if (Chance(4, item, item3) < _amount.Missed * array3[num12])
				{
					num++;
					Cues.Add(new Cue(Math.Max(0.0, num10), "Missed note: " + KeyMap.NoteName(item3) + array4[num12]));
					continue;
				}
				double num13 = Math.Max(0.0, num10 + (double)num11 * _amount.Roll * (0.5 + Chance(5, item, item3)));
				double val = (item2 - item) * (1.0 + Spread(6, item, item3) * _amount.Length);
				list.Add((num13, num13 + Math.Max(val, minimumLength), item3));
				if (Chance(7, item, item3) < _amount.Slips * array3[num12])
				{
					int num14 = item3 + ((Chance(8, item, item3) < 0.5) ? (-2) : 2);
					if (num14 >= low && num14 <= high)
					{
						num2++;
						Cues.Add(new Cue(num13, $"Slip: brushes {KeyMap.NoteName(num14)} next to {KeyMap.NoteName(item3)}{array4[num12]}"));
						list.Add((num13, num13 + 0.06, num14));
					}
				}
			}
			num4 = i;
		}
		Cues.Add(new Cue(0.0, $"Human feel {_feel}: chords up to {_amount.Jitter * 1000.0:0} ms early or late, tempo drifts up to {_amount.Drift * 1000.0:0} ms. This run has {num} missed notes and {num2} slips."));
		if (num3 > 0)
		{
			Cues.Add(new Cue(0.0, $"Ten fingers: {num3} notes left out of big chords"));
		}
		return list;
	}

	private static int Hand(int pitch)
	{
		return (pitch >= 60) ? 1 : 0;
	}

	private double Spread(int use, double time, int pitch)
	{
		return Chance(use, time, pitch) + Chance(use + 100, time, pitch) - 1.0;
	}

	private double Chance(int use, double time, int pitch)
	{
		long num = (long)(((ulong)(uint)_seed << 32) ^ (ulong)((long)(ulong)(time * 1000.0) * -7046029254386353131L)) ^ ((pitch * 1009 + use) * -4417276706812531889L);
		long num2 = (num ^ (num >>> 30)) * -4658895280553007687L;
		long num3 = (num2 ^ (num2 >>> 27)) * -7723592293110705685L;
		return (double)((ulong)(num3 ^ (num3 >>> 31)) >> 11) * 1.1102230246251565E-16;
	}
}
