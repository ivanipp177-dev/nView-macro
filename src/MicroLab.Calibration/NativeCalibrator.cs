using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroLab.Calibration;

/// <summary>
/// Probing loader and P/Invoke declarations for the Rust calibration
/// DLL (`shine_calibrator_rust`, sibling repository
/// ShineCalibratorRust, see its docs/NATIVE_DLL.md). The loader
/// probes the executable/assembly directory first, then walks up
/// looking for a locally built DLL — mirroring the EDF loader in
/// ShineStacker.Sharp. Every native failure is reported through
/// availability flags so callers can fall back to the C# code.
/// </summary>
internal static class NativeCalibrator
{
    public const string DllName = "shine_calibrator_rust";

    private static readonly string? _loadError;
    private static readonly uint _version;
    private static readonly bool _loaded;

    static NativeCalibrator()
    {
        foreach (string candidate in CandidatePaths())
        {
            if (!File.Exists(candidate))
                continue;
            try
            {
                NativeLibrary.Load(candidate);
                _loaded = true;
                break;
            }
            catch (Exception ex)
            {
                _loadError ??= ex.Message;
            }
        }

        if (_loaded)
        {
            try
            {
                _version = scal_version();
            }
            catch (Exception ex)
            {
                _loadError ??= ex.Message;
            }
        }
    }

    public static bool AnalyzeAvailable => _loaded && _version >= 0x0001_00;

    public static bool ValidateAvailable => _loaded && _version >= 0x0002_00;

    public static uint Version => _version;

    public static string? LoadError => _loadError;

    public static IEnumerable<string> CandidatePaths()
    {
        string[] fileNames = { "shine_calibrator_rust.dll", "libshine_calibrator_rust.so" };
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var baseDirs = new List<string>();

        void AddDir(string? dir)
        {
            if (!string.IsNullOrEmpty(dir))
                baseDirs.Add(dir);
        }

        string[] AddWithAllNames(string dir)
        {
            var paths = new List<string>();
            foreach (string name in fileNames)
            {
                string path = Path.Combine(dir, name);
                if (seen.Add(path))
                    paths.Add(path);
            }
            return paths.ToArray();
        }

        AddDir(AppContext.BaseDirectory);
        string? assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        AddDir(assemblyDir);

        var dirInfo = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dirInfo != null; i++)
        {
            AddDir(dirInfo.FullName);
            dirInfo = dirInfo.Parent;
        }

        foreach (string dir in baseDirs)
        {
            foreach (string path in AddWithAllNames(dir))
                yield return path;
            foreach (string path in AddWithAllNames(Path.Combine(dir, "target", "release")))
                yield return path;
            foreach (string path in AddWithAllNames(Path.Combine(dir, "target", "debug")))
                yield return path;
            // Sibling Rust repository next to this repo (dev machines).
            foreach (string path in AddWithAllNames(Path.Combine(
                         dir, "..", "ShineCalibratorRust", "target", "release")))
                yield return path;
            foreach (string path in AddWithAllNames(Path.Combine(
                         dir, "..", "ShineCalibratorRust", "target", "debug")))
                yield return path;
        }
    }

    public static string LastError()
    {
        try
        {
            byte[] buf = new byte[512];
            uint n = scal_last_error_message(buf, (uint)buf.Length);
            int len = (int)Math.Min(n, (uint)buf.Length);
            return Encoding.UTF8.GetString(buf, 0, len).Trim('\0');
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "scal_version")]
    public static extern uint scal_version();

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "scal_analyze")]
    public static extern int scal_analyze(
        byte[] gray,
        uint bytesLen,
        uint width,
        uint height,
        uint stride,
        ref ScalParams parms,
        ref ScalResult result,
        double[] marksXy,
        uint marksCapacityPairs,
        ref uint marksWritten);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "scal_validate")]
    public static extern int scal_validate(
        ScalValidateRecord[] records,
        uint recordCount,
        ref ScalValidateQuery query,
        ref ScalValidateParams parms,
        ref ScalValidateResult result,
        byte[] cameraBuf,
        uint cameraCapacity,
        ref uint cameraWritten,
        byte[] refCameraBuf,
        uint refCameraCapacity,
        ref uint refCameraWritten);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "scal_last_error_message")]
    public static extern uint scal_last_error_message(byte[] buf, uint len);
}

/// Layout must match src/params.rs in the Rust crate (repr(C), 0 = default).
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalParams
{
    public double DivisionUm;
    public uint MarksPolarity;
    public uint SpanMethod;
    public uint MinMarks;
    public uint MinIntervals;
    public uint MaxGapMultiple;
    public double GapTolerance;
    public double ExpectedPitchMinPx;
    public double ExpectedPitchMaxPx;
    public double ExpectedScaleUmPerPx;
    public double ExpectedScaleTolerancePct;
    public double AngleToleranceDeg;
    public double MinCoherence;
    public uint MaxBlurPasses;
    public double MinTickAspect;
    public double MinTickLengthFrac;
    public double MinTickThicknessPx;
    public double MergeTolerancePx;
    public uint RefineScans;
    public double RefineHalfContrast;
    public double MaxFitResidualPx;
    public int RoiX;
    public int RoiY;
    public int RoiW;
    public int RoiH;
    public uint Reserved0;
    public uint Reserved1;
    public uint Reserved2;
    public uint Reserved3;
}

/// Layout must match src/ffi.rs ScalResult (repr(C)).
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalResult
{
    public uint DetectedMarks;
    public uint Intervals;
    public double DistancePx;
    public double MicrometersPerPixel;
    public double AngleDegrees;
    public double PitchPx;
    public double RmsResidualPx;
    public double GapCv;
    public double Coherence;
    public uint BlurPassUsed;
    public uint QualityFlags;
    public uint Reserved;
}

/// Layout must match src/ffi.rs ScalKey (repr(C)). Camera id is a
/// borrowed pointer+length pair, valid only for the call duration.
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalKey
{
    public IntPtr CameraPtr;
    public uint CameraLen;
    public double Objective;
    public uint Width;
    public uint Height;
    public double FrontLens;
    public double CMount;
    public uint HasCMount;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalResolution
{
    public uint Width;
    public uint Height;
}

/// Layout must match src/ffi.rs ScalValidateRecord (repr(C)).
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalValidateRecord
{
    public ScalKey Key;
    public ScalKey ReferenceKey;
    public double ScaleX;
    public double ScaleY;
    public long CalibratedAtUnix;
    public uint Source;
    public uint HasReferenceKey;
    public uint Reserved;
}

/// Layout must match src/ffi.rs ScalValidateQuery (repr(C)).
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalValidateQuery
{
    public IntPtr CameraPtr;
    public uint CameraLen;
    public double Objective;
    public double FrontLens;
    public double CMount;
    public uint HasCMount;
    public uint CurrentWidth;
    public uint CurrentHeight;
    public IntPtr SupportedPtr;
    public uint SupportedCount;
    public uint HasReferenceKey;
    public ScalKey ReferenceKey;
    public long NowUnix;
    public uint Reserved;
}

/// Layout must match src/params.rs ScalValidateParams (repr(C), 0 = default).
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalValidateParams
{
    public double AspectTolerance;
    public double MaxZoomRatio;
    public double MaxResolutionRatio;
    public long MaxRecordAgeDays;
    public int MagnificationRoundingDecimals;
    public uint AllowCropExtrapolation;
    public uint Reserved0;
    public uint Reserved1;
}

/// Layout must match src/ffi.rs ScalValidateResult (repr(C)).
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct ScalValidateResult
{
    public uint Status;
    public uint IsValid;
    public uint IsExact;
    public uint Stale;
    public uint HasRecord;
    public uint HasReferenceKey;
    public uint Source;
    public uint KeyHasCMount;
    public double ScaleX;
    public double ScaleY;
    public double KeyObjective;
    public double KeyFrontLens;
    public double KeyCMount;
    public double RefObjective;
    public double RefFrontLens;
    public double RefCMount;
    public double ZoomFactor;
    public double LensFactor;
    public double CMountFactor;
    public double ScaleFactorX;
    public double ScaleFactorY;
    public long CalibratedAtUnix;
    public uint KeyWidth;
    public uint KeyHeight;
    public uint RefWidth;
    public uint RefHeight;
    public uint RefHasCMount;
    public uint Reserved0;
    public uint Reserved1;
    public uint Reserved2;
}
