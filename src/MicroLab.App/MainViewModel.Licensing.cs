using CommunityToolkit.Mvvm.ComponentModel;
using MicroLab.Core;
using MicroLab.Core.Licensing;
using MicroLab.App.Licensing;

namespace MicroLab.App;

public sealed partial class MainViewModel
{
    [ObservableProperty]
    private LicenseValidation? _licenseState;

    /// <summary>Демо-режим: нет валидной лицензии на текущую камеру. Просмотр и измерения доступны.</summary>
    public bool IsDemoMode => LicenseState?.IsValid != true;

    public string LicenseStatusText => LicenseState switch
    {
        null => "Лицензия не проверена",
        { IsValid: true } v => $"Лицензия «{v.Payload!.Edition}» ({v.Payload!.Customer})",
        { } v => "Демо-режим: " + LicenseRejectionText(v.Reason),
    };

    /// <summary>Проверка с перечитыванием лицензии и серийника камеры (для обработчиков платных функций).</summary>
    public bool LicenseAllows(LicenseFeatures feature)
    {
        RefreshLicenseState();
        return HasLicensedFeature(feature);
    }

    /// <summary>Проверка по свободному имени функции (методики обработки и пр.).</summary>
    public bool LicenseAllows(string featureName)
    {
        RefreshLicenseState();
        return LicenseState?.HasFeature(featureName) == true;
    }

    /// <summary>Проверка по уже загруженному состоянию (для CanExecute, без чтения файла).</summary>
    internal bool HasLicensedFeature(LicenseFeatures feature) =>
        LicenseState is { IsValid: true } v && v.Payload!.FeatureFlags.HasFlag(feature);

    public void RefreshLicenseState()
    {
        string? serial = CameraSerialNumber.TryGetSerialNumber(_session.Camera);
        LicenseState = LicenseService.Evaluate(serial);
        OnPropertyChanged(nameof(IsDemoMode));
        OnPropertyChanged(nameof(LicenseStatusText));
        OnPropertyChanged(nameof(EdfCaptureButtonToolTip));
        ToggleEdfCaptureCommand?.NotifyCanExecuteChanged();
        MakeEdfVideoCommand?.NotifyCanExecuteChanged();
    }

    private static string LicenseRejectionText(LicenseRejection reason) => reason switch
    {
        LicenseRejection.Missing => "файл лицензии не найден",
        LicenseRejection.Malformed => "файл лицензии повреждён",
        LicenseRejection.InvalidSignature => "неверная подпись лицензии",
        LicenseRejection.WrongProduct => "лицензия выдана для другого продукта",
        LicenseRejection.Expired => "лицензия истекла",
        LicenseRejection.ActivationWindowExpired => "истёк срок активации ключа",
        LicenseRejection.CameraMismatch => "лицензия выдана для другой камеры",
        _ => "нет лицензии",
    };
}
