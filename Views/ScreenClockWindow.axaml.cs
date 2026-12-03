using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ClassIsland.Shared;
using Screen_Clock.Models;
using Screen_Clock.Services;

namespace Screen_Clock.Views;

/// <summary>
/// 覆盖全屏的时钟窗口：黑色底、圆形指针钟、等宽字符文本时钟、右下角最小化/关闭按钮。
/// </summary>
public partial class ScreenClockWindow : Window
{
    private readonly DispatcherTimer _dialTimer;
    private int _lastTextSecond = -1;

    public ScreenClockWindow()
    {
        InitializeComponent();

        var settings = ClockSettings.Current;
        Dial.ShowSeconds = settings.ShowSeconds;
        Dial.SmoothSeconds = settings.SmoothRotation;
        ButtonBar.IsVisible = !settings.HideButtons;

        if (settings.HideTopBar)
        {
            SetMainWindowVisible(false);
        }

        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();
        KeyDown += OnKeyDown;
        Opened += OnOpened;
        Closed += OnClosed;

        // 表盘 60fps 重绘：平滑模式秒针连续，石英模式分针/时针连续（秒针整秒跳）。
        // 文本时钟也挂在这条时间线上，跨秒时才会更新，保证与秒针在同一秒边界同步。
        _dialTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _dialTimer.Tick += (_, _) =>
        {
            Dial.InvalidateVisual();
            var now = DateTime.Now;
            if (now.Second != _lastTextSecond)
            {
                _lastTextSecond = now.Second;
                UpdateText();
            }
        };
        _dialTimer.Start();

        UpdateText();
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        // 铺满主屏并置顶，确保盖住任务栏。
        NativeFullscreen.Apply(this);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _dialTimer.Stop();
        if (ClockSettings.Current.HideTopBar)
        {
            SetMainWindowVisible(true);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void UpdateText()
    {
        var now = DateTime.Now;
        TextClock.Text = ClockSettings.Current.ShowSeconds
            ? now.ToString("HH:mm:ss")
            : now.ToString("HH:mm");
    }

    /// <summary>
    /// 通过反射控制顶部主界面的显示。SettingsService 属于主程序集，插件不能直接引用。
    /// </summary>
    private static void SetMainWindowVisible(bool visible)
    {
        try
        {
            var services = IAppHost.Host?.Services;
            if (services is null)
            {
                return;
            }

            var settingsServiceType = Type.GetType("ClassIsland.Services.SettingsService, ClassIsland");
            if (settingsServiceType is null)
            {
                return;
            }

            var service = services.GetService(settingsServiceType);
            if (service is null)
            {
                return;
            }

            var settings = settingsServiceType.GetProperty("Settings")?.GetValue(service);
            settings?.GetType().GetProperty("IsMainWindowVisible")?.SetValue(settings, visible);
        }
        catch (Exception)
        {
            // 主界面控制失败不影响时钟窗口本身。
        }
    }
}
