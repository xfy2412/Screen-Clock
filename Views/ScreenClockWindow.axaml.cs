using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;
using Screen_Clock.Controls;
using Screen_Clock.Models;
using Screen_Clock.Services;

namespace Screen_Clock.Views;

/// <summary>
/// 覆盖全屏的时钟窗口：黑色底、圆形指针钟、等宽字符文本时钟、右下角最小化/关闭按钮。
/// 最小化会把界面缩成始终置顶的小窗，可拖动、双击还原。
/// </summary>
public partial class ScreenClockWindow : Window
{
    private const double MiniWidth = 420;
    private const double MiniHeight = 320;

    private readonly DispatcherTimer _dialTimer;
    private int _lastTextSecond = -1;
    private bool _isMiniMode;
    private bool _isTransitioning;
    private bool _isClosing;
    private bool _verifying;
    private Action? _pendingAction;

    /// <summary>打开时钟时记录的主界面可见性，关闭时原样恢复，避免改掉用户的设置。</summary>
    private bool? _originalMainWindowVisible;

    public ScreenClockWindow()
    {
        InitializeComponent();

        var settings = ClockSettings.Current;
        Dial.ShowSeconds = settings.ShowSeconds;
        Dial.SmoothSeconds = settings.SmoothRotation;
        // 小窗始终保留按钮（拖动小窗与长按手势会冲突），全屏时按设置隐藏。
        ButtonBar.IsVisible = _isMiniMode || !settings.HideButtons;
        ImmersiveOverlay.IsVisible = !_isMiniMode && settings.HideButtons;
        // 手势保护启用后，小窗只保留「还原」，隐藏「关闭」（关闭只能先还原回全屏）。
        CloseButton.IsVisible = !(_isMiniMode && settings.VerifyOnClose && GestureStore.IsSet);

        // 记录主界面原始可见性；按设置项决定是否隐藏，关闭时恢复原值。
        _originalMainWindowVisible = GetMainWindowVisible();
        if (settings.HideTopBar)
        {
            SetMainWindowVisible(false);
        }

        MinimizeButton.Click += (_, _) =>
        {
            // 全屏→小窗（最小化）需要验证；小窗→全屏（还原）不需要。
            if (_isMiniMode)
            {
                ToggleMini();
            }
            else
            {
                VerifyOrRun(ToggleMini);
            }
        };
        CloseButton.Click += (_, _) => VerifyOrRun(AnimateClose);
        GesturePad.Completed += OnGestureCompleted;
        ImmersiveOverlay.Triggered += action =>
        {
            if (action == ImmersiveAction.Close)
            {
                VerifyOrRun(AnimateClose);
            }
            else
            {
                VerifyOrRun(ToggleMini);
            }
        };
        KeyDown += OnKeyDown;
        Activated += (_, _) =>
        {
            if (_verifying)
            {
                GesturePad.Focus();
            }
        };
        Opened += OnOpened;
        Closed += OnClosed;
        PointerPressed += OnPointerPressed;
        DoubleTapped += OnDoubleTapped;

        // 表盘 60fps 重绘：平滑模式秒针连续，石英模式分针/时针连续（秒针整秒跳）。
        // 文本时钟也挂在这条时间线上，跨秒时才会更新，保证与秒针在同一秒边界同步。
        _dialTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _dialTimer.Tick += (_, _) =>
        {
            var now = GetNow();
            Dial.Now = now;
            Dial.InvalidateVisual();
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
        // 打开时淡入（初始 Opacity 为 0，这里触发过渡）。
        RootBorder.Opacity = 1;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _dialTimer.Stop();
        // 恢复打开前的可见性，不根据设置项盲目改值。
        if (_originalMainWindowVisible is { } original)
        {
            SetMainWindowVisible(original);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        // 数字/退格/回车由点阵控件内部处理；这里只处理直接退出。
        if (e.Key == Key.Escape)
        {
            AnimateClose();
            e.Handled = true;
        }
    }

    /// <summary>需要验证时先弹出手势面板，验证通过后执行动作。</summary>
    private void VerifyOrRun(Action action)
    {
        if (_verifying || _isTransitioning || _isClosing)
        {
            return;
        }

        if (ClockSettings.Current.VerifyOnClose && GestureStore.IsSet)
        {
            _pendingAction = action;
            ShowGestureOverlay();
            return;
        }

        action();
    }

    private void ShowGestureOverlay()
    {
        _verifying = true;
        // 沉浸模式下长按区与验证点阵重叠，验证期间隐藏长按区。
        ImmersiveOverlay.IsVisible = false;
        var size = Math.Clamp(ClockSettings.Current.GesturePadSize, 60, 300);
        GesturePad.Width = size;
        GesturePad.Height = size;
        GesturePad.Reset();
        GestureHint.Text = "请绘制手势";
        GestureHint.Foreground = Brushes.White;
        GestureOverlay.IsVisible = true;
        GesturePad.Focus();
    }

    private void OnGestureCompleted(string pattern)
    {
        if (!_verifying)
        {
            return;
        }

        if (pattern == GestureStore.Pattern)
        {
            _verifying = false;
            GestureOverlay.IsVisible = false;
            var action = _pendingAction;
            _pendingAction = null;
            action?.Invoke();
            return;
        }

        GestureHint.Text = "手势错误，请重试";
        GestureHint.Foreground = Brushes.OrangeRed;
        GesturePad.PlayError();
        GesturePad.Reset();
    }

    /// <summary>淡出后关闭窗口（打开/关闭都带过渡动画）。</summary>
    private async void AnimateClose()
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        RootBorder.Opacity = 0;
        await Task.Delay(260);
        Close();
    }

    /// <summary>在任意空白位置按下左键即可拖动窗口（按钮区域除外，保证按钮可点击）。</summary>
    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_isMiniMode || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.Source is Control source && source.FindAncestorOfType<Button>(includeSelf: true) is not null)
        {
            return;
        }

        BeginMoveDrag(e);
    }

    /// <summary>双击小窗还原为全屏。</summary>
    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_isMiniMode)
        {
            ToggleMini();
        }
    }

    /// <summary>切换全屏 / 小窗模式。</summary>
    private void ToggleMini()
    {
        if (_isTransitioning)
        {
            return;
        }

        _isMiniMode = !_isMiniMode;
        ApplyMiniState();
    }

    /// <summary>设置变化时实时重新应用（显示项、按钮、小窗布局与全屏行为）。</summary>
    public void ApplySettings()
    {
        var settings = ClockSettings.Current;
        Dial.ShowSeconds = settings.ShowSeconds;
        Dial.SmoothSeconds = settings.SmoothRotation;
        // 小窗始终保留按钮（拖动小窗与长按手势会冲突），全屏时按设置隐藏。
        ButtonBar.IsVisible = _isMiniMode || !settings.HideButtons;
        ImmersiveOverlay.IsVisible = !_isMiniMode && settings.HideButtons;
        // 手势保护启用后，小窗只保留「还原」，隐藏「关闭」（关闭只能先还原回全屏）。
        CloseButton.IsVisible = !(_isMiniMode && settings.VerifyOnClose && GestureStore.IsSet);

        if (_isMiniMode)
        {
            // 小窗模式下实时刷新小窗布局（仅文本、大小）。
            ApplyMiniLayout();
        }
        else if (settings.HideTopBar)
        {
            SetMainWindowVisible(false);
        }
        else
        {
            SetMainWindowVisible(_originalMainWindowVisible ?? true);
        }
    }

    /// <summary>
    /// 切换全屏 / 小窗。先淡出，彻底隐藏后再改变窗口状态，最后淡入，
    /// 避免窗口移动/全屏的瞬间被看到。
    /// </summary>
    private async void ApplyMiniState()
    {
        _isTransitioning = true;
        try
        {
            var settings = ClockSettings.Current;

            // 先淡出，等过渡走完（过渡时长 0.25s）再动窗口。
            RootBorder.Opacity = 0;
            await Task.Delay(260);

            if (_isMiniMode)
            {
                ApplyMiniLayout();
                MinimizeButton.Content = "还原";
                if (_originalMainWindowVisible is { } originalVisible)
                {
                    SetMainWindowVisible(originalVisible);
                }
            }
            else
            {
                RestoreGridRows();
                RootBorder.CornerRadius = new CornerRadius(0);
                RootBorder.BorderThickness = new Thickness(0);
                Dial.IsVisible = true;
                Dial.Width = 420;
                Dial.Height = 420;
                TextClock.FontSize = 72;
                TextClock.VerticalAlignment = VerticalAlignment.Top;
                TextClock.Margin = new Thickness(0, 32, 0, 0);
                ButtonBar.Margin = new Thickness(0, 0, 32, 32);
                MinimizeButton.Content = "最小化";
                WindowState = WindowState.FullScreen;
                NativeFullscreen.Apply(this);
                TextClock.IsHitTestVisible = true;

                if (settings.HideTopBar)
                {
                    SetMainWindowVisible(false);
                }
                else
                {
                    SetMainWindowVisible(_originalMainWindowVisible ?? true);
                }
            }

            // 淡入（主界面淡入后续还会使用，保留过渡动画）。
            RootBorder.Opacity = 1;

            // 小窗/全屏切换后重新应用按钮与沉浸模式的可见性。
            ApplySettings();
        }
        finally
        {
            _isTransitioning = false;
        }
    }

    /// <summary>应用小窗布局（窗口状态、尺寸、位置与文本布局）。</summary>
    private void ApplyMiniLayout()
    {
        var settings = ClockSettings.Current;
        var miniScale = Math.Clamp(settings.MiniScale, 0.5, 2.0);

        WindowState = WindowState.Normal;
        Topmost = true;
        RootBorder.CornerRadius = new CornerRadius(16);
        RootBorder.BorderThickness = new Thickness(1.5);

        if (settings.MiniTextOnly)
        {
            // 仅显示文本：窗口收紧为紧凑的长条，文本占满、按钮在角落。
            Width = 320 * miniScale;
            Height = 120 * miniScale;
            RootGrid.RowDefinitions[0].Height = new GridLength(0);
            RootGrid.RowDefinitions[1].Height = new GridLength(0);
            RootGrid.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            Dial.IsVisible = false;
            TextClock.FontSize = 40 * miniScale;
            TextClock.VerticalAlignment = VerticalAlignment.Center;
            TextClock.Margin = new Thickness(0);
            ButtonBar.Margin = new Thickness(0, 0, 8 * miniScale, 8 * miniScale);
        }
        else
        {
            RestoreGridRows();
            Width = MiniWidth * miniScale;
            Height = MiniHeight * miniScale;
            Dial.IsVisible = true;
            Dial.Width = 180 * miniScale;
            Dial.Height = 180 * miniScale;
            TextClock.FontSize = 28 * miniScale;
            TextClock.VerticalAlignment = VerticalAlignment.Top;
            TextClock.Margin = new Thickness(0, 8 * miniScale, 0, 0);
            ButtonBar.Margin = new Thickness(0, 0, 32 * miniScale, 32 * miniScale);
        }

        // 小窗文本不拦截指针，任何位置（含文本上）都能拖动窗口。
        TextClock.IsHitTestVisible = false;

        if (Screens.Primary is { } screen)
        {
            var scaling = screen.Scaling;
            var width = (int)(Width * scaling);
            var height = (int)(Height * scaling);
            var margin = (int)(16 * scaling);
            Position = new PixelPoint(
                screen.Bounds.X + screen.Bounds.Width - width - margin,
                screen.Bounds.Y + screen.Bounds.Height - height - margin);
        }
    }

    /// <summary>恢复全屏布局的行定义（表盘行 Auto、上下行均分）。</summary>
    private void RestoreGridRows()
    {
        RootGrid.RowDefinitions[0].Height = new GridLength(1, GridUnitType.Star);
        RootGrid.RowDefinitions[1].Height = GridLength.Auto;
        RootGrid.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
    }

    private void UpdateText()
    {
        var now = GetNow();
        TextClock.Text = ClockSettings.Current.ShowSeconds
            ? now.ToString("HH:mm:ss")
            : now.ToString("HH:mm");
    }

    /// <summary>当前时间：按设置使用 ClassIsland 的精确时间服务或系统时间。</summary>
    private static DateTime GetNow()
    {
        if (ClockSettings.Current.UseClassIslandTime &&
            IAppHost.TryGetService<IExactTimeService>() is { } timeService)
        {
            return timeService.GetCurrentLocalDateTime();
        }

        return DateTime.Now;
    }

    /// <summary>读取主界面可见性；无法读取时返回 null（不做恢复）。</summary>
    private static bool? GetMainWindowVisible()
    {
        try
        {
            var service = FindSettingsService();
            if (service is null)
            {
                return null;
            }

            var settings = service.Value.ServiceType.GetProperty("Settings")?.GetValue(service.Value.Service);
            var value = settings?.GetType().GetProperty("IsMainWindowVisible")?.GetValue(settings);
            return value as bool?;
        }
        catch (Exception)
        {
            // 读取失败时不做恢复。
            return null;
        }
    }

    /// <summary>
    /// 通过反射设置主界面可见性。SettingsService 属于主程序集，插件不能直接引用。
    /// </summary>
    private static void SetMainWindowVisible(bool visible)
    {
        try
        {
            var service = FindSettingsService();
            if (service is null)
            {
                return;
            }

            var settings = service.Value.ServiceType.GetProperty("Settings")?.GetValue(service.Value.Service);
            settings?.GetType().GetProperty("IsMainWindowVisible")?.SetValue(settings, visible);
        }
        catch (Exception)
        {
            // 主界面控制失败不影响时钟窗口本身。
        }
    }

    private static (object Service, Type ServiceType)? FindSettingsService()
    {
        var services = IAppHost.Host?.Services;
        if (services is null)
        {
            return null;
        }

        var settingsServiceType = Type.GetType("ClassIsland.Services.SettingsService, ClassIsland");
        if (settingsServiceType is null)
        {
            return null;
        }

        var service = services.GetService(settingsServiceType);
        return service is null ? null : (service, settingsServiceType);
    }
}
