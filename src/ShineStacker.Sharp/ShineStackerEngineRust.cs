using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ShineStacker.Sharp;

/// <summary>
/// Native Rust backend for <see cref="ShineStackerEngine"/>: same public
/// contract (frames in, <see cref="ShineStackerResult"/> out, progress and
/// cancellation semantics), but alignment and pyramid halo fusion run in
/// shine_stacker_rust.dll over the caller's pinned frame buffers — no
/// per-frame copies and no OpenCV dependency on this path. Requires
/// native DLL version 0.5.0 or newer (ssr_stack_ex displacements).
/// </summary>
public static class ShineStackerEngineRust
{
    public const string EngineName = "Shine Stacker Rust: rigid + pyramid halo (native DLL)";

    // ssr_version() >= 0x000500 is required for ssr_stack_ex.
    private const uint MinimumNativeVersion = 0x000500;

    // Native ABI pixel format codes (see NativeRust / NATIVE_DLL.md).
    private const uint FormatGray8 = 0;
    private const uint FormatBgr24 = 1;
    private const uint FormatBgr32 = 2;

    private const int SsrOk = 0;
    private const int SsrInvalidArg = 1;
    private const int SsrDimensionMismatch = 2;
    private const int SsrTooFewFrames = 3;
    private const int SsrNoFrameAligned = 4;
    private const int SsrCancelled = 5;

    public static Task<ShineStackerResult> StackAsync(
        IReadOnlyList<ShineFrame> frames,
        IProgress<ShineStackerProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frames);
        return Task.Run(() => Stack(frames, progress, cancellationToken), cancellationToken);
    }

    public static ShineStackerResult Stack(
        IReadOnlyList<ShineFrame> frames,
        IProgress<ShineStackerProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count < 2)
            throw new InvalidOperationException("Shine Stacker requires at least two EDF frames.");
        ShineFrame first = frames[0];
        for (int index = 1; index < frames.Count; index++)
        {
            if (frames[index].Width != first.Width || frames[index].Height != first.Height)
                throw new InvalidOperationException("All EDF frames must have the same size.");
        }

        long outBytesLong = (long)first.Width * first.Height * 3;
        if (outBytesLong > int.MaxValue)
            throw new InvalidOperationException("Frame is too large for the native stacking buffer.");

        NativeRust.EnsureAvailable();
        uint nativeVersion = NativeRust.ssr_version();
        if (nativeVersion < MinimumNativeVersion)
            throw new InvalidOperationException(
                $"shine_stacker_rust.dll is too old for the Rust backend: found version " +
                $"{(nativeVersion >> 16) & 0xFF}.{(nativeVersion >> 8) & 0xFF}.{nativeVersion & 0xFF}, " +
                "version 0.5.0 or newer is required. Rebuild the ShineStackerRust repo " +
                "(cargo build --release) and update the DLL next to the executable.");

        Report(progress, 2, "Preparing frames", "Preparing frames for native stacking", 0, frames.Count);

        var pins = new List<GCHandle>(frames.Count);
        byte[] cancelBytes = new byte[1];
        GCHandle cancelPin = GCHandle.Alloc(cancelBytes, GCHandleType.Pinned);
        CancellationTokenRegistration registration = default;
        try
        {
            registration = cancellationToken.Register(
                () => Interlocked.Exchange(ref cancelBytes[0], (byte)1));

            var descs = new SsrFrameDesc[frames.Count];
            for (int i = 0; i < frames.Count; i++)
            {
                GCHandle pin = GCHandle.Alloc(frames[i].Pixels, GCHandleType.Pinned);
                pins.Add(pin);
                descs[i] = new SsrFrameDesc
                {
                    Data = pin.AddrOfPinnedObject(),
                    Width = (uint)frames[i].Width,
                    Height = (uint)frames[i].Height,
                    Stride = (uint)frames[i].Stride,
                    Format = FormatCode(frames[i].Format),
                };
            }

            void OnNativeProgress(IntPtr user, ref SsrProgress nativeProgress)
            {
                // Map native phases onto the same percent bands the C#
                // engine reports: alignment 8-35, fusion 35-96.
                (int percent, string message) = nativeProgress.Phase switch
                {
                    0 => (Percent((int)nativeProgress.Percent, 8, 35),
                        $"Alignment: {nativeProgress.Current}/{nativeProgress.Total}"),
                    1 => (Percent((int)nativeProgress.Percent, 35, 50),
                        $"Pyramid fusion: {nativeProgress.Current}/{nativeProgress.Total}"),
                    2 => (Percent((int)nativeProgress.Percent, 50, 62),
                        $"Pyramid fusion: {nativeProgress.Current}/{nativeProgress.Total}"),
                    3 => (Percent((int)nativeProgress.Percent, 62, 90),
                        $"Pyramid fusion: {nativeProgress.Current}/{nativeProgress.Total}"),
                    4 => (Percent((int)nativeProgress.Percent, 90, 96),
                        $"Pyramid fusion: {nativeProgress.Current}/{nativeProgress.Total}"),
                    _ => (Percent((int)nativeProgress.Percent, 35, 96),
                        $"Pyramid fusion: {nativeProgress.Current}/{nativeProgress.Total}"),
                };
                string phase = nativeProgress.Phase == 0 ? "Alignment" : "Pyramid fusion";
                Report(progress, percent, phase, message,
                    (int)nativeProgress.Current, (int)nativeProgress.Total);
            }

            SsrProgressCb progressCb = OnNativeProgress;
            var parms = SsrParams.Default;
            var outPixels = new byte[(int)outBytesLong];
            var stats = new SsrStats();
            var displacements = new double[checked(frames.Count * 2)];
            uint displacementsWritten = 0;

            int code = NativeRust.ssr_stack_ex(
                descs,
                (uint)frames.Count,
                ref parms,
                outPixels,
                (uint)outPixels.Length,
                ref stats,
                progressCb,
                IntPtr.Zero,
                cancelPin.AddrOfPinnedObject(),
                displacements,
                (uint)displacements.Length,
                ref displacementsWritten);
            if (code != SsrOk)
                throw ExceptionForCode(code, cancellationToken);

            var resultDisplacements = new List<ShineFrameDisplacement>(frames.Count);
            for (int i = 0; i < frames.Count; i++)
            {
                double x = displacements[2 * i];
                double y = displacements[2 * i + 1];
                if (!double.IsNaN(x) && !double.IsNaN(y))
                    resultDisplacements.Add(new ShineFrameDisplacement(i, x, y));
            }

            Report(progress, 100, "Done", "Shine Stacker result is ready", 1, 1);
            return new ShineStackerResult
            {
                Width = first.Width,
                Height = first.Height,
                Stride = first.Width * 3,
                Pixels = outPixels,
                FrameCount = frames.Count,
                FramesUsed = (int)stats.FramesUsed,
                ReferenceFrameIndex = (int)stats.ReferenceIndex,
                Displacements = resultDisplacements,
                EngineName = EngineName,
                StageTimings = new[]
                {
                    new ShineStageTiming("Alignment — rigid (Rust DLL)", stats.AlignMs),
                    new ShineStageTiming("Pyramid fusion — halo reduction (Rust DLL)", stats.FusionMs),
                },
            };
        }
        finally
        {
            registration.Dispose();
            if (cancelPin.IsAllocated)
                cancelPin.Free();
            for (int i = pins.Count - 1; i >= 0; i--)
            {
                if (pins[i].IsAllocated)
                    pins[i].Free();
            }
        }
    }

    private static uint FormatCode(ShinePixelFormat format) => format switch
    {
        ShinePixelFormat.Gray8 => FormatGray8,
        ShinePixelFormat.Bgr24 => FormatBgr24,
        ShinePixelFormat.Bgr32 => FormatBgr32,
        _ => throw new InvalidOperationException($"Unsupported frame format {format}."),
    };

    private static Exception ExceptionForCode(int code, CancellationToken cancellationToken) => code switch
    {
        SsrCancelled => new OperationCanceledException(cancellationToken),
        SsrTooFewFrames => new InvalidOperationException("Shine Stacker requires at least two EDF frames."),
        SsrNoFrameAligned => new InvalidOperationException("No frame could be aligned."),
        SsrDimensionMismatch => new InvalidOperationException("All EDF frames must have the same size."),
        _ => new InvalidOperationException($"Native stacking failed (code {code}): {NativeRust.LastError()}"),
    };

    private static int Percent(int percent, int from, int to) =>
        from + (int)Math.Round((to - from) * (Math.Clamp(percent, 0, 100) / 100.0));

    private static void Report(IProgress<ShineStackerProgress>? progress, int percent, string phase,
        string message, int completed, int total)
    {
        progress?.Report(new ShineStackerProgress(Math.Clamp(percent, 0, 100), phase, message, completed, total));
    }
}
