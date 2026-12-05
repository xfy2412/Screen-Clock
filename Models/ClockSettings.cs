using System;
using System.IO;
using System.Text.Json;

namespace Screen_Clock.Models;

/// <summary>
/// 全屏时钟的设置。持久化到插件配置目录的 settings.json。
/// </summary>
public class ClockSettings
{
    /// <summary>全局设置实例。</summary>
    public static ClockSettings Current { get; private set; } = new();

    /// <summary>时钟是否精确到秒（文本时钟显示秒、表盘绘制秒针）。</summary>
    public bool ShowSeconds { get; set; } = true;

    /// <summary>
    /// 秒针运动方式：开启为纯平滑旋转（连续转动）；关闭为石英模式
    /// （秒针每秒整格跳，分针/时针仍连续平滑）。
    /// </summary>
    public bool SmoothRotation { get; set; } = true;

    /// <summary>最小化后的悬浮小窗是否仅显示文本时钟（隐藏表盘，避免表盘显得太紧凑）。</summary>
    public bool MiniTextOnly { get; set; } = true;

    /// <summary>最小化后悬浮小窗的大小倍率（参考官方「界面缩放」的设置方式）。</summary>
    public double MiniScale { get; set; } = 1.0;

    /// <summary>是否使用 ClassIsland 的精确时间服务（NTP 同步）；关闭则使用系统时间。</summary>
    public bool UseClassIslandTime { get; set; } = true;

    /// <summary>行动与行动组的图标 glyph（FluentIcon 格式，默认时钟图标 E4C4）。</summary>
    public string ActionIconGlyph { get; set; } = "\ue4c4";

    /// <summary>本次启动的全屏时钟在关闭/最小化前是否验证手势密码。</summary>
    public bool VerifyOnClose { get; set; } = false;

    /// <summary>手势点阵的显示尺寸（像素，60~300）。</summary>
    public double GesturePadSize { get; set; } = 60;

    /// <summary>时钟上显示的课程信息文本模板（支持 {科目名称/课间名称} 与 {HH:MM} 变量）。</summary>
    public string ScheduleTextTemplate { get; set; } = "现在是{科目名称/课间名称}时间，将于{HH:MM}结束";

    /// <summary>进入全屏后是否隐藏顶部主界面。</summary>
    public bool HideTopBar { get; set; } = true;

    /// <summary>是否在表盘上方显示说明文字区域（需先隐藏主界面，否则主界面自己就有信息）。</summary>
    public bool ShowStatusText { get; set; } = true;

    /// <summary>是否在时钟上显示 ClassIsland 提醒（上下课/天气/集控等，需先开启说明文字区域）。</summary>
    public bool ShowNotifications { get; set; } = true;

    /// <summary>进入考务页是否需要手势验证（在设置手势后生效）。</summary>
    public bool ProtectExamPage { get; set; } = true;
    /// <summary>是否隐藏右下角按钮（隐藏后仅可通过键盘退出）。</summary>
    public bool HideButtons { get; set; } = false;

    private static string? _path;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>由插件入口调用，指定配置文件位置并载入已有设置。</summary>
    public static void Initialize(string pluginConfigFolder)
    {
        _path = Path.Combine(pluginConfigFolder, "settings.json");
        try
        {
            if (File.Exists(_path) &&
                JsonSerializer.Deserialize<ClockSettings>(File.ReadAllText(_path), JsonOptions) is { } loaded)
            {
                Current = loaded;
            }
        }
        catch (Exception)
        {
            // 配置损坏时回退默认值，不阻断插件。
        }
    }

    /// <summary>把当前设置写回磁盘。</summary>
    public void Save()
    {
        if (_path is null)
        {
            return;
        }

        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception)
        {
            // 写盘失败时忽略，下次保存再试。
        }
    }
}
