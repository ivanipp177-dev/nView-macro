using System.Security.Cryptography;

namespace MicroLab.Core.Licensing;

/// <summary>Причина, по которой лицензия не засчитана (для демо-режима).</summary>
public enum LicenseRejection
{
    None = 0,
    Missing,
    Malformed,
    InvalidSignature,
    WrongProduct,
    Expired,
    ActivationWindowExpired,
    CameraMismatch,
}

/// <summary>Результат проверки лицензии на текущей камере.</summary>
public sealed record LicenseValidation(bool IsValid, LicensePayload? Payload, LicenseRejection Reason)
{
    public bool HasFeature(LicenseFeatures feature) =>
        IsValid && Payload is not null && Payload.FeatureFlags.HasFlag(feature);

    /// <summary>Есть ли в ключе функция со свободным именем (методики и пр.).</summary>
    public bool HasFeature(string? name) =>
        IsValid && Payload is not null && Payload.HasFeature(name);
}

/// <summary>
/// Проверка лицензии: подпись ECDSA P-256/SHA-256 публичным ключом, продукт,
/// привязка к серийнику камеры и двухэтапный срок: окно активации
/// (`activateBy`, пока ключ не активирован) и действие после активации
/// (`validDays` от даты первой активации, но не позже жёсткого `expiresAt`).
/// Формат текста: `base64url(payloadJson).base64url(signature IEEE P1363)`.
/// </summary>
public static class LicenseValidator
{
    public const string ExpectedProduct = "nView-macro";

    public static LicenseValidation Validate(
        string? licenseText, string publicKeyPem, string? currentCameraSerial,
        DateOnly? today = null, DateOnly? activatedOn = null)
    {
        if (string.IsNullOrWhiteSpace(licenseText))
            return Fail(LicenseRejection.Missing);

        string[] parts = licenseText.Trim().Split('.', 2);
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            return Fail(LicenseRejection.Malformed);

        byte[] payloadBytes, signatureBytes;
        try
        {
            payloadBytes = Base64UrlDecode(parts[0]);
            signatureBytes = Base64UrlDecode(parts[1]);
        }
        catch (FormatException) { return Fail(LicenseRejection.Malformed); }

        if (!VerifySignature(payloadBytes, signatureBytes, publicKeyPem))
            return Fail(LicenseRejection.InvalidSignature);

        LicensePayload? payload = LicensePayload.Parse(payloadBytes);
        if (payload is null)
            return Fail(LicenseRejection.Malformed);

        if (!string.Equals(payload.Product, ExpectedProduct, StringComparison.Ordinal))
            return Fail(LicenseRejection.WrongProduct);

        DateOnly todayDate = today ?? DateOnly.FromDateTime(DateTime.Today);

        // Окно активации: ключ ещё не активирован — после activateBy поздно.
        if (payload.ActivateBy is { } activateByText)
        {
            if (!DateOnly.TryParseExact(activateByText, "yyyy-MM-dd", out DateOnly activateBy))
                return Fail(LicenseRejection.Malformed);
            if (activatedOn is null && todayDate > activateBy)
                return Fail(LicenseRejection.ActivationWindowExpired);
        }

        // Эффективный конец: минимум из жёсткого потолка и активация+validDays.
        DateOnly? effectiveExpiry = null;
        if (payload.ExpiresAt is { } expiresText)
        {
            if (!DateOnly.TryParseExact(expiresText, "yyyy-MM-dd", out DateOnly expiresAt))
                return Fail(LicenseRejection.Malformed);
            effectiveExpiry = expiresAt;
        }
        if (payload.ValidDays > 0 && activatedOn is { } activationDate)
        {
            DateOnly fromActivation = activationDate.AddDays(payload.ValidDays);
            effectiveExpiry = effectiveExpiry is null ? fromActivation : DateOnly.FromDayNumber(Math.Min(effectiveExpiry.Value.DayNumber, fromActivation.DayNumber));
        }
        if (effectiveExpiry is { } expiry && todayDate > expiry)
            return Fail(LicenseRejection.Expired);

        string[] boundSerials = (payload.CameraSerials ?? [])
            .Select(CameraSerialNumber.Normalize)
            .Where(s => s is not null)
            .Select(s => s!)
            .ToArray();
        if (boundSerials.Length > 0)
        {
            string? current = CameraSerialNumber.Normalize(currentCameraSerial);
            if (current is null || !boundSerials.Any(s => string.Equals(s, current, StringComparison.OrdinalIgnoreCase)))
                return Fail(LicenseRejection.CameraMismatch);
        }

        return new LicenseValidation(true, payload, LicenseRejection.None);
    }

    /// <summary>Собирает текст лицензии из уже подписанных байтов (утилита выдачи, тесты).</summary>
    public static string Compose(byte[] payloadBytes, byte[] signatureBytes) =>
        Base64UrlEncode(payloadBytes) + "." + Base64UrlEncode(signatureBytes);

    public static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Base64UrlDecode(string text)
    {
        string t = text.Replace('-', '+').Replace('_', '/');
        switch (t.Length % 4)
        {
            case 2: t += "=="; break;
            case 3: t += "="; break;
            case 1: throw new FormatException("Invalid base64url length.");
        }
        return Convert.FromBase64String(t);
    }

    private static bool VerifySignature(byte[] payloadBytes, byte[] signatureBytes, string publicKeyPem)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(publicKeyPem);
            return ecdsa.VerifyData(payloadBytes, signatureBytes, HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    private static LicenseValidation Fail(LicenseRejection reason) => new(false, null, reason);
}
