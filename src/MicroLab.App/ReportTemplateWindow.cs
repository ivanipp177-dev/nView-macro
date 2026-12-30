using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MicroLab.App;

/// <summary>Редактор личного Markdown-шаблона отчёта текущего пользователя.</summary>
public sealed class ReportTemplateWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly TextBox _textBox;

    public ReportTemplateWindow(MainViewModel vm)
    {
        _vm = vm;
        Title = "Шаблон отчёта";
        Width = 780;
        Height = 580;
        MinWidth = 560;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var hint = new TextBlock
        {
            Text = "Шаблон сохраняется в личном файле пользователя и применяется при генерации отчёта. "
                + "Поля подставляются как {{Организация}}, {{Оператор}}, {{ТаблицаИзмерений}} и т.д.; "
                + "блок {{#if Поле}}…{{/if}} выводится только при заполненном поле.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 6),
        };
        var pathLabel = new TextBlock
        {
            Text = "Файл: " + vm.ReportTemplateFilePath,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        };

        _textBox = new TextBox
        {
            Text = vm.LoadReportTemplateForEdit(),
            AcceptsReturn = true,
            AcceptsTab = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
        };

        var defaultButton = new Button { Content = "Стандартный шаблон", MinWidth = 150, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        defaultButton.Click += (_, _) => _textBox.Text = ReportTemplateService.DefaultTemplate;
        var notepadButton = new Button { Content = "Открыть в Блокноте", MinWidth = 150, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        notepadButton.Click += (_, _) => OpenInNotepad();
        var saveButton = new Button { Content = "Сохранить", IsDefault = true, MinWidth = 110, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        saveButton.Click += (_, _) =>
        {
            if (SaveCurrent()) DialogResult = true;
        };
        var cancelButton = new Button { Content = "Отмена", IsCancel = true, MinWidth = 90, Padding = new Thickness(12, 6, 12, 6) };

        var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var leftButtons = new StackPanel { Orientation = Orientation.Horizontal };
        leftButtons.Children.Add(defaultButton);
        leftButtons.Children.Add(notepadButton);
        DockPanel.SetDock(leftButtons, Dock.Left);
        var rightButtons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        rightButtons.Children.Add(saveButton);
        rightButtons.Children.Add(cancelButton);
        buttons.Children.Add(leftButtons);
        buttons.Children.Add(rightButtons);

        var header = new StackPanel();
        header.Children.Add(pathLabel);
        header.Children.Add(hint);

        var panel = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(header);
        panel.Children.Add(buttons);
        panel.Children.Add(_textBox);
        Content = panel;
    }

    private bool SaveCurrent()
    {
        try
        {
            _vm.SaveReportTemplate(_textBox.Text);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось сохранить шаблон отчёта: " + ex.Message,
                "Шаблон отчёта", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void OpenInNotepad()
    {
        if (!SaveCurrent()) return;
        try
        {
            string path = _vm.ReportTemplateFilePath;
            using Process? process = Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"")
            {
                UseShellExecute = true,
            });
            process?.WaitForExit();
            _textBox.Text = _vm.LoadReportTemplateForEdit();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось открыть Блокнот: " + ex.Message,
                "Шаблон отчёта", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
