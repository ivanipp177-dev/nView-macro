namespace MicroLab.Core.Licensing;

/// <summary>Платные функции, доступность которых определяется лицензией.</summary>
[Flags]
public enum LicenseFeatures
{
    None = 0,
    Edf = 1 << 0,
    Autocalibration = 1 << 1,
    Export = 1 << 2,
    Print = 1 << 3,
}

/// <summary>Имена функций в JSON лицензии и обратно.</summary>
public static class LicenseFeatureNames
{
    public static LicenseFeatures Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "edf" => LicenseFeatures.Edf,
        "autocalibration" => LicenseFeatures.Autocalibration,
        "export" => LicenseFeatures.Export,
        "print" => LicenseFeatures.Print,
        _ => LicenseFeatures.None,
    };

    public static LicenseFeatures ParseAll(IEnumerable<string>? names)
    {
        LicenseFeatures result = LicenseFeatures.None;
        if (names is not null)
            foreach (string name in names)
                result |= Parse(name);
        return result;
    }

    public static string[] ToNames(LicenseFeatures features)
    {
        var names = new List<string>();
        if (features.HasFlag(LicenseFeatures.Edf)) names.Add("edf");
        if (features.HasFlag(LicenseFeatures.Autocalibration)) names.Add("autocalibration");
        if (features.HasFlag(LicenseFeatures.Export)) names.Add("export");
        if (features.HasFlag(LicenseFeatures.Print)) names.Add("print");
        return names.ToArray();
    }
}
