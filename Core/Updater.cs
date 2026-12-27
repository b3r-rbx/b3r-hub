using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace B3RHub.Core;

/// <summary>A published version that is newer than this one.</summary>
public sealed record Release(Version Version, string Tag)
{
	public string Page => $"https://github.com/{Updater.Repository}/releases/tag/{Tag}";

	public string File(string name) => $"https://github.com/{Updater.Repository}/releases/download/{Tag}/{name}";
}

/// <summary>
/// Looks for a newer release on GitHub, and installs it when the user asks for it.
/// It only ever downloads from this project's own releases, over HTTPS, and only keeps a file
/// whose SHA-256 matches the checksum published with that release.
/// </summary>
public sealed partial class Updater
{
	public const string Repository = "b3r-rbx/b3r-hub";

	public const string ExeName = "B3RHub.exe";

	public const string HashName = ExeName + ".sha256";

	private const long MaxBytes = 400L * 1024 * 1024;

	private static readonly TimeSpan Stalled = TimeSpan.FromSeconds(30);

	private readonly HttpClient _http;

	public Updater(HttpMessageHandler? handler = null)
	{
		_http = handler == null ? new HttpClient() : new HttpClient(handler);
		// GitHub refuses requests without a name. Nothing about the user is sent.
		_http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("B3RHub", null));
	}

	public static Version Current { get; } = Short(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));

	/// <summary>Where the download waits until it is installed.</summary>
	public static string DownloadPath => Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "B3RHub", "update", ExeName);

	private static Version Short(Version v) => new Version(v.Major, v.Minor, Math.Max(v.Build, 0));

	[GeneratedRegex(@"\Av([0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6})\z")]
	private static partial Regex TagPattern();

	[GeneratedRegex(@"\A\s*([0-9a-fA-F]{64})(\s|\z)")]
	private static partial Regex HashPattern();

	/// <summary>The newest release, or null when this version is up to date.</summary>
	public async Task<Release?> CheckAsync(Version current, CancellationToken cancel = default)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
		limit.CancelAfter(Stalled);
		string json = await _http.GetStringAsync($"https://api.github.com/repos/{Repository}/releases/latest", limit.Token);
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;
		string tag = root.GetProperty("tag_name").GetString() ?? "";
		Match match = TagPattern().Match(tag);
		if (!match.Success)
		{
			return null;
		}
		Version version = Version.Parse(match.Groups[1].Value);
		string?[] files = root.GetProperty("assets").EnumerateArray().Select(a => a.GetProperty("name").GetString()).ToArray();
		// A release that is still being put together has no files yet.
		bool complete = files.Contains(ExeName) && files.Contains(HashName);
		return version > current && complete ? new Release(version, tag) : null;
	}

	/// <summary>Downloads the release to path. Throws, and leaves no file, unless the checksum matches.</summary>
	public async Task DownloadAsync(Release release, string path, IProgress<double>? progress = null, CancellationToken cancel = default)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
		limit.CancelAfter(Stalled);
		Match expected = HashPattern().Match(await _http.GetStringAsync(release.File(HashName), limit.Token));
		if (!expected.Success)
		{
			throw new InvalidDataException("the release has no usable checksum");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		bool good = false;
		try
		{
			using HttpResponseMessage response = await _http.GetAsync(release.File(ExeName), HttpCompletionOption.ResponseHeadersRead, limit.Token);
			response.EnsureSuccessStatusCode();
			long total = response.Content.Headers.ContentLength ?? 0;
			using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			await using (Stream source = await response.Content.ReadAsStreamAsync(limit.Token))
			await using (FileStream file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				byte[] buffer = new byte[128 * 1024];
				long done = 0;
				int count;
				while ((count = await source.ReadAsync(buffer, limit.Token)) > 0)
				{
					limit.CancelAfter(Stalled);
					done += count;
					if (done > MaxBytes)
					{
						throw new InvalidDataException("the download is far too big");
					}
					hash.AppendData(buffer, 0, count);
					await file.WriteAsync(buffer.AsMemory(0, count), limit.Token);
					if (total > 0)
					{
						progress?.Report((double)done / total);
					}
				}
			}
			if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expected.Groups[1].Value)))
			{
				throw new InvalidDataException("the download didn't match its checksum, so it was deleted");
			}
			good = true;
		}
		finally
		{
			if (!good)
			{
				TryDelete(path);
			}
		}
	}

	/// <summary>
	/// Puts the download in the place of the running app and starts it. Windows lets a running
	/// .exe be renamed but not overwritten, so the old one steps aside until the next start.
	/// When anything fails, the old one is put back.
	/// </summary>
	public static void Install(string download, string exe, Action<string> start)
	{
		string old = OldName(exe);
		File.Delete(old);
		File.Move(exe, old);
		try
		{
			File.Copy(download, exe);
			start(exe);
		}
		catch
		{
			File.Move(old, exe, overwrite: true);
			throw;
		}
		TryDelete(download);
	}

	/// <summary>Removes what the last update left behind.</summary>
	public static void CleanUp(string exe)
	{
		TryDelete(OldName(exe));
	}

	private static string OldName(string exe) => exe + ".old";

	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}
}
