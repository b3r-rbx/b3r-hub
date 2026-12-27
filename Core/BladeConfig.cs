using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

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
		return Parse(File.ReadAllText(FilePath));
	}

	/// <summary>Changes a few values and leaves the rest of the file as it is, except for comments.</summary>
	public static void Change(Action<JsonObject> edit)
	{
		CreateFile();
		string text = Edited(File.ReadAllText(FilePath), edit);
		string fresh = FilePath + ".new";
		File.WriteAllText(fresh, text);
		File.Move(fresh, FilePath, overwrite: true);
	}

	/// <summary>Fails, rather than returning settings that can't be used.</summary>
	public static string Edited(string json, Action<JsonObject> edit)
	{
		JsonObject settings = JsonNode.Parse(json, null, new JsonDocumentOptions
		{
			CommentHandling = JsonCommentHandling.Skip,
			AllowTrailingCommas = true
		}) as JsonObject ?? throw new InvalidDataException("The file is empty.");
		edit(settings);
		string text = settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
		Parse(text);
		return text;
	}

	/// <summary>A part of the settings, such as "hotkeys". Adds it when the file doesn't have it.</summary>
	public static JsonObject Part(JsonObject settings, string name)
	{
		if (settings[name] is not JsonObject part)
		{
			settings[name] = part = new JsonObject();
		}
		return part;
	}

	public static BladeConfig Parse(string json)
	{
		BladeConfig bladeConfig = JsonSerializer.Deserialize<BladeConfig>(json, new JsonSerializerOptions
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
		if (!Array.Exists(bladeConfig.Curve.Presets, p => p.Enabled) || !Array.Exists(bladeConfig.FastCurve.Presets, p => p.Enabled))
		{
			throw new InvalidDataException("Each curve needs at least one angle that is on.");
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
