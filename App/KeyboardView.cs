using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using B3RHub.Core;

namespace B3RHub;

/// <summary>The piano on the Piano page. Lights the keys that are being pressed.</summary>
public sealed class KeyboardView : FrameworkElement
{
	private static readonly Brush White = Solid("#E6E8ED"), Black = Solid("#23262D"), Lit = Solid("#7AA3F8"), LitBlack = Solid("#4F7FE8");

	private HashSet<int> _held = new HashSet<int>();

	private bool _use88;

	public void Show(HashSet<int> held, bool use88)
	{
		if (use88 != _use88 || !held.SetEquals(_held))
		{
			_held = held;
			_use88 = use88;
			InvalidateVisual();
		}
	}

	protected override void OnRender(DrawingContext dc)
	{
		(int low, int high) = KeyMap.Range(_use88);
		double step = ActualWidth / Enumerable.Range(low, high - low + 1).Count(p => !KeyMap.IsBlack(p));
		double x = 0.0;
		for (int pitch = low; pitch <= high; pitch++)
		{
			if (!KeyMap.IsBlack(pitch))
			{
				dc.DrawRoundedRectangle(_held.Contains(pitch) ? Lit : White, null, new Rect(x, 0.0, Math.Max(step - 0.8, 1.0), ActualHeight), 1.5, 1.5);
				x += step;
			}
		}
		x = 0.0;
		for (int pitch = low; pitch <= high; pitch++)
		{
			if (KeyMap.IsBlack(pitch))
			{
				dc.DrawRectangle(_held.Contains(pitch) ? LitBlack : Black, null, new Rect(x - step * 0.32, 0.0, step * 0.62, ActualHeight * 0.6));
			}
			else
			{
				x += step;
			}
		}
	}

	private static Brush Solid(string color)
	{
		SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
		brush.Freeze();
		return brush;
	}
}
