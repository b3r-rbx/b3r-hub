namespace B3RHub.Core;

public sealed record BladeHotkeys
{
	public string Curve { get; init; } = "XBUTTON2";

	public string FastCurve { get; init; } = "LMB";

	public string ClashHold { get; init; } = "XBUTTON1";

	public string PauseToggle { get; init; } = "MBUTTON";
}
