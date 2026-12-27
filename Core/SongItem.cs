using System.ComponentModel;

namespace B3RHub.Core;

public sealed class SongItem(string path, string title, bool favorite) : INotifyPropertyChanged
{
	private bool _favorite = favorite;

	private bool _current;

	public string Path { get; } = path;

	public string Title { get; } = title;

	public bool IsFavorite
	{
		get
		{
			return _favorite;
		}
		set
		{
			if (_favorite != value)
			{
				_favorite = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsFavorite"));
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Star"));
			}
		}
	}

	public bool IsCurrent
	{
		get
		{
			return _current;
		}
		set
		{
			if (_current != value)
			{
				_current = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("IsCurrent"));
			}
		}
	}

	public string Star
	{
		get
		{
			if (!_favorite)
			{
				return "☆";
			}
			return "★";
		}
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}
