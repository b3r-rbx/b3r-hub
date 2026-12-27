using System.Runtime.InteropServices;

namespace B3RHub.Core;

internal static class Native
{
	public struct INPUT
	{
		public uint Type;

		public InputUnion U;
	}

	[StructLayout(LayoutKind.Explicit)]
	public struct InputUnion
	{
		[FieldOffset(0)]
		public MOUSEINPUT Mouse;

		[FieldOffset(0)]
		public KEYBDINPUT Keyboard;
	}

	public struct MOUSEINPUT
	{
		public int Dx;

		public int Dy;

		public uint MouseData;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	public struct KEYBDINPUT
	{
		public ushort Vk;

		public ushort Scan;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	public struct POINT
	{
		public int X;

		public int Y;
	}

	public const uint InputMouse = 0u;

	public const uint InputKeyboard = 1u;

	public const uint KeyUp = 2u;

	public const uint ScanCode = 8u;

	public const uint MouseMove = 1u;

	public const uint MouseLeftDown = 2u;

	public const uint MouseLeftUp = 4u;

	public const uint MouseRightDown = 8u;

	public const uint MouseRightUp = 16u;

	public const int WmHotkey = 786;

	public const int WmMouseActivate = 33;

	public const int MaNoActivate = 3;

	public const int GwlExStyle = -20;

	public const long WsExNoActivate = 134217728L;

	public const long WsExToolWindow = 128L;

	public const long WsExTransparent = 32L;

	public const uint ModNoRepeat = 16384u;

	[DllImport("user32.dll")]
	public static extern short GetAsyncKeyState(int key);

	[DllImport("user32.dll")]
	public static extern uint MapVirtualKeyW(uint code, uint type);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool GetCursorPos(out POINT point);

	[DllImport("user32.dll")]
	public static extern nint WindowFromPoint(POINT point);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern uint SendInput(uint count, [In] INPUT[] inputs, int size);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
	public static extern nint GetWindowLongPtr(nint window, int index);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	public static extern nint SetWindowLongPtr(nint window, int index, nint value);

	[DllImport("user32.dll")]
	public static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool SetForegroundWindow(nint window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool IsIconic(nint window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool ShowWindow(nint window, int command);

	[DllImport("user32.dll")]
	public static extern uint GetWindowThreadProcessId(nint window, out uint processId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool UnregisterHotKey(nint window, int id);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	public static extern nint CreateWaitableTimerExW(nint attributes, string? name, uint flags, uint access);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool SetWaitableTimer(nint timer, ref long dueTime, int period, nint callback, nint arg, [MarshalAs(UnmanagedType.Bool)] bool resume);

	[DllImport("kernel32.dll")]
	public static extern uint WaitForSingleObject(nint handle, uint milliseconds);

	[DllImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool CloseHandle(nint handle);
}
