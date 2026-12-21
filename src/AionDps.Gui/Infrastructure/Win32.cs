using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AionDps.Gui.Infrastructure;

internal static class Win32
{
	public struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	public struct MONITORINFO
	{
		public int cbSize;

		public RECT rcMonitor;

		public RECT rcWork;

		public uint dwFlags;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	public struct NOTIFYICONDATA
	{
		public int cbSize;

		public nint hWnd;

		public int uID;

		public int uFlags;

		public int uCallbackMessage;

		public nint hIcon;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
		public string szTip;

		public int dwState;

		public int dwStateMask;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
		public string szInfo;

		public int uVersion;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
		public string szInfoTitle;

		public int dwInfoFlags;

		public Guid guidItem;

		public nint hBalloonIcon;
	}

	public struct POINT
	{
		public int X;

		public int Y;
	}

	public const int GWL_EXSTYLE = -20;

	public const int GWL_STYLE = -16;

	public const int WS_MAXIMIZEBOX = 65536;

	public const int WS_MINIMIZEBOX = 131072;

	public const int WS_EX_TRANSPARENT = 32;

	public const int WS_EX_TOOLWINDOW = 128;

	public const int WS_EX_LAYERED = 524288;

	public const int WS_EX_NOACTIVATE = 134217728;

	public const int WM_EXITSIZEMOVE = 562;

	public const int WM_SIZING = 532;

	public const int WMSZ_TOP = 3;

	public const int WMSZ_BOTTOMRIGHT = 8;

	public const int WM_NCHITTEST = 132;

	public const int WM_DPICHANGED = 736;

	public const int HTTRANSPARENT = -1;

	public const int HTCLIENT = 1;

	public const int HTLEFT = 10;

	public const int HTRIGHT = 11;

	public const int HTTOP = 12;

	public const int HTTOPLEFT = 13;

	public const int HTTOPRIGHT = 14;

	public const int HTBOTTOM = 15;

	public const int HTBOTTOMLEFT = 16;

	public const int HTBOTTOMRIGHT = 17;

	public static readonly nint HWND_TOPMOST = new IntPtr(-1);

	public static readonly nint HWND_NOTOPMOST = new IntPtr(-2);

	public const uint SWP_NOSIZE = 1u;

	public const uint SWP_NOMOVE = 2u;

	public const uint SWP_NOACTIVATE = 16u;

	public const uint SND_ASYNC = 1u;

	public const uint SND_NODEFAULT = 2u;

	public const uint SND_MEMORY = 4u;

	public static readonly nint WAVE_MAPPER = new IntPtr(-1);

	public const uint MONITOR_DEFAULTTONEAREST = 2u;

	public const int NIM_ADD = 0;

	public const int NIM_MODIFY = 1;

	public const int NIM_DELETE = 2;

	public const int NIF_MESSAGE = 1;

	public const int NIF_ICON = 2;

	public const int NIF_TIP = 4;

	public const int WM_TRAYICON = 1057;

	public const int WM_LBUTTONUP = 514;

	public const int WM_RBUTTONUP = 517;

	public const int WM_LBUTTONDBLCLK = 515;

	public const uint MF_STRING = 0u;

	public const uint MF_SEPARATOR = 2048u;

	public const uint MF_CHECKED = 8u;

	public const uint MF_UNCHECKED = 0u;

	public const uint MF_GRAYED = 1u;

	public const uint TPM_RIGHTBUTTON = 2u;

	public const uint TPM_RETURNCMD = 256u;

	public const uint TPM_NONOTIFY = 128u;

	public const int STD_OUTPUT_HANDLE = -11;

	public const int ATTACH_PARENT_PROCESS = -1;

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
	public static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
	public static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	public static extern nint GetForegroundWindow();

	[DllImport("user32.dll", SetLastError = true)]
	public static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW", SetLastError = true)]
	public static extern int GetClassName(nint hWnd, StringBuilder lpClassName, int nMaxCount);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetWindowTextW", SetLastError = true)]
	public static extern int GetWindowText(nint hWnd, StringBuilder lpString, int nMaxCount);

	public static bool IsScreenCaptureActive()
	{
		try
		{
			nint fg = GetForegroundWindow();
			if (fg == IntPtr.Zero)
			{
				return false;
			}
			StringBuilder cls = new StringBuilder(128);
			if (GetClassName(fg, cls, cls.Capacity) > 0)
			{
				string className = cls.ToString();
				if (className.Contains("ScreenClip", StringComparison.OrdinalIgnoreCase)
					|| className.Contains("Snipping", StringComparison.OrdinalIgnoreCase)
					|| className.Contains("Snipper", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			StringBuilder title = new StringBuilder(128);
			if (GetWindowText(fg, title, title.Capacity) > 0)
			{
				string titleText = title.ToString();
				if (titleText.Contains("Screen Snipping", StringComparison.OrdinalIgnoreCase)
					|| titleText.Contains("Snipping Tool", StringComparison.OrdinalIgnoreCase)
					|| titleText.Contains("Ferramenta de Recorte", StringComparison.OrdinalIgnoreCase)
					|| titleText.Contains("Recorte e Esboço", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			GetWindowThreadProcessId(fg, out uint pid);
			if (pid != 0u)
			{
				using Process p = Process.GetProcessById((int)pid);
				string name = p.ProcessName;
				if (name.Equals("ScreenClippingHost", StringComparison.OrdinalIgnoreCase)
					|| name.Equals("SnippingTool", StringComparison.OrdinalIgnoreCase)
					|| name.Equals("ShareX", StringComparison.OrdinalIgnoreCase)
					|| name.Equals("Lightshot", StringComparison.OrdinalIgnoreCase)
					|| name.Equals("Greenshot", StringComparison.OrdinalIgnoreCase)
					|| name.Equals("Flameshot", StringComparison.OrdinalIgnoreCase)
					|| name.Equals("Snipaste", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	[DllImport("winmm.dll", SetLastError = true)]
	public static extern bool PlaySound(nint pszSound, nint hmod, uint fdwSound);

	[DllImport("winmm.dll")]
	public static extern int waveOutSetVolume(nint hwo, uint dwVolume);

	[DllImport("user32.dll")]
	public static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	public static extern bool GetMonitorInfoW(nint hMonitor, ref MONITORINFO lpmi);

	public static void NoSnapMaximize(nint hwnd)
	{
		long num = ((IntPtr)GetWindowLongPtr(hwnd, -16)).ToInt64();
		SetWindowLongPtr(hwnd, -16, new IntPtr(num & -196609));
	}

	public static long SetExStyle(nint hwnd, int bits, bool on)
	{
		long num = ((IntPtr)GetWindowLongPtr(hwnd, -20)).ToInt64();
		long value = (on ? (num | (uint)bits) : (num & (uint)(~bits)));
		SetWindowLongPtr(hwnd, -20, new IntPtr(value));
		return ((IntPtr)GetWindowLongPtr(hwnd, -20)).ToInt64();
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool Shell_NotifyIconW(int dwMessage, ref NOTIFYICONDATA lpData);

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	public static extern uint ExtractIconExW(string lpszFile, int nIconIndex, out nint phiconLarge, out nint phiconSmall, uint nIcons);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	public static extern nint LoadIconW(nint hInstance, nint lpIconName);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool DestroyIcon(nint hIcon);

	[DllImport("user32.dll")]
	public static extern nint CreatePopupMenu();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool DestroyMenu(nint hMenu);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool AppendMenu(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

	[DllImport("user32.dll")]
	public static extern int TrackPopupMenuEx(nint hMenu, uint fuFlags, int x, int y, nint hwnd, nint lptpm);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool GetCursorPos(out POINT lpPoint);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool AttachConsole(int dwProcessId);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static extern bool AllocConsole();
}
