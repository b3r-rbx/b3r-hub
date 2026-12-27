using System;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace B3RHub.Core;

public sealed record BladeConfig
{
	public string ParryKey { get; init; } = "F";

	public bool OnlyWhenRobloxFocused { get; init; } = true;

	public BladeHotkeys Hotkeys { get; init; } = new BladeHotkeys();

	public BladeCurve Curve { get; init; } = new BladeCurve();

	public BladeCurve FastCurve { get; init; } = new BladeCurve();

	public BladeClash Clash { get; init; } = new BladeClash();

	public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "B3RHub", "blade", "config.json");

	public static void CreateFile()
	{
		if (File.Exists(FilePath))
		{
			return;
		}
		using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BladeConfig.json") ?? throw new InvalidDataException("This build has no standard Blade Ball settings.");
		Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
		using FileStream destination = File.Create(FilePath);
		stream.CopyTo(destination);
	}

	public static BladeConfig Load()
	{
		CreateFile();
		BladeConfig bladeConfig = JsonSerializer.Deserialize<BladeConfig>(File.ReadAllText(FilePath), new JsonSerializerOptions
		{
			PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
			ReadCommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true
		}) ?? throw new InvalidDataException("The file is empty.");
		if ((object)bladeConfig.Hotkeys == null || (object)bladeConfig.Clash == null || bladeConfig.Curve?.Presets == null || bladeConfig.FastCurve?.Presets == null)
		{
			throw new InvalidDataException("A part of the settings is null.");
		}
		if (bladeConfig.Curve.Presets.Length == 0 || bladeConfig.FastCurve.Presets.Length == 0)
		{
			throw new InvalidDataException("Each curve needs at least one preset.");
		}
		string[] array = new string[5]
		{
			bladeConfig.ParryKey,
			bladeConfig.Hotkeys.Curve,
			bladeConfig.Hotkeys.FastCurve,
			bladeConfig.Hotkeys.ClashHold,
			bladeConfig.Hotkeys.PauseToggle
		};
		for (int i = 0; i < array.Length; i++)
		{
			BladeMacro.KeyCode(array[i]);
		}
		return bladeConfig;
	}
}
