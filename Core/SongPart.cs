using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace B3RHub.Core;

public sealed class SongPart : INotifyPropertyChanged
{
	public const int DrumChannel = 9;

	private bool _muted;

	private bool _soloed;

	private bool _audible = true;

	public required int Number { get; init; }

	public required string Name { get; init; }

	public required int Channel { get; init; }

	public required string Instrument { get; init; }

	public required int NoteCount { get; init; }

	public bool IsDrums => Channel == 9;

	public string ChannelText => $"Ch {Channel + 1}";

	public bool IsMuted
	{
		get
		{
			return _muted;
		}
		set
		{
			Set(ref _muted, value, "IsMuted");
		}
	}

	public bool IsSoloed
	{
		get
		{
			return _soloed;
		}
		set
		{
			Set(ref _soloed, value, "IsSoloed");
		}
	}

	public bool IsAudible
	{
		get
		{
			return _audible;
		}
		private set
		{
			Set(ref _audible, value, "IsAudible");
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	public static void UpdateAudible(IReadOnlyList<SongPart> parts)
	{
		bool flag = parts.Any((SongPart p) => p.IsSoloed);
		foreach (SongPart part in parts)
		{
			part.IsAudible = (flag ? part.IsSoloed : (!part.IsMuted));
		}
	}

	private void Set(ref bool field, bool value, string name)
	{
		if (field != value)
		{
			field = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}
	}
}
