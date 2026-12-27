using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using B3RHub.Core;

namespace B3RHub;

public partial class MainWindow
{
	private readonly Updater _updater = new Updater();

	private Release? _release;

	private bool _updating;

	/// <summary>Only the finished single .exe can replace itself. A build from the source folder can't.</summary>
#pragma warning disable IL3000 // An empty location is exactly what is being asked for.
	private static bool CanUpdate => typeof(MainWindow).Assembly.Location.Length == 0 && Environment.ProcessPath != null;
#pragma warning restore IL3000

	/// <summary>Asks GitHub once whether there is a newer version. Says so, and does nothing else.</summary>
	internal async void LookForUpdate()
	{
		if (!_settings.CheckUpdates || !CanUpdate)
		{
			return;
		}
		try
		{
			_release = await _updater.CheckAsync(Updater.Current);
			if (_release != null && !_quitting)
			{
				AddLog($"b3r Hub {_release.Version} is ready to install");
				_overlay.ShowUpdate($"b3r Hub {_release.Version} is ready. You have {Updater.Current}.", UpdateStep.Available);
			}
		}
		catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
		{
			AddLog("Couldn't look for updates: " + ex.Message);
		}
	}

	/// <summary>Runs only when the user clicks Update.</summary>
	internal async void InstallUpdate()
	{
		Release? release = _release;
		string? exe = Environment.ProcessPath;
		if (release == null || exe == null || _updating)
		{
			return;
		}
		_updating = true;
		try
		{
			_overlay.ShowUpdate($"Downloading {release.Version}…", UpdateStep.Busy);
			Progress<double> progress = new Progress<double>(done =>
			{
				if (_updating && !_quitting)
				{
					_overlay.ShowUpdate($"Downloading {release.Version}… {done * 100.0:0}%", UpdateStep.Busy);
				}
			});
			await _updater.DownloadAsync(release, Updater.DownloadPath, progress);
			if (_quitting)
			{
				return;
			}
			Updater.Install(Updater.DownloadPath, exe, path =>
			{
				Process.Start(new ProcessStartInfo(path)
				{
					UseShellExecute = false,
					ArgumentList = { App.AfterUpdate, Environment.ProcessId.ToString() }
				})?.Dispose();
			});
			_updating = false;
			_overlay.ShowUpdate("Restarting b3r Hub…", UpdateStep.Busy);
			Quit();
		}
		catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidDataException or IOException or UnauthorizedAccessException or Win32Exception)
		{
			_updating = false;
			string reason = ex is OperationCanceledException ? "the connection stopped" : ex.Message.TrimEnd('.');
			AddLog("Update failed: " + reason);
			_overlay.ShowUpdate($"The update couldn't be installed: {reason}. You can keep using this version.", UpdateStep.Failed);
		}
	}

	internal void OpenReleasePage()
	{
		if (_release == null)
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(_release.Page) { UseShellExecute = true })?.Dispose();
		}
		catch (Win32Exception ex)
		{
			AddLog("Couldn't open the browser: " + ex.Message);
		}
	}
}
