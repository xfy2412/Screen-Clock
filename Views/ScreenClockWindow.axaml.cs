using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.Templates;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Notification;
using ClassIsland.Shared;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Profile;
using Screen_Clock.Controls;
using Screen_Clock.Models;
using Screen_Clock.Services;

namespace Screen_Clock.Views;

/// <summary>
/// 覆盖全屏的时钟窗口：黑色底、圆形指针钟、等宽字符文本时钟、右下角最小化/关闭按钮。
/// 最小化会把界面缩成始终置顶的小窗，可拖动、双击还原。
/// </summary>
public partial class ScreenClockWindow : Window, INotificationConsumer
{
    private const double MiniWidth = 420;
    private const double MiniHeight = 320;

    /// <summary>
    /// 提醒消费者优先级。主界面提醒行用 -1，时钟要更低才能在全屏时优先接管官方提醒。
    /// </summary>
    private const int NotificationConsumerPriority = -2;

    private readonly DispatcherTimer _dialTimer;
    private readonly Queue<NotificationPlayingTicket> _notificationQueue = new();
    private readonly List<NotificationPlayingTicket> _playingTickets = [];

    private INotificationHostService? _notificationHost;
    private bool _isNotificationPlaying;
    private NotificationRequest? _progressRequest;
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
            Dial.Target = GetNextLessonTarget(now);
            Dial.InvalidateVisual();
            if (_progressRequest is { } progressRequest)
            {
                // 正文提醒的倒计时进度：官方 LeftProgress 由提醒后台服务按秒刷新。
                NotificationProgress.Value = Math.Clamp(progressRequest.LeftProgress, 0, 1);
            }

            if (now.Second != _lastTextSecond)
            {
                _lastTextSecond = now.Second;
                UpdateText();
            }
        };
        _dialTimer.Start();

        UpdateText();
    }

    /// <summary>下一个上课/下课时间点：上课中取下一课间（下课），否则取下一节课开始。</summary>
    private static DateTime? GetNextLessonTarget(DateTime now)
    {
        var lessons = IAppHost.TryGetService<ILessonsService>();
        if (lessons == null)
        {
            return null;
        }

        var item = lessons.CurrentState == TimeState.OnClass
            ? lessons.NextBreakingTimeLayoutItem
            : lessons.NextClassTimeLayoutItem;
        if (item is null || item == TimeLayoutItem.Empty || item.StartTime == TimeSpan.Zero)
        {
            return null;
        }

        var target = now.Date + item.StartTime;
        if (target <= now)
        {
            target = target.AddDays(1);
        }

        return target;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        // 铺满主屏并置顶，确保盖住任务栏。
        NativeFullscreen.Apply(this);
        // 打开时淡入（初始 Opacity 为 0，这里触发过渡）。
        RootBorder.Opacity = 1;

        // 接管官方提醒管道：主界面被隐藏期间，上下课/天气/集控等提醒都在时钟上显示。
        if (IsNotificationDisplayEnabled)
        {
            AttachNotifications();
        }

        if (!ClockSettings.Current.HideTopBar)
        {
            // 主界面保持可见时，要把它重新提到时钟上面（置顶层已由主界面自己决定）。
            ScheduleMainWindowTopmostRefresh();
        }
    }

    /// <summary>
    /// 让主界面重新确认一次置顶。
    /// 主界面只在自己发生窗口层级变化（WM_WINDOWPOSCHANGED）时才重新置顶；全屏时钟以 Topmost 窗口出现
    /// 不属于主界面的层级变化，所以主界面会被时钟盖住（表现为“没隐藏主界面却看不到”）。
    /// 这里直接调用主窗口自己的层级检查逻辑，它内部会按「窗口层级=置顶」的设置决定是否重新置顶。
    /// </summary>
    private static void RefreshMainWindowTopmost()
    {
        try
        {
            var services = IAppHost.Host?.Services;
            var mainWindowType = Type.GetType("ClassIsland.MainWindow, ClassIsland");
            if (services is null || mainWindowType is null)
            {
                return;
            }

            var mainWindow = services.GetService(mainWindowType);
            mainWindowType
                .GetMethod("ReCheckTopmostState", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(mainWindow, null);
        }
        catch (Exception)
        {
            // 主界面置顶刷新失败不影响时钟本身。
        }
    }

    /// <summary>等时钟窗口先完成 Topmost 生效，再刷新主界面置顶。</summary>
    private static void ScheduleMainWindowTopmostRefresh()
    {
        DispatcherTimer.RunOnce(RefreshMainWindowTopmost, TimeSpan.FromMilliseconds(150));
    }

    #region 官方提醒消费

    /// <summary>待播放的提醒数量（提醒主机据此决定是否继续推送）。</summary>
    public int QueuedNotificationCount => _notificationQueue.Count;

    /// <summary>
    /// 只在小窗以外的全屏时钟上接管提醒；正在播放时暂不接收（与主界面提醒行一致，
    /// 由提醒主机排队，播完再 Pull）。
    /// </summary>
    public bool AcceptsNotificationRequests =>
        !_isMiniMode && !_isClosing && !_isNotificationPlaying && IsVisible &&
        _notificationHost is not null && IsNotificationDisplayEnabled;

    /// <summary>说明文字区域的显示条件：主界面必须被隐藏，否则主界面自己就有信息。</summary>
    private static bool IsStatusTextEnabled =>
        ClockSettings.Current.HideTopBar && ClockSettings.Current.ShowStatusText;

    /// <summary>课程信息文本的显示条件：说明文字区域开着且模板非空。</summary>
    private static bool IsScheduleTextEnabled =>
        IsStatusTextEnabled && !string.IsNullOrWhiteSpace(ClockSettings.Current.ScheduleTextTemplate);

    /// <summary>是否需要在时钟上显示提醒：依赖说明文字区域开着（与课程信息文本同级）。</summary>
    private static bool IsNotificationDisplayEnabled =>
        IsStatusTextEnabled && ClockSettings.Current.ShowNotifications;

    public void ReceiveNotifications(IReadOnlyList<NotificationPlayingTicket> notificationRequests)
    {
        foreach (var ticket in notificationRequests)
        {
            _notificationQueue.Enqueue(ticket);
            _playingTickets.Add(ticket);
        }

        _ = ProcessNotificationQueueAsync();
    }

    private void AttachNotifications()
    {
        if (_notificationHost is not null)
        {
            return;
        }

        _notificationHost = IAppHost.TryGetService<INotificationHostService>();
        _notificationHost?.RegisterNotificationConsumer(this, NotificationConsumerPriority);
    }

    /// <summary>注销消费者；正在播放的提醒退回提醒主机，由其它消费者接手。</summary>
    private void DetachNotifications()
    {
        _notificationHost?.UnregisterNotificationConsumer(this);
        _notificationHost = null;

        foreach (var ticket in _playingTickets)
        {
            ticket.Cancel();
        }

        _playingTickets.Clear();
        _notificationQueue.Clear();
        HideNotificationVisuals();
    }

    private async Task ProcessNotificationQueueAsync()
    {
        if (_isNotificationPlaying)
        {
            return;
        }

        _isNotificationPlaying = true;
        try
        {
            while (_notificationQueue.Count > 0)
            {
                var ticket = _notificationQueue.Dequeue();
                try
                {
                    await PlayTicketAsync(ticket);
                }
                catch (OperationCanceledException)
                {
                    // 提醒被取消（关闭时钟/进入小窗），由提醒主机重新派发。
                }
                finally
                {
                    _playingTickets.Remove(ticket);
                    HideNotificationVisuals();
                }

                if (_isClosing)
                {
                    break;
                }

                var next = _notificationHost?.PullNotificationRequests();
                if (next is null)
                {
                    continue;
                }

                foreach (var item in next)
                {
                    _notificationQueue.Enqueue(item);
                    _playingTickets.Add(item);
                }
            }
        }
        finally
        {
            _isNotificationPlaying = false;
            HideNotificationVisuals();
            UpdateScheduleText();
        }
    }

    /// <summary>
    /// 播放一张提醒票证：遮罩 → 正文，时长、语音与音效由官方票证负责。
    /// 时钟上不画顶部横条，两部分内容都显示在课程信息的位置。
    /// </summary>
    private async Task PlayTicketAsync(NotificationPlayingTicket ticket)
    {
        var request = ticket.Request;

        if (request.MaskContent.Duration > TimeSpan.Zero)
        {
            var mask = request.MaskContent;
            PreProcessContent(mask);
            ShowNotificationContent(mask, null);
            PlayRipple(mask, ticket.Settings.IsNotificationEffectEnabled);
            await ticket.ProcessMask();
            await HideNotificationContentAsync();
        }

        if (request.OverlayContent is { } overlay && overlay.Duration > TimeSpan.Zero)
        {
            PreProcessContent(overlay);
            ShowNotificationContent(overlay, request);
            await ticket.ProcessOverlay();
            await HideNotificationContentAsync();
        }
    }

    /// <summary>内容模板与主界面提醒行一致：把资源键解析成当前主题里的 DataTemplate。</summary>
    private void PreProcessContent(NotificationContent content)
    {
        if (content.ContentTemplateResourceKey is { } key && this.TryFindResource(key, out var template))
        {
            content.ContentTemplate = template as DataTemplate;
        }
    }

    private void PlayRipple(NotificationContent mask, bool effectEnabled)
    {
        if (!effectEnabled || !IsGlobalNotificationEffectAllowed())
        {
            return;
        }

        if (mask.Color is { } color)
        {
            NotificationRipple.Fill = color;
        }

        NotificationRipple.Trigger();
    }

    /// <summary>在课程信息位置显示一段提醒内容；request 不为 null 时同时显示倒计时进度。</summary>
    private void ShowNotificationContent(NotificationContent content, NotificationRequest? request)
    {
        SchedulePanel.IsVisible = false;
        OverlayPresenter.Content = content.Content;
        OverlayPresenter.ContentTemplate = content.ContentTemplate;
        NotificationProgress.IsVisible = request is not null;
        NotificationProgress.Value = request is null ? 0 : Math.Clamp(request.LeftProgress, 0, 1);
        _progressRequest = request;
        NotificationPanel.IsVisible = true;
        NotificationPanel.Opacity = 1;
    }

    private async Task HideNotificationContentAsync()
    {
        NotificationPanel.Opacity = 0;
        await Task.Delay(200);
        NotificationPanel.IsVisible = false;
        _progressRequest = null;
        OverlayPresenter.Content = null;
    }

    private void HideNotificationVisuals()
    {
        NotificationPanel.IsVisible = false;
        NotificationPanel.Opacity = 0;
        OverlayPresenter.Content = null;
        _progressRequest = null;
    }

    /// <summary>主程序设置「允许提醒效果」；读不到时按允许处理。</summary>
    private static bool IsGlobalNotificationEffectAllowed()
    {
        try
        {
            var service = FindSettingsService();
            if (service is null)
            {
                return true;
            }

            var settings = service.Value.ServiceType.GetProperty("Settings")?.GetValue(service.Value.Service);
            return settings?.GetType().GetProperty("AllowNotificationEffect")?.GetValue(settings) as bool? ?? true;
        }
        catch (Exception)
        {
            return true;
        }
    }

    #endregion

    private void OnClosed(object? sender, EventArgs e)
    {
        _dialTimer.Stop();
        DetachNotifications();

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
        // 小窗模式下交还提醒：主界面此时已恢复可见，提醒回到主界面提醒行。
        if (_isMiniMode)
        {
            DetachNotifications();
        }
        else
        {
            AttachNotifications();
        }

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
            // 从隐藏切回显示时，主界面同样需要重新置顶才能盖住时钟。
            ScheduleMainWindowTopmostRefresh();
        }

        // 设置链变化时同步提醒接管状态与说明文字。
        if (!_isMiniMode && IsNotificationDisplayEnabled)
        {
            AttachNotifications();
        }
        else
        {
            DetachNotifications();
        }

        UpdateScheduleText();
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
            Dial.IsVisible = false;            TextClock.FontSize = 40 * miniScale;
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
        UpdateScheduleText();
    }

    /// <summary>根据课程状态填充课程信息文本与当前时间段进度（小窗/提醒播放期间不显示）。</summary>
    private void UpdateScheduleText()
    {
        if (_isMiniMode || _isNotificationPlaying || !IsScheduleTextEnabled)
        {
            SchedulePanel.IsVisible = false;
            return;
        }

        var template = ClockSettings.Current.ScheduleTextTemplate;
        if (string.IsNullOrWhiteSpace(template))
        {
            SchedulePanel.IsVisible = false;
            return;
        }

        var lessons = IAppHost.TryGetService<ILessonsService>();
        if (lessons is null ||
            lessons.CurrentTimeLayoutItem == TimeLayoutItem.Empty ||
            !lessons.IsLessonConfirmed)
        {
            SchedulePanel.IsVisible = false;
            return;
        }

        var item = lessons.CurrentTimeLayoutItem;
        var name = lessons.CurrentSubject?.Name ?? "暂无课程";
        var endText = $"{item.EndTime.Hours:00}:{item.EndTime.Minutes:00}";
        ScheduleText.Text = template
            .Replace("{科目名称/课间名称}", name)
            .Replace("{HH:MM}", endText);

        // 当前时间段总进度
        var now = GetNow().TimeOfDay;
        var lapsed = (now - item.StartTime).TotalSeconds;
        var total = (item.EndTime - item.StartTime).TotalSeconds;
        ScheduleProgress.Value = total > 0
            ? Math.Clamp(lapsed / total * 100, 0, 100)
            : 0;

        SchedulePanel.IsVisible = true;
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
