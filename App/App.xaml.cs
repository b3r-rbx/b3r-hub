using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using B3RHub.Core;

namespace B3RHub;

public partial class App : Application
{
	/// <summary>Followed by the process id of the old version, which must close first.</summary>
	internal const string AfterUpdate = "--after-update";

	private EventWaitHandle? _showSignal;

	private MainWindow? _main;

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		ShutdownMode = ShutdownMode.OnExplicitShutdown;
		ThemeMode = ThemeMode.Dark;
		FinishUpdate(e.Args);
		_showSignal = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "B3RHub.ShowOverlay", out var createdNew);
		if (!createdNew)
		{
			_showSignal.Set();
			Shutdown();
			return;
		}
		OldData.Move();
		_main = new MainWindow();
		_main.StartInOverlay();
		ThreadPool.RegisterWaitForSingleObject(_showSignal, (object? _, bool _) =>
		{
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_main.SetOverlay(show: true);
			}));
		}, null, -1, executeOnlyOnce: false);
	}

	private static void FinishUpdate(string[] args)
	{
		if (args.Length == 2 && args[0] == AfterUpdate && int.TryParse(args[1], out int id))
		{
			try
			{
				using Process old = Process.GetProcessById(id);
				old.WaitForExit(15000);
			}
			catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
			{
				// It has closed already.
			}
		}
		if (Environment.ProcessPath is string exe)
		{
			Updater.CleanUp(exe);
		}
	}

	protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
	{
		base.OnSessionEnding(e);
		_main?.Quit();
	}
}
