using System.Security.Cryptography;
using System.Text;
using MicroLab.Core.Licensing;

// LicenseIssuer — выдача лицензий nView-macro. Живёт только у разработчика:
// приватный ключ не должен попадать ни в репозиторий продукта, ни в поставку.
// Команды: keygen <private.pem> [public.pem]
//          issue --key private.pem --serial S1,S2 --customer "ООО Пример"
//                --edition Standard --features edf,autocalibration,export,print
//                --expires 2027-12-31|never|--days N --activate-days N --valid-days N --out license.txt
//          verify --license license.txt --pub public.pem [--serial CURRENT]
// Пароль приватного ключа: переменная NVIEW_LICENSE_KEY_PASSWORD или ручной ввод.

if (args.Length == 0) { Usage(); return 1; }
return args[0] switch
{
    "keygen" => Keygen(args.AsSpan(1).ToArray()),
    "issue" => Issue(args.AsSpan(1).ToArray()),
    "verify" => Verify(args.AsSpan(1).ToArray()),
    _ => Fail($"Неизвестная команда «{args[0]}»."),
};

static int Fail(string message) { Console.Error.WriteLine(message); Usage(); return 1; }

static void Usage()
{
    Console.WriteLine("""
        LicenseIssuer keygen <private.pem> [public.pem]
        LicenseIssuer issue --key private.pem --serial S1,S2 --customer "Название"
            --edition Standard --features edf,autocalibration,export,print
            --expires 2027-12-31|never|--days N --activate-days N --valid-days N --out license.txt
        LicenseIssuer verify --license license.txt --pub public.pem [--serial CURRENT]
        """);
}

static string Arg(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1]
        : throw new ArgumentException($"Не указан параметр {name}.");
}

static string ReadPassword(string prompt)
{
    string? env = Environment.GetEnvironmentVariable("NVIEW_LICENSE_KEY_PASSWORD");
    if (!string.IsNullOrEmpty(env)) return env;
    Console.Write(prompt);
    var sb = new StringBuilder();
    while (true)
    {
        ConsoleKeyInfo key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
        if (!char.IsControl(key.KeyChar)) sb.Append(key.KeyChar);
    }
    Console.WriteLine();
    return sb.ToString();
}

static ECDsa LoadPrivateKey(string path)
{
    string pem = File.ReadAllText(path);
    var plain = ECDsa.Create();
    try { plain.ImportFromPem(pem); return plain; }
    catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException) { plain.Dispose(); }
    string password = ReadPassword("Пароль приватного ключа: ");
    var encrypted = ECDsa.Create();
    encrypted.ImportFromEncryptedPem(pem.AsSpan(), password.AsSpan());
    return encrypted;
}

static int Keygen(string[] args)
{
    if (args.Length < 1) return Fail("keygen: укажите путь приватного ключа.");
    string privatePath = args[0];
    string publicPath = args.Length > 1 ? args[1] : privatePath + ".pub";
    string password = ReadPassword("Пароль нового приватного ключа: ");
    if (password.Length < 8) return Fail("Пароль должен быть не короче 8 символов.");
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    string privatePem = key.ExportEncryptedPkcs8PrivateKeyPem(password,
        new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 200_000));
    string publicPem = key.ExportSubjectPublicKeyInfoPem();
    File.WriteAllText(privatePath, privatePem);
    File.WriteAllText(publicPath, publicPem);
    Console.WriteLine($"Приватный ключ записан: {privatePath} (зашифрован, хранить офлайн!)");
    Console.WriteLine($"Публичный ключ записан: {publicPath}");
    Console.WriteLine("Встройте публичный ключ в приложение (LicensePublicKey.Pem):");
    Console.WriteLine(publicPem);
    return 0;
}

static int Issue(string[] args)
{
    string keyPath = Arg(args, "--key");
    string serialsText = Arg(args, "--serial");
    string customer = Arg(args, "--customer");
    string edition = Array.IndexOf(args, "--edition") >= 0 ? Arg(args, "--edition") : "Standard";
    string featuresText = Array.IndexOf(args, "--features") >= 0 ? Arg(args, "--features") : "";
    string expiresText = Array.IndexOf(args, "--expires") >= 0 ? Arg(args, "--expires") : "never";
    string outPath = Array.IndexOf(args, "--out") >= 0 ? Arg(args, "--out") : "license.txt";

    string[] serials = serialsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    string[] features = featuresText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    string? expiresAt;
    int daysIndex = Array.IndexOf(args, "--days");
    if (daysIndex >= 0 && Array.IndexOf(args, "--expires") >= 0)
        return Fail("Укажите только один срок: либо --days N, либо --expires дата.");
    if (daysIndex >= 0)
    {
        if (!int.TryParse(Arg(args, "--days"), out int days) || days <= 0)
            return Fail("--days: нужно положительное число дней.");
        expiresAt = DateOnly.FromDateTime(DateTime.Today).AddDays(days).ToString("yyyy-MM-dd");
    }
    else
    {
        expiresAt = expiresText.Equals("never", StringComparison.OrdinalIgnoreCase) ? null : expiresText;
    }

    int activateDays = 0, validDays = 0;
    if (Array.IndexOf(args, "--activate-days") >= 0
        && (!int.TryParse(Arg(args, "--activate-days"), out activateDays) || activateDays <= 0))
        return Fail("--activate-days: нужно положительное число дней.");
    if (Array.IndexOf(args, "--valid-days") >= 0
        && (!int.TryParse(Arg(args, "--valid-days"), out validDays) || validDays <= 0))
        return Fail("--valid-days: нужно положительное число дней.");
    string? activateBy = activateDays > 0
        ? DateOnly.FromDateTime(DateTime.Today).AddDays(activateDays).ToString("yyyy-MM-dd")
        : null;

    var payload = new LicensePayload(
        Version: 2,
        LicenseId: Guid.NewGuid().ToString(),
        Product: LicenseValidator.ExpectedProduct,
        Edition: edition,
        Customer: customer,
        IssuedAt: DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),
        ExpiresAt: expiresAt,
        CameraSerials: serials,
        Features: features,
        ActivateBy: activateBy,
        ValidDays: validDays);

    using ECDsa key = LoadPrivateKey(keyPath);
    byte[] payloadBytes = payload.ToJsonBytes();
    byte[] signature = key.SignData(payloadBytes, HashAlgorithmName.SHA256);
    File.WriteAllText(outPath, LicenseValidator.Compose(payloadBytes, signature));
    Console.WriteLine($"Лицензия записана: {outPath}");
    Console.WriteLine(payload.ToString());
    return 0;
}

static int Verify(string[] args)
{
    string licenseText = File.ReadAllText(Arg(args, "--license"));
    string publicPem = File.ReadAllText(Arg(args, "--pub"));
    string? serial = Array.IndexOf(args, "--serial") >= 0 ? Arg(args, "--serial") : null;
    LicenseValidation result = LicenseValidator.Validate(licenseText, publicPem, serial);
    Console.WriteLine(result.IsValid
        ? $"OK: лицензия валидна ({result.Payload!.Edition}, {result.Payload!.Customer}, функции: {result.Payload.FeatureFlags})."
        : result.Reason == LicenseRejection.CameraMismatch
            ? "Подпись верна; лицензия привязана к другой камере (серийник не совпал или не указан)."
            : $"НЕ ВАЛИДНА: {result.Reason}.");
    return result.IsValid || result.Reason == LicenseRejection.CameraMismatch ? 0 : 2;
}
