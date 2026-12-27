using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace B3RHub;

/// <summary>A small icon, drawn on a 24 by 24 grid in the colour of the text around it.</summary>
public sealed class Glyph : FrameworkElement
{
	public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(Geometry), typeof(Glyph),
		new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(nameof(Filled), typeof(bool), typeof(Glyph),
		new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Glyph),
		new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

	public Geometry? Data
	{
		get => (Geometry?)GetValue(DataProperty);
		set => SetValue(DataProperty, value);
	}

	public bool Filled
	{
		get => (bool)GetValue(FilledProperty);
		set => SetValue(FilledProperty, value);
	}

	public Brush Foreground
	{
		get => (Brush)GetValue(ForegroundProperty);
		set => SetValue(ForegroundProperty, value);
	}

	public Glyph()
	{
		Width = Height = 17.0;
		IsHitTestVisible = false;
	}

	protected override void OnRender(DrawingContext dc)
	{
		if (Data == null)
		{
			return;
		}
		Brush brush = Foreground;
		Pen pen = new Pen(brush, 2.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
		dc.PushTransform(new ScaleTransform(ActualWidth / 24.0, ActualHeight / 24.0));
		dc.DrawGeometry(Filled ? brush : null, pen, Data);
		dc.Pop();
	}
}
