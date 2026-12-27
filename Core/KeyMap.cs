using System;
using System.Collections.Generic;
using System.Linq;

namespace B3RHub.Core;

public static class KeyMap
{
	public const int Low61 = 36;

	public const int High61 = 96;

	public const int Low88 = 21;

	public const int High88 = 108;

	public const ushort SpaceScan = 57;

	private const string Layout = "1234567890qwertyuiopasdfghjklzxcvbnm";

	private static readonly Dictionary<int, KeyStroke> Map = Create();

	private static readonly Dictionary<KeyStroke, int> Pitches = Map.ToDictionary(pair => pair.Value, pair => pair.Key);

	private static readonly string[] NoteNames = new string[12]
	{
		"C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A",
		"A#", "B"
	};

	public static KeyStroke? Get(int pitch)
	{
		if (!Map.TryGetValue(pitch, out var value))
		{
			return null;
		}
		return value;
	}

	/// <summary>The note that a key plays, or null.</summary>
	public static int? PitchOf(KeyStroke key)
	{
		return Pitches.TryGetValue(key, out int pitch) ? pitch : null;
	}

	public static bool IsBlack(int pitch)
	{
		return (pitch % 12) is 1 or 3 or 6 or 8 or 10;
	}

	public static string NoteName(int pitch)
	{
		return NoteNames[pitch % 12] + (pitch / 12 - 1);
	}

	public static (int Low, int High) Range(bool use88)
	{
		if (!use88)
		{
			return (Low: 36, High: 96);
		}
		return (Low: 21, High: 108);
	}

	private static Dictionary<int, KeyStroke> Create()
	{
		Dictionary<int, KeyStroke> dictionary = new Dictionary<int, KeyStroke>();
		int num = -1;
		for (int i = 36; i <= 96; i++)
		{
			bool flag;
			switch (i % 12)
			{
			case 1:
			case 3:
			case 6:
			case 8:
			case 10:
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			bool flag2 = flag;
			if (!flag2)
			{
				num++;
			}
			dictionary[i] = new KeyStroke(Scan("1234567890qwertyuiopasdfghjklzxcvbnm"[num]), flag2 ? KeyModifier.Shift : KeyModifier.None);
		}
		int num2 = 0;
		for (int j = 21; j <= 108; j++)
		{
			if (j < 36 || j > 96)
			{
				dictionary[j] = new KeyStroke(Scan("1234567890qwertyuiopasdfghjklzxcvbnm"[num2++]), KeyModifier.Ctrl);
			}
		}
		return dictionary;
	}

	private static ushort Scan(char c)
	{
		(string, int)[] array = new (string, int)[4]
		{
			("1234567890", 2),
			("qwertyuiop", 16),
			("asdfghjkl", 30),
			("zxcvbnm", 44)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, int) tuple = array[i];
			string item = tuple.Item1;
			int item2 = tuple.Item2;
			int num = item.IndexOf(c);
			if (num >= 0)
			{
				return (ushort)(item2 + num);
			}
		}
		throw new ArgumentException($"No key for '{c}'.");
	}
}
