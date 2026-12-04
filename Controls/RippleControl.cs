using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Screen_Clock.Controls;

/// <summary>
/// 通知涟漪冲击波：仿官方 RippleEffect，从中心扩散到全屏并淡出（约 600ms）。
/// </summary>
public class RippleControl : Control
{
    private double _triggerMs = -1;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    /// <summary>涟漪颜色（默认取应用全局主题色）。</summary>
    public IBrush Fill { get; set; } = ResolveAccentBrush();

    private static IBrush ResolveAccentBrush()
    {
        if (Application.Current is { } app &&
            app.TryFindResource("AccentFillColorDefaultBrush", out var value) &&
            value is IBrush brush)
        {
            return brush;
        }

        return new SolidColorBrush(Color.FromRgb(0x3D, 0x7E, 0xFF));
    }

    public RippleControl()
    {
        _timer.Tick += (_, _) =>
        {
            if (_triggerMs < 0 || Environment.TickCount64 - _triggerMs > 600)
            {
                _timer.Stop();
            }

            InvalidateVisual();
        };
    }

    public void Trigger()
    {
        _triggerMs = Environment.TickCount64;
        _timer.Stop();
        _timer.Start();
        InvalidateVisual();
    }

    private static double EaseInQuadratic(double t) => t * t;

    private static double EaseInSine(double t) => 1 - Math.Cos(t * Math.PI / 2);

    public override void Render(DrawingContext context)
    {
        if (_triggerMs < 0)
        {
            return;
        }

        var elapsed = Environment.TickCount64 - _triggerMs;
        const double duration = 600;
        if (elapsed > duration)
        {
            return;
        }

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            // 自定义 Control 可能测量尺寸为 0，用顶层窗口尺寸兜底。
            var topLevel = TopLevel.GetTopLevel(this);
            width = topLevel?.Width ?? 0;
            height = topLevel?.Height ?? 0;
        }

        if (width <= 0 || height <= 0)
        {
            return;
        }

        var center = new Point(width / 2, height / 2);
        var t = elapsed / duration;

        // 圆从中心扩散到覆盖全屏（到四角的最大距离），同时淡出。
        var maxRadius = Math.Sqrt(width / 2.0 * width / 2.0 + height / 2.0 * height / 2.0);
        var scale = EaseInQuadratic(t);
        var opacity = 1 - EaseInSine(t);
        var radius = maxRadius * scale;
        if (radius <= 0 || opacity <= 0)
        {
            return;
        }

        var brush = Fill is ISolidColorBrush solid
            ? new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), solid.Color.R, solid.Color.G, solid.Color.B))
            : Fill;
        context.DrawEllipse(brush, null, center, radius, radius);
    }
}
