using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Screen_Clock.Controls;

public enum ImmersiveAction
{
    Close,
    Minimize,
}

/// <summary>
/// 沉浸模式控件：右下角长按后浮现圆与 L 形轨道，水平左滑（红/关闭）、垂直上滑（绿/最小化），松手触发。
/// </summary>
public class ImmersiveOverlay : Grid
{
    private enum State
    {
        Idle,
        Pressing,
        Active,
        Dragging,
        Cancelling,
    }

    /// <summary>触发关闭或最小化。</summary>
    public event Action<ImmersiveAction>? Triggered;

    private const double HoldMs = 500;
    private const double TrackLen = 170;
    private const double SlotW = 48;
    private const double Threshold = 0.98;
    private const double RevealMs = 300;
    private const double CancelMs = 300;

    private readonly PaintLayer _paint;
    private readonly DispatcherTimer _holdTimer = new() { Interval = TimeSpan.FromMilliseconds(HoldMs) };
    private readonly DispatcherTimer _frameTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    private State _state = State.Idle;
    private Point? _origin;
    private Point? _circle;
    private double _progress;
    private char _axis; // 'h' | 'v' | '\0'
    private double _revealStart;
    private Point? _cancelFrom;
    private double _cancelStart;
    private string _doneText = "";
    private double _doneUntil;

    public ImmersiveOverlay()
    {
        Width = 220;
        Height = 220;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom;
        Margin = new Thickness(0, 0, 24, 24);
        Background = Brushes.Transparent; // 可命中
        ClipToBounds = false;
        _paint = new PaintLayer(this) { IsHitTestVisible = false };
        Children.Add(_paint);

        _holdTimer.Tick += (_, _) =>
        {
            _holdTimer.Stop();
            if (_state == State.Pressing)
            {
                _state = State.Active;
                _revealStart = Environment.TickCount64;
            }
        };
        _frameTimer.Tick += (_, _) =>
        {
            // 回弹结束在定时器里处理（不能在 Render 中调用 Reset/InvalidateVisual）。
            if (_state == State.Cancelling && Environment.TickCount64 - _cancelStart >= CancelMs)
            {
                Reset();
                return;
            }

            _paint.InvalidateVisual();
        };

        AddHandler(PointerPressedEvent, OnPressed, Avalonia.Interactivity.RoutingStrategies.Bubble);
        AddHandler(PointerMovedEvent, OnMoved, Avalonia.Interactivity.RoutingStrategies.Bubble);
        AddHandler(PointerReleasedEvent, OnReleased, Avalonia.Interactivity.RoutingStrategies.Bubble);
    }

    private void Reset()
    {
        _state = State.Idle;
        _origin = null;
        _circle = null;
        _progress = 0;
        _axis = '\0';
        _cancelFrom = null;
        _doneText = "";
        _holdTimer.Stop();
        _frameTimer.Stop();
        _paint.InvalidateVisual();
    }

    private void Trigger(ImmersiveAction action)
    {
        _state = State.Idle;
        _doneText = action == ImmersiveAction.Close ? "已触发关闭" : "已触发最小化";
        _doneUntil = Environment.TickCount64 + 2000;
        _origin = null;
        _circle = null;
        _progress = 0;
        _axis = '\0';
        _holdTimer.Stop();
        _frameTimer.Stop();
        Triggered?.Invoke(action);
        _paint.InvalidateVisual();
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        // 触摸/鼠标长按都走这里；Handled 抑制触摸长按的默认右键菜单。
        e.Handled = true;
        if (_state != State.Idle)
        {
            return;
        }

        var pos = e.GetPosition(this);
        _origin = pos;
        _circle = pos;
        _state = State.Pressing;
        _progress = 0;
        _axis = '\0';
        _holdTimer.Stop();
        _holdTimer.Start();
        _frameTimer.Start();
        e.Pointer.Capture(this);
        _paint.InvalidateVisual();
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_origin is not { } origin || _state is not (State.Pressing or State.Active or State.Dragging))
        {
            return;
        }

        var pos = e.GetPosition(this);
        var dx = pos.X - origin.X;
        var dy = pos.Y - origin.Y;

        if (_state == State.Pressing)
        {
            if (Math.Sqrt(dx * dx + dy * dy) > 20)
            {
                Reset();
            }

            return;
        }

        _state = State.Dragging;
        if (Math.Abs(dx) >= Math.Abs(dy))
        {
            _axis = 'h';
            var d = Math.Max(0, -dx);
            _progress = Math.Min(1, d / TrackLen);
            _circle = new Point(origin.X - Math.Min(d, TrackLen), origin.Y);
        }
        else
        {
            _axis = 'v';
            var d = Math.Max(0, -dy);
            _progress = Math.Min(1, d / TrackLen);
            _circle = new Point(origin.X, origin.Y - Math.Min(d, TrackLen));
        }

        _paint.InvalidateVisual();
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_state == State.Dragging && _progress >= Threshold)
        {
            _frameTimer.Stop();
            Trigger(_axis == 'h' ? ImmersiveAction.Close : ImmersiveAction.Minimize);
            return;
        }

        if (_state is State.Pressing or State.Active or State.Dragging)
        {
            // 回弹 + 淡出
            _cancelFrom = _circle;
            _cancelStart = Environment.TickCount64;
            _state = State.Cancelling;
            _holdTimer.Stop();
            _frameTimer.Start();
            _paint.InvalidateVisual();
        }
    }

    /// <summary>绘制层：圆、L 形轨道、发光与淡出。</summary>
    private sealed class PaintLayer : Control
    {
        private readonly ImmersiveOverlay _owner;

        public PaintLayer(ImmersiveOverlay owner)
        {
            _owner = owner;
        }

        private static readonly IBrush DotGray = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));

        public override void Render(DrawingContext context)
        {
            var owner = _owner;
            if (owner._state is not (State.Active or State.Dragging or State.Cancelling))
            {
                return;
            }

            var ox = owner._origin?.X ?? 0;
            var oy = owner._origin?.Y ?? 0;
            var r = SlotW / 2;
            var xL = ox - TrackLen;
            var yT = oy - TrackLen;

            double reveal = 1;
            double cx = owner._circle?.X ?? ox;
            double cy = owner._circle?.Y ?? oy;
            if (owner._state == State.Cancelling && owner._cancelFrom is { } from)
            {
                var t = Math.Min(1, (Environment.TickCount64 - owner._cancelStart) / CancelMs);
                var ease = 1 - Math.Pow(1 - t, 3);
                cx = from.X + (ox - from.X) * ease;
                cy = from.Y + (oy - from.Y) * ease;
                reveal = 1 - t;
            }
            else if (owner._state == State.Active)
            {
                reveal = Math.Min(1, (Environment.TickCount64 - owner._revealStart) / RevealMs);
            }

            using (context.PushOpacity(reveal))
            {
                var p = owner._progress;
                var hColor = owner._axis == 'h'
                    ? Color.FromArgb(242, 255, (byte)Math.Round(255 - p * 140), (byte)Math.Round(255 - p * 140))
                    : Color.FromArgb(90, 255, 255, 255);
                var vColor = owner._axis == 'v'
                    ? Color.FromArgb(242, (byte)Math.Round(255 - p * 140), 255, (byte)Math.Round(255 - p * 140))
                    : Color.FromArgb(90, 255, 255, 255);

                if (owner._axis == '\0')
                {
                    // 未拖动：暗色完整 L 形轮廓
                    var geo = BuildLPath(ox, oy, r, xL, yT);
                    context.DrawGeometry(new SolidColorBrush(Color.FromArgb(13, 255, 255, 255)),
                        new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 2), geo);
                }
                else if (owner._axis == 'h')
                {
                    DrawSlot(context, xL - r, oy - r, TrackLen + r, SlotW, r, hColor);
                }
                else
                {
                    DrawSlot(context, ox - r, yT - r, SlotW, TrackLen + r, r, vColor);
                }

                // 末端图标
                var iconRed = owner._axis == 'h' && p > 0.6;
                var iconGreen = owner._axis == 'v' && p > 0.6;
                DrawIcon(context, "\u2715", xL, oy, iconRed ? Color.FromRgb(255, 120, 120) : Color.FromArgb(100, 255, 255, 255));
                DrawIcon(context, "\u2014", ox, yT, iconGreen ? Color.FromRgb(120, 255, 150) : Color.FromArgb(100, 255, 255, 255));

                // 圆
                var circleColor = owner._axis == 'h'
                    ? Color.FromRgb(255, (byte)Math.Round(255 - p * 175), (byte)Math.Round(255 - p * 175))
                    : owner._axis == 'v'
                        ? Color.FromRgb((byte)Math.Round(255 - p * 175), 255, (byte)Math.Round(255 - p * 175))
                        : Colors.White;
                context.DrawEllipse(new SolidColorBrush(circleColor), null, new Point(cx, cy), 20, 20);
                context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 3), new Point(cx, cy), 27, 27);

                // 松手触发提示
                if (p >= Threshold)
                {
                    DrawText(context, "松手触发", owner._axis == 'h' ? xL : ox, owner._axis == 'h' ? oy - 40 : yT - 30, 13, Colors.White);
                }
            }

            // 结果提示
            if (owner._state == State.Idle && owner._doneText.Length > 0)
            {
                DrawText(context, owner._doneText, 110, 60, 16, Colors.White);
                if (Environment.TickCount64 > owner._doneUntil)
                {
                    owner._doneText = "";
                }
            }
        }

        private static void DrawSlot(DrawingContext context, double x, double y, double w, double h, double r, Color color)
        {
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(x + r, y), true);
                ctx.LineTo(new Point(x + w - r, y));
                ctx.ArcTo(new Point(x + w, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
                ctx.LineTo(new Point(x + w, y + h - r));
                ctx.ArcTo(new Point(x + w - r, y + h), new Size(r, r), 0, false, SweepDirection.Clockwise);
                ctx.LineTo(new Point(x + r, y + h));
                ctx.ArcTo(new Point(x, y + h - r), new Size(r, r), 0, false, SweepDirection.Clockwise);
                ctx.LineTo(new Point(x, y + r));
                ctx.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise);
                ctx.EndFigure(true);
            }

            var fill = new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B));
            context.DrawGeometry(fill, new Pen(new SolidColorBrush(color), 2), geo);
            // 发光模拟：外圈半透明宽描边
            context.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(60, color.R, color.G, color.B)), 12), geo);
        }

        private static StreamGeometry BuildLPath(double ox, double oy, double r, double xL, double yT)
        {
            var geo = new StreamGeometry();
            using var ctx = geo.Open();
            ctx.BeginFigure(new Point(ox + r, yT), true);
            ctx.LineTo(new Point(ox + r, oy));
            ctx.ArcTo(new Point(ox, oy + r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(xL, oy + r));
            ctx.ArcTo(new Point(xL, oy - r), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.LineTo(new Point(ox - r, oy - r));
            ctx.LineTo(new Point(ox - r, yT));
            ctx.ArcTo(new Point(ox + r, yT), new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(true);
            return geo;
        }

        private static void DrawIcon(DrawingContext context, string text, double x, double y, Color color)
        {
            var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), 26,
                new SolidColorBrush(color));
            context.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
        }

        private static void DrawText(DrawingContext context, string text, double x, double y, double size, Color color)
        {
            var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), size,
                new SolidColorBrush(color));
            context.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
        }
    }
}
