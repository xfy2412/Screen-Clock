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

    public static readonly StyledProperty<bool> SmoothSecondsProperty =
        AvaloniaProperty.Register<ClockDialControl, bool>(nameof(SmoothSeconds), true);

    /// <summary>是否绘制秒针。</summary>
    public bool ShowSeconds
    {
        get => GetValue(ShowSecondsProperty);
        set => SetValue(ShowSecondsProperty, value);
    }

    /// <summary>秒针是否连续平滑转动；关闭时为石英模式（秒针每秒整格跳）。</summary>
    public bool SmoothSeconds
    {
        get => GetValue(SmoothSecondsProperty);
        set => SetValue(SmoothSecondsProperty, value);
    }

    /// <summary>绘制用的当前时间（窗口每帧传入，支持应用内时间服务）。</summary>
    public DateTime Now { get; set; } = DateTime.Now;

    private static readonly IBrush FaceBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0B));
    private static readonly IBrush DialBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7E, 0xFF));

    /// <summary>指针描边色：固定不透明深灰，保证分针描边叠在时针上时能看出轮廓。</summary>
    private static readonly IBrush HandStrokeBrush = new SolidColorBrush(Color.FromRgb(0x48, 0x48, 0x48));

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0)
        {
            return;
        }

        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = size / 2 - 4;
        var now = Now;

        // 秒针：平滑模式连续转动；石英模式整秒跳（分针/时针始终连续）。
        var exactSecond = now.Second + now.Millisecond / 1000.0;
        var dialSecond = SmoothSeconds ? exactSecond : now.Second;
        var minute = now.Minute + exactSecond / 60.0;
        var hour = now.Hour % 12 + minute / 60.0;

        // 表盘底与外圈。按预览程序（220px 表盘）的样式等比缩放，避免大表盘上线宽显得太细。
        var scale = size / 220.0;
        context.DrawEllipse(FaceBrush, new Pen(DialBrush, 2 * scale), center, radius, radius);

        // 60 格刻度，整点刻度更粗更长
        for (var i = 0; i < 60; i++)
        {
            var angle = Math.PI * 2 * i / 60 - Math.PI / 2;
            var length = (i % 5 == 0 ? 14 : 7) * scale;
            var outer = radius - 10 * scale;
            var inner = outer - length;
            context.DrawLine(
                new Pen(DialBrush, (i % 5 == 0 ? 2 : 1) * scale),
                new Point(center.X + Math.Cos(angle) * outer, center.Y + Math.Sin(angle) * outer),
                new Point(center.X + Math.Cos(angle) * inner, center.Y + Math.Sin(angle) * inner));
        }

        // 指针（带描边边框）
        DrawHand(context, center, radius * 0.5, hour * 30, 6 * scale, scale, DialBrush);
        DrawHand(context, center, radius * 0.72, minute * 6, 4 * scale, scale, DialBrush);
        if (ShowSeconds)
        {
            DrawHand(context, center, radius * 0.82, dialSecond * 6, 2 * scale, scale, AccentBrush);
        }

        // 中心点（带描边）
        context.DrawEllipse(AccentBrush, new Pen(HandStrokeBrush, 1.5 * scale), center, 4 * scale, 4 * scale);
    }

    private static void DrawHand(DrawingContext context, Point center, double length, double degrees, double width, double scale, IBrush brush)
    {
        var angle = degrees * Math.PI / 180 - Math.PI / 2;
        var tip = new Point(center.X + Math.Cos(angle) * length, center.Y + Math.Sin(angle) * length);
        var strokeWidth = 1.5 * scale;
        context.DrawLine(new Pen(HandStrokeBrush, width + strokeWidth * 2, lineCap: PenLineCap.Round), center, tip);
        context.DrawLine(new Pen(brush, width, lineCap: PenLineCap.Round), center, tip);
    }
}
