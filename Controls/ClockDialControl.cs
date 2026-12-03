using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Screen_Clock.Controls;

/// <summary>
/// 圆形指针钟表盘。ShowSeconds 控制是否绘制秒针。
/// </summary>
public class ClockDialControl : Control
{
    public static readonly StyledProperty<bool> ShowSecondsProperty =
        AvaloniaProperty.Register<ClockDialControl, bool>(nameof(ShowSeconds), true);

    /// <summary>是否绘制秒针。</summary>
    public bool ShowSeconds
    {
        get => GetValue(ShowSecondsProperty);
        set => SetValue(ShowSecondsProperty, value);
    }

    private static readonly IBrush FaceBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0B));
    private static readonly IBrush DialBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7E, 0xFF));

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0)
        {
            return;
        }

        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = size / 2 - 4;
        var now = DateTime.Now;

        // 表盘底与外圈
        context.DrawEllipse(FaceBrush, new Pen(DialBrush, 2), center, radius, radius);

        // 60 格刻度，整点刻度更粗更长
        for (var i = 0; i < 60; i++)
        {
            var angle = Math.PI * 2 * i / 60 - Math.PI / 2;
            var length = i % 5 == 0 ? 16 : 7;
            var outer = radius - 10;
            var inner = outer - length;
            context.DrawLine(
                new Pen(DialBrush, i % 5 == 0 ? 2 : 1),
                new Point(center.X + Math.Cos(angle) * outer, center.Y + Math.Sin(angle) * outer),
                new Point(center.X + Math.Cos(angle) * inner, center.Y + Math.Sin(angle) * inner));
        }

        // 指针
        DrawHand(context, center, radius * 0.5, (now.Hour % 12 + now.Minute / 60.0) * 30, 6, DialBrush);
        DrawHand(context, center, radius * 0.72, (now.Minute + now.Second / 60.0) * 6, 4, DialBrush);
        if (ShowSeconds)
        {
            DrawHand(context, center, radius * 0.82, now.Second * 6, 2, AccentBrush);
        }

        // 中心点
        context.DrawEllipse(AccentBrush, null, center, 5, 5);
    }

    private static void DrawHand(DrawingContext context, Point center, double length, double degrees, double width, IBrush brush)
    {
        var angle = degrees * Math.PI / 180 - Math.PI / 2;
        var tip = new Point(center.X + Math.Cos(angle) * length, center.Y + Math.Sin(angle) * length);
        context.DrawLine(new Pen(brush, width, lineCap: PenLineCap.Round), center, tip);
    }
}
