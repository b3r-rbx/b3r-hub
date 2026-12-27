using System;
using System.Diagnostics;

namespace B3RHub.Core;

public sealed class TargetWindow
{
	private const string RobloxProcess = "RobloxPlayerBeta";

	private nint _lastWindow;

	private bool _lastIsRoblox;

	private bool _lastIsSelf;

	public bool CanReceiveKeys(bool robloxOnly)
	{
		nint foregroundWindow = Native.GetForegroundWindow();
		if (foregroundWindow == IntPtr.Zero)
		{
			return false;
		}
		if (foregroundWindow != _lastWindow)
		{
			_lastWindow = foregroundWindow;
			Native.GetWindowThreadProcessId(foregroundWindow, out var processId);
			_lastIsSelf = processId == (uint)Environment.ProcessId;
			_lastIsRoblox = false;
			try
			{
				using Process process = Process.GetProcessById((int)processId);
				_lastIsRoblox = process.ProcessName.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase);
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is InvalidOperationException) ? true : false)
			{
			}
		}
		if (!robloxOnly)
		{
			return !_lastIsSelf;
		}
		return _lastIsRoblox;
	}

	public static bool IsRobloxOpen()
	{
		bool flag = false;
		Process[] processesByName = Process.GetProcessesByName("RobloxPlayerBeta");
		foreach (Process process in processesByName)
		{
			using (process)
			{
				flag |= process.MainWindowHandle != IntPtr.Zero;
			}
		}
		return flag;
	}

	public static bool FocusRoblox()
	{
		Process[] processesByName = Process.GetProcessesByName("RobloxPlayerBeta");
		foreach (Process process in processesByName)
		{
			using (process)
			{
				nint mainWindowHandle = process.MainWindowHandle;
				if (mainWindowHandle == IntPtr.Zero)
				{
					continue;
				}
				if (Native.IsIconic(mainWindowHandle))
				{
					Native.ShowWindow(mainWindowHandle, 9);
				}
				Native.SetForegroundWindow(mainWindowHandle);
				return true;
			}
		}
		return false;
	}
}
