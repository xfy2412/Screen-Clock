using System.Linq;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Core.Models.Automation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Screen_Clock.Actions;
using Screen_Clock.Models;
using Screen_Clock.Views;

namespace Screen_Clock;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        ClockSettings.Initialize(PluginConfigFolder);
        GestureStore.Initialize(PluginConfigFolder);
        ExamStore.Initialize(PluginConfigFolder);

        // 预先注册带图标的「全屏时钟」行动组；AddAction 会自动复用它。
        var iconGlyph = ClockSettings.Current.ActionIconGlyph;
        if (!IActionService.ActionMenuTree.Contains("全屏时钟"))
        {
            IActionService.ActionMenuTree.Add(new ActionMenuTreeGroup("全屏时钟", iconGlyph));
        }

        services.AddAction<OpenScreenClockAction>();
        // 设置页归入「全屏时钟」导航分组：主设置 / 考务。
        services.AddSettingsPageGroup("screenclock.group", "\ue4c4", "全屏时钟");
        services.AddSettingsPage<ClockSettingsPage>();
        services.AddSettingsPage<ExamSettingsPage>();
        services.AddSettingsPage<GestureSettingsPage>();

        ApplyActionIcon(iconGlyph);
    }

    /// <summary>把行动与分组的图标更新为指定 glyph。</summary>
    public static void ApplyActionIcon(string glyph)
    {
        if (!IActionService.ActionMenuTree.TryGetValue("全屏时钟", out var node) ||
            node is not ActionMenuTreeGroup group)
        {
            return;
        }

        group.IconGlyph = glyph;
        foreach (var item in group.Children.OfType<ActionMenuTreeItem>())
        {
            if (item.ActionItemId == "screenclock.open")
            {
                item.IconGlyph = glyph;
            }
        }
    }
}
