using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MicroLab.Core.Licensing;

/// <summary>
/// Содержимое лицензии (подписываемая часть). Сериализация одна и та же
/// у утилиты выдачи и у приложения — именно эти байты покрыты подписью.
/// Даты — строки `yyyy-MM-dd`. Срок двухэтапный: `ActivateBy` — до какой даты
/// ключ можно активировать с момента выпуска; `ValidDays` — сколько дней
/// действует после первой активации (0 — не ограничено активацией);
/// `ExpiresAt` — жёсткий календарный потолок. Пустой `CameraSerials` —
/// универсальная лицензия. Имена функций в `Features` свободные (методики
/// обработки и прочие возможности добавляются именами без смены формата).
/// </summary>
public sealed record LicensePayload(
    [property: JsonPropertyName("v")] int Version,
    [property: JsonPropertyName("licenseId")] string LicenseId,
    [property: JsonPropertyName("product")] string Product,
    [property: JsonPropertyName("edition")] string Edition,
    [property: JsonPropertyName("customer")] string Customer,
    [property: JsonPropertyName("issuedAt")] string? IssuedAt,
    [property: JsonPropertyName("expiresAt")] string? ExpiresAt,
    [property: JsonPropertyName("cameraSerials")] string[] CameraSerials,
    [property: JsonPropertyName("features")] string[] Features,
    [property: JsonPropertyName("activateBy")] string? ActivateBy = null,
    [property: JsonPropertyName("validDays")] int ValidDays = 0)
{
    [JsonIgnore]
    public LicenseFeatures FeatureFlags => LicenseFeatureNames.ParseAll(Features);

    /// <summary>Есть ли в ключе функция с таким именем (свободное имя, без учёта регистра).</summary>
    public bool HasFeature(string? name) =>
        !string.IsNullOrWhiteSpace(name) && Features is not null &&
        Features.Any(f => string.Equals(f?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    public byte[] ToJsonBytes() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static LicensePayload? Parse(byte[] utf8Json)
    {
        try { return JsonSerializer.Deserialize<LicensePayload>(utf8Json); }
        catch (JsonException) { return null; }
    }

    public override string ToString() => Encoding.UTF8.GetString(ToJsonBytes());
}
