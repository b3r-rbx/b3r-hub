using System.Collections.Generic;

namespace B3RHub.Core;

public sealed class SongSetup
{
	public int Transpose { get; set; }

	public double Speed { get; set; } = 1.0;

	public List<int>? Muted { get; set; }

	public List<int>? Soloed { get; set; }
}
