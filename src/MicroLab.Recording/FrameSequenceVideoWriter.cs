using System.Diagnostics;
using System.Globalization;
using MicroLab.Core;

namespace MicroLab.Recording;

/// <summary>
/// Сборка видео из последовательности сырых кадров (например, EDF-стека) через ffmpeg:
/// кадры подаются в stdin в заданном порядке, размер при необходимости уменьшается
/// до ограничения (по умолчанию не выше 1920×1080).
/// </summary>
public static class FrameSequenceVideoWriter
{
    public const int DefaultMaxWidth = 1920;
    public const int DefaultMaxHeight = 1080;

    /// <summary>
    /// Целевой размер видео: пропорции исходного кадра, без увеличения, не выше maxWidth×maxHeight;
    /// стороны чётные (требование yuv420p у H.264).
    /// </summary>
    public static (int Width, int Height) ComputeTargetSize(
        int width, int height,
        int maxWidth = DefaultMaxWidth, int maxHeight = DefaultMaxHeight)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Ширина кадра должна быть > 0.");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), "Высота кадра должна быть > 0.");
        if (maxWidth <= 0) throw new ArgumentOutOfRangeException(nameof(maxWidth), "Ограничение ширины должно быть > 0.");
        if (maxHeight <= 0) throw new ArgumentOutOfRangeException(nameof(maxHeight), "Ограничение высоты должно быть > 0.");
        double scale = Math.Min(1.0, Math.Min(maxWidth / (double)width, maxHeight / (double)height));
        // +1e-6: защита от float-ошибки на границе (3000 * 0.36 обязано дать 1080, а не 1079.999…)
        int targetWidth = Math.Max(2, (int)Math.Floor(width * scale / 2.0 + 1e-6) * 2);
        int targetHeight = Math.Max(2, (int)Math.Floor(height * scale / 2.0 + 1e-6) * 2);
        return (targetWidth, targetHeight);
    }

    public const double MinFps = 4.0;
    public const double MaxFps = 20.0;
    public const double DefaultFps = 8.0;

    /// <summary>Нормализация частоты кадров ролика: целое к/с в диапазоне 4–20; нечисловое значение — DefaultFps.</summary>
    public static double ClampFps(double fps) =>
        double.IsFinite(fps)
            ? Math.Clamp(Math.Round(fps, MidpointRounding.AwayFromZero), MinFps, MaxFps)
            : DefaultFps;

    /// <summary>
    /// Записать видео из файлов сырых кадров (<paramref name="frameFiles"/> в порядке показа).
    /// Каждый файл — <paramref name="stride"/>×<paramref name="height"/> байт (как кадры EDF-стека).
    /// <paramref name="progress"/> получает число уже записанных кадров.
    /// </summary>
    public static void Write(
        string outputPath, int width, int height, PixelFormat format, int stride,
        IReadOnlyList<string> frameFiles, double fps,
        VideoCodec codec = VideoCodec.H264,
        int maxWidth = DefaultMaxWidth, int maxHeight = DefaultMaxHeight,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(frameFiles);
        if (frameFiles.Count == 0) throw new InvalidOperationException("Нельзя собрать видео из пустого списка кадров.");
        if (fps <= 0) throw new ArgumentOutOfRangeException(nameof(fps), "Частота кадров должна быть > 0.");
        int bpp = format.BytesPerPixel();
        int packed = checked(width * bpp);
        if (stride < packed) throw new ArgumentOutOfRangeException(nameof(stride), "Шаг строки меньше упакованной ширины кадра.");

        string ffmpeg = Ffmpeg.Path ?? throw new InvalidOperationException(
            "ffmpeg не найден. Установите: winget install Gyan.FFmpeg, или положите ffmpeg.exe рядом с программой.");
        string fullOutput = System.IO.Path.GetFullPath(outputPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullOutput)!);

        var (targetWidth, targetHeight) = ComputeTargetSize(width, height, maxWidth, maxHeight);
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = false,
        };
        string[] args =
        [
            "-hide_banner", "-loglevel", "error", "-y",
            "-f", "rawvideo", "-pix_fmt", Ffmpeg.PixFmt(format),
            "-s", $"{width}x{height}",
            "-r", fps.ToString(CultureInfo.InvariantCulture),
            "-i", "-",
            .. ScaleArgs(width, height, targetWidth, targetHeight),
            .. codec.FfmpegArgs(),
            fullOutput,
        ];
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Не удалось запустить ffmpeg.");
        var stderr = process.StandardError.ReadToEndAsync();
        var stdin = process.StandardInput.BaseStream;
        bool submitted = false;
        try
        {
            for (int index = 0; index < frameFiles.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteFrameFile(stdin, frameFiles[index], stride, packed, height);
                progress?.Report(index + 1);
            }
            stdin.Flush();
            stdin.Close();
            submitted = true;
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            process.WaitForExit();
            TryDelete(fullOutput);
            throw;
        }
        catch (Exception)
        {
            TryKill(process);
            process.WaitForExit();
            TryDelete(fullOutput);
            throw;
        }

        if (!submitted) throw new InvalidOperationException("Подача кадров в ffmpeg не завершилась.");
        process.WaitForExit();
        string log = stderr.GetAwaiter().GetResult().Trim();
        if (process.ExitCode != 0)
        {
            TryDelete(fullOutput);
            throw new InvalidOperationException(
                $"ffmpeg завершился с кодом {process.ExitCode}. {Tail(log)}".Trim());
        }
    }

    private static string[] ScaleArgs(int width, int height, int targetWidth, int targetHeight) =>
        targetWidth == width && targetHeight == height
            ? []
            : ["-vf", $"scale={targetWidth}:{targetHeight}:flags=lanczos"];

    private static void WriteFrameFile(Stream destination, string path, int stride, int packed, int height)
    {
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 1024 * 1024, FileOptions.SequentialScan);
        long expected = (long)stride * height;
        if (source.Length < expected)
            throw new InvalidDataException($"Кадр «{path}» короче ожидаемого: {source.Length} байт вместо {expected}.");
        if (stride == packed)
        {
            source.CopyTo(destination, 1024 * 1024);
        }
        else
        {
            var row = new byte[stride];
            for (int y = 0; y < height; y++)
            {
                source.ReadExactly(row, 0, stride);
                destination.Write(row, 0, packed);
            }
        }
    }

    private static void TryKill(Process process)
    {
        try { process.Kill(entireProcessTree: false); } catch (InvalidOperationException) { }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
    }

    private static string Tail(string s) => s.Length > 600 ? s[^600..] : s;
}
