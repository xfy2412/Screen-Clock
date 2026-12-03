using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using ClassIsland.Core;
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
        MiniTextOnlyBox.IsChecked = settings.MiniTextOnly;
        HideTopBarBox.IsChecked = settings.HideTopBar;
        HideButtonsBox.IsChecked = settings.HideButtons;
        MiniScaleSlider.Value = settings.MiniScale;
        UseClassIslandTimeBox.IsChecked = settings.UseClassIslandTime;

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
            ClockWindowManager.Instance.RefreshSettings();
        };
        HideButtonsBox.IsCheckedChanged += (_, _) =>
        {
            settings.HideButtons = HideButtonsBox.IsChecked == true;
            settings.Save();
            ClockWindowManager.Instance.RefreshSettings();
        };
        LaunchButton.Click += (_, _) => ClockWindowManager.Instance.Show();

        BuildIconGrid();
    }

    /// <summary>枚举 FluentSystemIcons 字体中的全部图标，点击即可设为行动图标。</summary>
    private void BuildIconGrid()
    {
        var fontFamily = AppBase.FluentIconsFontFamily;
        ActionIconPreview.FontFamily = fontFamily;
        ActionIconPreview.Text = ClockSettings.Current.ActionIconGlyph;

        var typeface = new Typeface(fontFamily);
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface) || glyphTypeface is null)
        {
            return;
        }

        var vertical = new StackPanel();
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var inLine = 0;
        for (var codepoint = 0xE000; codepoint <= 0xF8FF; codepoint++)
        {
            if (!glyphTypeface.TryGetGlyph((uint)codepoint, out _))
            {
                continue;
            }

            var glyph = ((char)codepoint).ToString();
            var code = codepoint.ToString("X4");
            var button = new Button
            {
                Width = 32,
                Height = 32,
                Padding = new Thickness(0),
                Margin = new Thickness(1),
                Content = new TextBlock
                {
                    Text = glyph,
                    FontFamily = fontFamily,
                    FontSize = 18,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            button.Click += (_, _) => CopyIconCode(code);
            line.Children.Add(button);

            if (++inLine >= 16)
            {
                vertical.Children.Add(line);
                line = new StackPanel { Orientation = Orientation.Horizontal };
                inLine = 0;
            }
        }

        if (inLine > 0)
        {
            vertical.Children.Add(line);
        }

        IconPanel.Children.Add(vertical);
    }

    private async void CopyIconCode(string code)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(code);
            }
        }
        catch (Exception)
        {
            // 剪贴板不可用时仍显示提示。
        }

        CopyHint.Text = $"已复制 {code}";
    }
}
