using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using MicroLab.Core;

namespace MicroLab.Calibration;

/// <summary>
/// Rollback switch for the Rust calibration pilot: setting the
/// environment variable SCAL_USE_DOTNET=1 forces the original C#
/// analyzer and service even when the native DLL is present.
/// </summary>
internal static class RustCalibrationSwitch
{
    public static bool UseDotNet =>
        string.Equals(Environment.GetEnvironmentVariable("SCAL_USE_DOTNET"), "1",
            StringComparison.Ordinal);
}

/// <summary>
/// Rust-backed micrometer scale analysis (P3 pilot adapter over
/// <c>scal_analyze</c>). Returns false whenever the native library
/// is unavailable or reports an error, so
/// <see cref="MicrometerCalibrationAnalyzer"/> can fall back to the
/// C# implementation unchanged.
/// </summary>
public static class RustMicrometerCalibrationAnalyzer
{
    /// <summary>True when the native analyzer would be used right now.</summary>
    public static bool IsAvailable =>
        !RustCalibrationSwitch.UseDotNet && NativeCalibrator.AnalyzeAvailable;

    /// <summary>Last native failure text, for pilot diagnostics.</summary>
    public static string? LastError { get; private set; }

    /// <summary>True when SCAL_USE_DOTNET=1 forces the C# implementation.</summary>
    public static bool DotNetForced => RustCalibrationSwitch.UseDotNet;

    /// <summary>Loaded native DLL version packed as (major&lt;&lt;16)|(minor&lt;&lt;8)|patch; 0 when unavailable.</summary>
    public static uint NativeVersion => NativeCalibrator.Version;

    public static bool TryAnalyze(
        byte[] grayscalePixels,
        int width,
        int height,
        double micrometersPerDivision,
        [NotNullWhen(true)] out MicrometerCalibrationResult? result)
    {
        result = null;
        LastError = null;
        if (RustCalibrationSwitch.UseDotNet || !NativeCalibrator.AnalyzeAvailable)
            return false;

        try
        {
            var parms = RustCalibrationSettings.Current.ToNativeAnalyzer(micrometersPerDivision);
            foreach (int capacity in new[] { 8192, 65536 })
            {
                var marks = new double[capacity * 2];
                var nativeResult = new ScalResult();
                uint written = 0;
                int code = NativeCalibrator.scal_analyze(
                    grayscalePixels,
                    (uint)grayscalePixels.Length,
                    (uint)width,
                    (uint)height,
                    (uint)width,
                    ref parms,
                    ref nativeResult,
                    marks,
                    (uint)capacity,
                    ref written);
                if (code == 0)
                {
                    var markList = new List<CalibrationMark>((int)written);
                    for (int i = 0; i < written; i++)
                        markList.Add(new CalibrationMark(marks[2 * i], marks[2 * i + 1]));
                    result = new MicrometerCalibrationResult(
                        (int)nativeResult.DetectedMarks,
                        (int)nativeResult.Intervals,
                        nativeResult.DistancePx,
                        nativeResult.MicrometersPerPixel,
                        nativeResult.AngleDegrees,
                        nativeResult.PitchPx,
                        markList);
                    return true;
                }

                if (code == 6 && capacity == 8192)
                    continue; // OUTPUT_TOO_SMALL: retry with the larger buffer.

                LastError = $"scal_analyze failed with code {code}: {NativeCalibrator.LastError()}";
                return false;
            }

            LastError = "scal_analyze exceeded the largest marks buffer.";
            return false;
        }
        catch (Exception ex)
        {
            LastError = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }
}

/// <summary>
/// Rust-backed calibration validation (P3 pilot adapter over
/// <c>scal_validate</c>). The native call decides the status and
/// extrapolated scales; stored records are materialised from the
/// caller's catalog so timestamps keep their original precision.
/// Returns false on any native problem, letting
/// <see cref="CalibrationService"/> run its C# logic unchanged.
/// </summary>
public static class RustCalibrationValidator
{
    /// <summary>True when native validation would be used right now.</summary>
    public static bool IsAvailable =>
        !RustCalibrationSwitch.UseDotNet && NativeCalibrator.ValidateAvailable;

    /// <summary>Last native failure text, for pilot diagnostics.</summary>
    public static string? LastError { get; private set; }

    public static bool TryValidate(
        IEnumerable<CalibrationRecord> records,
        OpticalSystemContext opticalSystem,
        CalibrationResolution currentResolution,
        CalibrationKey? referenceKey,
        [NotNullWhen(true)] out CalibrationValidationResult? result)
    {
        result = null;
        LastError = null;
        if (RustCalibrationSwitch.UseDotNet || !NativeCalibrator.ValidateAvailable)
            return false;

        var catalog = records.ToArray();
        using var pinned = new PinnedStrings();
        GCHandle supportedHandle = default;
        bool supportedPinned = false;
        try
        {
            ScalKey MakeKey(CalibrationKey key)
            {
                (IntPtr ptr, uint len) = pinned.Get(key.CameraId);
                return new ScalKey
                {
                    CameraPtr = ptr,
                    CameraLen = len,
                    Objective = key.ObjectiveMagnification,
                    Width = (uint)key.Width,
                    Height = (uint)key.Height,
                    FrontLens = key.FrontLensMagnification,
                    CMount = key.CMountMagnification ?? 0.0,
                    HasCMount = key.CMountMagnification.HasValue ? 1u : 0u,
                };
            }

            var nativeRecords = new ScalValidateRecord[catalog.Length];
            for (int i = 0; i < catalog.Length; i++)
            {
                CalibrationRecord record = catalog[i];
                nativeRecords[i] = new ScalValidateRecord
                {
                    Key = MakeKey(record.Key),
                    ReferenceKey = record.ReferenceKey is { } rk ? MakeKey(rk) : default,
                    ScaleX = record.MicrometersPerPixelX,
                    ScaleY = record.MicrometersPerPixelY,
                    CalibratedAtUnix = record.CalibratedAt.ToUnixTimeSeconds(),
                    Source = (uint)record.Source,
                    HasReferenceKey = record.ReferenceKey is null ? 0u : 1u,
                };
            }

            ScalResolution[] supported = opticalSystem.SupportedResolutions
                .Select(r => new ScalResolution { Width = (uint)r.Width, Height = (uint)r.Height })
                .ToArray();
            supportedHandle = GCHandle.Alloc(supported, GCHandleType.Pinned);
            supportedPinned = true;

            (IntPtr cameraPtr, uint cameraLen) = pinned.Get(opticalSystem.CameraId);
            var query = new ScalValidateQuery
            {
                CameraPtr = cameraPtr,
                CameraLen = cameraLen,
                Objective = opticalSystem.ObjectiveMagnification,
                FrontLens = opticalSystem.FrontLensMagnification,
                CMount = opticalSystem.CMountMagnification ?? 0.0,
                HasCMount = opticalSystem.CMountMagnification.HasValue ? 1u : 0u,
                CurrentWidth = (uint)currentResolution.Width,
                CurrentHeight = (uint)currentResolution.Height,
                SupportedPtr = supportedHandle.AddrOfPinnedObject(),
                SupportedCount = (uint)supported.Length,
                HasReferenceKey = referenceKey is null ? 0u : 1u,
                ReferenceKey = referenceKey is { } wanted ? MakeKey(wanted) : default,
                NowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            };

            var parms = RustCalibrationSettings.Current.ToNativeValidate();
            var nativeResult = new ScalValidateResult();
            byte[] cameraBuf = new byte[1024];
            byte[] refCameraBuf = new byte[1024];
            uint cameraWritten = 0;
            uint refWritten = 0;
            int code = NativeCalibrator.scal_validate(
                nativeRecords,
                (uint)nativeRecords.Length,
                ref query,
                ref parms,
                ref nativeResult,
                cameraBuf,
                (uint)cameraBuf.Length,
                ref cameraWritten,
                refCameraBuf,
                (uint)refCameraBuf.Length,
                ref refWritten);
            if (code != 0)
            {
                LastError = $"scal_validate failed with code {code}: {NativeCalibrator.LastError()}";
                return false;
            }

            var status = (CalibrationValidityStatus)nativeResult.Status;
            if (nativeResult.HasRecord == 0)
            {
                result = new CalibrationValidationResult(status, null);
                return true;
            }

            static CalibrationKey BuildKey(
                string camera, double objective, double frontLens, double cmount,
                uint hasCMount, uint width, uint height) =>
                new(camera, objective, (int)width, (int)height, frontLens,
                    hasCMount != 0 ? cmount : null);

            CalibrationRecord? MostRecentMatching(CalibrationKey wanted) =>
                catalog.Where(r => r.Key.Equals(wanted))
                    .OrderByDescending(r => r.CalibratedAt)
                    .FirstOrDefault();

            CalibrationKey recordKey = BuildKey(
                Decode(cameraBuf, cameraWritten),
                nativeResult.KeyObjective,
                nativeResult.KeyFrontLens,
                nativeResult.KeyCMount,
                nativeResult.KeyHasCMount,
                nativeResult.KeyWidth,
                nativeResult.KeyHeight);
            CalibrationRecord? stored = MostRecentMatching(recordKey);

            if (status == CalibrationValidityStatus.Valid && stored is not null)
            {
                result = new CalibrationValidationResult(status, stored)
                {
                    ReferenceKey = stored.ReferenceKey,
                };
                return true;
            }

            if (status == CalibrationValidityStatus.CalculatedFromReference)
            {
                if (stored is { Source: CalibrationSource.CalculatedFromReference })
                {
                    result = new CalibrationValidationResult(status, stored)
                    {
                        ReferenceKey = stored.ReferenceKey,
                    };
                    return true;
                }

                if (nativeResult.HasReferenceKey == 0)
                {
                    LastError = "scal_validate returned an extrapolated record without a reference key.";
                    return false;
                }

                CalibrationKey referenceKeyWanted = BuildKey(
                    Decode(refCameraBuf, refWritten),
                    nativeResult.RefObjective,
                    nativeResult.RefFrontLens,
                    nativeResult.RefCMount,
                    nativeResult.RefHasCMount,
                    nativeResult.RefWidth,
                    nativeResult.RefHeight);
                CalibrationRecord? reference = MostRecentMatching(referenceKeyWanted);
                if (reference is null)
                {
                    LastError = "scal_validate reference record is not in the catalog.";
                    return false;
                }

                var extrapolated = new CalibrationRecord(
                    opticalSystem.CreateKey(currentResolution),
                    nativeResult.ScaleX,
                    nativeResult.ScaleY,
                    reference.CalibratedAt,
                    CalibrationSource.CalculatedFromReference,
                    reference.Key);
                result = new CalibrationValidationResult(status, extrapolated)
                {
                    ReferenceKey = reference.Key,
                };
                return true;
            }

            LastError = $"scal_validate returned unexpected status {nativeResult.Status} with a record.";
            return false;
        }
        catch (Exception ex)
        {
            LastError = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
        finally
        {
            if (supportedPinned)
                supportedHandle.Free();
        }
    }

    private static string Decode(byte[] buffer, uint written) =>
        Encoding.UTF8.GetString(buffer, 0, (int)Math.Min(written, (uint)buffer.Length));

    private sealed class PinnedStrings : IDisposable
    {
        private readonly Dictionary<string, (IntPtr Ptr, uint Len)> _cache = new();
        private readonly List<GCHandle> _handles = [];

        public (IntPtr Ptr, uint Len) Get(string value)
        {
            if (_cache.TryGetValue(value, out (IntPtr Ptr, uint Len) cached))
                return cached;
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            _handles.Add(handle);
            var entry = (handle.AddrOfPinnedObject(), (uint)bytes.Length);
            _cache[value] = entry;
            return entry;
        }

        public void Dispose()
        {
            foreach (GCHandle handle in _handles)
                handle.Free();
            _handles.Clear();
        }
    }
}
