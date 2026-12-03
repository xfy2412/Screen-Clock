using Screen_Clock.Views;

namespace Screen_Clock.Services;

/// <summary>
/// 全屏时钟窗口的管理器，保证同一时间只有一个实例。
/// </summary>
public sealed class ClockWindowManager
{
    /// <summary>全局单例。</summary>
    public static ClockWindowManager Instance { get; } = new();

    private ScreenClockWindow? _window;

    /// <summary>打开全屏时钟；已打开时把现有窗口激活。</summary>
    public void Show()
    {
        if (_window is { } existing)
        {
            if (existing.IsVisible)
            {
                existing.Activate();
            }
            else
            {
                _window = null;
            }
            return;
        }

        _window = new ScreenClockWindow();
        _window.Closed += (_, _) => _window = null;
        _window.Show();
    }

    /// <summary>小窗大小设置变化时，实时重新应用到当前小窗。</summary>
    public void RefreshMiniScale()
    {
        _window?.RefreshMiniScale();
    }
}
