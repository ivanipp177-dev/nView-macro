namespace MicroLab.App.Licensing;

/// <summary>
/// Встроенный публичный ключ проверки лицензий (ECDSA P-256, SPKI PEM).
/// Сейчас — DEV-ключ для разработки и тестов. Перед выпуском заменить
/// публичным ключом от пары, сгенерированной утилитой LicenseIssuer (keygen)
/// на машине разработчика; приватный ключ в репозиторий и поставку не попадает.
/// </summary>
internal static class LicensePublicKey
{
    public const string Pem = """
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE1V9C89zqA7A9IRLQj1BWEWkV5CRA
R3+JDP91Sm5fxkqX6lJpfFzY0kVhUIsXzk1YMZkvvAPQX+mMlzEkyKcAnw==
-----END PUBLIC KEY-----
""";
}
