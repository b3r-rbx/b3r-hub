using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using B3RHub.Core;

namespace B3RHub;

public sealed class MarksWindow : Window
{
	private sealed class Board : FrameworkElement
	{
		public RhythmStatus? Status;

		public bool[] Held = Array.Empty<bool>();

		public double OriginX;

		public double OriginY;

		protected override void OnRender(DrawingContext dc)
		{
			RhythmStatus status = Status;
			if ((object)status == null)
			{
				return;
			}
			DpiScale dpi = VisualTreeHelper.GetDpi(this);
			dc.PushTransform(new ScaleTransform(1.0 / dpi.DpiScaleX, 1.0 / dpi.DpiScaleY));
			dc.PushTransform(new TranslateTransform(0.0 - OriginX, 0.0 - OriginY));
			RhythmMarks marks = status.Marks;
			Brush brush = (status.Running ? Playing : Waiting);
			Pen pen = new Pen(brush, 2.0);
			double[] array = new double[2] { marks.Y1, marks.Y2 };
			foreach (double y in array)
			{
				dc.DrawLine(pen, new Point(marks.Left - 16.0, y), new Point(marks.Left - 6.0, y));
				dc.DrawLine(pen, new Point(marks.Right + 6.0, y), new Point(marks.Right + 16.0, y));
			}
			for (int j = 0; j < marks.Lanes.Length && j < Keys.Length; j++)
			{
				bool flag = j < Held.Length && Held[j];
				Brush brush2 = (flag ? Brushes.White : LaneColors[j]);
				dc.DrawEllipse(null, new Pen(brush2, flag ? 4 : 2), new Point(marks.Lanes[j], marks.Receptor), 14.0, 14.0);
				Write(dc, Keys[j], marks.Lanes[j], marks.Y1 - 24.0, 15.0, brush2);
			}
			string text;
			if (status.Running)
			{
				double? accuracy = status.Accuracy;
				if (accuracy.HasValue)
				{
					double valueOrDefault = accuracy.GetValueOrDefault();
					text = $"PLAYING  {valueOrDefault:0}%";
				}
				else
				{
					text = "PLAYING";
				}
			}
			else
			{
				text = "F1 TO START";
			}
			string text2 = text;
			Write(dc, text2, (marks.Lanes[0] + marks.Lanes[^1]) / 2.0, marks.Y1 - 46.0, 13.0, brush);
			dc.Pop();
			dc.Pop();
		}

		private static void Write(DrawingContext dc, string text, double x, double y, double size, Brush brush)
		{
			Typeface typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
			FormattedText formattedText = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0);
			dc.DrawText(formattedText, new Point(x - formattedText.Width / 2.0, y - formattedText.Height / 2.0));
		}
	}

	private const double Side = 24.0;

	private const double Above = 64.0;

	private const double Below = 24.0;

	internal static readonly string[] Keys = new string[5] { "X", "C", "V", "B", "N" };

	internal static readonly Brush[] LaneColors = new string[5] { "#44EE55", "#FF4444", "#FFDD33", "#33BBFF", "#FF9933" }.Select(Solid).ToArray();

	private static readonly Brush Playing = Solid("#55FF88");

	private static readonly Brush Waiting = Solid("#FFAA33");

	private readonly Board _drawing = new Board();

	public MarksWindow()
	{
		Title = "b3r Hub marks";
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		ResizeMode = ResizeMode.NoResize;
		Topmost = true;
		ShowInTaskbar = false;
		ShowActivated = false;
		Focusable = false;
		IsHitTestVisible = false;
		WindowStartupLocation = WindowStartupLocation.Manual;
		Content = _drawing;
	}

	private static Brush Solid(string color)
	{
		SolidColorBrush solidColorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public void ShowHeld(bool[] held)
	{
		_drawing.Held = held;
		if (IsVisible)
		{
			_drawing.InvalidateVisual();
		}
	}

	public void Update(RhythmStatus? status)
	{
		if ((object)status != null && status.Focused)
		{
			RhythmSettings settings = status.Settings;
			if ((object)settings != null && settings.ShowOverlay)
			{
				RhythmMarks marks = status.Marks;
				if ((object)marks != null)
				{
					double[] lanes = marks.Lanes;
					if (lanes != null && lanes.Length > 0)
					{
						RhythmMarks marks2 = status.Marks;
						double dpiScaleX = VisualTreeHelper.GetDpi(this).DpiScaleX;
						RhythmMarks rhythmMarks = _drawing.Status?.Marks;
						bool num = (object)rhythmMarks == null || rhythmMarks.Left != marks2.Left || rhythmMarks.Right != marks2.Right || rhythmMarks.Y1 != marks2.Y1;
						_drawing.Status = status;
						if (num)
						{
							_drawing.OriginX = marks2.Left - 24.0;
							_drawing.OriginY = marks2.Y1 - 64.0;
							Left = _drawing.OriginX / dpiScaleX;
							Top = _drawing.OriginY / dpiScaleX;
							Width = (marks2.Right - marks2.Left + 48.0) / dpiScaleX;
							Height = (marks2.Receptor - marks2.Y1 + 64.0 + 24.0) / dpiScaleX;
						}
						_drawing.InvalidateVisual();
						if (!IsVisible)
						{
							Show();
						}
						return;
					}
				}
			}
		}
		if (IsVisible)
		{
			Hide();
		}
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		nint handle = new WindowInteropHelper(this).Handle;
		long num = ((IntPtr)Native.GetWindowLongPtr(handle, -20)).ToInt64();
		num |= 0x80000A0;
		Native.SetWindowLongPtr(handle, -20, new IntPtr(num));
	}
}
