using System;
using Avalonia.Controls;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared;
using Screen_Clock.Controls;
using Screen_Clock.Models;

namespace Screen_Clock.Views;

/// <summary>
/// 手势密码专页（不出现在左侧导航）。修改/移除手势都通过独立窗口完成。
/// </summary>
[SettingsPageInfo("screenclock.gesture", "手势密码", "\ue8e8", "\ue8e8", true)]
public partial class GestureSettingsPage : SettingsPageBase
{
    public GestureSettingsPage()
    {
        InitializeComponent();

        BackButton.Click += (_, _) =>
            IAppHost.TryGetService<IUriNavigationService>()?.Navigate(new Uri("classisland://app/settings/screenclock"));

        VerifyOnCloseSwitch.IsChecked = ClockSettings.Current.VerifyOnClose;
        VerifyOnCloseSwitch.IsCheckedChanged += (_, _) =>
        {
            ClockSettings.Current.VerifyOnClose = VerifyOnCloseSwitch.IsChecked == true;
            ClockSettings.Current.Save();
        };

        ProtectExamPageSwitch.IsChecked = ClockSettings.Current.ProtectExamPage;
        ProtectExamPageSwitch.IsCheckedChanged += (_, _) =>
        {
            ClockSettings.Current.ProtectExamPage = ProtectExamPageSwitch.IsChecked == true;
            ClockSettings.Current.Save();
        };

        RefreshManage();
    }

    private void RefreshManage()
    {
        StatusText.Text = GestureStore.IsSet ? "已设置" : "未设置";
        ManageButtons.Children.Clear();

        if (GestureStore.IsSet)
        {
            // 修改：先验证旧手势，再设置新手势（两次确认）。
            ManageButtons.Children.Add(VerifyButton.Create("修改手势", "等待独立窗口验证中……", () => new GesturePadWindow(
                GesturePadWindow.Mode.Set,
                () => Dispatcher.UIThread.Post(RefreshManage)).Show()));

            // 移除：先验证旧手势，通过后清除。
            ManageButtons.Children.Add(VerifyButton.Create("移除手势", "等待独立窗口验证中……", () =>
            {
                GestureStore.Clear();
                Dispatcher.UIThread.Post(RefreshManage);
            }));
        }
        else
        {
            var setButton = new Button { Content = "设置手势", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            setButton.Click += (_, _) => new GesturePadWindow(
                GesturePadWindow.Mode.Set,
                () => Dispatcher.UIThread.Post(RefreshManage)).Show();
            ManageButtons.Children.Add(setButton);
        }
    }
}
