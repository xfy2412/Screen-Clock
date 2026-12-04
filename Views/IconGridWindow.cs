using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using ClassIsland.Core;

namespace Screen_Clock.Views;

/// <summary>
/// 图标枚举弹窗：列出 FluentSystemIcons 全部图标，点击复制码点。
/// </summary>
public class IconGridWindow : Window
{
    public IconGridWindow()
    {
        Title = "选择图标（点击复制码点）";
        Width = 900;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E));

        var fontFamily = AppBase.FluentIconsFontFamily;
        var hint = new TextBlock
        {
            Foreground = Brushes.LightGray,
            Margin = new Thickness(8, 4, 8, 4),
            FontSize = 13,
        };

        var vertical = new StackPanel { Margin = new Thickness(4) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        var inLine = 0;
        var count = 0;

        if (FontManager.Current.TryGetGlyphTypeface(new Typeface(fontFamily), out var glyphTypeface) && glyphTypeface is not null)
        {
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
                    Width = 40,
                    Height = 44,
                    Padding = new Thickness(0),
                    Margin = new Thickness(1),
                    Content = new TextBlock
                    {
                        Text = glyph,
                        FontFamily = fontFamily,
                        FontSize = 20,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };
                button.Click += async (_, _) =>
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
                        // 剪贴板不可用时忽略。
                    }

                    hint.Text = $"已复制 {code}";
                };
                line.Children.Add(button);
                count++;
                if (++inLine >= 20)
                {
                    vertical.Children.Add(line);
                    line = new StackPanel { Orientation = Orientation.Horizontal };
                    inLine = 0;
                }
            }
        }

        if (inLine > 0)
        {
            vertical.Children.Add(line);
        }

        hint.Text = $"共 {count} 个图标，点击复制码点";

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(hint, 0);
        root.Children.Add(hint);
        var scrollViewer = new ScrollViewer
        {
            Content = vertical,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(scrollViewer, 1);
        root.Children.Add(scrollViewer);
        Content = root;
    }
}
