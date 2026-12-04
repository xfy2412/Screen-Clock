using System;
using System.IO;
using System.Text.Json;

namespace Screen_Clock.Models;

/// <summary>
/// 手势密码的独立明文存储（与 settings.json 隔离，方便遗忘时直接查看/修改/移除文件）。
/// </summary>
public static class GestureStore
{
    private static string? _path;

    /// <summary>当前手势（点序列，如 "1-2-3-6-9"）。空字符串表示未设置。</summary>
    public static string Pattern { get; private set; } = "";

    /// <summary>是否已设置手势。</summary>
    public static bool IsSet => !string.IsNullOrEmpty(Pattern);

    /// <summary>由插件入口调用，指定存储位置并载入已有手势。</summary>
    public static void Initialize(string pluginConfigFolder)
    {
        _path = Path.Combine(pluginConfigFolder, "gesture.json");
        try
        {
            if (File.Exists(_path))
            {
                var loaded = JsonSerializer.Deserialize<GestureFile>(File.ReadAllText(_path));
                Pattern = loaded?.Pattern ?? "";
            }
        }
        catch (Exception)
        {
            // 文件损坏时视为未设置。
            Pattern = "";
        }
    }

    /// <summary>保存手势（明文）。</summary>
    public static void Save(string pattern)
    {
        Pattern = pattern;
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

            File.WriteAllText(_path, JsonSerializer.Serialize(new GestureFile { Pattern = pattern }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // 写盘失败时保留内存值。
        }
    }

    /// <summary>清除手势。</summary>
    public static void Clear()
    {
        Pattern = "";
        if (_path is not null && File.Exists(_path))
        {
            try
            {
                File.Delete(_path);
            }
            catch (Exception)
            {
                // 删除失败时忽略。
            }
        }
    }

    private sealed class GestureFile
    {
        public string Pattern { get; set; } = "";
    }
}
