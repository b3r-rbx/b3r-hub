namespace B3RHub.Core;

public sealed record BladePreset
{
	public string Name { get; init; } = "";

	public double Weight { get; init; } = 1.0;

	public int Dx { get; init; }

	public int Dy { get; init; }
}
