using System;
using System.IO;
using System.Text.Json;

namespace Screen_Clock.Models;

/// <summary>
/// 考务数据的持久化（插件配置目录下的 exam.json）。
/// 与 ClassIsland 档案分离：插件只读写自己这份文件，不切换当前档案。
/// </summary>
public static class ExamStore
{
    private static string? _path;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>当前考务数据。</summary>
    public static ExamData Current { get; private set; } = ExamData.CreateDefault();

    /// <summary>由插件入口调用，指定存储位置并载入已有数据。</summary>
    public static void Initialize(string pluginConfigFolder)
    {
        _path = Path.Combine(pluginConfigFolder, "exam.json");
        try
        {
            if (File.Exists(_path) &&
                JsonSerializer.Deserialize<ExamData>(File.ReadAllText(_path), JsonOptions) is { } loaded)
            {
                Current = loaded;
                EnsureDefaults(Current);
            }
        }
        catch (Exception)
        {
            // 文件损坏时回退默认数据，不阻断插件。
            Current = ExamData.CreateDefault();
        }
    }

    /// <summary>旧版本数据缺少的默认项（如提示信号）补上，不覆盖已有内容。</summary>
    private static void EnsureDefaults(ExamData data)
    {
        var defaults = ExamData.CreateDefault();
        if (data.Subjects.Count == 0)
        {
            data.Subjects = defaults.Subjects;
        }

        if (data.Templates.Count == 0)
        {
            data.Templates = defaults.Templates;
        }

        foreach (var key in new[] { "normal", "foreign" })
        {
            if (!data.Signals.TryGetValue(key, out var signals) || signals.Count == 0)
            {
                data.Signals[key] = defaults.Signals[key];
            }
        }
    }

    /// <summary>保存当前考务数据。</summary>
    public static void Save()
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

            File.WriteAllText(_path, JsonSerializer.Serialize(Current, JsonOptions));
        }
        catch (Exception)
        {
            // 写盘失败时保留内存值，下次保存再试。
        }
    }
}
