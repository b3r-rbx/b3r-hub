using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using B3RHub.Core;

namespace B3RHub;

/// <summary>The Blade Ball page: its state, the map of angles and the choice of buttons.</summary>
public partial class OverlayWindow
{
	private static readonly string[] MouseButtons = { "LMB", "RMB", "MBUTTON", "XBUTTON1", "XBUTTON2" };

	private static readonly string[] ParryKeys = { "F", "E", "Q", "R" };

	/// <summary>The names in config.json. The last one is the parry key, which isn't a hotkey.</summary>
	private static readonly (string Label, string Name)[] Binds =
	{
		("Delay curve", "curve"), ("Fast curve", "fast_curve"), ("Clash (hold)", "clash_hold"), ("Start or stop", "pause_toggle"), ("Parry key", "parry_key")
	};

	private BladeConfig? _blade;

	private ToggleButton? _move;

	private string? _openBind;

	private DispatcherTimer? _saveClash;

	internal void ShowBlade(bool on, bool robloxInFront)
	{
		bool waiting = on && !robloxInFront;
		ShowState(BladeState, BladeDot, on ? (waiting ? "Waiting" : "On") : "Off", on ? (waiting ? "WarmUpBrush" : "PlayingBrush") : "QuietBrush");
		BladeHint.Text = on ? (waiting ? "Click Roblox to carry on" : "Pause it before you use menus or the chat") : "Press Start or F1";
		ShowStart(BladeStart, on ? "Stop" : "Start", on ? (waiting ? "wait" : "stop") : "play");
		if (_main.Page == AppPage.Blade)
		{
			ShowCompact();
		}
	}

	internal void ShowBladeConfig(BladeConfig config)
	{
		_blade = config;
		BladeCurveKey.Content = KeyText(config.Hotkeys.Curve);
		BladeFastKey.Content = KeyText(config.Hotkeys.FastCurve);
		BladeClashKey.Content = KeyText(config.Hotkeys.ClashHold);
		if (_saveClash?.IsEnabled != true)
		{
			FillClash(config.Clash);
		}
		ShowAngles();
		ShowBinds();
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
			_ => text
		};
	}

	private void Move_Click(object sender, RoutedEventArgs e)
	{
		ShowMove((ToggleButton)sender);
	}

	private void ShowMove(ToggleButton move)
	{
		_move = move;
		MoveCurve.IsChecked = move == MoveCurve;
		MoveFast.IsChecked = move == MoveFast;
		MoveClash.IsChecked = move == MoveClash;
		AnglesPanel.Visibility = VisibleIf(move != MoveClash);
		ClashPanel.Visibility = VisibleIf(move == MoveClash);
		ShowAngles();
	}

	private BladePreset[] Angles()
	{
		return ((_move == MoveFast) ? _blade?.FastCurve : _blade?.Curve)?.Presets ?? Array.Empty<BladePreset>();
	}

	private void AngleMap_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		DrawAngles();
	}

	private void ShowAngles()
	{
		BladePreset[] angles = Angles();
		double total = angles.Where(a => a.Enabled).Sum(a => Math.Max(0.0, a.Weight));
		AngleCount.Text = $"{angles.Count(a => a.Enabled)} of {angles.Length} on";
		AngleButtons.Children.Clear();
		for (int i = 0; i < angles.Length; i++)
		{
			int index = i;
			BladePreset angle = angles[i];
			string share = !angle.Enabled ? "off" : ((total > 0.0) ? $"{Math.Max(0.0, angle.Weight) / total * 100.0:0}%" : "");
			ToggleButton button = Choice(AngleName(angle.Name) + "  " + share, angle.Enabled);
			button.ToolTip = "Turns this angle on or off. The number is how often it is picked";
			button.Click += (object _, RoutedEventArgs _) => SwitchAngle(index);
			AngleButtons.Children.Add(button);
		}
		DrawAngles();
	}

	private static string AngleName(string name)
	{
		string text = name.Replace('_', ' ').Trim();
		return (text.Length == 0) ? "No name" : (char.ToUpperInvariant(text[0]) + text.Substring(1));
	}

	private ToggleButton Choice(string text, bool on)
	{
		return new ToggleButton
		{
			Style = (Style)FindResource("Flat"),
			Content = text,
			IsChecked = on,
			Height = 30.0,
			Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
		};
	}

	private void SwitchAngle(int index)
	{
		BladePreset[] angles = Angles();
		bool on = !angles[index].Enabled;
		if (!on && angles.Count(a => a.Enabled) == 1)
		{
			ShowAngles();
			ShowBladeMessage("Keep at least one angle on.");
			return;
		}
		string part = (_move == MoveFast) ? "fast_curve" : "curve";
		_main.ChangeBlade(settings =>
		{
			if (BladeConfig.Part(settings, part)["presets"] is not JsonArray presets || presets.Count != angles.Length)
			{
				throw new InvalidOperationException("The file has changed. Try again.");
			}
			presets[index]!["enabled"] = on;
		});
		ShowAngles();
	}

	/// <summary>Draws where the camera goes: sideways as it is, and up as up. Each curve fills the map.</summary>
	private void DrawAngles()
	{
		AngleMap.Children.Clear();
		BladePreset[] angles = Angles();
		double width = AngleMap.ActualWidth;
		if (width <= 0.0 || angles.Length == 0)
		{
			return;
		}
		const double Edge = 16.0;
		double up = Math.Max(0, -angles.Min(a => a.Dy)), down = Math.Max(0, angles.Max(a => a.Dy));
		double scaleX = (width / 2.0 - Edge) / Math.Max(1, angles.Max(a => Math.Abs(a.Dx)));
		double scaleY = (AngleMap.Height - 2.0 * Edge) / Math.Max(1.0, up + down);
		Point from = new Point(width / 2.0, Edge + up * scaleY);
		double most = Math.Max(1.0, angles.Max(a => a.Weight));
		Brush line = (Brush)FindResource("LineBrush"), text = (Brush)FindResource("TextBrush"), song = (Brush)FindResource("SongBrush"), quiet = (Brush)FindResource("QuietBrush");
		AngleMap.Children.Add(new Line { X1 = 12.0, X2 = width - 12.0, Y1 = from.Y, Y2 = from.Y, Stroke = line, StrokeThickness = 1.0 });
		foreach (BladePreset angle in angles.OrderBy(a => a.Enabled))
		{
			Point to = new Point(from.X + angle.Dx * scaleX, from.Y + angle.Dy * scaleY);
			Point bend = new Point((from.X + to.X) / 2.0, to.Y);
			Brush brush = angle.Enabled ? song : quiet;
			double opacity = angle.Enabled ? 1.0 : 0.4;
			Path path = new Path
			{
				Data = new PathGeometry(new[] { new PathFigure(from, new[] { new QuadraticBezierSegment(bend, to, isStroked: true) }, closed: false) }),
				Stroke = brush,
				StrokeThickness = 2.0,
				Opacity = opacity
			};
			if (!angle.Enabled)
			{
				path.StrokeDashArray = new DoubleCollection { 2.0, 2.0 };
			}
			AngleMap.Children.Add(path);
			AddDot(to, 4.0 + 5.0 * Math.Max(0.0, angle.Weight) / most, brush, opacity);
		}
		AddDot(from, 5.0, text, 1.0);
	}

	private void AddDot(Point at, double radius, Brush brush, double opacity)
	{
		Ellipse dot = new Ellipse { Width = radius * 2.0, Height = radius * 2.0, Fill = brush, Opacity = opacity };
		Canvas.SetLeft(dot, at.X - radius);
		Canvas.SetTop(dot, at.Y - radius);
		AngleMap.Children.Add(dot);
	}

	private void FillClash(BladeClash clash)
	{
		_filling = true;
		foreach (Slider slider in new[] { ClashMinSlider, ClashMaxSlider })
		{
			slider.Minimum = Math.Min(30.0, Math.Min(clash.IntervalMinMs, clash.IntervalMaxMs));
			slider.Maximum = Math.Max(120.0, Math.Max(clash.IntervalMinMs, clash.IntervalMaxMs));
		}
		ClashMinSlider.Value = clash.IntervalMinMs;
		ClashMaxSlider.Value = clash.IntervalMaxMs;
		_filling = false;
		ShowClash();
	}

	private void ShowClash()
	{
		ClashMinValue.Text = $"{ClashMinSlider.Value:0} ms";
		ClashMaxValue.Text = $"{ClashMaxSlider.Value:0} ms";
	}

	private void Clash_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_filling || !IsInitialized)
		{
			return;
		}
		if (ClashMinSlider.Value > ClashMaxSlider.Value)
		{
			_filling = true;
			Slider other = (sender == ClashMinSlider) ? ClashMaxSlider : ClashMinSlider;
			other.Value = ((Slider)sender).Value;
			_filling = false;
		}
		ShowClash();
		if (_saveClash == null)
		{
			_saveClash = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400.0) };
			_saveClash.Tick += (object? _, EventArgs _) => SaveClash();
		}
		_saveClash.Stop();
		_saveClash.Start();
	}

	private void SaveClash()
	{
		_saveClash?.Stop();
		int shortest = (int)Math.Round(ClashMinSlider.Value), longest = (int)Math.Round(ClashMaxSlider.Value);
		_main.ChangeBlade(settings =>
		{
			JsonObject clash = BladeConfig.Part(settings, "clash");
			clash["interval_min_ms"] = shortest;
			clash["interval_max_ms"] = longest;
		});
	}

	private string Bound(string name)
	{
		string key = name switch
		{
			"curve" => _blade!.Hotkeys.Curve,
			"fast_curve" => _blade!.Hotkeys.FastCurve,
			"clash_hold" => _blade!.Hotkeys.ClashHold,
			"pause_toggle" => _blade!.Hotkeys.PauseToggle,
			_ => _blade!.ParryKey
		};
		return key.Trim().ToUpperInvariant();
	}

	/// <summary>One row for each action. A click on its button unfolds the choices below it.</summary>
	private void ShowBinds()
	{
		BindRows.Children.Clear();
		if (_blade == null)
		{
			return;
		}
		foreach ((string label, string name) in Binds)
		{
			string current = Bound(name);
			bool open = _openBind == name;
			DockPanel row = new DockPanel { Margin = new Thickness(0.0, 0.0, 0.0, 6.0) };
			ToggleButton button = Choice(KeyText(current), open);
			button.Width = 132.0;
			button.Margin = new Thickness(0.0);
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_openBind = open ? null : name;
				ShowBinds();
			};
			System.Windows.Automation.AutomationProperties.SetName(button, label + ": " + KeyText(current));
			DockPanel.SetDock(button, Dock.Right);
			row.Children.Add(button);
			row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
			BindRows.Children.Add(row);
			if (open)
			{
				WrapPanel choices = new WrapPanel { Margin = new Thickness(0.0, 0.0, -6.0, 6.0) };
				foreach (string key in ((name == "parry_key") ? ParryKeys : MouseButtons).Append(current).Distinct())
				{
					ToggleButton choice = Choice(KeyText(key), key == current);
					choice.Click += (object _, RoutedEventArgs _) => Bind(name, key);
					choices.Children.Add(choice);
				}
				BindRows.Children.Add(choices);
			}
		}
	}

	private void Bind(string name, string key)
	{
		string old = Bound(name);
		_openBind = null;
		if (key == old)
		{
			ShowBinds();
			return;
		}
		// Two actions on one button would fire together, so they trade places.
		List<string> same = Binds.Select(b => b.Name).Where(n => n != name && n != "parry_key" && Bound(n) == key).ToList();
		_main.ChangeBlade(settings =>
		{
			if (name == "parry_key")
			{
				settings[name] = key;
				return;
			}
			JsonObject hotkeys = BladeConfig.Part(settings, "hotkeys");
			hotkeys[name] = key;
			foreach (string other in same)
			{
				hotkeys[other] = old;
			}
		});
		ShowBinds();
	}
}
