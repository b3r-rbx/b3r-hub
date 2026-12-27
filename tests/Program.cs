// Checks the updater, the move from KeyB3R and the settings that the overlay changes, without the internet. Run with: dotnet run --project tests
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using B3RHub.Core;

int failed = 0;
string folder = Directory.CreateTempSubdirectory("b3r-hub-tests").FullName;
byte[] app = RandomNumberGenerator.GetBytes(300_000);
string hash = Convert.ToHexString(SHA256.HashData(app)).ToLowerInvariant();
string latest = $"https://api.github.com/repos/{Updater.Repository}/releases/latest";
string files = $"https://github.com/{Updater.Repository}/releases/download/v0.5.0/";
Version old = new Version(0, 4, 0);

static byte[] Text(string text) => System.Text.Encoding.UTF8.GetBytes(text);
static byte[] Latest(string tag, params string[] names) =>
	Text($$"""{"tag_name":"{{tag}}","assets":[{{string.Join(',', Array.ConvertAll(names, n => $$"""{"name":"{{n}}"}"""))}}]}""");

async Task<Release?> Check(byte[] answer) => await new Updater(new Fake { [latest] = answer }).CheckAsync(old);

await Test("offers a newer release", async () => (await Check(Latest("v0.5.0", Updater.ExeName, Updater.HashName)))?.Version == new Version(0, 5, 0));
await Test("compares numbers, not text", async () => (await Check(Latest("v0.10.0", Updater.ExeName, Updater.HashName))) != null);
await Test("ignores the same version", async () => await Check(Latest("v0.4.0", Updater.ExeName, Updater.HashName)) == null);
await Test("ignores an older version", async () => await Check(Latest("v0.3.9", Updater.ExeName, Updater.HashName)) == null);
await Test("ignores a release without a checksum", async () => await Check(Latest("v0.5.0", Updater.ExeName)) == null);
await Test("ignores a tag that isn't a version", async () => await Check(Latest("v0.5.0/../../evil", Updater.ExeName, Updater.HashName)) == null);
await Test("fails when there is no release", () => Throws<HttpRequestException>(() => new Updater(new Fake()).CheckAsync(old)));

Release release = new Release(new Version(0, 5, 0), "v0.5.0");
string download = Path.Combine(folder, "update", Updater.ExeName);

await Test("keeps a download that matches", async () =>
{
	Fake web = new Fake { [files + Updater.ExeName] = app, [files + Updater.HashName] = Text($"{hash}  {Updater.ExeName}\n") };
	await new Updater(web).DownloadAsync(release, download);
	return File.ReadAllBytes(download).AsSpan().SequenceEqual(app);
});
await Test("deletes a download that was changed", async () =>
{
	byte[] changed = (byte[])app.Clone();
	changed[1234] ^= 1;
	Fake web = new Fake { [files + Updater.ExeName] = changed, [files + Updater.HashName] = Text(hash) };
	return await Throws<InvalidDataException>(() => new Updater(web).DownloadAsync(release, download)) && !File.Exists(download);
});
await Test("refuses a broken checksum", async () =>
{
	Fake web = new Fake { [files + Updater.ExeName] = app, [files + Updater.HashName] = Text("<html>") };
	return await Throws<InvalidDataException>(() => new Updater(web).DownloadAsync(release, download)) && !File.Exists(download);
});

string exe = Path.Combine(folder, "app.exe");
string fresh = Path.Combine(folder, "new.exe");
await Test("puts the new app in place", () =>
{
	File.WriteAllText(exe, "old");
	File.WriteAllText(fresh, "new");
	string? started = null;
	Updater.Install(fresh, exe, path => started = path);
	bool good = File.ReadAllText(exe) == "new" && started == exe && !File.Exists(fresh);
	Updater.CleanUp(exe);
	return Task.FromResult(good && !File.Exists(exe + ".old"));
});
await Test("puts the old app back when the new one won't start", async () =>
{
	File.WriteAllText(exe, "old");
	File.WriteAllText(fresh, "new");
	bool threw = await Throws<IOException>(() =>
	{
		Updater.Install(fresh, exe, _ => throw new IOException("blocked"));
		return Task.CompletedTask;
	});
	return threw && File.ReadAllText(exe) == "old" && !File.Exists(exe + ".old");
});
await Test("can replace an app that is running", () =>
{
	string self = Environment.ProcessPath!;
	if (Path.GetFileNameWithoutExtension(self) != "tests")
	{
		return Task.FromResult(true);
	}
	string copy = Path.Combine(folder, "copy.exe");
	File.Copy(self, copy);
	Updater.Install(copy, self, _ => { });
	return Task.FromResult(File.Exists(self) && File.Exists(self + ".old"));
});
await Test("moves the KeyB3R data once", () =>
{
	string from = Path.Combine(folder, "KeyB3R"), to = Path.Combine(folder, "B3RHub");
	Directory.CreateDirectory(from);
	File.WriteAllText(Path.Combine(from, "settings.json"), "mine");
	OldData.Move(from, to);
	Directory.CreateDirectory(from);
	OldData.Move(from, to);
	return Task.FromResult(File.ReadAllText(Path.Combine(to, "settings.json")) == "mine" && Directory.Exists(from));
});

string blade = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "BladeConfig.json"));
await Test("turns a Blade Ball angle off and keeps the rest", () =>
{
	string text = BladeConfig.Edited(blade, s => BladeConfig.Part(s, "curve")["presets"]![1]!["enabled"] = false);
	BladeConfig before = BladeConfig.Parse(blade), after = BladeConfig.Parse(text);
	return Task.FromResult(before.Curve.Presets.All(p => p.Enabled) && !after.Curve.Presets[1].Enabled && after.Curve.Presets.Count(p => p.Enabled) == 4
		&& after.FastCurve.Presets.SequenceEqual(before.FastCurve.Presets) && after.Clash == before.Clash && after.Hotkeys == before.Hotkeys);
});
await Test("refuses to turn every angle off", () => Throws<InvalidDataException>(() =>
{
	BladeConfig.Edited(blade, s =>
	{
		foreach (JsonNode? preset in BladeConfig.Part(s, "curve")["presets"]!.AsArray())
		{
			preset!["enabled"] = false;
		}
	});
	return Task.CompletedTask;
}));
await Test("refuses a button that doesn't exist", () => Throws<InvalidDataException>(() =>
{
	BladeConfig.Edited(blade, s => BladeConfig.Part(s, "hotkeys")["curve"] = "XBUTTON9");
	return Task.CompletedTask;
}));
await Test("changes settings that have comments and a missing part", () =>
{
	string text = BladeConfig.Edited("""{ /* mine */ "curve": {"presets": [{"name": "a"}]}, "fast_curve": {"presets": [{"name": "b"}],}, }""",
		s => BladeConfig.Part(s, "clash")["interval_min_ms"] = 60);
	return Task.FromResult(BladeConfig.Parse(text).Clash.IntervalMinMs == 60.0);
});
await Test("knows the note of every piano key", () =>
	Task.FromResult(Enumerable.Range(21, 88).All(p => KeyMap.PitchOf(KeyMap.Get(p)!.Value) == p)));
await Test("knows which keys are down", () =>
{
	KeyStroke c = KeyMap.Get(60)!.Value, e = KeyMap.Get(64)!.Value;
	HeldKeys keys = new HeldKeys(new[]
	{
		new PlayEvent(1.0, EventKind.NoteOn, 1, c), new PlayEvent(1.5, EventKind.NoteOn, 2, e), new PlayEvent(2.0, EventKind.NoteOff, 1, c), new PlayEvent(3.0, EventKind.NoteOff, 2, e)
	});
	return Task.FromResult(keys.Between(0.0, 0.9).Count == 0 && keys.Between(1.6, 1.7).SetEquals(new[] { 60, 64 }) && keys.Between(2.1, 2.2).SetEquals(new[] { 64 }));
});

Console.WriteLine(failed == 0 ? "All tests passed" : $"{failed} failed");
return failed;

async Task Test(string name, Func<Task<bool>> body)
{
	bool good;
	try
	{
		good = await body();
	}
	catch (Exception ex)
	{
		good = false;
		Console.WriteLine(ex);
	}
	Console.WriteLine($"{(good ? "ok    " : "FAILED")} {name}");
	failed += good ? 0 : 1;
}

static async Task<bool> Throws<T>(Func<Task> body) where T : Exception
{
	try
	{
		await body();
		return false;
	}
	catch (T)
	{
		return true;
	}
}

/// <summary>Stands in for the internet: knows a few addresses and answers 404 to the rest.</summary>
sealed class Fake : HttpMessageHandler
{
	private readonly Dictionary<string, byte[]> _pages = new();

	public byte[] this[string url] { set => _pages[url] = value; }

	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
		Task.FromResult(_pages.TryGetValue(request.RequestUri!.ToString(), out byte[]? page)
			? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(page) }
			: new HttpResponseMessage(HttpStatusCode.NotFound));
}
