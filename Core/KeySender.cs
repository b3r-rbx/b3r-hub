using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace B3RHub.Core;

public sealed class KeySender
{
	private const ushort ShiftScan = 42;

	private const ushort CtrlScan = 29;

	private readonly Dictionary<ushort, int> _heldBy = new Dictionary<ushort, int>();

	private readonly List<Native.INPUT> _batch = new List<Native.INPUT>();

	private bool _pedal;

	public void Send(List<PlayEvent> events, int start, int end)
	{
		_batch.Clear();
		KeyModifier current = KeyModifier.None;
		for (int i = start; i < end; i++)
		{
			PlayEvent playEvent = events[i];
			switch (playEvent.Kind)
			{
			case EventKind.NoteOff:
			{
				if (_heldBy.TryGetValue(playEvent.Key.Scan, out var value) && value == playEvent.NoteId)
				{
					Add(playEvent.Key.Scan, up: true);
					_heldBy.Remove(playEvent.Key.Scan);
				}
				break;
			}
			case EventKind.PedalUp:
			case EventKind.PedalDown:
				SetPedal(playEvent.Kind == EventKind.PedalDown);
				break;
			case EventKind.NoteOn:
				if (_heldBy.ContainsKey(playEvent.Key.Scan))
				{
					Add(playEvent.Key.Scan, up: true);
				}
				SwitchModifier(ref current, playEvent.Key.Modifier);
				Add(playEvent.Key.Scan, up: false);
				_heldBy[playEvent.Key.Scan] = playEvent.NoteId;
				break;
			}
		}
		SwitchModifier(ref current, KeyModifier.None);
		Flush();
	}

	public void ReleaseAll()
	{
		_batch.Clear();
		foreach (ushort key in _heldBy.Keys)
		{
			Add(key, up: true);
		}
		_heldBy.Clear();
		SetPedal(down: false);
		Flush();
	}

	public void SetPedalNow(bool down)
	{
		_batch.Clear();
		SetPedal(down);
		Flush();
	}

	private void SetPedal(bool down)
	{
		if (_pedal != down)
		{
			_pedal = down;
			Add(57, !down);
		}
	}

	private void SwitchModifier(ref KeyModifier current, KeyModifier wanted)
	{
		if (current != wanted)
		{
			if (current != KeyModifier.None)
			{
				Add(ModifierScan(current), up: true);
			}
			if (wanted != KeyModifier.None)
			{
				Add(ModifierScan(wanted), up: false);
			}
			current = wanted;
		}
	}

	private static ushort ModifierScan(KeyModifier m)
	{
		if (m != KeyModifier.Shift)
		{
			return 29;
		}
		return 42;
	}

	private void Add(ushort scan, bool up)
	{
		_batch.Add(new Native.INPUT
		{
			Type = 1u,
			U = new Native.InputUnion
			{
				Keyboard = new Native.KEYBDINPUT
				{
					Scan = scan,
					Flags = (uint)(8 | (up ? 2 : 0))
				}
			}
		});
	}

	private void Flush()
	{
		if (_batch.Count != 0)
		{
			Native.SendInput((uint)_batch.Count, _batch.ToArray(), Marshal.SizeOf<Native.INPUT>());
			_batch.Clear();
		}
	}
}
