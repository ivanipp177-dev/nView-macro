namespace MicroLab.Calibration;

/// <summary>
/// Пользовательские параметры нативной DLL калибровки
/// (`shine_calibrator_rust`): анализ изображения шкалы
/// (`scal_analyze`) и валидация/пересчёт (`scal_validate`).
/// Каждое поле повторяет поле C ABI структуры с семантикой
/// «0 = встроенное умолчание DLL» (полный список и диапазоны —
/// в репозитории ShineCalibratorRust, docs/CALIBRATION-DLL.md).
/// Экземпляр хранится в настройках приложения (AppPreferences),
/// редактируется диалогом «Автокалибровка» и передаётся в DLL
/// адаптерами <see cref="RustMicrometerCalibrationAnalyzer"/> /
/// <see cref="RustCalibrationValidator"/>.
/// </summary>
public sealed class CalibrationDllSettings
{
    // Анализ изображения (ScalParams)

    /// <summary>Цена деления линейки, мкм. 0 — значение вызывающего (окно калибровки передаёт 1000).</summary>
    public double DivisionUm { get; set; }
    /// <summary>0 — тёмные риски на светлом поле; 1 — инверсия.</summary>
    public uint MarksPolarity { get; set; }
    /// <summary>Метод пролёта: 0 — крайние риски, 1 — регрессия, 2 — медианный зазор.</summary>
    public uint SpanMethod { get; set; }
    /// <summary>Минимум обнаруженных рисок. 0 → 6.</summary>
    public uint MinMarks { get; set; }
    /// <summary>Минимум минимальных интервалов. 0 → 5.</summary>
    public uint MinIntervals { get; set; }
    /// <summary>Макс. кратность пропуска риски. 0 → 2.</summary>
    public uint MaxGapMultiple { get; set; }
    /// <summary>Допуск отклонения зазора от целой кратности, доля шага. 0 → 0,28.</summary>
    public double GapTolerance { get; set; }
    /// <summary>Ожидаемый диапазон шага рисок, px. 0 — без границы с этой стороны.</summary>
    public double ExpectedPitchMinPx { get; set; }
    public double ExpectedPitchMaxPx { get; set; }
    /// <summary>Правдоподобный масштаб для флага качества, мкм/px. 0 — выключено.</summary>
    public double ExpectedScaleUmPerPx { get; set; }
    /// <summary>Допуск правдоподобия масштаба, %. 0 → 25 при заданном масштабе.</summary>
    public double ExpectedScaleTolerancePct { get; set; }
    /// <summary>Допуск отбора рисок по ориентации, градусы. 0 → 12.</summary>
    public double AngleToleranceDeg { get; set; }
    /// <summary>Мин. когерентность ориентации. 0 → 0,72.</summary>
    public double MinCoherence { get; set; }
    /// <summary>Проходов блюра при поиске шкалы. 0 → 12.</summary>
    public uint MaxBlurPasses { get; set; }
    /// <summary>Мин. отношение длина/толщина риски. 0 → 3,5.</summary>
    public double MinTickAspect { get; set; }
    /// <summary>Мин. длина риски, доля min(w,h). 0 → 0,05.</summary>
    public double MinTickLengthFrac { get; set; }
    /// <summary>Мин. толщина риски, px. 0 → авто.</summary>
    public double MinTickThicknessPx { get; set; }
    /// <summary>Слияние соседних позиций ближе этого расстояния, px. 0 → авто.</summary>
    public double MergeTolerancePx { get; set; }
    /// <summary>Полос уточнения центра риски. 0 → 7.</summary>
    public uint RefineScans { get; set; }
    /// <summary>Доля контраста для полуконтрастных кромок, (0,1). 0 → 0,5.</summary>
    public double RefineHalfContrast { get; set; }
    /// <summary>Порог RMS-остатка рисок, px. 0 — выключен.</summary>
    public double MaxFitResidualPx { get; set; }
    /// <summary>Область анализа в кадре. Ширина/высота 0 — до края кадра.</summary>
    public int RoiX { get; set; }
    public int RoiY { get; set; }
    public int RoiW { get; set; }
    public int RoiH { get; set; }

    // Валидация и пересчёт (ScalValidateParams)

    /// <summary>Допуск аспекта «та же геометрия». 0 → 1e-6.</summary>
    public double AspectTolerance { get; set; }
    /// <summary>Макс. отношение зума опора/цель в обе стороны. 0 — без ограничения.</summary>
    public double MaxZoomRatio { get; set; }
    /// <summary>Макс. отношение разрешений опора/цель. 0 — без ограничения.</summary>
    public double MaxResolutionRatio { get; set; }
    /// <summary>Порог возраста записи для флага stale, дней. 0 — выключен.</summary>
    public long MaxRecordAgeDays { get; set; }
    /// <summary>Округление увеличений до N знаков при сравнении ключей. 0 — точное сравнение (C#).</summary>
    public int MagnificationRoundingDecimals { get; set; }
    /// <summary>Разрешить пересчёт при смене аспекта (кроп с тем же шагом пикселя).</summary>
    public bool AllowCropExtrapolation { get; set; }

    public CalibrationDllSettings Clone() => new()
    {
        DivisionUm = DivisionUm,
        MarksPolarity = MarksPolarity,
        SpanMethod = SpanMethod,
        MinMarks = MinMarks,
        MinIntervals = MinIntervals,
        MaxGapMultiple = MaxGapMultiple,
        GapTolerance = GapTolerance,
        ExpectedPitchMinPx = ExpectedPitchMinPx,
        ExpectedPitchMaxPx = ExpectedPitchMaxPx,
        ExpectedScaleUmPerPx = ExpectedScaleUmPerPx,
        ExpectedScaleTolerancePct = ExpectedScaleTolerancePct,
        AngleToleranceDeg = AngleToleranceDeg,
        MinCoherence = MinCoherence,
        MaxBlurPasses = MaxBlurPasses,
        MinTickAspect = MinTickAspect,
        MinTickLengthFrac = MinTickLengthFrac,
        MinTickThicknessPx = MinTickThicknessPx,
        MergeTolerancePx = MergeTolerancePx,
        RefineScans = RefineScans,
        RefineHalfContrast = RefineHalfContrast,
        MaxFitResidualPx = MaxFitResidualPx,
        RoiX = RoiX,
        RoiY = RoiY,
        RoiW = RoiW,
        RoiH = RoiH,
        AspectTolerance = AspectTolerance,
        MaxZoomRatio = MaxZoomRatio,
        MaxResolutionRatio = MaxResolutionRatio,
        MaxRecordAgeDays = MaxRecordAgeDays,
        MagnificationRoundingDecimals = MagnificationRoundingDecimals,
        AllowCropExtrapolation = AllowCropExtrapolation,
    };

    private static bool NonNegativeFinite(double value) => double.IsFinite(value) && value >= 0;


    /// <summary>
    /// Проверка диапазонов строго по правилам DLL: недопустимые
    /// сочетания диалог не сохраняет, а повреждённый JSON настроек
    /// при загрузке сбрасывается к умолчаниям.
    /// </summary>
    public bool IsValid(out string? error)
    {
        if (!NonNegativeFinite(DivisionUm))
        {
            error = "Цена деления: ожидается 0 (по умолчанию) или положительное число.";
            return false;
        }
        if (MarksPolarity > 1)
        {
            error = "Полярность рисок: допустимы только 0 или 1.";
            return false;
        }
        if (SpanMethod > 2)
        {
            error = "Метод пролёта: допустимы только 0, 1 или 2.";
            return false;
        }
        if (!NonNegativeFinite(GapTolerance) || GapTolerance >= 0.5)
        {
            error = "Допуск зазора: 0 (по умолчанию) или число меньше 0,5.";
            return false;
        }
        if (!NonNegativeFinite(ExpectedPitchMinPx) || !NonNegativeFinite(ExpectedPitchMaxPx))
        {
            error = "Ожидаемый шаг в пикселях не может быть отрицательным.";
            return false;
        }
        if (ExpectedPitchMinPx > 0 && ExpectedPitchMaxPx > 0 && ExpectedPitchMinPx > ExpectedPitchMaxPx)
        {
            error = "Ожидаемый шаг: минимум не может превышать максимум.";
            return false;
        }
        if (!NonNegativeFinite(ExpectedScaleUmPerPx))
        {
            error = "Правдоподобный масштаб не может быть отрицательным.";
            return false;
        }
        if (!NonNegativeFinite(ExpectedScaleTolerancePct))
        {
            error = "Допуск правдоподобия: 0 (по умолчанию) или положительное число.";
            return false;
        }
        if (!NonNegativeFinite(AngleToleranceDeg))
        {
            error = "Допуск ориентации: 0 (по умолчанию) или положительное число.";
            return false;
        }
        if (!double.IsFinite(MinCoherence) || MinCoherence < 0 || MinCoherence > 1)
        {
            error = "Когерентность: 0 (по умолчанию) или число от 0 до 1.";
            return false;
        }
        if (!NonNegativeFinite(MinTickAspect) || !NonNegativeFinite(MinTickLengthFrac)
            || !NonNegativeFinite(MinTickThicknessPx) || !NonNegativeFinite(MergeTolerancePx))
        {
            error = "Пороги детектирования рисок: 0 (по умолчанию) или положительные числа.";
            return false;
        }
        if (!double.IsFinite(RefineHalfContrast) || RefineHalfContrast < 0 || RefineHalfContrast >= 1)
        {
            error = "Доля контраста для кромок: 0 (по умолчанию) или число из диапазона (0; 1).";
            return false;
        }
        if (!NonNegativeFinite(MaxFitResidualPx))
        {
            error = "Максимальный RMS-остаток не может быть отрицательным.";
            return false;
        }
        if (RoiX < 0 || RoiY < 0 || RoiW < 0 || RoiH < 0)
        {
            error = "Область анализа (ROI): все координаты и размеры не могут быть отрицательными.";
            return false;
        }
        if (!NonNegativeFinite(AspectTolerance))
        {
            error = "Допуск аспекта не может быть отрицательным.";
            return false;
        }
        if (!NonNegativeFinite(MaxZoomRatio) || !NonNegativeFinite(MaxResolutionRatio))
        {
            error = "Ограничения отношений не могут быть отрицательными (0 — без ограничения).";
            return false;
        }
        if (MaxRecordAgeDays < 0)
        {
            error = "Максимальный возраст записи не может быть отрицательным (0 — выключен).";
            return false;
        }
        if (MagnificationRoundingDecimals < 0 || MagnificationRoundingDecimals > 15)
        {
            error = "Округление увеличений: 0 (точное сравнение) или от 1 до 15.";
            return false;
        }
        error = null;
        return true;
    }

    internal ScalParams ToNativeAnalyzer(double callerDivisionUm) => new()
    {
        DivisionUm = DivisionUm != 0 ? DivisionUm : callerDivisionUm,
        MarksPolarity = MarksPolarity,
        SpanMethod = SpanMethod,
        MinMarks = MinMarks,
        MinIntervals = MinIntervals,
        MaxGapMultiple = MaxGapMultiple,
        GapTolerance = GapTolerance,
        ExpectedPitchMinPx = ExpectedPitchMinPx,
        ExpectedPitchMaxPx = ExpectedPitchMaxPx,
        ExpectedScaleUmPerPx = ExpectedScaleUmPerPx,
        ExpectedScaleTolerancePct = ExpectedScaleTolerancePct,
        AngleToleranceDeg = AngleToleranceDeg,
        MinCoherence = MinCoherence,
        MaxBlurPasses = MaxBlurPasses,
        MinTickAspect = MinTickAspect,
        MinTickLengthFrac = MinTickLengthFrac,
        MinTickThicknessPx = MinTickThicknessPx,
        MergeTolerancePx = MergeTolerancePx,
        RefineScans = RefineScans,
        RefineHalfContrast = RefineHalfContrast,
        MaxFitResidualPx = MaxFitResidualPx,
        RoiX = RoiX,
        RoiY = RoiY,
        RoiW = RoiW,
        RoiH = RoiH,
    };

    internal ScalValidateParams ToNativeValidate() => new()
    {
        AspectTolerance = AspectTolerance,
        MaxZoomRatio = MaxZoomRatio,
        MaxResolutionRatio = MaxResolutionRatio,
        MaxRecordAgeDays = MaxRecordAgeDays,
        MagnificationRoundingDecimals = MagnificationRoundingDecimals,
        AllowCropExtrapolation = AllowCropExtrapolation ? 1u : 0u,
    };
}

/// <summary>
/// Текущие настройки DLL калибровки: загрузка приложения кладёт
/// сюда значения из AppPreferences, диалог «Автокалибровка»
/// обновляет при сохранении. Адаптеры читают значение на каждый
/// вызов, поэтому изменения применяются без перезапуска.
/// </summary>
public static class RustCalibrationSettings
{
    private static volatile CalibrationDllSettings _current = new();

    public static CalibrationDllSettings Current => _current;

    public static void SetCurrent(CalibrationDllSettings? value) =>
        _current = value?.Clone() ?? new CalibrationDllSettings();
}
