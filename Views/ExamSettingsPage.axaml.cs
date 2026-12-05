using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using Screen_Clock.Controls;
using Screen_Clock.Models;

namespace Screen_Clock.Views;

/// <summary>
/// 考务页：考试项目列表、全局资源（科目库/时间表模板/提示信号）、项目详情（日期安排/科目顺序）。
/// 设置了手势密码且开启了「考务页需要手势验证」时，进入前先绘制手势。
/// </summary>
[SettingsPageInfo("screenclock.exam", "考务", "\ue72e", "\ue72e")]
[Group("screenclock.group")]
public partial class ExamSettingsPage : SettingsPageBase
{
    private const int SwitchAnimationMs = 200;
    private const double SwitchOffsetPx = 48;

    private static readonly IBrush RowBackground = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    private static readonly IBrush SelectedRowBackground = new SolidColorBrush(Color.Parse("#243049"));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#3D7EFF"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#9A9A9A"));

    private ExamProject? _selected;
    private int _calYear;
    private int _calMonth;
    private int _orderCursor;
    private string _activeTemplateId = "";
    private string _signalTab = "normal";

    private sealed record SessionRow(string DateKey, string Start, string End, string TemplateName, string DefaultSubject);

    public ExamSettingsPage()
    {
        InitializeComponent();

        var today = DateTime.Today;
        _calYear = today.Year;
        _calMonth = today.Month;
        _activeTemplateId = ExamStore.Current.Templates.FirstOrDefault()?.Id ?? "";

        NewProjectButton.Click += async (_, _) => await CreateProjectAsync();
        BackButton.Click += async (_, _) => await ShowListAsync();
        DeleteProjectButton.Click += async (_, _) => await DeleteProjectAsync();
        PrevMonthButton.Click += (_, _) => ShiftMonth(-1);
        NextMonthButton.Click += (_, _) => ShiftMonth(1);
        TodayButton.Click += (_, _) =>
        {
            var now = DateTime.Today;
            _calYear = now.Year;
            _calMonth = now.Month;
            RenderCalendar();
        };
        FillOrderButton.Click += (_, _) => FillSubjectOrder();
        SaveButton.Click += (_, _) => SaveOnly();
        SaveAndExitButtonDetail.Click += async (_, _) =>
        {
            ExamStore.Save();
            await ShowListAsync();
        };

        AddSubjectButton.Click += (_, _) => AddSubject();
        AddSessionButton.Click += (_, _) => AddTemplateSession();
        NewTemplateButton.Click += (_, _) => CreateTemplate();
        DeleteTemplateButton.Click += (_, _) => DeleteTemplate();
        ImportTemplateButton.Click += async (_, _) => await ImportTemplatesAsync();
        NormalSignalsButton.Click += (_, _) => SwitchSignalTab("normal");
        ForeignSignalsButton.Click += (_, _) => SwitchSignalTab("foreign");
        AddSignalButton.Click += (_, _) => AddSignal();

        NameBox.TextChanged += (_, _) => UpdateSelected(p =>
        {
            p.Name = NameBox.Text ?? "";
            DetailTitle.Text = p.Name;
        });
        NumberBox.TextChanged += (_, _) => UpdateSelected(p => p.Number = NumberBox.Text ?? "");
        RoomBox.TextChanged += (_, _) => UpdateSelected(p => p.Room = RoomBox.Text ?? "");
    }

    /// <summary>页面被设置窗口重新加载（首次进入）时上锁。</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyLockState();
    }

    private void ApplyLockState()
    {
        if (ClockSettings.Current.ProtectExamPage && GestureStore.IsSet)
        {
            ListScroll.IsVisible = false;
            DetailScroll.IsVisible = false;
            LockPanel.IsVisible = true;
            UnlockHost.Children.Clear();
            UnlockHost.Children.Add(VerifyButton.Create("进入考务", "等待独立窗口验证中……", Unlock));
        }
        else
        {
            Unlock();
        }
    }

    private void Unlock()
    {
        LockPanel.IsVisible = false;
        _ = ShowListAsync();
    }

    // ================= 视图切换 =================

    private async Task ShowListAsync()
    {
        if (DetailScroll.IsVisible)
        {
            AnimateOut(DetailScroll, 1);
            await Task.Delay(SwitchAnimationMs);
            DetailScroll.IsVisible = false;
        }

        _selected = null;
        RenderProjects();
        RenderGlobalResources();
        ListScroll.IsVisible = true;
        AnimateIn(ListScroll, -1);
    }

    private async Task ShowProjectAsync(ExamProject project)
    {
        if (ListScroll.IsVisible)
        {
            AnimateOut(ListScroll, -1);
            await Task.Delay(SwitchAnimationMs);
            ListScroll.IsVisible = false;
        }

        _selected = project;
        _orderCursor = 0;
        DetailTitle.Text = project.Name;
        NameBox.Text = project.Name;
        NumberBox.Text = project.Number;
        RoomBox.Text = project.Room;

        var today = DateTime.Today;
        _calYear = today.Year;
        _calMonth = today.Month;
        RenderCalendar();
        RenderSessions();

        DetailScroll.IsVisible = true;
        AnimateIn(DetailScroll, 1);
    }

    private static void AnimateOut(Control control, int direction)
    {
        control.Opacity = 0;
        control.RenderTransform = TransformOperations.Parse($"translateX({direction * SwitchOffsetPx}px)");
    }

    private static void AnimateIn(Control control, int direction)
    {
        var transitions = control.Transitions;
        control.Transitions = null;
        control.Opacity = 0;
        control.RenderTransform = TransformOperations.Parse($"translateX({direction * SwitchOffsetPx}px)");
        control.Transitions = transitions;

        Dispatcher.UIThread.Post(() =>
        {
            control.Opacity = 1;
            control.RenderTransform = TransformOperations.Identity;
        }, DispatcherPriority.Render);
    }

    // ================= 项目列表 =================

    private void RenderProjects()
    {
        ProjectListHost.Children.Clear();
        var projects = ExamStore.Current.Projects;

        if (projects.Count == 0)
        {
            ProjectListHost.Children.Add(new TextBlock
            {
                Text = "还没有考试项目，点右上角「新建考试」。",
                Opacity = 0.6
            });
            return;
        }

        foreach (var project in projects)
        {
            ProjectListHost.Children.Add(CreateProjectRow(project));
        }
    }

    private Control CreateProjectRow(ExamProject project)
    {
        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(new TextBlock
        {
            Text = project.Name,
            FontSize = 14,
            FontWeight = FontWeight.SemiBold
        });

        var meta = string.IsNullOrWhiteSpace(project.Number) ? "未填编号" : project.Number;
        if (!string.IsNullOrWhiteSpace(project.Room))
        {
            meta += " · " + project.Room;
        }
        meta += $" · {project.Dates.Count} 天";
        info.Children.Add(new TextBlock { Text = meta, FontSize = 12, Opacity = 0.6 });

        var enter = new Button { Content = "进入", VerticalAlignment = VerticalAlignment.Center };
        enter.Click += async (_, _) => await ShowProjectAsync(project);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(info, 0);
        Grid.SetColumn(enter, 1);
        grid.Children.Add(info);
        grid.Children.Add(enter);

        return new Border
        {
            Padding = new Thickness(8, 6),
            CornerRadius = new CornerRadius(6),
            Background = RowBackground,
            Child = grid
        };
    }

    private async Task CreateProjectAsync()
    {
        var project = new ExamProject
        {
            Name = "新考试",
            Number = $"EXAM-{ExamStore.Current.Projects.Count + 1}"
        };
        ExamStore.Current.Projects.Add(project);
        ExamStore.Save();
        await ShowProjectAsync(project);
    }

    private async Task DeleteProjectAsync()
    {
        if (_selected is null)
        {
            return;
        }

        ExamStore.Current.Projects.Remove(_selected);
        ExamStore.Save();
        await ShowListAsync();
    }

    private void UpdateSelected(Action<ExamProject> update)
    {
        if (_selected is null)
        {
            return;
        }

        update(_selected);
        ExamStore.Save();
    }

    private void SaveOnly()
    {
        ExamStore.Save();
    }

    // ================= 全局资源 =================

    private void RenderGlobalResources()
    {
        RenderSubjects();
        RenderTemplates();
        RenderSignals();
    }

    // ---------- 科目库 ----------

    private void RenderSubjects()
    {
        SubjectChipsHost.Children.Clear();

        foreach (var subject in ExamStore.Current.Subjects)
        {
            var chip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 6)
            };
            chip.Children.Add(new TextBlock
            {
                Text = subject.Initial,
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = AccentBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            chip.Children.Add(new TextBlock
            {
                Text = subject.Name,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            });

            var remove = new Button
            {
                Content = "✕",
                Padding = new Thickness(4, 0),
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            remove.Classes.Add("subtle");
            var name = subject.Name;
            remove.Click += (_, _) =>
            {
                ExamStore.Current.Subjects.Remove(subject);
                ExamStore.Save();
                RenderSubjects();
            };
            chip.Children.Add(remove);

            SubjectChipsHost.Children.Add(new Border
            {
                Background = RowBackground,
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(10, 4),
                Child = chip
            });
        }
    }

    private void AddSubject()
    {
        var name = SubjectNameBox.Text?.Trim() ?? "";
        if (name.Length == 0)
        {
            return;
        }

        if (ExamStore.Current.Subjects.Any(s => s.Name == name))
        {
            return;
        }

        var initial = SubjectInitialBox.Text?.Trim() ?? "";
        if (initial.Length == 0)
        {
            initial = name[..1];
        }

        ExamStore.Current.Subjects.Add(new ExamSubject { Name = name, Initial = initial });
        SubjectNameBox.Text = "";
        SubjectInitialBox.Text = "";
        ExamStore.Save();
        RenderSubjects();
    }

    // ---------- 时间表模板 ----------

    private void RenderTemplates()
    {
        var templates = ExamStore.Current.Templates;
        if (templates.Count == 0)
        {
            TemplateChipsHost.Children.Clear();
            TemplateSessionHost.Children.Clear();
            return;
        }

        if (templates.All(t => t.Id != _activeTemplateId))
        {
            _activeTemplateId = templates[0].Id;
        }

        TemplateChipsHost.Children.Clear();
        foreach (var template in templates)
        {
            var active = template.Id == _activeTemplateId;
            var chip = new Button
            {
                Content = template.Name,
                Margin = new Thickness(0, 0, 6, 6)
            };
            chip.Classes.Set("accent", active);
            var id = template.Id;
            chip.Click += (_, _) =>
            {
                _activeTemplateId = id;
                RenderTemplates();
            };
            TemplateChipsHost.Children.Add(chip);
        }

        RenderTemplateSessions();
    }

    private void RenderTemplateSessions()
    {
        TemplateSessionHost.Children.Clear();
        var template = ExamStore.Current.Templates.FirstOrDefault(t => t.Id == _activeTemplateId);
        if (template is null)
        {
            return;
        }

        for (var i = 0; i < template.Sessions.Count; i++)
        {
            var session = template.Sessions[i];
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 2)
            };

            row.Children.Add(new TextBox
            {
                Text = session.Start,
                Width = 74,
                VerticalContentAlignment = VerticalAlignment.Center
            });
            var startBox = (TextBox)row.Children[^1];
            startBox.TextChanged += (_, _) =>
            {
                if (TimeSpan.TryParse(startBox.Text, out var ts))
                {
                    session.Start = ts.ToString(@"hh\:mm");
                }
            };

            row.Children.Add(new TextBox
            {
                Text = session.End,
                Width = 74,
                VerticalContentAlignment = VerticalAlignment.Center
            });
            var endBox = (TextBox)row.Children[^1];
            endBox.TextChanged += (_, _) =>
            {
                if (TimeSpan.TryParse(endBox.Text, out var ts))
                {
                    session.End = ts.ToString(@"hh\:mm");
                }
            };

            var subjectNames = ExamStore.Current.Subjects.Select(s => s.Name).ToList();
            subjectNames.Insert(0, "（无）");
            var subjectCombo = new ComboBox
            {
                ItemsSource = subjectNames,
                SelectedIndex = Math.Max(0, subjectNames.IndexOf(string.IsNullOrWhiteSpace(session.Subject) ? "（无）" : session.Subject)),
                MinWidth = 100
            };
            subjectCombo.SelectionChanged += (_, _) =>
            {
                session.Subject = subjectCombo.SelectedIndex <= 0 ? "" : subjectNames[subjectCombo.SelectedIndex];
                ExamStore.Save();
            };
            row.Children.Add(subjectCombo);

            var variantCombo = new ComboBox
            {
                ItemsSource = new List<string> { "普通", "外语" },
                SelectedIndex = session.Variant == "foreign" ? 1 : 0,
                MinWidth = 80
            };
            variantCombo.SelectionChanged += (_, _) =>
            {
                session.Variant = variantCombo.SelectedIndex == 1 ? "foreign" : "normal";
                ExamStore.Save();
            };
            row.Children.Add(variantCombo);

            var skip = new CheckBox
            {
                Content = "无考前哨",
                IsChecked = session.SkipPreExamSignals,
                VerticalAlignment = VerticalAlignment.Center
            };
            skip.IsCheckedChanged += (_, _) =>
            {
                session.SkipPreExamSignals = skip.IsChecked == true;
                ExamStore.Save();
            };
            row.Children.Add(skip);

            var remove = new Button { Content = "✕", VerticalAlignment = VerticalAlignment.Center };
            var sessionRef = session;
            remove.Click += (_, _) =>
            {
                if (template.Sessions.Count <= 1)
                {
                    return;
                }

                template.Sessions.Remove(sessionRef);
                ExamStore.Save();
                RenderTemplates();
            };
            row.Children.Add(remove);

            TemplateSessionHost.Children.Add(row);
        }
    }

    private void AddTemplateSession()
    {
        var template = ExamStore.Current.Templates.FirstOrDefault(t => t.Id == _activeTemplateId);
        if (template is null)
        {
            return;
        }

        template.Sessions.Add(new ExamSession { Start = "09:00", End = "11:00" });
        ExamStore.Save();
        RenderTemplates();
    }

    private void CreateTemplate()
    {
        var template = new ExamTemplate
        {
            Name = $"新模板 {ExamStore.Current.Templates.Count + 1}",
            Sessions = [new ExamSession { Start = "09:00", End = "11:00" }]
        };
        ExamStore.Current.Templates.Add(template);
        _activeTemplateId = template.Id;
        ExamStore.Save();
        RenderTemplates();
    }

    private void DeleteTemplate()
    {
        if (ExamStore.Current.Templates.Count <= 1)
        {
            return;
        }

        var template = ExamStore.Current.Templates.FirstOrDefault(t => t.Id == _activeTemplateId);
        if (template is null)
        {
            return;
        }

        ExamStore.Current.Templates.Remove(template);
        foreach (var project in ExamStore.Current.Projects)
        {
            foreach (var key in project.Dates.Where(x => x.Value == template.Id).Select(x => x.Key).ToList())
            {
                project.Dates.Remove(key);
            }
        }

        _activeTemplateId = ExamStore.Current.Templates[0].Id;
        ExamStore.Save();
        RenderTemplates();
    }

    private async Task ImportTemplatesAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
        {
            return;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 ClassIsland 档案",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("ClassIsland 档案") { Patterns = ["*.json"] }]
        });

        if (files.Count == 0)
        {
            return;
        }

        try
        {
            await using var stream = await files[0].OpenReadAsync();
            var dto = await JsonSerializer.DeserializeAsync<ProfileDto>(stream);
            if (dto?.TimeLayouts is null)
            {
                return;
            }

            foreach (var layout in dto.TimeLayouts.Values)
            {
                var sessions = (layout.Layouts ?? [])
                    .Where(x => x.TimeType == 0)
                    .Select(x => new ExamSession
                    {
                        Start = NormalizeTime(x.StartTime),
                        End = NormalizeTime(x.EndTime)
                    })
                    .Where(x => x.Start != "" && x.End != "")
                    .ToList();

                if (sessions.Count == 0)
                {
                    continue;
                }

                ExamStore.Current.Templates.Add(new ExamTemplate
                {
                    Name = "导入 · " + (layout.Name ?? "时间表"),
                    Sessions = sessions
                });
            }

            ExamStore.Save();
            RenderTemplates();
        }
        catch (Exception)
        {
            // 导入失败不影响现有数据。
        }
    }

    private static string NormalizeTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        if (TimeSpan.TryParse(value, out var ts))
        {
            return ts.ToString(@"hh\:mm");
        }

        return "";
    }

    private sealed class ProfileDto
    {
        public Dictionary<string, TimeLayoutDto>? TimeLayouts { get; set; }
    }

    private sealed class TimeLayoutDto
    {
        public string? Name { get; set; }
        public List<TimeLayoutItemDto>? Layouts { get; set; }
    }

    private sealed class TimeLayoutItemDto
    {
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public int TimeType { get; set; }
    }

    // ---------- 提示信号 ----------

    private void SwitchSignalTab(string tab)
    {
        _signalTab = tab;
        RenderSignals();
    }

    private void RenderSignals()
    {
        if (!ExamStore.Current.Signals.TryGetValue(_signalTab, out var signals))
        {
            signals = [];
            ExamStore.Current.Signals[_signalTab] = signals;
        }

        NormalSignalsButton.Classes.Set("accent", _signalTab == "normal");
        ForeignSignalsButton.Classes.Set("accent", _signalTab == "foreign");

        SignalHost.Children.Clear();

        for (var i = 0; i < signals.Count; i++)
        {
            var signal = signals[i];
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 2)
            };

            var fromCombo = new ComboBox
            {
                ItemsSource = new List<string> { "相对开考", "相对终了" },
                SelectedIndex = signal.From == "end" ? 1 : 0,
                MinWidth = 96
            };
            fromCombo.SelectionChanged += (_, _) =>
            {
                signal.From = fromCombo.SelectedIndex == 1 ? "end" : "start";
                ExamStore.Save();
            };
            row.Children.Add(fromCombo);

            var offsetBox = new TextBox
            {
                Text = FormatOffset(signal.Offset),
                Width = 84,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            offsetBox.TextChanged += (_, _) =>
            {
                if (TryParseOffset(offsetBox.Text, out var seconds))
                {
                    signal.Offset = seconds;
                }
            };
            row.Children.Add(offsetBox);

            var kindCombo = new ComboBox
            {
                ItemsSource = new List<string> { "铃", "哨" },
                SelectedIndex = signal.Kind == "whistle" ? 1 : 0,
                MinWidth = 70
            };
            kindCombo.SelectionChanged += (_, _) =>
            {
                signal.Kind = kindCombo.SelectedIndex == 1 ? "whistle" : "bell";
                ExamStore.Save();
            };
            row.Children.Add(kindCombo);

            var textBox = new TextBox
            {
                Text = signal.Text,
                Width = 260,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            textBox.TextChanged += (_, _) =>
            {
                signal.Text = textBox.Text ?? "";
            };
            row.Children.Add(textBox);

            var remove = new Button { Content = "✕", VerticalAlignment = VerticalAlignment.Center };
            var signalRef = signal;
            remove.Click += (_, _) =>
            {
                signals.Remove(signalRef);
                ExamStore.Save();
                RenderSignals();
            };
            row.Children.Add(remove);

            SignalHost.Children.Add(row);
        }
    }

    private static string FormatOffset(int seconds)
    {
        var sign = seconds < 0 ? "−" : seconds > 0 ? "+" : "";
        var abs = Math.Abs(seconds);
        return $"{sign}{abs / 60:00}:{abs % 60:00}";
    }

    private static bool TryParseOffset(string? text, out int seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim().Replace('−', '-');
        var negative = value.StartsWith('-');
        if (negative)
        {
            value = value[1..];
        }
        else if (value.StartsWith('+'))
        {
            value = value[1..];
        }

        var parts = value.Split(':');
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], out var minutes) ||
            !int.TryParse(parts[1], out var secs))
        {
            return false;
        }

        seconds = (minutes * 60 + secs) * (negative ? -1 : 1);
        return true;
    }

    private void AddSignal()
    {
        if (!ExamStore.Current.Signals.TryGetValue(_signalTab, out var signals))
        {
            signals = [];
            ExamStore.Current.Signals[_signalTab] = signals;
        }

        signals.Add(new ExamSignal { From = "start", Offset = 0, Kind = "whistle", Text = "新提示" });
        ExamStore.Save();
        RenderSignals();
    }

    // ================= 日期安排 =================

    private void ShiftMonth(int delta)
    {
        _calMonth += delta;
        if (_calMonth > 12)
        {
            _calMonth = 1;
            _calYear++;
        }
        else if (_calMonth < 1)
        {
            _calMonth = 12;
            _calYear--;
        }

        RenderCalendar();
    }

    private void RenderCalendar()
    {
        if (_selected is null)
        {
            return;
        }

        MonthText.Text = $"{_calYear} 年 {_calMonth} 月";
        CalendarGrid.Children.Clear();

        foreach (var w in new[] { "日", "一", "二", "三", "四", "五", "六" })
        {
            CalendarGrid.Children.Add(new TextBlock
            {
                Text = w,
                FontSize = 11,
                Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2)
            });
        }

        var first = new DateTime(_calYear, _calMonth, 1);
        var startOffset = (int)first.DayOfWeek;
        var startDate = first.AddDays(-startOffset);

        for (var i = 0; i < 42; i++)
        {
            var date = startDate.AddDays(i);
            var key = date.ToString("yyyy-MM-dd");
            var isCurrentMonth = date.Month == _calMonth && date.Year == _calYear;
            CalendarGrid.Children.Add(CreateDayCell(date, key, isCurrentMonth));
        }
    }

    private ExamTemplate? GetTemplateOfDate(string key)
    {
        if (_selected is null || !_selected.Dates.TryGetValue(key, out var id))
        {
            return null;
        }

        return ExamStore.Current.Templates.FirstOrDefault(t => t.Id == id);
    }

    private Control CreateDayCell(DateTime date, string key, bool isCurrentMonth)
    {
        var template = GetTemplateOfDate(key);
        var content = new StackPanel { Spacing = 2 };
        content.Children.Add(new TextBlock
        {
            Text = date.Day.ToString(),
            FontSize = 12,
            Opacity = isCurrentMonth ? 0.9 : 0.4
        });

        if (template is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = template.Name,
                FontSize = 10.5,
                Foreground = AccentBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }
        else
        {
            content.Children.Add(new TextBlock { Text = "未排期", FontSize = 10.5, Opacity = 0.35 });
        }

        var cell = new Border
        {
            Margin = new Thickness(2),
            Padding = new Thickness(4),
            CornerRadius = new CornerRadius(6),
            MinHeight = 56,
            Background = template is null ? RowBackground : SelectedRowBackground,
            Child = content
        };

        cell.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(cell).Properties.IsRightButtonPressed)
            {
                ClearDate(key);
                e.Handled = true;
                return;
            }

            ShowTemplateFlyout(cell, key);
            e.Handled = true;
        };

        return cell;
    }

    private void ShowTemplateFlyout(Control anchor, string key)
    {
        if (_selected is null)
        {
            return;
        }

        var panel = new StackPanel { Spacing = 2, MinWidth = 220 };
        foreach (var template in ExamStore.Current.Templates)
        {
            var button = new Button
            {
                Content = $"{template.Name}（{template.Sessions.Count} 场）",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            var templateId = template.Id;
            button.Click += (_, _) => BindDate(key, templateId);
            panel.Children.Add(button);
        }

        if (GetTemplateOfDate(key) is not null)
        {
            var clear = new Button
            {
                Content = "清除排期",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            clear.Click += (_, _) => ClearDate(key);
            panel.Children.Add(clear);
        }

        var flyout = new Flyout { Content = panel };
        flyout.ShowAt(anchor);
    }

    private void BindDate(string key, string templateId)
    {
        if (_selected is null)
        {
            return;
        }

        _selected.Dates[key] = templateId;
        ApplyTemplateDefaults(_selected);
        ExamStore.Save();
        RenderCalendar();
        RenderSessions();
    }

    private void ClearDate(string key)
    {
        if (_selected is null)
        {
            return;
        }

        _selected.Dates.Remove(key);
        ApplyTemplateDefaults(_selected);
        ExamStore.Save();
        RenderCalendar();
        RenderSessions();
    }

    // ================= 科目顺序 =================

    private List<SessionRow> GetSessions(ExamProject project)
    {
        return GetSessionsStatic(project);
    }

    private static void ApplyTemplateDefaults(ExamProject project)
    {
        var sessions = GetSessionsStatic(project);
        while (project.SubjectOrder.Count < sessions.Count)
        {
            project.SubjectOrder.Add("");
        }

        for (var i = 0; i < sessions.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(project.SubjectOrder[i]) &&
                !string.IsNullOrWhiteSpace(sessions[i].DefaultSubject))
            {
                project.SubjectOrder[i] = sessions[i].DefaultSubject;
            }
        }
    }

    private static List<SessionRow> GetSessionsStatic(ExamProject project)
    {
        var list = new List<SessionRow>();
        foreach (var key in project.Dates.Keys.OrderBy(k => k))
        {
            var template = ExamStore.Current.Templates.FirstOrDefault(t => t.Id == project.Dates[key]);
            if (template is null)
            {
                continue;
            }

            foreach (var session in template.Sessions)
            {
                list.Add(new SessionRow(key, session.Start, session.End, template.Name, session.Subject));
            }
        }

        return list;
    }

    private void RenderSessions()
    {
        if (_selected is null)
        {
            return;
        }

        var sessions = GetSessions(_selected);
        SessionListHost.Children.Clear();

        if (sessions.Count == 0)
        {
            SessionListHost.Children.Add(new TextBlock
            {
                Text = "先在「日期安排」里排期，场次才会出现在这里。",
                Opacity = 0.6
            });
            OrderCountText.Text = "0 场";
            RenderPalette();
            return;
        }

        _orderCursor = Math.Min(_orderCursor, sessions.Count - 1);

        for (var i = 0; i < sessions.Count; i++)
        {
            var session = sessions[i];
            var subjectName = i < _selected.SubjectOrder.Count ? _selected.SubjectOrder[i] : "";
            var subject = ExamStore.Current.Subjects.FirstOrDefault(s => s.Name == subjectName);

            var when = new TextBlock
            {
                Text = $"{session.DateKey[5..]} {session.Start}–{session.End}",
                FontSize = 12,
                Foreground = MutedBrush,
                Width = 132
            };

            var templateName = new TextBlock
            {
                Text = session.TemplateName,
                FontSize = 11.5,
                Opacity = 0.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };

            var subjectText = new TextBlock
            {
                Text = (subject?.Initial ?? "?") + "  " + (subjectName == "" ? "（未指定）" : subjectName),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            };

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("24,132,*,Auto") };
            Grid.SetColumn(new TextBlock
            {
                Text = (i + 1).ToString(),
                FontSize = 11.5,
                Opacity = 0.5,
                VerticalAlignment = VerticalAlignment.Center
            }, 0);
            Grid.SetColumn(when, 1);
            Grid.SetColumn(templateName, 2);
            Grid.SetColumn(subjectText, 3);
            grid.Children.Add(new TextBlock
            {
                Text = (i + 1).ToString(),
                FontSize = 11.5,
                Opacity = 0.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            grid.Children.Add(when);
            grid.Children.Add(templateName);
            grid.Children.Add(subjectText);

            var selected = i == _orderCursor;
            var row = new Border
            {
                Padding = new Thickness(8, 6),
                CornerRadius = new CornerRadius(6),
                Background = selected ? SelectedRowBackground : RowBackground,
                BorderBrush = selected ? AccentBrush : Brushes.Transparent,
                BorderThickness = new Thickness(selected ? 1 : 0),
                Child = grid
            };

            var index = i;
            row.PointerPressed += (_, _) =>
            {
                _orderCursor = index;
                RenderSessions();
            };

            SessionListHost.Children.Add(row);
        }

        var filled = _selected.SubjectOrder.Take(sessions.Count).Count(x => !string.IsNullOrWhiteSpace(x));
        OrderCountText.Text = $"{filled} / {sessions.Count} 场已排";
        RenderPalette();
    }

    private void RenderPalette()
    {
        SubjectPaletteHost.Children.Clear();

        foreach (var subject in ExamStore.Current.Subjects)
        {
            var tile = new Button
            {
                Content = subject.Initial,
                Width = 40,
                Height = 36,
                Margin = new Thickness(0, 0, 6, 6),
                FontSize = 14,
                FontWeight = FontWeight.SemiBold
            };
            var name = subject.Name;
            tile.Click += (_, _) => AssignSubject(name);
            SubjectPaletteHost.Children.Add(tile);
        }

        var none = new Button
        {
            Content = "（未指定）",
            Height = 36,
            Margin = new Thickness(0, 0, 6, 6),
            FontSize = 11.5
        };
        none.Click += (_, _) => AssignSubject("");
        SubjectPaletteHost.Children.Add(none);
    }

    private void AssignSubject(string name)
    {
        if (_selected is null)
        {
            return;
        }

        var sessions = GetSessions(_selected);
        if (sessions.Count == 0)
        {
            return;
        }

        while (_selected.SubjectOrder.Count < sessions.Count)
        {
            _selected.SubjectOrder.Add("");
        }

        _selected.SubjectOrder[_orderCursor] = name;
        if (_orderCursor < sessions.Count - 1)
        {
            _orderCursor++;
        }

        ExamStore.Save();
        RenderSessions();
    }

    private void FillSubjectOrder()
    {
        if (_selected is null)
        {
            return;
        }

        var sessions = GetSessions(_selected);
        _selected.SubjectOrder = ExamStore.Current.Subjects
            .Take(sessions.Count)
            .Select(s => s.Name)
            .ToList();
        ExamStore.Save();
        RenderSessions();
    }
}
