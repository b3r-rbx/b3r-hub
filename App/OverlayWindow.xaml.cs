using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using B3RHub.Core;

namespace B3RHub;

public partial class OverlayWindow : Window
{
	private enum PlayStyle
	{
		Perfect,
		Hold,
		Custom
	}

	private sealed record Mistakes(double Target, double Great, double Good, double Miss);

	private readonly Dictionary<PlayStyle, Mistakes> _kept = new Dictionary<PlayStyle, Mistakes>
	{
		[PlayStyle.Perfect] = new Mistakes(0.0, 0.0, 0.0, 0.0),
		[PlayStyle.Hold] = new Mistakes(95.0, 30.0, 10.0, 0.0),
		[PlayStyle.Custom] = new Mistakes(0.0, 10.0, 5.0, 0.0)
	};

	private PlayStyle _style;

	private bool _filling = true;

	private long _changedAt = -10000L;

	private long _messageUntil;

	private string _message = "";

	private readonly MainWindow _main;

	private Point _dragStart;

	private double _startLeft;

	private double _startTop;

	private nint _handle;

	private bool _typing;

	private bool _resumeAfterTyping;

	private Performance? _plan;

	private double _fraction;

	private string _songTitle = "";

	public bool IsDragging { get; private set; }

	private (ToggleButton Button, HumanFeel Feel, bool WarmUp, bool Fumble, bool Practice)[] Characters => new (ToggleButton, HumanFeel, bool, bool, bool)[4]
	{
		(CharOff, HumanFeel.Off, false, false, false),
		(CharSkilled, HumanFeel.Natural, true, false, false),
		(CharCasual, HumanFeel.Natural, true, true, false),
		(CharLearning, HumanFeel.Sloppy, false, true, true)
	};

	public event Action? Moved;

	internal void ShowBlade(bool on, bool robloxInFront)
	{
		TextBlock bladeTitle = BladeTitle;
		string text;
		if (on)
		{
			text = (robloxInFront ? "On" : "Waiting");
		}
		else
		{
			text = "Off";
		}
		bladeTitle.Text = text;
		TextBlock bladeTitle2 = BladeTitle;
		string resourceKey;
		if (on)
		{
			resourceKey = (robloxInFront ? "PlayingBrush" : "WarmUpBrush");
		}
		else
		{
			resourceKey = "TextBrush";
		}
		bladeTitle2.Foreground = (Brush)FindResource(resourceKey);
		TextBlock bladeHint = BladeHint;
		string text2;
		if (on)
		{
			text2 = (robloxInFront ? "Pause it before you use menus or the chat" : "Click Roblox to carry on");
		}
		else
		{
			text2 = "Press Start or F1";
		}
		bladeHint.Text = text2;
		BladeStart.Content = (on ? "Stop (F1)" : "Start (F1)");
		if (_main.Page == AppPage.Blade)
		{
			CompactPlay.Content = (on ? "\ue769" : "\ue768");
			CompactTime.Text = BladeTitle.Text;
		}
	}

	internal void ShowBladeKeys(BladeConfig config)
	{
		BladeCurveKey.Text = KeyText(config.Hotkeys.Curve);
		BladeFastKey.Text = KeyText(config.Hotkeys.FastCurve);
		BladeClashKey.Text = KeyText(config.Hotkeys.ClashHold);
		BladePauseKey.Text = KeyText(config.Hotkeys.PauseToggle);
		BladeParryKey.Text = KeyText(config.ParryKey);
	}

	internal void ShowBladeMessage(string text)
	{
		BladeMessage.Text = text;
		BladeMessage.Visibility = VisibleIf(text.Length > 0);
	}

	private static string KeyText(string key)
	{
		string text = key.Trim().ToUpperInvariant();
		return text switch
		{
			"LMB" => "Left click", 
			"RMB" => "Right click", 
			"MBUTTON" => "Middle click", 
			"XBUTTON1" => "Mouse 4", 
			"XBUTTON2" => "Mouse 5", 
			_ => text, 
		};
	}

	private void BladeStart_Click(object sender, RoutedEventArgs e)
	{
		_main.ToggleBlade();
	}

	private void BladeEdit_Click(object sender, RoutedEventArgs e)
	{
		_main.EditBlade();
	}

	private void Mode_Click(object sender, RoutedEventArgs e)
	{
		EndTyping();
		_main.SetPage((sender == RhythmMode) ? AppPage.Rhythm : ((sender == BladeMode) ? AppPage.Blade : AppPage.Piano));
		ShowLayout();
	}

	internal void ShowLayout()
	{
		bool flag = _main.Page == AppPage.Piano;
		bool flag2 = _main.Page == AppPage.Rhythm;
		bool flag3 = _main.Page == AppPage.Blade;
		bool compact = _main.Compact;
		PianoMode.IsChecked = flag;
		RhythmMode.IsChecked = flag2;
		BladeMode.IsChecked = flag3;
		ModeBar.Visibility = VisibleIf(!compact);
		PianoView.Visibility = VisibleIf(flag);
		Details.Visibility = VisibleIf(!compact);
		RhythmView.Visibility = VisibleIf(flag2 && !compact);
		BladeView.Visibility = VisibleIf(flag3 && !compact);
		CompactTime.Visibility = VisibleIf(compact);
		CompactPlay.Visibility = VisibleIf(compact);
		CompactButton.Content = (compact ? "\ue70d" : "\ue70e");
		CompactButton.ToolTip = (compact ? "Show everything" : "Compact view");
		TextBlock titleText = TitleText;
		string text;
		if (flag2)
		{
			text = "Rhythm";
		}
		else
		{
			text = (flag3 ? "Blade Ball" : _songTitle);
		}
		titleText.Text = text;
	}

	private void CompactPlay_Click(object sender, RoutedEventArgs e)
	{
		if (_main.RhythmMode)
		{
			_main.ToggleRhythm();
		}
		else if (_main.Page == AppPage.Blade)
		{
			_main.ToggleBlade();
		}
		else
		{
			_main.TogglePlay();
		}
	}

	internal void ShowRhythm(RhythmStatus status)
	{
		RhythmControls.IsEnabled = true;
		RhythmTitle.Text = status.Title;
		TextBlock rhythmTitle = RhythmTitle;
		string mood = status.Mood;
		string resourceKey;
		if (mood == "good")
		{
			resourceKey = "PlayingBrush";
		}
		else
		{
			resourceKey = ((!(mood == "wait")) ? "TextBrush" : "WarmUpBrush");
		}
		rhythmTitle.Foreground = (Brush)FindResource(resourceKey);
		RhythmHint.Text = status.Hint;
		RhythmBoard.Text = status.Board;
		TextBlock rhythmAccuracy = RhythmAccuracy;
		double? accuracy = status.Accuracy;
		string text;
		if (accuracy.HasValue)
		{
			double valueOrDefault = accuracy.GetValueOrDefault();
			text = $"{valueOrDefault:0}%";
		}
		else
		{
			text = "";
		}
		rhythmAccuracy.Text = text;
		RhythmAccuracyName.Text = ((!status.Accuracy.HasValue) ? "" : status.AccuracyName);
		PerfectCount.Text = status.Hits.Perfect.ToString();
		GreatCount.Text = status.Hits.Great.ToString();
		GoodCount.Text = status.Hits.Good.ToString();
		MissCount.Text = status.Hits.Miss.ToString();
		RhythmStart.Content = (status.Running ? "Stop (F1)" : "Start (F1)");
		RecordButton.Content = (status.Recording ? "Stop recording (F7)" : "Record (F7)");
		if (_main.RhythmMode)
		{
			CompactPlay.Content = (status.Running ? "\ue769" : "\ue768");
			CompactTime.Text = ((status.Running && RhythmAccuracy.Text.Length > 0) ? (status.Title + " " + RhythmAccuracy.Text) : status.Title);
		}
		RhythmPlan plan = status.Plan;
		PlanText.Text = $"about {plan.Accuracy:0}% accuracy";
		double[] array = new double[4]
		{
			Math.Max(0.0, 100.0 - plan.Great - plan.Good - plan.Miss),
			plan.Great,
			plan.Good,
			plan.Miss
		};
		for (int i = 0; i < array.Length; i++)
		{
			PlanBar.ColumnDefinitions[i].Width = new GridLength(array[i], GridUnitType.Star);
		}
		if (Environment.TickCount64 - _changedAt > 700)
		{
			FillSettings(status.Settings);
		}
		string text2;
		if (IsVisible && CoversBoard(status.KeepClear))
		{
			text2 = "This overlay covers the notes. Please move it.";
		}
		else
		{
			text2 = ((Environment.TickCount64 < _messageUntil) ? _message : status.Message);
		}
		RhythmMessage.Text = text2;
		RhythmMessage.Visibility = VisibleIf(text2.Length > 0);
	}

	internal void ShowRhythmMessage(string text)
	{
		_message = text;
		_messageUntil = Environment.TickCount64 + 7000;
		RhythmMessage.Text = text;
		RhythmMessage.Visibility = Visibility.Visible;
	}

	internal void ShowRhythmStopped(string problem)
	{
		RhythmControls.IsEnabled = false;
		RhythmTitle.Text = "Not running";
		RhythmTitle.Foreground = (Brush)FindResource("TextBrush");
		RhythmHint.Text = "Press Start to try again";
		RhythmStart.Content = "Start (F1)";
		if (_main.RhythmMode)
		{
			CompactPlay.Content = "\ue768";
			CompactTime.Text = RhythmTitle.Text;
		}
		ShowRhythmMessage(problem);
	}

	private bool CoversBoard(double[][] areas)
	{
		DpiScale dpi = VisualTreeHelper.GetDpi(this);
		double left = Left * dpi.DpiScaleX;
		double top = Top * dpi.DpiScaleY;
		double right = left + ActualWidth * dpi.DpiScaleX;
		double bottom = top + ActualHeight * dpi.DpiScaleY;
		return areas.Any((double[] a) => a.Length == 4 && left < a[2] && right > a[0] && top < a[3] && bottom > a[1]);
	}

	private void FillSettings(RhythmSettings settings)
	{
		_filling = true;
		Mistakes mistakes = new Mistakes(settings.TargetAccuracy, settings.GreatPercent, settings.GoodPercent, settings.MissPercent);
		PlayStyle playStyle = ((mistakes.Target > 0.0) ? PlayStyle.Hold : ((mistakes.Great > 0.0 || mistakes.Good > 0.0 || mistakes.Miss > 0.0) ? PlayStyle.Custom : PlayStyle.Perfect));
		if (_style != PlayStyle.Custom || playStyle != PlayStyle.Perfect)
		{
			_style = playStyle;
		}
		if (_style != PlayStyle.Perfect)
		{
			_kept[_style] = mistakes;
		}
		AccuracySlider.Value = mistakes.Target;
		GreatSlider.Value = mistakes.Great;
		GoodSlider.Value = mistakes.Good;
		MissSlider.Value = mistakes.Miss;
		OffsetSlider.Value = settings.TimingOffsetMs;
		AutoTiming.IsChecked = settings.AutoTiming;
		StarPower.IsChecked = settings.StarPower;
		Vibrato.IsChecked = settings.Vibrato;
		ShowMarks.IsChecked = settings.ShowOverlay;
		ShowStyle();
		_filling = false;
	}

	private void ShowStyle()
	{
		StylePerfect.IsChecked = _style == PlayStyle.Perfect;
		StyleHold.IsChecked = _style == PlayStyle.Hold;
		StyleCustom.IsChecked = _style == PlayStyle.Custom;
		PerfectText.Visibility = VisibleIf(_style == PlayStyle.Perfect);
		AccuracyRow.Visibility = VisibleIf(_style == PlayStyle.Hold);
		GreatRow.Visibility = VisibleIf(_style != PlayStyle.Perfect);
		GoodRow.Visibility = GreatRow.Visibility;
		MissRow.Visibility = VisibleIf(_style == PlayStyle.Custom);
		GreatName.Text = ((_style == PlayStyle.Hold) ? "GREAT, up to" : "GREAT");
		GoodName.Text = ((_style == PlayStyle.Hold) ? "GOOD, up to" : "GOOD");
		AccuracyValue.Text = $"{AccuracySlider.Value:0}%";
		GreatValue.Text = $"{GreatSlider.Value:0}%";
		GoodValue.Text = $"{GoodSlider.Value:0}%";
		MissValue.Text = $"{MissSlider.Value:0}%";
		OffsetValue.Text = $"{OffsetSlider.Value:0} ms";
		OffsetRow.IsEnabled = AutoTiming.IsChecked != true;
	}

	private void ChangeRhythm(Dictionary<string, object> changes)
	{
		_changedAt = Environment.TickCount64;
		_main.ChangeRhythm(changes);
		ShowStyle();
	}

	private void Style_Click(object sender, RoutedEventArgs e)
	{
		_style = ((sender == StyleHold) ? PlayStyle.Hold : ((sender == StyleCustom) ? PlayStyle.Custom : PlayStyle.Perfect));
		var (value, value2, value3, value4) = _kept[_style];
		_filling = true;
		AccuracySlider.Value = value;
		GreatSlider.Value = value2;
		GoodSlider.Value = value3;
		MissSlider.Value = value4;
		_filling = false;
		SendMistakes();
	}

	private void Mistake_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_filling)
		{
			return;
		}
		if (GreatSlider.Value + GoodSlider.Value > 100.0)
		{
			_filling = true;
			if (sender == GreatSlider)
			{
				GoodSlider.Value = 100.0 - GreatSlider.Value;
			}
			else
			{
				GreatSlider.Value = 100.0 - GoodSlider.Value;
			}
			_filling = false;
		}
		SendMistakes();
	}

	private void SendMistakes()
	{
		Mistakes mistakes = new Mistakes((_style == PlayStyle.Hold) ? AccuracySlider.Value : 0.0, (_style == PlayStyle.Perfect) ? 0.0 : GreatSlider.Value, (_style == PlayStyle.Perfect) ? 0.0 : GoodSlider.Value, (_style == PlayStyle.Custom) ? MissSlider.Value : 0.0);
		_kept[_style] = mistakes;
		ChangeRhythm(new Dictionary<string, object>
		{
			["target_accuracy"] = (int)Math.Round(mistakes.Target),
			["great_percent"] = (int)Math.Round(mistakes.Great),
			["good_percent"] = (int)Math.Round(mistakes.Good),
			["miss_percent"] = (int)Math.Round(mistakes.Miss)
		});
	}

	private void Offset_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_filling)
		{
			ChangeRhythm(new Dictionary<string, object> { ["timing_offset_ms"] = (int)Math.Round(OffsetSlider.Value) });
		}
	}

	private void RhythmOption_Click(object sender, RoutedEventArgs e)
	{
		ToggleButton toggleButton = (ToggleButton)sender;
		ChangeRhythm(new Dictionary<string, object> { [(string)toggleButton.Tag] = toggleButton.IsChecked == true });
	}

	private void RhythmStart_Click(object sender, RoutedEventArgs e)
	{
		_main.ToggleRhythm();
	}

	private void Record_Click(object sender, RoutedEventArgs e)
	{
		_main.RecordRhythm();
	}

	private void RhythmFiles_Click(object sender, RoutedEventArgs e)
	{
		_main.OpenRhythmFiles();
	}

	private void RhythmLog_Click(object sender, RoutedEventArgs e)
	{
		RhythmLogPanel.Visibility = VisibleIf(RhythmLogButton.IsChecked == true);
	}

	public OverlayWindow(MainWindow main, double? left, double? top)
	{
		InitializeComponent();
		_main = main;
		MoveInsideScreen(left ?? 24.0, top ?? 80.0);
		Link(Use88, main.Use88);
		Link(FoldNotes, main.FoldNotes);
		Link(UsePedal, main.UsePedal);
		Link(SkipDrums, main.SkipDrums);
		Link(AutoNext, main.AutoNext);
		Link(Shuffle, main.Shuffle);
		Link(RobloxOnly, main.RobloxOnly);
		Link(CheckUpdates, main.CheckUpdates);
		Link(SpeedText, main.SpeedText);
		Link(TransposeText, main.TransposeText);
		Link(RangeText, main.RangeText);
		LogItems.ItemsSource = main.LogLines;
		RhythmLogItems.ItemsSource = main.LogLines;
		OpenTab(SongsTab);
		ShowAct();
		ShowLayout();
		Deactivated += (object? _, EventArgs _) =>
		{
			EndTyping();
		};
	}

	private static void Link(CheckBox mine, CheckBox source)
	{
		mine.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsChecked")
		{
			Source = source,
			Mode = BindingMode.TwoWay
		});
	}

	private static void Link(TextBlock mine, TextBlock source)
	{
		mine.SetBinding(TextBlock.TextProperty, new Binding("Text")
		{
			Source = source,
			Mode = BindingMode.OneWay
		});
	}

	public void ShowSongs(IReadOnlyList<SongItem> songs, string search, bool favorites, bool noLibrary)
	{
		SongItems.ItemsSource = songs;
		FavoritesButton.IsChecked = favorites;
		if (SearchBox.Text != search)
		{
			SearchBox.Text = search;
		}
		EmptyPanel.Visibility = ((!noLibrary) ? Visibility.Collapsed : Visibility.Visible);
	}

	public void ShowSong(string title, IReadOnlyList<SongPart>? parts)
	{
		_songTitle = title;
		if (_main.Page == AppPage.Piano)
		{
			TitleText.Text = title;
		}
		TrackList.ItemsSource = parts;
	}

	public void ShowProgress(string time, double fraction, bool playing, string status)
	{
		TimeText.Text = time;
		_fraction = Math.Clamp(fraction, 0.0, 1.0);
		ShowPlayed();
		PlayButton.Content = (playing ? "\ue769" : "\ue768");
		if (_main.Page == AppPage.Piano)
		{
			CompactTime.Text = time;
			CompactPlay.Content = PlayButton.Content;
		}
		StatusText.Text = status;
	}

	public void ShowPlan(Performance plan)
	{
		_plan = plan;
		double warmUpEnd = plan.WarmUpEnd;
		double num = plan.SongStart - plan.WarmUpEnd;
		double value = Math.Max(plan.Duration - plan.SongStart, 0.01);
		Grid[] array = new Grid[2] { PartsAhead, PartsPlayed };
		foreach (Grid obj in array)
		{
			obj.ColumnDefinitions[0].Width = new GridLength(warmUpEnd, GridUnitType.Star);
			obj.ColumnDefinitions[1].Width = new GridLength(num, GridUnitType.Star);
			obj.ColumnDefinitions[2].Width = new GridLength(value, GridUnitType.Star);
		}
		bool flag = plan.StumbleTimes.Any();
		WarmUpLegend.Visibility = VisibleIf(warmUpEnd > 0.0);
		PracticeLegend.Visibility = VisibleIf(num > 0.0);
		FumbleLegend.Visibility = VisibleIf(flag);
		Legend.Visibility = VisibleIf((warmUpEnd > 0.0 || num > 0.0) | flag);
		DrawFumbles();
	}

	private static Visibility VisibleIf(bool visible)
	{
		if (!visible)
		{
			return Visibility.Collapsed;
		}
		return Visibility.Visible;
	}

	private void DrawFumbles()
	{
		FumbleMarks.Children.Clear();
		Performance plan = _plan;
		if (plan == null || !(plan.Duration > 0.0))
		{
			return;
		}
		foreach (double stumbleTime in _plan.StumbleTimes)
		{
			Rectangle rectangle = new Rectangle
			{
				Width = 3.0,
				Height = 13.0,
				Fill = (Brush)FindResource("FumbleBrush")
			};
			Canvas.SetLeft(rectangle, stumbleTime / _plan.Duration * SeekBar.ActualWidth - 1.5);
			Canvas.SetTop(rectangle, (SeekBar.Height - rectangle.Height) / 2.0);
			FumbleMarks.Children.Add(rectangle);
		}
	}

	private void ShowPlayed()
	{
		PartsPlayed.Clip = new RectangleGeometry(new Rect(0.0, 0.0, _fraction * SeekBar.ActualWidth, PartsPlayed.Height));
	}

	private void SeekBar_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		ShowPlayed();
		DrawFumbles();
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		_handle = new WindowInteropHelper(this).Handle;
		SetCanActivate(allow: false);
		HwndSource.FromHwnd(_handle).AddHook(OnMessage);
	}

	private void SetCanActivate(bool allow)
	{
		long num = ((IntPtr)Native.GetWindowLongPtr(_handle, -20)).ToInt64() | 0x80;
		num = (allow ? (num & -134217729) : (num | 0x8000000));
		Native.SetWindowLongPtr(_handle, -20, new IntPtr(num));
	}

	private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
	{
		if (message != 33 || _typing)
		{
			return IntPtr.Zero;
		}
		handled = true;
		return new IntPtr(3);
	}

	private void SearchBox_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (!_typing)
		{
			_typing = true;
			_resumeAfterTyping = _main.PauseForTyping();
			SetCanActivate(allow: true);
			Activate();
			SearchBox.Focus();
		}
	}

	private void SearchBox_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return && SongItems.Items.Count > 0)
		{
			Choose((SongItem)SongItems.Items[0]);
		}
		else
		{
			if (e.Key != Key.Escape)
			{
				return;
			}
			if (EndTyping())
			{
				_main.Resume();
			}
			else
			{
				TargetWindow.FocusRoblox();
			}
		}
		e.Handled = true;
	}

	private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
	{
		SearchHint.Visibility = ((SearchBox.Text.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
		if (IsInitialized && _typing)
		{
			_main.SetFilter(SearchBox.Text, FavoritesButton.IsChecked == true);
		}
	}

	private bool EndTyping()
	{
		bool result = _typing && _resumeAfterTyping;
		if (_typing)
		{
			_typing = false;
			_resumeAfterTyping = false;
			Keyboard.ClearFocus();
			SetCanActivate(allow: false);
		}
		return result;
	}

	private void Choose(SongItem item)
	{
		bool typing = _typing;
		bool flag = EndTyping();
		_main.ChooseSong(item, flag);
		if (typing && !flag)
		{
			TargetWindow.FocusRoblox();
		}
	}

	private void Header_MouseDown(object sender, MouseButtonEventArgs e)
	{
		_dragStart = ScreenPoint(e);
		_startLeft = Left;
		_startTop = Top;
		IsDragging = Header.CaptureMouse();
	}

	private void Header_MouseMove(object sender, MouseEventArgs e)
	{
		if (IsDragging)
		{
			Vector vector = ScreenPoint(e) - _dragStart;
			Left = _startLeft + vector.X;
			Top = _startTop + vector.Y;
		}
	}

	private void Header_MouseUp(object sender, MouseButtonEventArgs e)
	{
		Header.ReleaseMouseCapture();
	}

	private void Header_LostCapture(object sender, MouseEventArgs e)
	{
		if (IsDragging)
		{
			IsDragging = false;
			MoveInsideScreen(Left, Top);
			Moved?.Invoke();
		}
	}

	private Point ScreenPoint(MouseEventArgs e)
	{
		Point point = PointToScreen(e.GetPosition(this));
		DpiScale dpi = VisualTreeHelper.GetDpi(this);
		return new Point(point.X / dpi.DpiScaleX, point.Y / dpi.DpiScaleY);
	}

	private void MoveInsideScreen(double left, double top)
	{
		double virtualScreenLeft = SystemParameters.VirtualScreenLeft;
		double virtualScreenTop = SystemParameters.VirtualScreenTop;
		double val = virtualScreenLeft + SystemParameters.VirtualScreenWidth - Width;
		double val2 = virtualScreenTop + SystemParameters.VirtualScreenHeight - Math.Max(120.0, ActualHeight);
		Left = Math.Max(virtualScreenLeft, Math.Min(left, val));
		Top = Math.Max(virtualScreenTop, Math.Min(top, val2));
	}

	protected override void OnRenderSizeChanged(SizeChangedInfo info)
	{
		base.OnRenderSizeChanged(info);
		if (!IsDragging)
		{
			MoveInsideScreen(Left, Top);
		}
	}

	private void Tab_Click(object sender, RoutedEventArgs e)
	{
		ToggleButton toggleButton = (ToggleButton)sender;
		OpenTab((toggleButton.IsChecked == true) ? toggleButton : null);
	}

	private void OpenTab(ToggleButton? open)
	{
		(ToggleButton, FrameworkElement)[] array = new (ToggleButton, FrameworkElement)[4]
		{
			(SongsTab, SongsPanel),
			(TracksTab, TracksPanel),
			(SettingsTab, SettingsPanel),
			(LogTab, LogPanel)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(ToggleButton, FrameworkElement) tuple = array[i];
			ToggleButton item = tuple.Item1;
			FrameworkElement item2 = tuple.Item2;
			item.IsChecked = item == open;
			item2.Visibility = ((item != open) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void Play_Click(object sender, RoutedEventArgs e)
	{
		_main.TogglePlay();
	}

	private void Stop_Click(object sender, RoutedEventArgs e)
	{
		_main.Stop();
	}

	private void Previous_Click(object sender, RoutedEventArgs e)
	{
		_main.ChangeSong(-1);
	}

	private void Next_Click(object sender, RoutedEventArgs e)
	{
		_main.ChangeSong(1);
	}

	private void Hide_Click(object sender, RoutedEventArgs e)
	{
		_main.SetOverlay(show: false);
	}

	private void Track_Click(object sender, RoutedEventArgs e)
	{
		_main.TracksChanged();
	}

	private void ClearLog_Click(object sender, RoutedEventArgs e)
	{
		_main.LogLines.Clear();
	}

	private void CopyLog_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			Clipboard.SetText(string.Join(Environment.NewLine, _main.LogLines.Reverse()));
		}
		catch (ExternalException)
		{
		}
	}

	private void Quit_Click(object sender, RoutedEventArgs e)
	{
		_main.Quit();
	}

	private void Option_Click(object sender, RoutedEventArgs e)
	{
		_main.OptionsChanged();
	}

	private void Human_Click(object sender, RoutedEventArgs e)
	{
		HumanFeel human = ((sender == HumanLight) ? HumanFeel.Light : ((sender == HumanNatural) ? HumanFeel.Natural : ((sender == HumanSloppy) ? HumanFeel.Sloppy : HumanFeel.Off)));
		_main.SetHuman(human);
		ShowAct();
	}

	private void Act_Click(object sender, RoutedEventArgs e)
	{
		_main.SetAct(ActWarmUp.IsChecked == true, ActFumble.IsChecked == true, ActPractice.IsChecked == true);
		ShowAct();
	}

	private void Character_Click(object sender, RoutedEventArgs e)
	{
		(ToggleButton, HumanFeel, bool, bool, bool) tuple = Characters.First(((ToggleButton Button, HumanFeel Feel, bool WarmUp, bool Fumble, bool Practice) x) => x.Button == sender);
		_main.SetCharacter((string)tuple.Item1.Content, tuple.Item2, tuple.Item3, tuple.Item4, tuple.Item5);
		ShowAct();
	}

	private void ResetSong_Click(object sender, RoutedEventArgs e)
	{
		_main.ResetSong();
	}

	private void Compact_Click(object sender, RoutedEventArgs e)
	{
		_main.Compact = !_main.Compact;
		ShowLayout();
	}

	private void ShowAct()
	{
		HumanFeel human = _main.Human;
		var (flag, flag2, flag3) = _main.Act;
		ActWarmUp.IsChecked = flag;
		ActFumble.IsChecked = flag2;
		ActPractice.IsChecked = flag3;
		(ToggleButton, HumanFeel, bool, bool, bool)[] characters = Characters;
		for (int i = 0; i < characters.Length; i++)
		{
			(ToggleButton, HumanFeel, bool, bool, bool) tuple2 = characters[i];
			ToggleButton item = tuple2.Item1;
			HumanFeel item2 = tuple2.Item2;
			bool item3 = tuple2.Item3;
			bool item4 = tuple2.Item4;
			bool item5 = tuple2.Item5;
			HumanFeel humanFeel = human;
			bool flag4 = flag;
			bool flag5 = flag2;
			bool flag6 = flag3;
			item.IsChecked = item2 == humanFeel && item3 == flag4 && item4 == flag5 && item5 == flag6;
		}
		HumanOff.IsChecked = human == HumanFeel.Off;
		HumanLight.IsChecked = human == HumanFeel.Light;
		HumanNatural.IsChecked = human == HumanFeel.Natural;
		HumanSloppy.IsChecked = human == HumanFeel.Sloppy;
	}

	private void Slower_Click(object sender, RoutedEventArgs e)
	{
		_main.ChangeSpeed(-0.05);
	}

	private void Faster_Click(object sender, RoutedEventArgs e)
	{
		_main.ChangeSpeed(0.05);
	}

	private void Lower_Click(object sender, RoutedEventArgs e)
	{
		_main.ChangeTranspose(-1);
	}

	private void Higher_Click(object sender, RoutedEventArgs e)
	{
		_main.ChangeTranspose(1);
	}

	private void BestFit_Click(object sender, RoutedEventArgs e)
	{
		_main.BestFit();
	}

	private void Folder_Click(object sender, RoutedEventArgs e)
	{
		_main.ChooseFolder();
	}

	private void FullWindow_Click(object sender, RoutedEventArgs e)
	{
		_main.OpenFullWindow();
	}

	private void Favorites_Click(object sender, RoutedEventArgs e)
	{
		_main.SetFilter(SearchBox.Text, FavoritesButton.IsChecked == true);
	}

	private void Song_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: SongItem dataContext })
		{
			Choose(dataContext);
		}
	}

	private void Star_Click(object sender, RoutedEventArgs e)
	{
		if (sender is FrameworkElement { DataContext: SongItem dataContext })
		{
			_main.ToggleFavorite(dataContext);
		}
	}

	private void SeekBar_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (SeekBar.ActualWidth > 0.0)
		{
			_main.SeekTo(e.GetPosition(SeekBar).X / SeekBar.ActualWidth);
		}
	}
}
