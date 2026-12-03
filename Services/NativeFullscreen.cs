using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Screen_Clock.Services;

/// <summary>
/// 把窗口全屏置顶盖住任务栏。用窗口句柄直接 SetWindowPos，不依赖窗口标题。
/// </summary>
public static class NativeFullscreen
{
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    /// <summary>把窗口铺满主屏并置顶（物理像素）。</summary>
    public static void Apply(Window window)
    {
        try
        {
            var handle = window.TryGetPlatformHandle();
            var screen = window.Screens?.Primary;
            if (handle is null || screen is null)
            {
                return;
            }

            var bounds = screen.Bounds;
            SetWindowPos(handle.Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_SHOWWINDOW);
        }
        catch (Exception)
        {
            // 全屏置顶失败时窗口仍以 FullScreen 状态显示，忽略。
        }
    }
}
