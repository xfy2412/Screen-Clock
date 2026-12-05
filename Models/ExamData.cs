using System;
using System.Collections.Generic;

namespace Screen_Clock.Models;

/// <summary>一场考试的时间安排（时间表模板里的一项）。</summary>
public class ExamSession
{
    /// <summary>开始时间（HH:mm）。</summary>
    public string Start { get; set; } = "09:00";

    /// <summary>结束时间（HH:mm）。</summary>
    public string End { get; set; } = "11:00";

    /// <summary>默认科目名（可空）。</summary>
    public string Subject { get; set; } = "";

    /// <summary>信号模板：normal 或 foreign。</summary>
    public string Variant { get; set; } = "normal";

    /// <summary>是否跳过考前提示（预备铃/拆封/发卷）。</summary>
    public bool SkipPreExamSignals { get; set; }
}

/// <summary>时间表模板：只描述时间与信号，不绑定科目顺序。</summary>
public class ExamTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "";

    public List<ExamSession> Sessions { get; set; } = new();
}

/// <summary>科目（全局共享）。</summary>
public class ExamSubject
{
    public string Name { get; set; } = "";

    /// <summary>简称，用于科目盘方块。</summary>
    public string Initial { get; set; } = "";

    public bool IsOutDoor { get; set; }
}

/// <summary>一次考试项目：考场号、日期安排与科目顺序。</summary>
public class ExamProject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "";

    /// <summary>考试编号。</summary>
    public string Number { get; set; } = "";

    /// <summary>考场号（本次考试期间固定）。</summary>
    public string Room { get; set; } = "";

    /// <summary>日期（yyyy-MM-dd）→ 时间表模板 Id。</summary>
    public Dictionary<string, string> Dates { get; set; } = new();

    /// <summary>按场次时间顺序排列的科目名。</summary>
    public List<string> SubjectOrder { get; set; } = new();
}

/// <summary>一条提示信号（三铃四哨/三铃三哨里的一项）。</summary>
public class ExamSignal
{
    /// <summary>相对基准：start（开考）或 end（终了）。</summary>
    public string From { get; set; } = "start";

    /// <summary>相对基准的偏移（秒，负数表示之前）。</summary>
    public int Offset { get; set; }

    /// <summary>信号类型：bell（铃）或 whistle（哨）。</summary>
    public string Kind { get; set; } = "bell";

    /// <summary>提示文案。</summary>
    public string Text { get; set; } = "";
}
/// <summary>考务数据根对象，整体保存到插件配置目录的 exam.json。</summary>
public class ExamData
{
    public List<ExamSubject> Subjects { get; set; } = new();

    public List<ExamTemplate> Templates { get; set; } = new();

    public List<ExamProject> Projects { get; set; } = new();

    /// <summary>提示信号模板：normal 普通、foreign 外语。</summary>
    public Dictionary<string, List<ExamSignal>> Signals { get; set; } = new();

    /// <summary>创建一套带推荐值的默认数据（首次使用）。</summary>
    public static ExamData CreateDefault()
    {
        var data = new ExamData
        {
            Subjects =
            [
                new ExamSubject { Name = "语文", Initial = "语" },
                new ExamSubject { Name = "数学", Initial = "数" },
                new ExamSubject { Name = "外语", Initial = "外" },
                new ExamSubject { Name = "物理", Initial = "物" },
                new ExamSubject { Name = "历史", Initial = "史" },
                new ExamSubject { Name = "政治", Initial = "政" },
                new ExamSubject { Name = "地理", Initial = "地" },
                new ExamSubject { Name = "化学", Initial = "化" },
                new ExamSubject { Name = "生物", Initial = "生" }
            ],
            Templates =
            [
                new ExamTemplate
                {
                    Name = "高考标准时一",
                    Sessions =
                    [
                        new ExamSession { Start = "09:00", End = "11:30", Subject = "语文" },
                        new ExamSession { Start = "15:00", End = "17:00", Subject = "数学" }
                    ]
                },
                new ExamTemplate
                {
                    Name = "高考标准时二",
                    Sessions =
                    [
                        new ExamSession { Start = "09:00", End = "10:15" },
                        new ExamSession { Start = "15:00", End = "17:00", Subject = "外语", Variant = "foreign" }
                    ]
                },
                new ExamTemplate
                {
                    Name = "上2h · 下3→2×75",
                    Sessions =
                    [
                        new ExamSession { Start = "09:00", End = "11:00" },
                        new ExamSession { Start = "15:00", End = "16:15", SkipPreExamSignals = true },
                        new ExamSession { Start = "16:25", End = "17:40" }
                    ]
                },
                new ExamTemplate
                {
                    Name = "上2h · 下2.5→2×75",
                    Sessions =
                    [
                        new ExamSession { Start = "09:00", End = "11:00" },
                        new ExamSession { Start = "14:30", End = "15:45", SkipPreExamSignals = true },
                        new ExamSession { Start = "15:50", End = "17:05" }
                    ]
                },
                new ExamTemplate
                {
                    Name = "上2h · 下2.5→2h",
                    Sessions =
                    [
                        new ExamSession { Start = "09:00", End = "11:00" },
                        new ExamSession { Start = "14:30", End = "16:30" }
                    ]
                },
                new ExamTemplate
                {
                    Name = "上2h+75 · 下2h",
                    Sessions =
                    [
                        new ExamSession { Start = "08:00", End = "10:00" },
                        new ExamSession { Start = "10:30", End = "11:45" },
                        new ExamSession { Start = "14:30", End = "16:30" }
                    ]
                }
            ]
        };

        data.Signals["normal"] =
        [
            new ExamSignal { From = "start", Offset = -1200, Kind = "bell", Text = "预备铃：考生进场" },
            new ExamSignal { From = "start", Offset = -600, Kind = "whistle", Text = "拆封试卷" },
            new ExamSignal { From = "start", Offset = -300, Kind = "whistle", Text = "分发试卷" },
            new ExamSignal { From = "start", Offset = 0, Kind = "bell", Text = "开考" },
            new ExamSignal { From = "start", Offset = 900, Kind = "whistle", Text = "迟到考生禁止入场" },
            new ExamSignal { From = "end", Offset = -900, Kind = "whistle", Text = "距结束 15 分钟" },
            new ExamSignal { From = "end", Offset = 0, Kind = "bell", Text = "考试结束" }
        ];
        data.Signals["foreign"] =
        [
            new ExamSignal { From = "start", Offset = -1800, Kind = "bell", Text = "预备铃：组织入场" },
            new ExamSignal { From = "start", Offset = -900, Kind = "whistle", Text = "禁止迟到入场 · 分发答题卡" },
            new ExamSignal { From = "start", Offset = -600, Kind = "whistle", Text = "分发试卷 · 听力试听" },
            new ExamSignal { From = "start", Offset = 0, Kind = "bell", Text = "开考（听力开始）" },
            new ExamSignal { From = "end", Offset = -900, Kind = "whistle", Text = "距结束 15 分钟" },
            new ExamSignal { From = "end", Offset = 0, Kind = "bell", Text = "考试结束" }
        ];

        return data;
    }
}
