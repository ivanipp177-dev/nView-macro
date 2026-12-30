using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MicroLab.Calibration;

namespace MicroLab.App;

/// <summary>
/// Диалог «Автокалибровка»: все изменяемые параметры нативной DLL
/// калибровки (анализ шкалы и валидация/пересчёт). Работает с копией
/// <see cref="CalibrationDllSettings"/>; результат отдаётся только
/// после успешной проверки диапазонов (правила — как в DLL).
/// Значение 0 везде означает встроенное умолчание DLL.
/// </summary>
public partial class AutocalibrationWindow : Window
{
    private readonly CalibrationDllSettings _working;
    private readonly Action<string>? _issueSuperKey;
    private readonly List<FieldRow> _fields = [];
    private StackPanel _sectionPanel = new();

    public AutocalibrationWindow(CalibrationDllSettings initial, Action<string>? issueSuperKey = null)
    {
        InitializeComponent();
        _issueSuperKey = issueSuperKey;
        SuperKeyButton.Visibility = issueSuperKey is null ? Visibility.Collapsed : Visibility.Visible;
        _working = initial.Clone();
        BuildFields();
        StatusText.Text = BuildStatusText();
    }

    /// <summary>Отредактированные настройки; заполняется после «Сохранить».</summary>
    public CalibrationDllSettings? ResultSettings { get; private set; }

    private string BuildStatusText()
    {
        if (RustMicrometerCalibrationAnalyzer.DotNetForced)
            return "Сейчас включён откат SCAL_USE_DOTNET=1: работает C#-реализация, параметры DLL не применяются.";
        if (RustMicrometerCalibrationAnalyzer.IsAvailable || RustCalibrationValidator.IsAvailable)
        {
            uint v = RustMicrometerCalibrationAnalyzer.NativeVersion;
            return $"DLL shine_calibrator_rust {v >> 16}.{v >> 8 & 0xFF}.{v & 0xFF} доступна: анализ и валидация выполняются Rust-ядром.";
        }
        return "DLL не найдена рядом с приложением и в соседнем репозитории: работает C#-реализация (фолбэк). Параметры сохранятся и применятся, когда DLL появится.";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        CalibrationDllSettings candidate = _working.Clone();
        foreach (FieldRow field in _fields)
        {
            string? error = field.Apply(candidate);
            if (error is not null)
            {
                MessageBox.Show(this, error, "Автокалибровка", MessageBoxButton.OK, MessageBoxImage.Warning);
                field.Input.Focus();
                return;
            }
        }

        if (!candidate.IsValid(out string? validationError))
        {
            MessageBox.Show(this, validationError, "Автокалибровка", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultSettings = candidate;
        DialogResult = true;
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        foreach (FieldRow field in _fields)
            field.Reset();
    }

    private void IssueSuperKey_Click(object sender, RoutedEventArgs e)
    {
        if (_issueSuperKey is null) return;
        var dialog = new SaveFileDialog
        {
            Title = "Файл USB-ключа Super",
            FileName = "snl-super.key",
            Filter = "Файл ключа Super (snl-super.key)|snl-super.key",
            DefaultExt = ".key",
            InitialDirectory = DriveInfo.GetDrives()
                .FirstOrDefault(drive => drive.DriveType == DriveType.Removable && drive.IsReady)?.Name,
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _issueSuperKey(dialog.FileName);
            MessageBox.Show(this,
                "USB-ключ Super записан.\n\nХраните носитель в безопасном месте: этот файл открывает скрытый вход Super без пароля. Выпуск нового ключа отключает предыдущий.",
                "Автокалибровка", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось записать ключ Super: " + ex.Message,
                "Автокалибровка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ── Построение полей ───────────────────────────────────────────

    private sealed class FieldRow(
        string label,
        Control input,
        Func<CalibrationDllSettings, string?> apply,
        Action reset)
    {
        public string Label { get; } = label;
        public Control Input { get; } = input;
        public Func<CalibrationDllSettings, string?> Apply { get; } = apply;
        public Action Reset { get; } = reset;
    }

    private void BuildFields()
    {
        AddSection("Анализ изображения шкалы (scal_analyze)");
        AddDouble("Цена деления линейки, мкм", "0 — значение из окна калибровки (1000)",
            d => d.DivisionUm, (d, v) => d.DivisionUm = v);
        AddCombo("Полярность рисок", "Что темнее: риски или фон",
            ["0 — тёмные риски на светлом", "1 — светлые риски (инверсия)"],
            d => (int)d.MarksPolarity, (d, v) => d.MarksPolarity = (uint)v);
        AddCombo("Метод пролёта", "Как считается расстояние между крайними рисками",
            ["0 — крайние риски (по умолчанию)", "1 — линейная регрессия", "2 — медианный зазор"],
            d => (int)d.SpanMethod, (d, v) => d.SpanMethod = (uint)v);
        AddUInt("Минимум рисок", "0 → 6", d => d.MinMarks, (d, v) => d.MinMarks = v);
        AddUInt("Минимум интервалов", "0 → 5", d => d.MinIntervals, (d, v) => d.MinIntervals = v);
        AddUInt("Макс. кратность пропуска риски", "0 → 2 (одиночный двойной интервал)",
            d => d.MaxGapMultiple, (d, v) => d.MaxGapMultiple = v);
        AddDouble("Допуск зазора, доля шага", "0 → 0,28; допустимо меньше 0,5",
            d => d.GapTolerance, (d, v) => d.GapTolerance = v);
        AddDouble("Ожидаемый шаг рисок, минимум px", "0 — без нижней границы",
            d => d.ExpectedPitchMinPx, (d, v) => d.ExpectedPitchMinPx = v);
        AddDouble("Ожидаемый шаг рисок, максимум px", "0 — без верхней границы",
            d => d.ExpectedPitchMaxPx, (d, v) => d.ExpectedPitchMaxPx = v);
        AddDouble("Правдоподобный масштаб, мкм/px", "0 — проверка выключена (только флаг качества)",
            d => d.ExpectedScaleUmPerPx, (d, v) => d.ExpectedScaleUmPerPx = v);
        AddDouble("Допуск правдоподобия масштаба, %", "0 → 25% при заданном масштабе",
            d => d.ExpectedScaleTolerancePct, (d, v) => d.ExpectedScaleTolerancePct = v);
        AddDouble("Допуск ориентации рисок, °", "0 → 12",
            d => d.AngleToleranceDeg, (d, v) => d.AngleToleranceDeg = v);
        AddDouble("Мин. когерентность ориентации", "0 → 0,72; не больше 1",
            d => d.MinCoherence, (d, v) => d.MinCoherence = v);
        AddUInt("Проходов блюра при поиске шкалы", "0 → 12",
            d => d.MaxBlurPasses, (d, v) => d.MaxBlurPasses = v);
        AddDouble("Мин. отношение длина/толщина риски", "0 → 3,5",
            d => d.MinTickAspect, (d, v) => d.MinTickAspect = v);
        AddDouble("Мин. длина риски, доля кадра", "0 → 0,05 от min(ширина, высота)",
            d => d.MinTickLengthFrac, (d, v) => d.MinTickLengthFrac = v);
        AddDouble("Мин. толщина риски, px", "0 → авто: max(1,5; min(ширина,высота)/256)",
            d => d.MinTickThicknessPx, (d, v) => d.MinTickThicknessPx = v);
        AddDouble("Слияние соседних позиций, px", "0 → авто: max(1,25; min*0,0015)",
            d => d.MergeTolerancePx, (d, v) => d.MergeTolerancePx = v);
        AddUInt("Полос уточнения центра риски", "0 → 7",
            d => d.RefineScans, (d, v) => d.RefineScans = v);
        AddDouble("Доля контраста для кромок", "0 → 0,5; допустимо (0; 1)",
            d => d.RefineHalfContrast, (d, v) => d.RefineHalfContrast = v);
        AddDouble("Макс. RMS-остаток рисок, px", "0 — проверка равномерности шага выключена",
            d => d.MaxFitResidualPx, (d, v) => d.MaxFitResidualPx = v);
        AddInt("ROI: левый край, px", "Область анализа в кадре; 0 — от края",
            d => d.RoiX, (d, v) => d.RoiX = v);
        AddInt("ROI: верхний край, px", "Область анализа в кадре; 0 — от края",
            d => d.RoiY, (d, v) => d.RoiY = v);
        AddInt("ROI: ширина, px", "0 — до правого края; область не меньше 64 px",
            d => d.RoiW, (d, v) => d.RoiW = v);
        AddInt("ROI: высота, px", "0 — до нижнего края; область не меньше 64 px",
            d => d.RoiH, (d, v) => d.RoiH = v);

        AddSection("Валидация и пересчёт (scal_validate)");
        AddDouble("Допуск аспекта кадра", "0 → 1e-6, как в C#-реализации",
            d => d.AspectTolerance, (d, v) => d.AspectTolerance = v);
        AddDouble("Макс. отношение зумов опора/цель", "0 — без ограничения; дальше — «калибровка отсутствует»",
            d => d.MaxZoomRatio, (d, v) => d.MaxZoomRatio = v);
        AddDouble("Макс. отношение разрешений", "0 — без ограничения",
            d => d.MaxResolutionRatio, (d, v) => d.MaxResolutionRatio = v);
        AddLong("Макс. возраст записи калибровки, дней", "0 — флаг устаревания выключен; статус не меняет",
            d => d.MaxRecordAgeDays, (d, v) => d.MaxRecordAgeDays = v);
        AddInt("Округление увеличений при сравнении ключей", "0 — точное сравнение (C#); 1–15 — округлить до N знаков",
            d => d.MagnificationRoundingDecimals, (d, v) => d.MagnificationRoundingDecimals = v);
        AddCheck("Пересчёт через кроп (другой аспект кадра)", "Тот же шаг пикселя, без отношения разрешений; по умолчанию запрещено",
            d => d.AllowCropExtrapolation, (d, v) => d.AllowCropExtrapolation = v);
    }

    private void AddSection(string header)
    {
        _sectionPanel = new StackPanel();
        var groupBox = new GroupBox
        {
            Header = header,
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 12),
            Content = _sectionPanel,
        };
        SectionsPanel.Children.Add(groupBox);
    }

    private void AddRow(FieldRow row, string hint)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var label = new TextBlock
        {
            Text = row.Label,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 10, 0),
        };
        Grid.SetColumn(label, 0);
        grid.Children.Add(label);

        Grid.SetColumn(row.Input, 1);
        grid.Children.Add(row.Input);

        var hintText = new TextBlock
        {
            Text = hint,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.Gray,
            FontSize = 11,
            Margin = new Thickness(10, 0, 0, 0),
        };
        Grid.SetColumn(hintText, 2);
        grid.Children.Add(hintText);

        _sectionPanel.Children.Add(grid);
        _fields.Add(row);
    }

    private void AddDouble(string label, string hint,
        Func<CalibrationDllSettings, double> get, Action<CalibrationDllSettings, double> set)
    {
        var box = new TextBox { Text = FormatDouble(get(_working)), MinHeight = 24, VerticalContentAlignment = VerticalAlignment.Center };
        AddRow(new FieldRow(label, box, dto =>
        {
            if (!TryParseDouble(box.Text, out double value))
                return $"«{label}»: введите число (десятичный разделитель — точка или запятая).";
            set(dto, value);
            return null;
        }, () => box.Text = "0"), hint);
    }

    private void AddUInt(string label, string hint,
        Func<CalibrationDllSettings, uint> get, Action<CalibrationDllSettings, uint> set)
    {
        var box = new TextBox { Text = get(_working).ToString(CultureInfo.InvariantCulture), MinHeight = 24, VerticalContentAlignment = VerticalAlignment.Center };
        AddRow(new FieldRow(label, box, dto =>
        {
            if (!uint.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint value))
                return $"«{label}»: введите целое неотрицательное число.";
            set(dto, value);
            return null;
        }, () => box.Text = "0"), hint);
    }

    private void AddInt(string label, string hint,
        Func<CalibrationDllSettings, int> get, Action<CalibrationDllSettings, int> set)
    {
        var box = new TextBox { Text = get(_working).ToString(CultureInfo.InvariantCulture), MinHeight = 24, VerticalContentAlignment = VerticalAlignment.Center };
        AddRow(new FieldRow(label, box, dto =>
        {
            if (!int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                return $"«{label}»: введите целое число.";
            set(dto, value);
            return null;
        }, () => box.Text = "0"), hint);
    }

    private void AddLong(string label, string hint,
        Func<CalibrationDllSettings, long> get, Action<CalibrationDllSettings, long> set)
    {
        var box = new TextBox { Text = get(_working).ToString(CultureInfo.InvariantCulture), MinHeight = 24, VerticalContentAlignment = VerticalAlignment.Center };
        AddRow(new FieldRow(label, box, dto =>
        {
            if (!long.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                return $"«{label}»: введите целое число.";
            set(dto, value);
            return null;
        }, () => box.Text = "0"), hint);
    }

    private void AddCombo(string label, string hint, string[] items,
        Func<CalibrationDllSettings, int> get, Action<CalibrationDllSettings, int> set)
    {
        var combo = new ComboBox { MinHeight = 24 };
        foreach (string item in items)
            combo.Items.Add(item);
        int current = get(_working);
        combo.SelectedIndex = current >= 0 && current < items.Length ? current : 0;
        AddRow(new FieldRow(label, combo, dto =>
        {
            if (combo.SelectedIndex < 0)
                return $"«{label}»: выберите значение.";
            set(dto, combo.SelectedIndex);
            return null;
        }, () => combo.SelectedIndex = 0), hint);
    }

    private void AddCheck(string label, string hint,
        Func<CalibrationDllSettings, bool> get, Action<CalibrationDllSettings, bool> set)
    {
        var check = new CheckBox
        {
            Content = "Включено",
            IsChecked = get(_working),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AddRow(new FieldRow(label, check, dto =>
        {
            set(dto, check.IsChecked == true);
            return null;
        }, () => check.IsChecked = false), hint);
    }

    private static string FormatDouble(double value)
    {
        if (value == 0)
            return "0";
        string text = value.ToString("0.######", CultureInfo.InvariantCulture);
        return TryParseDouble(text, out double parsed) && parsed == value
            ? text
            : value.ToString("G15", CultureInfo.InvariantCulture);
    }

    private static bool TryParseDouble(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        return double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out value);
    }
}
