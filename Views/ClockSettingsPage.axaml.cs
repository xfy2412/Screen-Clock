using System;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared;
using Screen_Clock.Controls;
using Screen_Clock.Models;
using Screen_Clock.Services;

namespace Screen_Clock.Views;

/// <summary>
/// 全屏时钟的插件设置页，使用与官方一致的 SettingsExpander 卡片样式。
/// </summary>
[SettingsPageInfo("screenclock", "主设置")]
[Group("screenclock.group")]
public partial class ClockSettingsPage : SettingsPageBase
{
    public ClockSettingsPage()
    {
        InitializeComponent();

        var settings = ClockSettings.Current;
        ShowSecondsBox.IsChecked = settings.ShowSeconds;
        SmoothRotationBox.IsChecked = settings.SmoothRotation;
        MiniTextOnlyBox.IsChecked = settings.MiniTextOnly;
        HideTopBarBox.IsChecked = settings.HideTopBar;
        HideButtonsBox.IsChecked = settings.HideButtons;
        MiniScaleSlider.Value = settings.MiniScale;
        UseClassIslandTimeBox.IsChecked = settings.UseClassIslandTime;
        GestureSizeSlider.Value = settings.GesturePadSize;
        ScheduleTextBox.Text = settings.ScheduleTextTemplate;
        ShowStatusTextBox.IsChecked = settings.ShowStatusText;
        ShowNotificationsBox.IsChecked = settings.ShowNotifications;
        UpdateDependentSettingsState();

        ShowSecondsBox.IsCheckedChanged += (_, _) =>
        {
            settings.ShowSeconds = ShowSecondsBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        UseClassIslandTimeBox.IsCheckedChanged += (_, _) =>
        {
            settings.UseClassIslandTime = UseClassIslandTimeBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        SmoothRotationBox.IsCheckedChanged += (_, _) =>
        {
            settings.SmoothRotation = SmoothRotationBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        MiniTextOnlyBox.IsCheckedChanged += (_, _) =>
        {
            settings.MiniTextOnly = MiniTextOnlyBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        MiniScaleSlider.ValueChanged += (_, e) =>
        {
            settings.MiniScale = e.NewValue;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        HideTopBarBox.IsCheckedChanged += (_, _) =>
        {
            settings.HideTopBar = HideTopBarBox.IsChecked == true;
            settings.Save();
            UpdateDependentSettingsState();
            ClockWindowManager.Instance.RefreshSettings();
        };
        ShowStatusTextBox.IsCheckedChanged += (_, _) =>
        {
            settings.ShowStatusText = ShowStatusTextBox.IsChecked == true;
            settings.Save();
            UpdateDependentSettingsState();
            ClockWindowManager.Instance.RefreshSettings();
        };
        ShowNotificationsBox.IsCheckedChanged += (_, _) =>
        {
            settings.ShowNotifications = ShowNotificationsBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        HideButtonsBox.IsCheckedChanged += (_, _) =>
        {
            settings.HideButtons = HideButtonsBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        GestureSizeSlider.ValueChanged += (_, e) =>
        {
            settings.GesturePadSize = e.NewValue;
            settings.Save();
        };
        ScheduleTextBox.TextChanged += (_, _) =>
        {
            settings.ScheduleTextTemplate = ScheduleTextBox.Text ?? "";
            settings.Save();
            UpdateDependentSettingsState();
            ClockWindowManager.Instance.RefreshSettings();
        };
        ManageGestureHost.Children.Add(VerifyButton.Create(
            "管理",
            "等待独立窗口验证中……",
            () => IAppHost.TryGetService<IUriNavigationService>()?.Navigate(new Uri("classisland://app/settings/screenclock.gesture"))));
        BrowseIconsButton.Click += (_, _) => new IconGridWindow().Show();
        LaunchButton.Click += (_, _) => ClockWindowManager.Instance.Show();

        ActionIconPreview.FontFamily = AppBase.FluentIconsFontFamily;
        ActionIconPreview.Text = settings.ActionIconGlyph;
        UpdateGestureStatus();
    }

    /// <summary>
    /// 折叠依赖链：进入全屏后隐藏顶部主界面 → 在表盘上方显示说明文字 →（课程信息文本 / 显示通知）。
    /// 上一级关闭时下一级折叠并置灰；课程信息文本与显示通知同级。
    /// </summary>
    private void UpdateDependentSettingsState()
    {
        var hideTopBar = HideTopBarBox.IsChecked == true;
        var statusTextEnabled = hideTopBar && ShowStatusTextBox.IsChecked == true;

        HideTopBarExpander.IsExpanded = hideTopBar;
        StatusTextExpander.IsEnabled = hideTopBar;
        StatusTextExpander.IsExpanded = statusTextEnabled;
        ScheduleTextItem.IsEnabled = statusTextEnabled;
        NotificationsItem.IsEnabled = statusTextEnabled;
    }

    private void UpdateGestureStatus()
    {
        GestureStatus.Text = GestureStore.IsSet ? "已设置" : "未设置";
        ActionIconPreview.Text = ClockSettings.Current.ActionIconGlyph;
    }
}
