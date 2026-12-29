using System.Runtime.InteropServices;

namespace ShineStacker.Sharp;

/// <summary>
/// P/Invoke declarations for the native Rust stacking library
/// (shine_stacker_rust.dll, C ABI — see the ShineStackerRust repo,
/// docs/NATIVE_DLL.md). The loader probes for the DLL next to the
/// executable first, then in ShineStackerRust/target/release walking
/// up from the executable directory (covers sibling-checkout layouts
/// where the app was built before the DLL).
/// </summary>
internal static class NativeRust
{
    public const string Dll = "shine_stacker_rust";

    /// SsrParams.Flags: bit0 = align before fusion.
    public const uint FlagAlign = 1;
    /// SsrParams.Flags: bit1 = depth-map fusion instead of pyramid halo.
    public const uint FlagDepthMap = 2;
    /// SsrParams.Flags: bit2 = tiled fusion for large frames.
    public const uint FlagTiled = 4;

    private static readonly bool _loaded;
    private static readonly string? _loadError;

    static NativeRust()
    {
        foreach (string candidate in CandidatePaths())
        {
            if (!File.Exists(candidate))
                continue;
            try
            {
                NativeLibrary.Load(candidate);
                _loaded = true;
            }
            catch (Exception ex)
            {
                _loadError = ex.Message;
            }
            break;
        }
    }

    public static bool IsAvailable => _loaded;

    public static void EnsureAvailable()
    {
        if (_loaded)
            return;
        string searched = string.Join("; ", CandidatePaths().Take(4));
        string hint = _loadError is { } error
            ? $"Found a DLL but loading failed: {error}"
            : "The DLL was not found. Build the Rust library (cargo build --release " +
              "in the ShineStackerRust repo) and copy shine_stacker_rust.dll next " +
              "to the executable, or install the Microsoft Visual C++ " +
              "Redistributable 2015-2022 (x64).";
        throw new InvalidOperationException(
            $"Native stacking library is not available. Searched: {searched}. {hint}");
    }

    public static IEnumerable<string> CandidatePaths()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "shine_stacker_rust.dll");
        string? assemblyDir = Path.GetDirectoryName(typeof(NativeRust).Assembly.Location);
        if (!string.IsNullOrEmpty(assemblyDir) &&
            !string.Equals(assemblyDir, AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
            yield return Path.Combine(assemblyDir!, "shine_stacker_rust.dll");
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir != null; i++)
        {
            yield return Path.Combine(dir.FullName, "target", "release", "shine_stacker_rust.dll");
            dir = dir.Parent;
        }
    }

    public static string LastError()
    {
        byte[] buf = new byte[512];
        uint n = ssr_last_error_message(buf, (uint)buf.Length);
        int len = (int)Math.Min(n, (uint)buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, len).Trim('\0');
    }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "ssr_version")]
    public static extern uint ssr_version();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "ssr_stack_ex")]
    public static extern int ssr_stack_ex(
        [In] SsrFrameDesc[] frames,
        uint frameCount,
        ref SsrParams parms,
        byte[] outPixels,
        uint outCapacity,
        ref SsrStats stats,
        SsrProgressCb? progress,
        IntPtr user,
        IntPtr cancelFlag,
        double[] displacements,
        uint displacementsCapacity,
        ref uint displacementsWritten);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "ssr_last_error_message")]
    public static extern uint ssr_last_error_message(byte[] buf, uint len);
}

[StructLayout(LayoutKind.Sequential)]
internal struct SsrFrameDesc
{
    public IntPtr Data;
    public uint Width;
    public uint Height;
    public uint Stride;
    public uint Format; // 0=Gray8 1=Bgr24 2=Bgr32 3=Rgb24 (native ABI)
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct SsrParams
{
    public uint MinSize;
    public float GenKernel;
    public uint MaxFeatures;
    public uint MinGoodMatches;
    public double RansacThreshold;
    public ulong RansacSeed;
    public uint Flags;

    public static SsrParams Default => new()
    {
        MinSize = 32,
        GenKernel = 0.4f,
        MaxFeatures = 500,
        MinGoodMatches = 20,
        RansacThreshold = 3.0,
        RansacSeed = 12345,
        Flags = NativeRust.FlagAlign,
    };
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct SsrStats
{
    public uint FrameCount;
    public uint FramesUsed;
    public uint ReferenceIndex;
    public uint Reserved;
    public ulong AlignMs;
    public ulong FusionMs;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SsrProgress
{
    public uint Phase; // 0=Aligning 1=BuildingPyramids 2=FusingBase 3=FusingLevels 4=Collapsing
    public uint Current;
    public uint Total;
    public uint Percent;
}

internal delegate void SsrProgressCb(IntPtr user, ref SsrProgress progress);
