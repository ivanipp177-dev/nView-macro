namespace MicroLab.Measurement;

/// <summary>Комментарий-указатель: стрелка от хвоста к острию с необязательной подписью у хвоста.</summary>
/// <param name="Id">Идентификатор фигуры.</param>
/// <param name="TipX">Нормализованная X-координата острия (указываемой точки).</param>
/// <param name="TipY">Нормализованная Y-координата острия.</param>
/// <param name="TailX">Нормализованная X-координата хвоста стрелки.</param>
/// <param name="TailY">Нормализованная Y-координата хвоста стрелки.</param>
/// <param name="Text">Подпись у хвоста; может быть пустой.</param>
public sealed record PointerAnnotation(
    Guid Id,
    double TipX,
    double TipY,
    double TailX,
    double TailY,
    string Text) : IMeasurementFigure;
