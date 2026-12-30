using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MicroLab.Wpf;

/// <summary>Небольшой диалог ввода/правки текста аннотации на снимке.</summary>
public sealed class AnnotationTextDialog : Window
{
    private readonly TextBox _textBox = new() { MinWidth = 320, AcceptsReturn = false };

    public AnnotationTextDialog(string title, string? initialText)
    {
        Title = title;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;

        _textBox.Text = initialText ?? string.Empty;
        _textBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { DialogResult = true; e.Handled = true; }
        };
        Loaded += (_, _) =>
        {
            _textBox.Focus();
            _textBox.SelectAll();
        };

        var okButton = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        okButton.Click += (_, _) => DialogResult = true;
        var cancelButton = new Button { Content = "Отмена", IsCancel = true, MinWidth = 80 };
        cancelButton.Click += (_, _) => DialogResult = false;
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };
        buttons.Children.Add(okButton);
        buttons.Children.Add(cancelButton);

        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(_textBox);
        panel.Children.Add(buttons);
        Content = panel;
    }

    public string TextValue => _textBox.Text;

    /// <summary>Показывает диалог; возвращает введённый текст либо null при отмене.</summary>
    public static string? Prompt(Window? owner, string title, string? initialText)
    {
        var dialog = new AnnotationTextDialog(title, initialText);
        if (owner is not null) dialog.Owner = owner;
        return dialog.ShowDialog() == true ? dialog.TextValue : null;
    }
}
