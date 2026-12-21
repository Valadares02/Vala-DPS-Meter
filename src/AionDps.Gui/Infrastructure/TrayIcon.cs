using System;
using System.Runtime.InteropServices;
using AionDps.Gui.Resources;

namespace AionDps.Gui.Infrastructure;

internal sealed class TrayIcon : IDisposable
{
	public const int IdShowHide = 1;

	public const int IdResetPos = 2;

	public const int IdResetMeter = 3;

	public const int IdClickThrough = 4;

	public const int IdLockPos = 5;

	public const int IdSetup = 6;

	public const int IdCheckUpdates = 7;

	public const int IdExit = 9;

	private readonly nint _hwnd;

	private nint _icon;

	private bool _added;

	private bool _ownsIcon;

	public bool Added => _added;

	public TrayIcon(nint hwnd, string tip)
	{
		_hwnd = hwnd;
		_icon = LoadAppIcon();
		Win32.NOTIFYICONDATA lpData = New(7);
		lpData.hIcon = _icon;
		lpData.szTip = ((tip.Length > 127) ? tip.Substring(0, 127) : tip);
		_added = Win32.Shell_NotifyIconW(0, ref lpData);
	}

	private Win32.NOTIFYICONDATA New(int flags)
	{
		return new Win32.NOTIFYICONDATA
		{
			cbSize = Marshal.SizeOf<Win32.NOTIFYICONDATA>(),
			hWnd = _hwnd,
			uID = 1,
			uFlags = flags,
			uCallbackMessage = 1057,
			szTip = "",
			szInfo = "",
			szInfoTitle = ""
		};
	}

	private nint LoadAppIcon()
	{
		try
		{
			string processPath = Environment.ProcessPath;
			if (!string.IsNullOrEmpty(processPath) && Win32.ExtractIconExW(processPath, 0, out var phiconLarge, out var phiconSmall, 1u) != 0)
			{
				if (phiconLarge != IntPtr.Zero && phiconLarge != phiconSmall)
				{
					Win32.DestroyIcon(phiconLarge);
				}
				if (phiconSmall != IntPtr.Zero)
				{
					_ownsIcon = true;
					return phiconSmall;
				}
				if (phiconLarge != IntPtr.Zero)
				{
					_ownsIcon = true;
					return phiconLarge;
				}
			}
		}
		catch
		{
		}
		return Win32.LoadIconW(IntPtr.Zero, new IntPtr(32512));
	}

	public int ShowMenu(bool visible, bool clickThrough, bool lockPos, bool allowClientSetup = true)
	{
		nint num = Win32.CreatePopupMenu();
		if (num == IntPtr.Zero)
		{
			return 0;
		}
		try
		{
			Win32.AppendMenu(num, 0u, 1u, visible ? UiMessages.Get("HideOverlay") : UiMessages.Get("ShowOverlay"));
			Win32.AppendMenu(num, 2048u, UIntPtr.Zero, null);
			Win32.AppendMenu(num, (uint)(0 | (clickThrough ? 8 : 0)), 4u, UiMessages.Get("ClickThrough"));
			Win32.AppendMenu(num, (uint)(0 | (lockPos ? 8 : 0)), 5u, UiMessages.Get("LockPosition"));
			Win32.AppendMenu(num, 0u, 2u, UiMessages.Get("ResetWindowPosition"));
			Win32.AppendMenu(num, 2048u, UIntPtr.Zero, null);
			Win32.AppendMenu(num, 0u, 3u, UiMessages.Get("ResetMeter"));
			if (allowClientSetup)
			{
				Win32.AppendMenu(num, 2048u, UIntPtr.Zero, null);
				Win32.AppendMenu(num, 0u, 6u, UiMessages.Get("GameFolderPatch"));
			}
			Win32.AppendMenu(num, 2048u, UIntPtr.Zero, null);
			Win32.AppendMenu(num, 0u, 7u, UiMessages.Get("UpdateCheck"));
			Win32.AppendMenu(num, 2048u, UIntPtr.Zero, null);
			Win32.AppendMenu(num, 0u, 9u, UiMessages.Get("Exit"));
			Win32.GetCursorPos(out var lpPoint);
			Win32.SetForegroundWindow(_hwnd);
			return Win32.TrackPopupMenuEx(num, 258u, lpPoint.X, lpPoint.Y, _hwnd, IntPtr.Zero);
		}
		finally
		{
			Win32.DestroyMenu(num);
		}
	}

	public void ShowBalloon(string title, string message)
	{
		if (!_added)
		{
			return;
		}
		try
		{
			Win32.NOTIFYICONDATA lpData = New(16); // NIF_INFO
			lpData.szInfoTitle = title.Length > 63 ? title.Substring(0, 63) : title;
			lpData.szInfo = message.Length > 255 ? message.Substring(0, 255) : message;
			lpData.dwInfoFlags = 1; // NIIF_INFO
			Win32.Shell_NotifyIconW(1, ref lpData); // NIM_MODIFY
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		if (_added)
		{
			Win32.NOTIFYICONDATA lpData = New(0);
			Win32.Shell_NotifyIconW(2, ref lpData);
			_added = false;
		}
		if (_ownsIcon && _icon != IntPtr.Zero)
		{
			Win32.DestroyIcon(_icon);
			_icon = IntPtr.Zero;
		}
	}
}
