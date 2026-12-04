using System;
using Avalonia.Controls;
using Screen_Clock.Models;
using Screen_Clock.Views;

namespace Screen_Clock.Controls;

/// <summary>
/// 统一的「等待验证」按钮工厂：点击后禁用按钮并显示等待文案，弹出独立手势验证窗口；
/// 验证通过执行回调，取消或失败后恢复原按钮。
/// </summary>
public static class VerifyButton
{
    public static Button Create(string text, string waitingText, Action onVerified)
    {
        var button = new Button { Content = text, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        button.Click += (_, _) =>
        {
            if (!button.IsEnabled)
            {
                return;
            }

            // 未设置手势密码时无需验证，直接执行。
            if (!GestureStore.IsSet)
            {
                onVerified();
                return;
            }

            var original = button.Content;
            button.IsEnabled = false;
            button.Content = waitingText;

            var win = new GesturePadWindow(GesturePadWindow.Mode.Verify, () =>
            {
                onVerified();
            });
            win.Closed += (_, _) =>
            {
                button.IsEnabled = true;
                button.Content = original;
            };
            win.Show();
        };
        return button;
    }
}
