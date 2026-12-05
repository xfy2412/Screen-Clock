using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace Screen_Clock.Controls;

/// <summary>
/// 3×3 九点手势点阵。容器用透明背景 Grid 保证可命中，点与连线由自绘子层绘制。
/// 键盘输入默认遮盖（不显示已选点，仅九点整体闪烁反馈），按住 Shift 才显示已输入的点。
/// </summary>
public class GesturePadControl : Grid
{
    /// <summary>手势完成事件（点序列，如 "1-2-3-6-9"）。</summary>
    public event Action<string>? Completed;

    private readonly List<int> _selected = [];
    private readonly GesturePaintControl _paint = new() { IsHitTestVisible = false };
    private readonly DispatcherTimer _flashTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private Point? _pointer;
    private bool _dragging;
    private bool _shiftHeld;

    public GesturePadControl()
    {
        Focusable = true;
        Background = Brushes.Transparent; // 关键：让容器可以命中指针事件
        ClipToBounds = true;
        Children.Add(_paint);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble);
        AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Bubble);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnPadKeyDown, RoutingStrategies.Bubble);
        AddHandler(KeyUpEvent, OnPadKeyUp, RoutingStrategies.Bubble);
        RenderTransform = TransformOperations.Identity;
        Transitions = new Transitions
        {
            new TransformOperationsTransition
            {
                Property = RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(250),
                Easing = new CubicEaseInOut(),
            },
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(250),
                Easing = new CubicEaseInOut(),
            },
        };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            _paint.FlashAll = false;
            _paint.InvalidateVisual();
        };
    }

    private static TransformOperations ParseTransform(string value) => TransformOperations.Parse(value);

    /// <summary>第一次输入完成：点阵先原地缩小，再向左移出（同时淡出消散）；完成后执行回调。</summary>
    public void PlaySlideOutLeft(Action? onDone)
    {
        // 阶段1：原地缩小
        Opacity = 1;
        RenderTransform = ParseTransform("scale(0.5)");
        var shrinkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        shrinkTimer.Tick += (_, _) =>
        {
            shrinkTimer.Stop();
            // 阶段2：保持小尺寸向左移出，同时淡出
            RenderTransform = ParseTransform("scale(0.5) translateX(-120px)");
            Opacity = 0;
            var moveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            moveTimer.Tick += (_, _) =>
            {
                moveTimer.Stop();
                onDone?.Invoke();
            };
            moveTimer.Start();
        };
        shrinkTimer.Start();
    }

    /// <summary>第二个点阵：先保持小尺寸从右侧移入居中（同时淡入），再原地放大。</summary>
    public void PlaySlideInFromRight()
    {
        // 瞬间放到右侧小尺寸、透明（无过渡）
        var transitions = Transitions;
        Transitions = null;
        RenderTransform = ParseTransform("scale(0.5) translateX(120px)");
        Opacity = 0;
        Transitions = transitions;

        // 阶段1：小尺寸从右侧滑入居中，同时淡入
        Dispatcher.UIThread.Post(() =>
        {
            RenderTransform = ParseTransform("scale(0.5) translateX(0px)");
            Opacity = 1;
        }, DispatcherPriority.Render);

        // 阶段2：滑入完成后原地放大
        var growTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        growTimer.Tick += (_, _) =>
        {
            growTimer.Stop();
            RenderTransform = TransformOperations.Identity;
        };
        growTimer.Start();
    }

    /// <summary>输入错误：点阵变红并左右摇动。</summary>
    public void PlayError()
    {
        Opacity = 1;
        _paint.IsError = true;
        _paint.InvalidateVisual();
        var steps = new[] { "-12px", "12px", "-10px", "10px", "-8px", "0px" };
        var index = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        timer.Tick += (_, _) =>
        {
            if (index >= steps.Length)
            {
                timer.Stop();
                _paint.IsError = false;
                _paint.InvalidateVisual();
                return;
            }

            RenderTransform = ParseTransform($"translateX({steps[index]})");
            index++;
        };
        timer.Start();
    }

    /// <summary>把主键盘数字与小键盘数字映射到 1-9；其它按键返回 null。</summary>
    private static int? DigitFromKey(Key key)
    {
        if (key is >= Key.D1 and <= Key.D9)
        {
            return (int)key - (int)Key.D0;
        }

        if (key is >= Key.NumPad1 and <= Key.NumPad9)
        {
            return (int)key - (int)Key.NumPad0;
        }

        return null;
    }

    /// <summary>点阵控件自身的键盘处理（数字/退格/回车、Shift 跟踪），不依赖窗口焦点。</summary>
    private void OnPadKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift)
        {
            // 按住 Shift 随时查看当前已输入的点。
            _shiftHeld = true;
            ShowSelection = true;
            return;
        }

        if (DigitFromKey(e.Key) is { } digit)
        {
            ShowSelection = _shiftHeld;
            InputDigit(digit, _shiftHeld);
            e.Handled = true;
        }
        else if (e.Key == Key.Back)
        {
            ShowSelection = _shiftHeld;
            RemoveLast(_shiftHeld);
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Return)
        {
            Confirm();
            e.Handled = true;
        }
    }

    private void OnPadKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift)
        {
            // 松开 Shift 恢复遮盖（隐藏已输入的点）。
            _shiftHeld = false;
            ShowSelection = false;
        }
    }

    /// <summary>键盘输入一个数字（1-9，对应点阵编号）。reveal 为 true 时显示已选点，否则仅闪烁。</summary>
    public void InputDigit(int digit, bool reveal)
    {
        if (digit is < 1 or > 9 || _selected.Contains(digit))
        {
            return;
        }

        _selected.Add(digit);
        if (reveal)
        {
            SyncPaint(true);
        }
        else
        {
            // 遮盖：记录已选点但不显示，仅整体闪烁；按住 Shift 时仍能显示出来。
            SyncPaint(false);
            Flash();
        }
    }

    /// <summary>退格：删除最后选中的一个点。reveal 为 true 时显示已选点，否则仅闪烁。</summary>
    public void RemoveLast(bool reveal)
    {
        if (_selected.Count == 0)
        {
            return;
        }

        _selected.RemoveAt(_selected.Count - 1);
        if (reveal)
        {
            SyncPaint(true);
        }
        else
        {
            SyncPaint(false);
            Flash();
        }
    }

    /// <summary>确认当前手势（键盘回车或鼠标松开时调用）。</summary>
    public void Confirm()
    {
        var pattern = string.Join("-", _selected);
        _selected.Clear();
        SyncPaint(true);
        if (!string.IsNullOrEmpty(pattern))
        {
            Completed?.Invoke(pattern);
        }
    }

    /// <summary>重置当前输入。</summary>
    public void Reset()
    {
        _selected.Clear();
        SyncPaint(true);
    }

    /// <summary>设置是否显示已选点（键盘 Shift 状态由外部控制）。</summary>
    public bool ShowSelection
    {
        get => _paint.ShowSelection;
        set
        {
            _paint.ShowSelection = value;
            _paint.InvalidateVisual();
        }
    }

    /// <summary>九点整体闪烁一下（遮盖模式的输入反馈）。</summary>
    private void Flash()
    {
        _paint.FlashAll = true;
        _paint.InvalidateVisual();
        _flashTimer.Stop();
        _flashTimer.Start();
    }

    private void SyncPaint(bool showSelection)
    {
        _paint.Selected = _selected.ToArray();
        _paint.ShowSelection = showSelection;
        _paint.InvalidateVisual();
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        Focus();
        e.Pointer.Capture(this);
        _dragging = true;
        _pointer = e.GetPosition(this);
        _selected.Clear();
        SyncPaint(true);
        if (HitTestDot(e.GetPosition(this)) is { } index)
        {
            AddDot(index);
        }
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _pointer = e.GetPosition(this);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
            HitTestDot(e.GetPosition(this)) is { } index)
        {
            AddDot(index);
        }
        else
        {
            SyncPaint(true);
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        _pointer = null;
        e.Pointer.Capture(null);
        Confirm();
    }

    private void AddDot(int index)
    {
        if (!_selected.Contains(index))
        {
            _selected.Add(index);
            SyncPaint(true);
        }
    }

    private int? HitTestDot(Point point)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0)
        {
            size = 200;
        }

        var radius = size * 0.08; // 约 1.15 倍点半径，接近画出的圆
        for (var i = 1; i <= 9; i++)
        {
            var center = GesturePaintControl.GetDotCenter(size, i);
            var dx = point.X - center.X;
            var dy = point.Y - center.Y;
            if (dx * dx + dy * dy <= radius * radius)
            {
                return i;
            }
        }

        return null;
    }
}

/// <summary>手势点阵的自绘层：绘制九点、选中连线与跟随指针的临时线。</summary>
public class GesturePaintControl : Control
{
    public IReadOnlyList<int> Selected { get; set; } = [];

    /// <summary>是否显示已选点与连线（遮盖模式为 false）。</summary>
    public bool ShowSelection { get; set; } = true;

    /// <summary>九点整体闪烁（遮盖模式输入反馈）。</summary>
    public bool FlashAll { get; set; }

    /// <summary>错误状态：点与连线变红。</summary>
    public bool IsError { get; set; }

    /// <summary>拖动时的指针位置（用于实时临时线）。</summary>
    public Point? Pointer { get; set; }

    private static readonly IBrush DotBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
    private static readonly IBrush SelectedDotBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7E, 0xFF));
    private static readonly IBrush LineBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7E, 0xFF));
    private static readonly IBrush TempLineBrush = new SolidColorBrush(Color.FromArgb(115, 0x3D, 0x7E, 0xFF));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0x55, 0x55));

    internal static Point GetDotCenter(double size, int index)
    {
        var margin = size * 0.16;
        var step = (size - margin * 2) / 2;
        var row = (index - 1) / 3;
        var col = (index - 1) % 3;
        return new Point(margin + col * step, margin + row * step);
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0)
        {
            return;
        }

        var dotRadius = size * 0.07;
        var lineWidth = size * 0.02;

        if (ShowSelection)
        {
            var lineBrush = IsError ? ErrorBrush : LineBrush;
            for (var i = 1; i < Selected.Count; i++)
            {
                context.DrawLine(new Pen(lineBrush, lineWidth, lineCap: PenLineCap.Round),
                    GetDotCenter(size, Selected[i - 1]), GetDotCenter(size, Selected[i]));
            }

            // 跟随指针的临时线
            if (Pointer is { } pointer && Selected.Count > 0)
            {
                context.DrawLine(new Pen(TempLineBrush, lineWidth, lineCap: PenLineCap.Round),
                    GetDotCenter(size, Selected[^1]), pointer);
            }
        }

        for (var i = 1; i <= 9; i++)
        {
            var center = GetDotCenter(size, i);
            var lit = FlashAll || (ShowSelection && Selected.Contains(i));
            var brush = IsError ? ErrorBrush : (lit ? SelectedDotBrush : DotBrush);
            context.DrawEllipse(lit || IsError ? brush : null,
                new Pen(brush, size * 0.012),
                center, dotRadius, dotRadius);
        }
    }
}
