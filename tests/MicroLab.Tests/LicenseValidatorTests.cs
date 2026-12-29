using System.Security.Cryptography;
using MicroLab.Core.Licensing;

namespace MicroLab.Tests;

public sealed class LicenseValidatorTests
{
    private static (string PublicPem, string LicenseText) Issue(
        string[] cameraSerials, string[] features, string? expiresAt = null,
        string product = LicenseValidator.ExpectedProduct, string? activateBy = null, int validDays = 0)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var payload = new LicensePayload(2, Guid.NewGuid().ToString(), product,
            "Test", "Tester", "2026-01-01", expiresAt, cameraSerials, features, activateBy, validDays);
        byte[] bytes = payload.ToJsonBytes();
        byte[] signature = key.SignData(bytes, HashAlgorithmName.SHA256);
        return (key.ExportSubjectPublicKeyInfoPem(), LicenseValidator.Compose(bytes, signature));
    }

    [Fact]
    public void ValidLicenseForBoundCameraPasses()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf", "export"]);
        LicenseValidation result = LicenseValidator.Validate(lic, pub, "abc123");
        Assert.True(result.IsValid);
        Assert.Equal(LicenseFeatures.Edf | LicenseFeatures.Export, result.Payload!.FeatureFlags);
    }

    [Fact]
    public void WrongCameraSerialRejected()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"]);
        LicenseValidation result = LicenseValidator.Validate(lic, pub, "XYZ999");
        Assert.False(result.IsValid);
        Assert.Equal(LicenseRejection.CameraMismatch, result.Reason);
    }

    [Fact]
    public void BoundLicenseWithoutCameraSerialRejected()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"]);
        Assert.Equal(LicenseRejection.CameraMismatch,
            LicenseValidator.Validate(lic, pub, null).Reason);
    }

    [Fact]
    public void UniversalLicenseAcceptsAnyCamera()
    {
        var (pub, lic) = Issue([], ["print"]);
        Assert.True(LicenseValidator.Validate(lic, pub, null).IsValid);
        Assert.True(LicenseValidator.Validate(lic, pub, "ANY").IsValid);
    }

    [Fact]
    public void TamperedLicenseRejected()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"]);
        char[] chars = lic.ToCharArray();
        chars[12] = chars[12] == 'A' ? 'B' : 'A';
        Assert.False(LicenseValidator.Validate(new string(chars), pub, "ABC123").IsValid);
    }

    [Fact]
    public void ExpiredLicenseRejected()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"], expiresAt: "2029-01-01");
        Assert.Equal(LicenseRejection.Expired,
            LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2030, 1, 1)).Reason);
        Assert.True(LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2028, 1, 1)).IsValid);
    }

    [Fact]
    public void MissingAndMalformedRejected()
    {
        var (pub, _) = Issue(["ABC123"], ["edf"]);
        Assert.Equal(LicenseRejection.Missing, LicenseValidator.Validate("", pub, "ABC123").Reason);
        Assert.Equal(LicenseRejection.Malformed, LicenseValidator.Validate("not-a-license", pub, "ABC123").Reason);
    }

    [Fact]
    public void WrongProductRejected()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"], product: "OtherProduct");
        Assert.Equal(LicenseRejection.WrongProduct,
            LicenseValidator.Validate(lic, pub, "ABC123").Reason);
    }

    [Fact]
    public void FeatureNamesRoundtrip()
    {
        LicenseFeatures flags = LicenseFeatureNames.ParseAll(["EDF", " Print ", "unknown"]);
        Assert.Equal(LicenseFeatures.Edf | LicenseFeatures.Print, flags);
        Assert.Equal(["edf", "print"], LicenseFeatureNames.ToNames(flags));
    }

    [Fact]
    public void FreeFormFeatureNamesCheckedByName()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf", "custom.method", "Measure.Report"]);
        LicenseValidation result = LicenseValidator.Validate(lic, pub, "ABC123");
        Assert.True(result.IsValid);
        Assert.True(result.HasFeature("CUSTOM.METHOD"));
        Assert.True(result.HasFeature("measure.report"));
        Assert.False(result.HasFeature("print"));
    }

    [Fact]
    public void ActivationWindowClosedRejected()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"], activateBy: "2026-01-31", validDays: 30);
        LicenseValidation result = LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2026, 2, 1));
        Assert.False(result.IsValid);
        Assert.Equal(LicenseRejection.ActivationWindowExpired, result.Reason);
    }

    [Fact]
    public void NotYetActivatedWithinWindowAccepted()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"], activateBy: "2026-01-31", validDays: 30);
        Assert.True(LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2026, 1, 15)).IsValid);
    }

    [Fact]
    public void ValidDaysCountedFromActivation()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"], activateBy: "2026-01-31", validDays: 30);
        var activatedOn = new DateOnly(2026, 1, 1);
        Assert.True(LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2026, 1, 20), activatedOn).IsValid);
        Assert.Equal(LicenseRejection.Expired,
            LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2026, 2, 15), activatedOn).Reason);
    }

    [Fact]
    public void HardCapBeatsActivationExtension()
    {
        var (pub, lic) = Issue(["ABC123"], ["edf"], expiresAt: "2026-06-30", activateBy: "2026-06-10", validDays: 365);
        var activatedOn = new DateOnly(2026, 6, 1);
        Assert.True(LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2026, 6, 15), activatedOn).IsValid);
        Assert.Equal(LicenseRejection.Expired,
            LicenseValidator.Validate(lic, pub, "ABC123", today: new DateOnly(2026, 7, 15), activatedOn).Reason);
    }
}
