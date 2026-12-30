namespace MicroLab.Measurement;

/// <summary>Текстовая аннотация-комментарий на снимке; точка — левый верхний угол надписи.</summary>
/// <param name="Id">Идентификатор фигуры.</param>
/// <param name="X">Нормализованная X-координата левого верхнего угла текста.</param>
/// <param name="Y">Нормализованная Y-координата левого верхнего угла текста.</param>
/// <param name="Text">Текст комментария.</param>
public sealed record TextAnnotation(
    Guid Id,
    double X,
    double Y,
    string Text) : IMeasurementFigure;
