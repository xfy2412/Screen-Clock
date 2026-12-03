using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using Screen_Clock.Models;
using Screen_Clock.Services;

namespace Screen_Clock.Views;

/// <summary>
/// 全屏时钟的插件设置页，使用与官方一致的 SettingsExpander 卡片样式。
/// </summary>
[SettingsPageInfo("screenclock", "全屏时钟")]
public partial class ClockSettingsPage : SettingsPageBase
{
    public ClockSettingsPage()
    {
        InitializeComponent();

        var settings = ClockSettings.Current;
        ShowSecondsBox.IsChecked = settings.ShowSeconds;
        SmoothRotationBox.IsChecked = settings.SmoothRotation;
        HideTopBarBox.IsChecked = settings.HideTopBar;
        HideButtonsBox.IsChecked = settings.HideButtons;

        ShowSecondsBox.IsCheckedChanged += (_, _) =>
        {
            settings.ShowSeconds = ShowSecondsBox.IsChecked == true;
            settings.Save();
        };
        SmoothRotationBox.IsCheckedChanged += (_, _) =>
        {
            settings.SmoothRotation = SmoothRotationBox.IsChecked == true;
            settings.Save();
        };
        HideTopBarBox.IsCheckedChanged += (_, _) =>
        {
            settings.HideTopBar = HideTopBarBox.IsChecked == true;
            settings.Save();
        };
        HideButtonsBox.IsCheckedChanged += (_, _) =>
        {
            settings.HideButtons = HideButtonsBox.IsChecked == true;
            settings.Save();
        };
        LaunchButton.Click += (_, _) => ClockWindowManager.Instance.Show();
    }
}
