namespace B3RHub.Core;

public sealed class PlaySettings
{
	public bool Use88Keys { get; init; }

	public bool FoldOutOfRange { get; init; }

	public bool UsePedal { get; init; }

	public int Transpose { get; init; }

	public HumanFeel Human { get; init; }

	public int HumanSeed { get; init; }

	public bool WarmUp { get; init; }

	public bool Fumble { get; init; }

	public bool Practice { get; init; }
}
