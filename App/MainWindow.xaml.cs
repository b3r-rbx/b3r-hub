using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using B3RHub.Core;
using Microsoft.Win32;

namespace B3RHub;

public partial class MainWindow : Window
{
	private readonly BladeMacro _blade = new BladeMacro();

	private const int HotMarks = 6;

	private const int HotRecord = 7;

	private static readonly (int Id, uint Key, string Name)[] RhythmHotkeys = new (int, uint, string)[2]
	{
		(6, 116u, "F5"),
		(7, 118u, "F7")
	};

	private readonly RhythmEngine _rhythm = new RhythmEngine();

	private readonly MarksWindow _marks;

	private RhythmStatus? _rhythmStatus;

	private const int HotPlay = 1;

	private const int HotBack = 2;

	private const int HotForward = 3;

	private const int HotStop = 4;

	private const int HotOverlay = 5;

	private static readonly (int Id, uint Key, string Name)[] Hotkeys = new (int, uint, string)[5]
	{
		(1, 112u, "F1"),
		(2, 113u, "F2"),
		(3, 114u, "F3"),
		(4, 115u, "F4"),
		(5, 117u, "F6")
	};

	private readonly Settings _settings = Settings.Load();

	private readonly Player _player = new Player();

	private readonly DispatcherTimer _clock = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(100L)
	};

	private readonly TargetWindow _front = new TargetWindow();

	private readonly OverlayWindow _overlay;

	private List<SongItem> _songs = new List<SongItem>();

	private SongItem? _current;

	private Song? _song;

	private int _transpose;

	private int _humanSeed = Random.Shared.Next();

	private bool _continuing;

	private Performance? _plan;

	private HeldKeys _held = new HeldKeys(new List<PlayEvent>());

	private int _nextCue;

	private double _lastPosition;

	private (Song, int, HumanFeel, bool, bool, bool) _planFor;

	private bool _loading;

	private long _saveAt;

	private bool _updatingSlider;

	private nint _handle;

	private bool _overlayOn = true;

	private bool _pinned = true;

	private bool _dialogOpen;

	private bool _quitting;

	private bool _robloxOpen;

	private long _robloxCheckedAt = long.MinValue;

	internal AppPage Page => _settings.Page;

	internal bool RhythmMode => Page == AppPage.Rhythm;

	internal ObservableCollection<string> LogLines { get; } = new ObservableCollection<string>();

	internal HumanFeel Human => _settings.Human;

	internal bool Compact
	{
		get
		{
			return _settings.Compact;
		}
		set
		{
			_settings.Compact = value;
			_settings.Save();
		}
	}

	/// <summary>How solid the overlay's panel is, in percent.</summary>
	internal double PanelOpacity
	{
		get
		{
			return Math.Clamp(_settings.PanelOpacity, 70.0, 100.0);
		}
		set
		{
			_settings.PanelOpacity = value;
			_saveAt = Environment.TickCount64 + 1000;
		}
	}

	internal (bool WarmUp, bool Fumble, bool Practice) Act => (WarmUp: _settings.WarmUp, Fumble: _settings.Fumble, Practice: _settings.Practice);

	private void ConnectBlade()
	{
		_blade.Logged += (string text) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				AddLog(text);
			}));
		};
		_blade.PausePressed += () =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (!_quitting && Page == AppPage.Blade)
				{
					SwitchBlade();
				}
			}));
		};
	}

	private void OpenBlade()
	{
		BladeConfig bladeConfig = LoadBlade();
		if ((object)bladeConfig != null)
		{
			_blade.Listen(bladeConfig);
		}
		UpdateBlade();
	}

	private BladeConfig? LoadBlade()
	{
		try
		{
			BladeConfig bladeConfig = BladeConfig.Load();
			_overlay.ShowBladeConfig(bladeConfig);
			return bladeConfig;
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
			_overlay.ShowBladeMessage("The settings can't be used: " + ex.Message);
		}
		return null;
	}

	internal void ToggleBlade()
	{
		if (!_blade.IsOn && !TargetWindow.FocusRoblox())
		{
			_overlay.ShowBladeMessage("Open Roblox first, then press Start.");
		}
		else
		{
			SwitchBlade();
		}
	}

	private void SwitchBlade()
	{
		if (_blade.IsOn)
		{
			StopBlade();
		}
		else
		{
			BladeConfig bladeConfig = LoadBlade();
			if ((object)bladeConfig != null)
			{
				_overlay.ShowBladeMessage("");
				_blade.Start(bladeConfig);
				AddLog("Blade Ball macro on");
			}
		}
		UpdateBlade();
	}

	private void StopBlade()
	{
		if (_blade.IsOn)
		{
			AddLog("Blade Ball macro off");
		}
		_blade.Stop();
		UpdateBlade();
	}

	private void UpdateBlade()
	{
		_overlay.ShowBlade(_blade.IsOn, _front.CanReceiveKeys(robloxOnly: true));
	}

	/// <summary>Saves a change to the Blade Ball settings and uses it at once.</summary>
	internal void ChangeBlade(Action<JsonObject> edit)
	{
		try
		{
			BladeConfig.Change(edit);
		}
		catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or InvalidOperationException)
		{
			_overlay.ShowBladeMessage("Couldn't save the settings: " + ex.Message);
			return;
		}
		_overlay.ShowBladeMessage("");
		BladeConfig? config = LoadBlade();
		if (config != null && Page == AppPage.Blade)
		{
			_blade.Listen(config);
		}
	}

	internal void EditBlade()
	{
		try
		{
			BladeConfig.CreateFile();
			Process.Start(new ProcessStartInfo("notepad.exe")
			{
				ArgumentList = { BladeConfig.FilePath }
			})?.Dispose();
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is Win32Exception) ? true : false)
		{
			_overlay.ShowBladeMessage("Couldn't open the settings: " + ex.Message);
		}
	}

	private void ConnectRhythm()
	{
		_rhythm.StatusChanged += (RhythmStatus status) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (!_quitting)
				{
					_rhythmStatus = status;
					_overlay.ShowRhythm(status);
					_marks.Update(RhythmMode ? status : null);
				}
			}));
		};
		_rhythm.HeldChanged += (bool[] held) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (!_quitting)
				{
					_marks.ShowHeld(held);
					_overlay.ShowHeld(held);
				}
			}));
		};
		_rhythm.Logged += (string text) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				AddLog(text);
			}));
		};
		_rhythm.Stopped += (string problem) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (!_quitting)
				{
					_rhythmStatus = null;
					_marks.Update(null);
					if (problem.Length == 0)
					{
						problem = "The rhythm engine closed. Press Start to open it again.";
					}
					AddLog(problem);
					_overlay.ShowRhythmStopped(problem);
				}
			}));
		};
	}

	internal void SetPage(AppPage page)
	{
		AppPage page2 = Page;
		if (page != page2)
		{
			if (page2 == AppPage.Piano)
			{
				_player.Pause();
			}
			if (page2 == AppPage.Rhythm)
			{
				_rhythm.Send("stop");
				UseRhythmHotkeys(on: false);
			}
			if (page2 == AppPage.Blade)
			{
				StopBlade();
				_blade.Close();
			}
			_settings.Page = page;
			_settings.Save();
			_marks.Update(RhythmMode ? _rhythmStatus : null);
			_overlay.ShowLayout();
			if (RhythmMode)
			{
				UseRhythmHotkeys(on: true);
			}
			OpenPage();
		}
	}

	private void OpenPage()
	{
		if (RhythmMode)
		{
			StartEngine();
		}
		else if (Page == AppPage.Blade)
		{
			OpenBlade();
		}
	}

	private void StartEngine()
	{
		Task.Run((Action)_rhythm.Start);
	}

	private void UseRhythmHotkeys(bool on)
	{
		(int, uint, string)[] rhythmHotkeys = RhythmHotkeys;
		for (int i = 0; i < rhythmHotkeys.Length; i++)
		{
			var (id, key, text) = rhythmHotkeys[i];
			if (!on)
			{
				Native.UnregisterHotKey(_handle, id);
			}
			else if (!Native.RegisterHotKey(_handle, id, 16384u, key))
			{
				AddLog("Another app is using " + text + ", so it does nothing here.");
			}
		}
	}

	internal async void ToggleRhythm()
	{
		RhythmStatus rhythmStatus = _rhythmStatus;
		if ((object)rhythmStatus != null && rhythmStatus.Running)
		{
			_rhythm.Send("stop");
			return;
		}
		if ((_rhythmStatus?.Settings.RequireRobloxFocus ?? true) && !TargetWindow.FocusRoblox())
		{
			_overlay.ShowRhythmMessage("Open Roblox first, then press Start.");
			return;
		}
		await Task.Run((Action)_rhythm.Start);
		if (RhythmMode)
		{
			_rhythm.Send("start");
		}
	}

	internal void RecordRhythm()
	{
		_rhythm.Send("record");
	}

	internal void ChangeRhythm(Dictionary<string, object> changes)
	{
		_rhythm.Change(changes);
	}

	private void ToggleMarks()
	{
		RhythmStatus rhythmStatus = _rhythmStatus;
		if ((object)rhythmStatus != null)
		{
			ChangeRhythm(new Dictionary<string, object> { ["show_overlay"] = !rhythmStatus.Settings.ShowOverlay });
		}
	}

	internal void OpenRhythmFiles()
	{
		try
		{
			Directory.CreateDirectory(RhythmEngine.DataFolder);
			Process.Start(new ProcessStartInfo(RhythmEngine.DataFolder)
			{
				UseShellExecute = true
			})?.Dispose();
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception) ? true : false)
		{
			_overlay.ShowRhythmMessage("Couldn't open the folder: " + ex.Message);
		}
	}

	public MainWindow()
	{
		InitializeComponent();
		Use88.IsChecked = _settings.Use88Keys;
		FoldNotes.IsChecked = _settings.FoldOutOfRange;
		UsePedal.IsChecked = _settings.UsePedal;
		SkipDrums.IsChecked = _settings.SkipDrums;
		AutoNext.IsChecked = _settings.AutoNext;
		Shuffle.IsChecked = _settings.Shuffle;
		RobloxOnly.IsChecked = _settings.RobloxOnly;
		OnTop.IsChecked = _settings.AlwaysOnTop;
		CheckUpdates.IsChecked = _settings.CheckUpdates;
		Topmost = _settings.AlwaysOnTop;
		Overlay.IsChecked = true;
		_overlay = new OverlayWindow(this, _settings.OverlayLeft, _settings.OverlayTop);
		_overlay.ShowSong("No song selected", null);
		_marks = new MarksWindow();
		ConnectRhythm();
		ConnectBlade();
		_overlay.Moved += () =>
		{
			_settings.OverlayLeft = _overlay.Left;
			_settings.OverlayTop = _overlay.Top;
			_settings.Save();
		};
		_player.RobloxOnly = _settings.RobloxOnly;
		_player.Finished += () =>
		{
			Dispatcher.BeginInvoke(new Action(OnFinished));
		};
		_player.Paused += (PauseReason reason) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				WriteLog((reason == PauseReason.LostFocus) ? "Paused: another window is active" : "Paused");
				if (reason == PauseReason.LostFocus)
				{
					StatusText.Text = (_settings.RobloxOnly ? "Paused because Roblox isn't the active window. Go back to it and press F1." : "Paused. Click the window you want to play into, then press F1.");
				}
				UpdateClock();
			}));
		};
		_clock.Tick += (object? _, EventArgs _) =>
		{
			UpdateClock();
			UpdateOverlayVisibility();
			if (Page == AppPage.Blade)
			{
				UpdateBlade();
			}
			if (_saveAt != 0L && Environment.TickCount64 >= _saveAt)
			{
				_saveAt = 0L;
				_settings.Save();
			}
		};
		_clock.Start();
		LoadLibrary();
	}

	private void LoadLibrary()
	{
		if (string.IsNullOrEmpty(_settings.SongFolder) || !Directory.Exists(_settings.SongFolder))
		{
			StatusText.Text = "Choose the folder that has your .mid files to begin.";
			ApplyFilter();
			return;
		}
		try
		{
			_songs = SongLibrary.Scan(_settings.SongFolder, _settings.Favorites);
			StatusText.Text = $"{_songs.Count} songs in {_settings.SongFolder}";
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			_songs = new List<SongItem>();
			StatusText.Text = "Couldn't read that folder: " + ex.Message;
		}
		MarkCurrent();
		ApplyFilter();
	}

	private void MarkCurrent()
	{
		foreach (SongItem song in _songs)
		{
			song.IsCurrent = song.Path == _current?.Path;
		}
	}

	internal void SetFilter(string text, bool favorites)
	{
		FavoritesOnly.IsChecked = favorites;
		if (SearchBox.Text != text)
		{
			SearchBox.Text = text;
		}
		else
		{
			ApplyFilter();
		}
	}

	internal void ChooseSong(SongItem item, bool play)
	{
		play |= _player.IsPlaying;
		if (LoadSong(item))
		{
			SongList.SelectedItem = item;
			if (play)
			{
				StartPlaying();
			}
		}
	}

	private void ApplyFilter()
	{
		string[] words = SearchBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		bool favorites = FavoritesOnly.IsChecked == true;
		List<SongItem> list = (from s in _songs
			where !favorites || s.IsFavorite
			where words.All((string w) => s.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase))
			select s).ToList();
		SongList.ItemsSource = list;
		_overlay.ShowSongs(list, SearchBox.Text, favorites, _songs.Count == 0);
		SongList.SelectedItem = SongList.Items.Cast<SongItem>().FirstOrDefault((SongItem s) => s.Path == _current?.Path);
	}

	private bool LoadSong(SongItem item, bool continuing = false)
	{
		try
		{
			Song song = MidiFile.Load(item.Path);
			if (song.Notes.Count == 0)
			{
				throw new InvalidDataException("The file has no notes.");
			}
			_song = song;
			_current = item;
			_continuing = continuing;
			MarkCurrent();
			ApplySetup(song, _settings.Songs.GetValueOrDefault(item.Path));
			TrackList.ItemsSource = song.Parts;
			_overlay.ShowSong(item.Title, song.Parts);
			NowPlaying.Text = item.Title;
			Rearrange(keepPosition: false);
			StatusText.Text = "Ready. Open the piano in Roblox, then press F1.";
			return true;
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is OverflowException) ? true : false)
		{
			StatusText.Text = "Couldn't open \"" + item.Title + "\": " + ex.Message;
			return false;
		}
	}

	private void ApplySetup(Song song, SongSetup? setup)
	{
		foreach (SongPart part in song.Parts)
		{
			part.IsMuted = setup?.Muted?.Contains(part.Number) ?? (part.IsDrums && _settings.SkipDrums);
			part.IsSoloed = setup?.Soloed?.Contains(part.Number) == true;
		}
		_transpose = Math.Clamp(setup?.Transpose ?? 0, -24, 24);
		_loading = true;
		SpeedSlider.Value = setup?.Speed ?? 1.0;
		_loading = false;
	}

	private void RememberSong()
	{
		if (!_loading && _song != null && _current != null)
		{
			bool flag = _song.Parts.All((SongPart p) => !p.IsSoloed && p.IsMuted == (p.IsDrums && _settings.SkipDrums));
			SongSetup songSetup = new SongSetup
			{
				Transpose = _transpose,
				Speed = Math.Round(SpeedSlider.Value, 2),
				Muted = (flag ? null : (from p in _song.Parts
					where p.IsMuted
					select p.Number).ToList()),
				Soloed = (flag ? null : (from p in _song.Parts
					where p.IsSoloed
					select p.Number).ToList())
			};
			if (flag && songSetup.Transpose == 0 && songSetup.Speed == 1.0)
			{
				_settings.Songs.Remove(_current.Path);
			}
			else
			{
				_settings.Songs[_current.Path] = songSetup;
			}
			_saveAt = Environment.TickCount64 + 1000;
		}
	}

	internal void ResetSong()
	{
		if (_song != null)
		{
			ApplySetup(_song, null);
			Rearrange(keepPosition: true);
			RememberSong();
			WriteLog("Song setup reset");
		}
	}

	private void Rearrange(bool keepPosition)
	{
		TransposeText.Text = _transpose.ToString("+0;-0;0");
		if (_song != null)
		{
			SongPart.UpdateAudible(_song.Parts);
			PlaySettings playSettings = new PlaySettings
			{
				Use88Keys = _settings.Use88Keys,
				FoldOutOfRange = _settings.FoldOutOfRange,
				UsePedal = _settings.UsePedal,
				Transpose = _transpose,
				Human = _settings.Human,
				HumanSeed = _humanSeed,
				WarmUp = (_settings.WarmUp && !_continuing),
				Fumble = _settings.Fumble,
				Practice = _settings.Practice
			};
			Performance plan = _plan;
			(Song, int, HumanFeel, bool, bool, bool) tuple = (_song, _humanSeed, playSettings.Human, playSettings.WarmUp, playSettings.Fumble, playSettings.Practice);
			int num;
			if (plan != null)
			{
				(Song, int, HumanFeel, bool, bool, bool) tuple2 = tuple;
				Song item = tuple2.Item1;
				int item2 = tuple2.Item2;
				HumanFeel item3 = tuple2.Item3;
				bool item4 = tuple2.Item4;
				bool item5 = tuple2.Item5;
				bool item6 = tuple2.Item6;
				(Song, int, HumanFeel, bool, bool, bool) planFor = _planFor;
				Song item7 = planFor.Item1;
				int item8 = planFor.Item2;
				HumanFeel item9 = planFor.Item3;
				bool item10 = planFor.Item4;
				bool item11 = planFor.Item5;
				bool item12 = planFor.Item6;
				num = ((item == item7 && item2 == item8 && item3 == item9 && item4 == item10 && item5 == item11 && item6 == item12) ? 1 : 0);
			}
			else
			{
				num = 0;
			}
			bool flag = (byte)num != 0;
			Performance performance = new Performance(_song, playSettings);
			List<PlayEvent> events = Arranger.Arrange(_song, playSettings, performance);
			double? position = null;
			if (keepPosition)
			{
				double position2 = _player.Position;
				position = ((flag || plan == null || position2 == 0.0) ? position2 : performance.ToPerformance(plan.ToSong(position2)));
			}
			_plan = performance;
			_planFor = tuple;
			_held = new HeldKeys(events);
			_player.SetEvents(events, performance.Duration, position);
			FindNextCue(position.GetValueOrDefault());
			_overlay.ShowPlan(performance);
			_updatingSlider = true;
			SeekSlider.Maximum = Math.Max(performance.Duration, 0.1);
			_updatingSlider = false;
			int num2 = Arranger.CountOutOfRange(_song, _settings.Use88Keys, _transpose);
			string text = (_settings.Use88Keys ? "88" : "61");
			int num3 = Arranger.CountAudible(_song);
			TextBlock rangeText = RangeText;
			string text2;
			if (num3 != 0)
			{
				text2 = ((num2 == 0) ? ("Every note fits on " + text + " keys.") : $"{100.0 * (double)num2 / (double)num3:0.0}% of notes don't fit on {text} keys.");
			}
			else
			{
				text2 = "All tracks are muted.";
			}
			rangeText.Text = text2;
			UpdateClock();
		}
	}

	private void SongList_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (SongList.SelectedItem is SongItem { Path: var path } songItem && path != _current?.Path)
		{
			LoadSong(songItem);
		}
	}

	private void SongList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource is FrameworkElement { DataContext: SongItem dataContext } && dataContext == SongList.SelectedItem && !_player.IsPlaying)
		{
			TogglePlay();
		}
	}

	private void Star_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: SongItem dataContext })
		{
			ToggleFavorite(dataContext);
		}
	}

	internal void ToggleFavorite(SongItem item)
	{
		item.IsFavorite = !item.IsFavorite;
		if (item.IsFavorite)
		{
			_settings.Favorites.Add(item.Path);
		}
		else
		{
			_settings.Favorites.Remove(item.Path);
		}
		_settings.Save();
		if (FavoritesOnly.IsChecked == true)
		{
			ApplyFilter();
		}
	}

	private void Filter_Changed(object sender, RoutedEventArgs e)
	{
		if (IsInitialized)
		{
			ApplyFilter();
		}
	}

	private void Refresh_Click(object sender, RoutedEventArgs e)
	{
		LoadLibrary();
	}

	private void ChooseFolder_Click(object sender, RoutedEventArgs e)
	{
		ChooseFolder();
	}

	internal void ChooseFolder()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = "Choose your MIDI folder"
		};
		_dialogOpen = true;
		bool valueOrDefault;
		try
		{
			valueOrDefault = openFolderDialog.ShowDialog(IsVisible ? ((Window)this) : ((Window)_overlay)) == true;
		}
		finally
		{
			_dialogOpen = false;
		}
		if (valueOrDefault)
		{
			_settings.SongFolder = openFolderDialog.FolderName;
			_settings.Save();
			LoadLibrary();
		}
	}

	internal void TogglePlay()
	{
		if (_player.IsPlaying)
		{
			_player.Pause();
			StatusText.Text = "Paused.";
		}
		else if (_song == null)
		{
			StatusText.Text = "Pick a song first.";
		}
		else if (Arranger.CountAudible(_song) == 0)
		{
			StatusText.Text = "Every track is muted. Unmute one, or click Play all tracks.";
		}
		else
		{
			StartPlaying();
		}
	}

	private async void StartPlaying()
	{
		SetPage(AppPage.Piano);
		if (_settings.RobloxOnly)
		{
			if (!TargetWindow.FocusRoblox())
			{
				StatusText.Text = "Roblox isn't open. Open it, or turn off \"Only play into Roblox\".";
				return;
			}
			await Task.Delay(200);
			if (Page != AppPage.Piano)
			{
				return;
			}
		}
		else if (IsActive || _overlay.IsActive)
		{
			StatusText.Text = "Click the window you want to play into, then press F1.";
			return;
		}
		if ((_settings.Human != HumanFeel.Off || _settings.WarmUp || _settings.Fumble || _settings.Practice) && _player.Position == 0.0)
		{
			_humanSeed = Random.Shared.Next();
			Rearrange(keepPosition: true);
		}
		WriteLog((_player.Position == 0.0) ? ("Playing " + _current?.Title) : ("Continuing " + _current?.Title));
		_player.Play();
		StatusText.Text = "Playing.";
		UpdateClock();
	}

	private void OnFinished()
	{
		if (_nextCue > 0)
		{
			LogCues(double.MaxValue);
		}
		WriteLog("Finished", _plan?.Duration);
		UpdateClock();
		StatusText.Text = "Finished.";
		if (_settings.AutoNext)
		{
			PlayNext(start: true, 1, continuing: true);
		}
	}

	internal bool PauseForTyping()
	{
		bool isPlaying = _player.IsPlaying;
		_player.Pause();
		StatusText.Text = (isPlaying ? "Paused while you search." : "Type to search. Enter picks the first song.");
		return isPlaying;
	}

	internal void Resume()
	{
		if (_song != null && !_player.IsPlaying)
		{
			StartPlaying();
		}
	}

	internal void ChangeSpeed(double step)
	{
		SpeedSlider.Value += step;
	}

	internal void ChangeSong(int step)
	{
		PlayNext(_player.IsPlaying, step);
	}

	internal void SeekTo(double fraction)
	{
		if (_plan != null)
		{
			_player.Seek(fraction * _plan.Duration);
			UpdateClock();
		}
	}

	private void PlayNext(bool start, int step = 1, bool continuing = false)
	{
		List<SongItem> list = SongList.Items.Cast<SongItem>().ToList();
		if (list.Count == 0)
		{
			return;
		}
		int num = list.FindIndex((SongItem s) => s.Path == _current?.Path);
		if (!_settings.Shuffle || list.Count <= 1)
		{
			num = ((num >= 0) ? ((num + step + list.Count) % list.Count) : ((step <= 0) ? (list.Count - 1) : 0));
		}
		else
		{
			int num2;
			do
			{
				num2 = Random.Shared.Next(list.Count);
			}
			while (num2 == num);
			num = num2;
		}
		if (LoadSong(list[num], continuing))
		{
			SongList.SelectedItem = list[num];
			SongList.ScrollIntoView(list[num]);
			if (start)
			{
				StartPlaying();
			}
		}
	}

	internal void Stop()
	{
		if (_player.Position > 0.0)
		{
			WriteLog("Stopped");
		}
		_player.Stop();
		StatusText.Text = "Stopped. All keys released.";
		UpdateClock();
	}

	internal void Skip(double seconds)
	{
		_player.Seek(_player.Position + seconds);
		UpdateClock();
	}

	private void UpdateClock()
	{
		double position = _player.Position;
		if (position < _lastPosition || position > _lastPosition + 1.5)
		{
			FindNextCue(position);
		}
		else if (_player.IsPlaying)
		{
			LogCues(position);
		}
		_lastPosition = position;
		PlayButton.Content = (_player.IsPlaying ? "Pause (F1)" : "Play (F1)");
		TimeText.Text = Format(position) + " / " + Format(_plan?.Duration ?? 0.0);
		Performance plan = _plan;
		double fraction = ((plan != null && plan.Duration > 0.0) ? (position / _plan.Duration) : 0.0);
		bool playing = _player.IsPlaying;
		_overlay.ShowProgress(Format(position), Format(_plan?.Duration ?? 0.0), fraction, playing, position > 0.0, StatusText.Text);
		// The clock ticks ten times a second, so short notes since the last tick count too.
		_overlay.ShowKeys(playing ? _held.Between(position - 0.1 * _player.Speed, position) : new HashSet<int>(), _settings.Use88Keys);
		if (!SeekSlider.IsMouseCaptureWithin)
		{
			_updatingSlider = true;
			SeekSlider.Value = position;
			_updatingSlider = false;
		}
	}

	private static string Format(double seconds)
	{
		return $"{(int)seconds / 60}:{(int)seconds % 60:00}";
	}

	private void SeekSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_updatingSlider && IsInitialized)
		{
			_player.Seek(e.NewValue);
		}
	}

	private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (IsInitialized)
		{
			_player.Speed = e.NewValue;
			SpeedText.Text = $"Speed {e.NewValue:0.00}x";
			RememberSong();
		}
	}

	private void Play_Click(object sender, RoutedEventArgs e)
	{
		TogglePlay();
	}

	private void Back_Click(object sender, RoutedEventArgs e)
	{
		Skip(-10.0);
	}

	private void Forward_Click(object sender, RoutedEventArgs e)
	{
		Skip(10.0);
	}

	private void Stop_Click(object sender, RoutedEventArgs e)
	{
		Stop();
	}

	private void Next_Click(object sender, RoutedEventArgs e)
	{
		ChangeSong(1);
	}

	private void WriteLog(string text, double? position = null)
	{
		AddLog("[" + Format(position ?? _player.Position) + "]  " + text);
	}

	private void AddLog(string text)
	{
		LogLines.Insert(0, $"{DateTime.Now:HH:mm:ss}  {text}");
		while (LogLines.Count > 1000)
		{
			LogLines.RemoveAt(LogLines.Count - 1);
		}
	}

	private void LogCues(double position)
	{
		if (_plan != null)
		{
			while (_nextCue < _plan.Cues.Count && _plan.Cues[_nextCue].Time <= position)
			{
				WriteLog(_plan.Cues[_nextCue].Text, _plan.Cues[_nextCue].Time);
				_nextCue++;
			}
		}
	}

	private void FindNextCue(double position)
	{
		_lastPosition = position;
		_nextCue = 0;
		if (_plan != null)
		{
			while (_nextCue < _plan.Cues.Count && _plan.Cues[_nextCue].Time < position)
			{
				_nextCue++;
			}
		}
	}

	internal void TracksChanged()
	{
		Rearrange(keepPosition: true);
		RememberSong();
	}

	private void Track_Click(object sender, RoutedEventArgs e)
	{
		TracksChanged();
	}

	private void PlayAllTracks_Click(object sender, RoutedEventArgs e)
	{
		if (_song == null)
		{
			return;
		}
		foreach (SongPart part in _song.Parts)
		{
			part.IsSoloed = false;
			part.IsMuted = part.IsDrums && _settings.SkipDrums;
		}
		TracksChanged();
	}

	internal void SetOverlay(bool show)
	{
		_overlayOn = show;
		_pinned = show;
		Overlay.IsChecked = show;
		UpdateOverlayVisibility();
	}

	internal void StartInOverlay()
	{
		new WindowInteropHelper(this).EnsureHandle();
		SetOverlay(show: true);
		OpenPage();
		LookForUpdate();
	}

	internal void OpenFullWindow()
	{
		Show();
		if (WindowState == WindowState.Minimized)
		{
			WindowState = WindowState.Normal;
		}
		Activate();
	}

	internal void Quit()
	{
		_quitting = true;
		Close();
	}

	protected override void OnClosing(CancelEventArgs e)
	{
		base.OnClosing(e);
		if (!_quitting)
		{
			e.Cancel = true;
			Hide();
			SetOverlay(show: true);
		}
	}

	private void Overlay_Click(object sender, RoutedEventArgs e)
	{
		SetOverlay(Overlay.IsChecked == true);
	}

	private void UpdateOverlayVisibility()
	{
		bool flag = _front.CanReceiveKeys(robloxOnly: true);
		if (flag)
		{
			_pinned = false;
		}
		if (Environment.TickCount64 - 2000 > _robloxCheckedAt)
		{
			_robloxOpen = TargetWindow.IsRobloxOpen();
			_robloxCheckedAt = Environment.TickCount64;
		}
		bool flag2 = _overlayOn && (flag || _pinned || _dialogOpen || _overlay.IsDragging || _overlay.IsActive || !_robloxOpen || !_settings.RobloxOnly);
		if (flag2 != _overlay.IsVisible)
		{
			if (flag2)
			{
				_overlay.Show();
			}
			else
			{
				_overlay.Hide();
			}
		}
	}

	internal void OptionsChanged()
	{
		Option_Changed(this, new RoutedEventArgs());
		if (_settings.SkipDrums != (SkipDrums.IsChecked == true))
		{
			SkipDrums_Click(this, new RoutedEventArgs());
		}
		if (_settings.Use88Keys != (Use88.IsChecked == true) || _settings.FoldOutOfRange != (FoldNotes.IsChecked == true) || _settings.UsePedal != (UsePedal.IsChecked == true))
		{
			Arrangement_Changed(this, new RoutedEventArgs());
		}
	}

	internal void SetHuman(HumanFeel feel)
	{
		_settings.Human = feel;
		WriteLog($"Human feel set to {feel}");
		_settings.Save();
		Rearrange(keepPosition: true);
	}

	internal void SetCharacter(string name, HumanFeel feel, bool warmUp, bool fumble, bool practice)
	{
		_settings.Human = feel;
		_settings.WarmUp = warmUp;
		_settings.Fumble = fumble;
		_settings.Practice = practice;
		_settings.Save();
		WriteLog("Character set to " + name);
		Rearrange(keepPosition: true);
	}

	internal void SetAct(bool warmUp, bool fumble, bool practice)
	{
		_settings.WarmUp = warmUp;
		_settings.Fumble = fumble;
		_settings.Practice = practice;
		List<string> list = new List<string>();
		if (warmUp)
		{
			list.Add("Warm-up");
		}
		if (fumble)
		{
			list.Add("Fumble");
		}
		if (practice)
		{
			list.Add("Practice");
		}
		WriteLog("Act set to " + ((list.Count == 0) ? "nothing" : string.Join(", ", list)));
		_settings.Save();
		Rearrange(keepPosition: true);
	}

	internal void ChangeTranspose(int step)
	{
		SetTranspose(_transpose + step);
	}

	private void Arrangement_Changed(object sender, RoutedEventArgs e)
	{
		_settings.Use88Keys = Use88.IsChecked == true;
		_settings.FoldOutOfRange = FoldNotes.IsChecked == true;
		_settings.UsePedal = UsePedal.IsChecked == true;
		_settings.Save();
		Rearrange(keepPosition: true);
	}

	private void SkipDrums_Click(object sender, RoutedEventArgs e)
	{
		_settings.SkipDrums = SkipDrums.IsChecked == true;
		_settings.Save();
		if (_song == null)
		{
			return;
		}
		foreach (SongPart item in _song.Parts.Where((SongPart p) => p.IsDrums))
		{
			item.IsMuted = _settings.SkipDrums;
		}
		TracksChanged();
	}

	private void Option_Changed(object sender, RoutedEventArgs e)
	{
		_settings.AutoNext = AutoNext.IsChecked == true;
		_settings.Shuffle = Shuffle.IsChecked == true;
		_settings.RobloxOnly = RobloxOnly.IsChecked == true;
		_settings.AlwaysOnTop = OnTop.IsChecked == true;
		_settings.CheckUpdates = CheckUpdates.IsChecked == true;
		_player.RobloxOnly = _settings.RobloxOnly;
		Topmost = _settings.AlwaysOnTop;
		_settings.Save();
	}

	private void SetTranspose(int value)
	{
		_transpose = Math.Clamp(value, -24, 24);
		Rearrange(keepPosition: true);
		RememberSong();
	}

	private void TransposeDown_Click(object sender, RoutedEventArgs e)
	{
		SetTranspose(_transpose - 1);
	}

	private void TransposeUp_Click(object sender, RoutedEventArgs e)
	{
		SetTranspose(_transpose + 1);
	}

	private void BestFit_Click(object sender, RoutedEventArgs e)
	{
		BestFit();
	}

	internal void BestFit()
	{
		if (_song != null)
		{
			SetTranspose(Arranger.SuggestTranspose(_song, _settings.Use88Keys));
		}
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_handle = new WindowInteropHelper(this).Handle;
		HwndSource.FromHwnd(_handle).AddHook(OnMessage);
		List<string> list = new List<string>();
		(int, uint, string)[] hotkeys = Hotkeys;
		for (int i = 0; i < hotkeys.Length; i++)
		{
			var (id, key, item) = hotkeys[i];
			if (!Native.RegisterHotKey(_handle, id, 16384u, key))
			{
				list.Add(item);
			}
		}
		if (list.Count > 0)
		{
			StatusText.Text = "Another app is using " + string.Join(", ", list) + ". Close that app (MIDI++, for example) and restart b3r Hub.";
		}
		if (RhythmMode)
		{
			UseRhythmHotkeys(on: true);
		}
	}

	private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
	{
		if (message != 786)
		{
			return IntPtr.Zero;
		}
		handled = true;
		switch (((IntPtr)wParam).ToInt32())
		{
		case 1:
			if (RhythmMode)
			{
				ToggleRhythm();
			}
			else if (Page == AppPage.Blade)
			{
				ToggleBlade();
			}
			else
			{
				TogglePlay();
			}
			break;
		case 2:
			if (Page == AppPage.Piano)
			{
				Skip(-10.0);
			}
			break;
		case 3:
			if (Page == AppPage.Piano)
			{
				Skip(10.0);
			}
			break;
		case 4:
			if (RhythmMode)
			{
				_rhythm.Send("stop");
			}
			else if (Page == AppPage.Blade)
			{
				StopBlade();
			}
			else
			{
				Stop();
			}
			break;
		case 6:
			ToggleMarks();
			break;
		case 7:
			RecordRhythm();
			break;
		case 5:
			SetOverlay(!_overlayOn);
			break;
		}
		return IntPtr.Zero;
	}

	protected override void OnClosed(EventArgs e)
	{
		_clock.Stop();
		(int, uint, string)[] hotkeys = Hotkeys;
		for (int i = 0; i < hotkeys.Length; i++)
		{
			(int, uint, string) tuple = hotkeys[i];
			Native.UnregisterHotKey(_handle, tuple.Item1);
		}
		if (RhythmMode)
		{
			UseRhythmHotkeys(on: false);
		}
		_marks.Close();
		_overlay.Close();
		_player.Dispose();
		_rhythm.Dispose();
		_blade.Dispose();
		_settings.Save();
		base.OnClosed(e);
		Application.Current.Shutdown();
	}
}
