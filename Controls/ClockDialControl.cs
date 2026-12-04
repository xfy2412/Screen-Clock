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

    /// <summary>倒计时目标时间（下一个上课/下课时间点）。为 null 时不绘制倒计时。</summary>
    public DateTime? Target { get; set; }

    private static readonly IBrush FaceBrush = new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0B));
    private static readonly IBrush DialBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7E, 0xFF));

    /// <summary>指针描边色：固定不透明深灰，保证分针描边叠在时针上时能看出轮廓。</summary>
    private static readonly IBrush HandStrokeBrush = new SolidColorBrush(Color.FromRgb(0x48, 0x48, 0x48));

    private static readonly IBrush SectorPurple = new SolidColorBrush(Color.FromRgb(0xB5, 0x8B, 0xFF));
    private static readonly IBrush SectorBlue = new SolidColorBrush(Color.FromRgb(0x6C, 0xB6, 0xFF));
    private static readonly IBrush SectorGreen = new SolidColorBrush(Color.FromRgb(0x55, 0xE0, 0x8A));

    private const double Tau = Math.PI * 2;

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

        // 倒计时扇形 + 两条全半径边界线（绘制在指针下层）
        if (Target is { } target)
        {
            var leftMs = (target - now).TotalMilliseconds;
            if (leftMs > 0)
            {
                double fromFraction, toFraction, sectorRadius;
                IBrush sectorBrush;
                if (leftMs > 45 * 60 * 1000)
                {
                    fromFraction = hour / 12.0;
                    toFraction = (target.Hour % 12 + target.Minute / 60.0) / 12.0;
                    sectorRadius = radius * 0.5 * 0.9;
                    sectorBrush = SectorPurple;
                }
                else if (leftMs > 45 * 1000)
                {
                    fromFraction = minute / 60.0;
                    toFraction = (target.Minute + target.Second / 60.0) / 60.0;
                    sectorRadius = radius * 0.72 * 0.9;
                    sectorBrush = SectorBlue;
                }
                else
                {
                    fromFraction = exactSecond / 60.0;
                    toFraction = (target.Second + target.Millisecond / 1000.0) / 60.0;
                    sectorRadius = radius * 0.82 * 0.9;
                    sectorBrush = SectorGreen;
                }

                // 两条独立全半径线：一条跟随当前指针，一条停在目标
                DrawLine(context, center, radius, fromFraction, 2 * scale, WithAlpha(sectorBrush, 0xAA));
                DrawLine(context, center, radius, toFraction, 2 * scale, WithAlpha(sectorBrush, 0xAA));

                // 扇形（半径=指针长度*0.9）
                DrawSector(context, center, sectorRadius, fromFraction, toFraction, sectorBrush, scale);
            }
        }

        // 指针（带描边边框）
        DrawHand(context, center, radius * 0.5, hour * 30, 6 * scale, scale, DialBrush);
        DrawHand(context, center, radius * 0.72, minute * 6, 4 * scale, scale, DialBrush);
        if (ShowSeconds)
        {
            DrawHand(context, center, radius * 0.82, dialSecond * 6, 2 * scale, scale, AccentBrush, hasTail: true);
        }

        // 中心点（带描边）
        context.DrawEllipse(AccentBrush, new Pen(HandStrokeBrush, 1.5 * scale), center, 4 * scale, 4 * scale);
    }

    private static IBrush WithAlpha(IBrush brush, byte alpha)
    {
        if (brush is ISolidColorBrush solid)
        {
            var c = solid.Color;
            return new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        }

        return brush;
    }

    private static void DrawLine(DrawingContext context, Point center, double length, double fraction, double width, IBrush brush)
    {
        var angle = fraction * Tau - Math.PI / 2;
        context.DrawLine(new Pen(brush, width, lineCap: PenLineCap.Round), center,
            new Point(center.X + Math.Cos(angle) * length, center.Y + Math.Sin(angle) * length));
    }

    private static void DrawSector(DrawingContext context, Point center, double radius, double fromFraction, double toFraction, IBrush brush, double scale)
    {
        var start = fromFraction * Tau - Math.PI / 2;
        var end = toFraction * Tau - Math.PI / 2;
        var sweep = end - start;
        if (sweep <= 0)
        {
            sweep += Tau;
        }

        if (sweep <= 0.0001)
        {
            return;
        }

        // 用逐点折线近似圆弧（Avalonia 的 ArcTo 会自行选择弧心，这里保持与 Canvas 一致的圆心）。
        const int steps = 48;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(center, true);
            for (var i = 0; i <= steps; i++)
            {
                var a = start + sweep * i / steps;
                ctx.LineTo(new Point(center.X + Math.Cos(a) * radius, center.Y + Math.Sin(a) * radius));
            }

            ctx.EndFigure(true);
        }

        context.DrawGeometry(WithAlpha(brush, 0x55), new Pen(brush, 2 * scale), geo);
        context.DrawEllipse(brush, null, center, 4 * scale, 4 * scale);
    }

    private static void DrawHand(DrawingContext context, Point center, double length, double degrees, double width, double scale, IBrush brush, bool hasTail = false)
    {
        var angle = degrees * Math.PI / 180 - Math.PI / 2;

        // 尖端；秒针额外带反向尾巴（时针/分针保持单边，避免动态时显得杂乱）。
        var tip = new Point(center.X + Math.Cos(angle) * length, center.Y + Math.Sin(angle) * length);
        var tail = hasTail
            ? new Point(center.X - Math.Cos(angle) * length * 0.15, center.Y - Math.Sin(angle) * length * 0.15)
            : center;

        var strokeWidth = 1.5 * scale;
        context.DrawLine(new Pen(HandStrokeBrush, width + strokeWidth * 2, lineCap: PenLineCap.Round), tail, tip);
        context.DrawLine(new Pen(brush, width, lineCap: PenLineCap.Round), tail, tip);
    }
}
