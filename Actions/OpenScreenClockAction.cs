using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Attributes;
using Screen_Clock.Services;

namespace Screen_Clock.Actions;

/// <summary>
/// 打开全屏时钟的行动。
/// </summary>
[ActionInfo("screenclock.open", "打开全屏时钟", iconGlyph: "\ue4c4", addDefaultToMenu: true, defaultGroupToMenu: "全屏时钟")]
public class OpenScreenClockAction : ActionBase
{
    protected override async Task OnInvoke()
    {
        await base.OnInvoke();
        ClockWindowManager.Instance.Show();
    }
}
