using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MicroLab.Core.Licensing;

namespace MicroLab.App.Licensing;

/// <summary>
/// Поиск и проверка файла лицензии для текущей камеры (фаза 1 — приложение).
/// Дополнительно запоминает дату первой активации ключа (профиль пользователя):
/// срок действия после активации от неё и считается, переустановка приложения
/// дату не сбрасывает, а после закрытия окна активации ключ не активируется.
/// </summary>
internal static class LicenseService
{
    private sealed class ActivationRecord
    {
        public string? LicenseId { get; set; }
        public string? ActivatedOn { get; set; }
    }

    public static LicenseValidation Evaluate(string? currentCameraSerial)
    {
        string? licenseText = ReadLicenseText();
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        string? licenseId = PeekLicenseId(licenseText);
        DateOnly? activatedOn = LoadActivationDate(licenseId);

        LicenseValidation result = LicenseValidator.Validate(
            licenseText, LicensePublicKey.Pem, currentCameraSerial, today, activatedOn);

        // Первая успешная проверка с двухэтапным сроком фиксирует активацию.
        if (result.IsValid && result.Payload is { } payload && activatedOn is null
            && (payload.ValidDays > 0 || payload.ActivateBy is not null))
        {
            SaveActivation(payload.LicenseId, today);
        }

        return result;
    }

    /// <summary>Сохраняет выбранный пользователем файл лицензии в стандартное место
    /// (папка программы, иначе профиль пользователя) и возвращает сохранённый путь.</summary>
    public static string SaveLicenseFile(string sourcePath)
    {
        string text = File.ReadAllText(sourcePath);
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidDataException("Файл лицензии пуст.");

        foreach (string path in CandidatePaths())
        {
            try
            {
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, text.Trim());
                return path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Пробуем следующий стандартный путь.
            }
        }

        throw new IOException("Не удалось сохранить лицензию ни в папку программы, ни в профиль пользователя.");
    }

    /// <summary>Есть ли файл лицензии в стандартных местах (папка приложения или профиль).</summary>
    public static bool HasLicenseFile() => CandidatePaths().Any(File.Exists);

    private static string? ReadLicenseText()
    {
        foreach (string path in CandidatePaths())
        {
            try
            {
                if (File.Exists(path))
                    return File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Нечитаемый файл не должен ронять приложение: дальше — демо.
            }
        }
        return null;
    }

    private static IEnumerable<string> CandidatePaths()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "license.txt");
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local))
            yield return Path.Combine(local, "SNL-macro", "license.txt");
    }

    // licenseId нужен только чтобы найти запись активации; доверять payload
    // начинает лишь валидатор после проверки подписи полной цепочкой выше.
    private static string? PeekLicenseId(string? licenseText)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(licenseText)) return null;
            string[] parts = licenseText.Trim().Split('.', 2);
            if (parts.Length != 2) return null;
            return LicensePayload.Parse(LicenseValidator.Base64UrlDecode(parts[0]))?.LicenseId;
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static string ActivationPath()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(string.IsNullOrEmpty(local) ? AppContext.BaseDirectory : local,
            "SNL-macro", "license-activation.json");
    }

    private static DateOnly? LoadActivationDate(string? licenseId)
    {
        if (string.IsNullOrWhiteSpace(licenseId)) return null;
        try
        {
            string path = ActivationPath();
            if (!File.Exists(path)) return null;
            ActivationRecord? record = JsonSerializer.Deserialize<ActivationRecord>(File.ReadAllText(path));
            return record is not null
                && string.Equals(record.LicenseId, licenseId, StringComparison.OrdinalIgnoreCase)
                && DateOnly.TryParseExact(record.ActivatedOn, "yyyy-MM-dd", out DateOnly date)
                    ? date
                    : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void SaveActivation(string licenseId, DateOnly activatedOn)
    {
        try
        {
            string path = ActivationPath();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var record = new ActivationRecord
            {
                LicenseId = licenseId,
                ActivatedOn = activatedOn.ToString("yyyy-MM-dd"),
            };
            File.WriteAllText(path, JsonSerializer.Serialize(record));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Не удалось запомнить активацию — не падаем, срок посчитается от пустой даты.
        }
    }
}
