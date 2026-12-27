namespace B3RHub.Core;

public sealed record BladePreset
{
	public string Name { get; init; } = "";

	public double Weight { get; init; } = 1.0;

	/// <summary>False: the macro never picks this angle.</summary>
	public bool Enabled { get; init; } = true;

	public int Dx { get; init; }

	public int Dy { get; init; }
}
