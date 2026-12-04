using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core;
using Screen_Clock.Controls;
using Screen_Clock.Models;

namespace Screen_Clock.Views;

/// <summary>
/// 手势密码弹窗：设置（两次确认）、清除或验证（关闭时钟前）。
/// </summary>
public class GesturePadWindow : Window
{
    public enum Mode
    {
        Set,
        Clear,
        Verify,
    }

    private readonly Mode _mode;
    private readonly Action? _onChanged;
    private readonly GesturePadControl _pad;
    private readonly TextBlock _hint;
    private int _step = 1;
    private string _pending = "";

    public GesturePadWindow(Mode mode, Action? onChanged = null)
    {
        _mode = mode;
        _onChanged = onChanged;

        Title = mode switch
        {
            Mode.Set => "设置手势密码",
            Mode.Clear => "清除手势密码",
            _ => "验证手势密码",
        };
        Topmost = mode == Mode.Verify;
        var size = Math.Clamp(ClockSettings.Current.GesturePadSize, 60, 300);
        Width = size + 120;
        Height = size + 170;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E));

        Opened += (_, _) =>
        {
            if (Screens.Primary is { } screen)
            {
                var scaling = screen.Scaling;
                var margin = (int)(16 * scaling);
                Position = new PixelPoint(
                    screen.Bounds.X + screen.Bounds.Width - (int)(Width * scaling) - margin,
                    screen.Bounds.Y + screen.Bounds.Height - (int)(Height * scaling) - margin);
            }
        };

        _pad = new GesturePadControl
        {
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
        };        _hint = new TextBlock
        {
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _pad.Completed += OnPadCompleted;

        var stack = new StackPanel { Spacing = 10, Margin = new Thickness(16) };
        stack.Children.Add(new TextBlock
        {
            Text = Title,
            Foreground = Brushes.White,
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        stack.Children.Add(_hint);
        stack.Children.Add(_pad);

        var cancel = new Button
        {
            Content = new TextBlock
            {
                Text = "\ue670",
                FontFamily = AppBase.FluentIconsFontFamily,
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        cancel.Click += (_, _) => Close();

        var next = new Button
        {
            Content = new TextBlock
            {
                Text = "\ue130",
                FontFamily = AppBase.FluentIconsFontFamily,
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
            },
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        next.Click += (_, _) =>
        {
            _pad.Confirm();
            _pad.Focus();
        };

        var buttonRow = new Grid();
        buttonRow.Children.Add(cancel);
        buttonRow.Children.Add(next);
        stack.Children.Add(buttonRow);
        Content = stack;

        KeyDown += OnKeyDown;
        Activated += (_, _) => _pad.Focus();
        UpdateHint();
    }

    private void UpdateHint()
    {
        _hint.Text = _mode switch
        {
            Mode.Set => _step == 1 ? "请绘制新手势（第一次）" : "请再次绘制确认",
            Mode.Clear => "请绘制当前手势以清除",
            _ => "请绘制手势以验证",
        };
    }

    private void OnPadCompleted(string pattern)
    {
        if (_mode == Mode.Set)
        {
            if (_step == 1)
            {
                _pending = pattern;
                _step = 2;
                // 第一个点阵缩小左移出，第二个从右侧移入并放大。
                _pad.PlaySlideOutLeft(() =>
                {
                    _pad.Reset();
                    _pad.PlaySlideInFromRight();
                });
                UpdateHint();
                return;
            }

            if (pattern == _pending)
            {
                GestureStore.Save(pattern);
                _onChanged?.Invoke();
                Close();
            }
            else
            {
                _hint.Text = "两次手势不一致，请重新绘制";
                _step = 1;
                _pending = "";
                _pad.PlayError();
                _pad.Reset();
            }
            return;
        }

        if (pattern == GestureStore.Pattern)
        {
            if (_mode == Mode.Clear)
            {
                GestureStore.Clear();
            }

            _onChanged?.Invoke();
            Close();
        }
        else
        {
            _hint.Text = "手势错误，请重试";
            _pad.PlayError();
            _pad.Reset();
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
