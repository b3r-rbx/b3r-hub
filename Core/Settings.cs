using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace B3RHub.Core;

public sealed class Settings
{
	public string? SongFolder { get; set; }

	public HashSet<string> Favorites { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, SongSetup> Songs { get; set; } = new Dictionary<string, SongSetup>(StringComparer.OrdinalIgnoreCase);

	public bool Compact { get; set; }

	public AppPage Page { get; set; }

	public bool Use88Keys { get; set; }

	public bool FoldOutOfRange { get; set; } = true;

	public bool UsePedal { get; set; }

	public bool SkipDrums { get; set; } = true;

	public bool RobloxOnly { get; set; } = true;

	public bool AlwaysOnTop { get; set; }

	public bool CheckUpdates { get; set; } = true;

	public bool AutoNext { get; set; }

	public bool Shuffle { get; set; }

	public HumanFeel Human { get; set; }

	public bool WarmUp { get; set; }

	public bool Fumble { get; set; }

	public bool Practice { get; set; }

	public double PanelOpacity { get; set; } = 95.0;

	public double? OverlayLeft { get; set; }

	public double? OverlayTop { get; set; }

	private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "B3RHub", "settings.json");

	public static Settings Load()
	{
		try
		{
			Settings? obj = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
			obj.Favorites = new HashSet<string>(obj.Favorites ?? new HashSet<string>(), StringComparer.OrdinalIgnoreCase);
			obj.Songs = new Dictionary<string, SongSetup>(obj.Songs ?? new Dictionary<string, SongSetup>(), StringComparer.OrdinalIgnoreCase);
			return obj;
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
			return new Settings();
		}
	}

	public void Save()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
			File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}
}
