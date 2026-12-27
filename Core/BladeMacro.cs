using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace B3RHub.Core;

public sealed class BladeMacro : IDisposable
{
	private const int RightButton = 2;

	private readonly AutoResetEvent _wake = new AutoResetEvent(initialState: false);

	private readonly TargetWindow _target = new TargetWindow();

	private readonly Thread _thread;

	private readonly nint _timer;

	private volatile BladeConfig? _config;

	private volatile bool _listening;

	private volatile bool _on;

	private volatile bool _quit;

	public bool IsOn => _on;

	public event Action? PausePressed;

	public event Action<string>? Logged;

	public BladeMacro()
	{
		_timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 2u, 2031619u);
		_thread = new Thread(Run)
		{
			IsBackground = true,
			Priority = ThreadPriority.Highest,
			Name = "Blade Ball"
		};
		_thread.Start();
	}

	public void Listen(BladeConfig config)
	{
		_config = config;
		_listening = true;
		_wake.Set();
	}

	public void Start(BladeConfig config)
	{
		Listen(config);
		_on = true;
	}

	public void Stop()
	{
		_on = false;
	}

	public void Close()
	{
		_on = false;
		_listening = false;
	}

	public static int KeyCode(string? name)
	{
		string text = (name ?? "").Trim().ToUpperInvariant();
		if (text.Length == 1 && char.IsAsciiLetterOrDigit(text[0]))
		{
			return text[0];
		}
		int length = text.Length;
		bool flag = (uint)(length - 2) <= 1u;
		if (flag && text[0] == 'F' && int.TryParse(text.AsSpan(1), out var result) && result >= 1 && result <= 12)
		{
			return 111 + result;
		}
		return text switch
		{
			"LMB" => 1, 
			"RMB" => 2, 
			"MBUTTON" => 4, 
			"XBUTTON1" => 5, 
			"XBUTTON2" => 6, 
			"SHIFT" => 16, 
			"CTRL" => 17, 
			"ALT" => 18, 
			"LSHIFT" => 160, 
			"RSHIFT" => 161, 
			"LCTRL" => 162, 
			"RCTRL" => 163, 
			"LALT" => 164, 
			"RALT" => 165, 
			"SPACE" => 32, 
			_ => throw new InvalidDataException("\"" + name + "\" is not a key this app knows."), 
		};
	}

	private void Run()
	{
		bool flag = true;
		bool flag2 = true;
		bool flag3 = true;
		string text = "";
		string text2 = "";
		long num = 0L;
		while (!_quit)
		{
			if (_listening)
			{
				BladeConfig config = _config;
				if ((object)config != null)
				{
					BladeHotkeys hotkeys = config.Hotkeys;
					bool flag4 = _target.CanReceiveKeys(config.OnlyWhenRobloxFocused);
					bool flag5 = IsDown(hotkeys.PauseToggle);
					if (((flag5 && !flag3) & flag4) && !OverOwnWindow())
					{
						PausePressed?.Invoke();
					}
					flag3 = flag5;
					bool flag6 = IsDown(hotkeys.Curve);
					bool flag7 = IsDown(hotkeys.FastCurve);
					if (!_on || !flag4)
					{
						flag = flag6;
						flag2 = flag7;
						num = 0L;
						Sleep(10.0);
						continue;
					}
					if (flag6 && !flag && !OverOwnWindow())
					{
						text = Shoot(config.ParryKey, config.Curve, text);
						Logged?.Invoke("Delay curve: " + text);
					}
					flag = flag6;
					if (flag7 && !flag2 && !OverOwnWindow())
					{
						text2 = Shoot(config.ParryKey, config.FastCurve, text2);
						Logged?.Invoke("Fast curve: " + text2);
					}
					flag2 = flag7;
					if (IsDown(hotkeys.ClashHold))
					{
						if (Stopwatch.GetTimestamp() >= num && !OverOwnWindow())
						{
							Parry(config.ParryKey, Between(config.Clash.HoldMinMs, config.Clash.HoldMaxMs));
							num = Stopwatch.GetTimestamp() + (long)(Between(config.Clash.IntervalMinMs, config.Clash.IntervalMaxMs) / 1000.0 * (double)Stopwatch.Frequency);
						}
					}
					else
					{
						num = 0L;
					}
					Sleep(2.0);
					continue;
				}
			}
			flag = (flag2 = (flag3 = true));
			_wake.WaitOne();
		}
	}

	private string Shoot(string parryKey, BladeCurve curve, string last)
	{
		BladePreset bladePreset = Pick(curve, last);
		double low = 1.0 - curve.AngleVariationPct;
		double high = 1.0 + curve.AngleVariationPct;
		int totalX = ((bladePreset.Dx == 0) ? Random.Shared.Next(-90, 91) : ((int)Math.Round((double)bladePreset.Dx * Between(low, high))));
		int totalY = (int)Math.Round((double)bladePreset.Dy * Between(low, high));
		bool flag = false;
		try
		{
			if (curve.UseRmbCamera && !IsDown(2))
			{
				Mouse(8u);
				flag = true;
				Wait(Between(curve.RmbLockDelayMsMin, curve.RmbLockDelayMsMax));
			}
			int steps = Random.Shared.Next(curve.PreFlickStepsMin, Math.Max(curve.PreFlickStepsMin, curve.PreFlickStepsMax) + 1);
			List<(int, int, double)> moves = Flick(totalX, totalY, steps, Between(curve.PreFlickDurationMsMin, curve.PreFlickDurationMsMax), curve.JitterPx);
			if (curve.SendParry)
			{
				Wait(Between(curve.DelayBeforeParryMsMin, curve.DelayBeforeParryMsMax));
				Parry(parryKey, Between(curve.ParryHoldMsMin, curve.ParryHoldMsMax));
			}
			Wait(Between(curve.DelayBeforeSnapbackMsMin, curve.DelayBeforeSnapbackMsMax));
			TurnBack(moves, curve.SnapbackYScale);
			if (flag)
			{
				Wait(Between(curve.RmbReleaseDelayMsMin, curve.RmbReleaseDelayMsMax));
			}
		}
		finally
		{
			if (flag)
			{
				Mouse(16u);
			}
		}
		return bladePreset.Name;
	}

	private static BladePreset Pick(BladeCurve curve, string last)
	{
		BladePreset[] array = curve.Presets.Where((BladePreset p) => p.Enabled).ToArray();
		if (curve.NoRepeat && array.Length > 1)
		{
			BladePreset[] array2 = array.Where((BladePreset p) => p.Name != last).ToArray();
			if (array2.Length != 0)
			{
				array = array2;
			}
		}
		double num = Random.Shared.NextDouble() * array.Sum((BladePreset p) => Math.Max(0.0, p.Weight));
		BladePreset[] array3 = array;
		foreach (BladePreset bladePreset in array3)
		{
			num -= Math.Max(0.0, bladePreset.Weight);
			if (num < 0.0)
			{
				return bladePreset;
			}
		}
		return array[^1];
	}

	private List<(int X, int Y, double Ms)> Flick(int totalX, int totalY, int steps, double duration, int jitter)
	{
		steps = Math.Max(1, steps);
		jitter = Math.Max(0, jitter);
		double num = Math.Max(0.0, duration) / (double)steps;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		List<(int, int, double)> list = new List<(int, int, double)>();
		for (int i = 1; i <= steps; i++)
		{
			double num6 = 0.5 - 0.5 * Math.Cos(Math.PI * (double)i / (double)steps);
			int num7 = (int)Math.Round((double)totalX * num6);
			int num8 = (int)Math.Round((double)totalY * num6);
			int num9;
			int num10;
			if (i == steps)
			{
				num9 = totalX - num4;
				num10 = totalY - num5;
			}
			else
			{
				num9 = num7 - num2 + Random.Shared.Next(-jitter, jitter + 1);
				num10 = num8 - num3 + Random.Shared.Next(-jitter, jitter + 1);
			}
			Move(num9, num10);
			num4 += num9;
			num5 += num10;
			num2 = num7;
			num3 = num8;
			double num11 = num * Between(0.8, 1.2);
			list.Add((num9, num10, num11));
			Wait(num11);
		}
		return list;
	}

	private void TurnBack(List<(int X, int Y, double Ms)> moves, double scaleY)
	{
		int num = (int)Math.Round((double)(-moves.Sum(((int X, int Y, double Ms) m) => m.Y)) * scaleY);
		int num2 = 0;
		for (int num3 = moves.Count - 1; num3 >= 0; num3--)
		{
			int num4 = ((num3 == 0) ? (num - num2) : ((int)Math.Round((double)(-moves[num3].Y) * scaleY)));
			num2 += num4;
			Move(-moves[num3].X, num4);
			Wait(moves[num3].Ms);
		}
	}

	private static double Between(double low, double high)
	{
		return low + Random.Shared.NextDouble() * (high - low);
	}

	private static bool IsDown(string key)
	{
		return IsDown(KeyCode(key));
	}

	private static bool IsDown(int key)
	{
		return (Native.GetAsyncKeyState(key) & 0x8000) != 0;
	}

	private static bool OverOwnWindow()
	{
		if (!Native.GetCursorPos(out var point))
		{
			return false;
		}
		nint num = Native.WindowFromPoint(point);
		if (num == IntPtr.Zero)
		{
			return false;
		}
		Native.GetWindowThreadProcessId(num, out var processId);
		return processId == (uint)Environment.ProcessId;
	}

	private void Parry(string key, double holdMs)
	{
		int num = KeyCode(key);
		if (num == 1)
		{
			Mouse(2u);
			Wait(holdMs);
			Mouse(4u);
		}
		else
		{
			ushort scan = (ushort)Native.MapVirtualKeyW((uint)num, 0u);
			Key(scan, 0u);
			Wait(holdMs);
			Key(scan, 2u);
		}
	}

	private static void Key(ushort scan, uint flags)
	{
		SendOne(new Native.INPUT
		{
			Type = 1u,
			U = new Native.InputUnion
			{
				Keyboard = new Native.KEYBDINPUT
				{
					Scan = scan,
					Flags = (8 | flags)
				}
			}
		});
	}

	private static void Mouse(uint flags, int dx = 0, int dy = 0)
	{
		SendOne(new Native.INPUT
		{
			Type = 0u,
			U = new Native.InputUnion
			{
				Mouse = new Native.MOUSEINPUT
				{
					Dx = dx,
					Dy = dy,
					Flags = flags
				}
			}
		});
	}

	private static void Move(int dx, int dy)
	{
		if (dx != 0 || dy != 0)
		{
			Mouse(1u, dx, dy);
		}
	}

	private static void SendOne(Native.INPUT input)
	{
		Native.SendInput(1u, new Native.INPUT[1] { input }, Marshal.SizeOf<Native.INPUT>());
	}

	private void Wait(double milliseconds)
	{
		if (!(milliseconds <= 0.0))
		{
			long timestamp = Stopwatch.GetTimestamp();
			if (milliseconds > 1.5)
			{
				Sleep(milliseconds - 1.0);
			}
			while (Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds < milliseconds)
			{
				Thread.SpinWait(50);
			}
		}
	}

	private void Sleep(double milliseconds)
	{
		long dueTime = -(long)(milliseconds * 10000.0);
		if (_timer != IntPtr.Zero && Native.SetWaitableTimer(_timer, ref dueTime, 0, IntPtr.Zero, IntPtr.Zero, resume: false))
		{
			Native.WaitForSingleObject(_timer, 1000u);
		}
		else
		{
			Thread.Sleep(1);
		}
	}

	public void Dispose()
	{
		Close();
		_quit = true;
		_wake.Set();
		if (_thread.Join(1000) && _timer != IntPtr.Zero)
		{
			Native.CloseHandle(_timer);
		}
	}
}
