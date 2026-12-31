using MicroLab.Recording;

namespace MicroLab.Tests;

public sealed class FrameSequenceVideoTests
{
    [Fact]
    public void ComputeTargetSize_DoesNotUpscale()
    {
        var (w, h) = FrameSequenceVideoWriter.ComputeTargetSize(800, 600);
        Assert.Equal(800, w);
        Assert.Equal(600, h);
    }

    [Fact]
    public void ComputeTargetSize_CapsHeightAt1080()
    {
        // 4000x3000: масштаб ограничен высотой (1080/3000 = 0.36 против 1920/4000 = 0.48)
        var (w, h) = FrameSequenceVideoWriter.ComputeTargetSize(4000, 3000);
        Assert.Equal(1440, w);
        Assert.Equal(1080, h);
    }

    [Fact]
    public void ComputeTargetSize_CapsWidthAt1920()
    {
        // 8000x1000: масштаб ограничен шириной (1920/8000 = 0.24)
        var (w, h) = FrameSequenceVideoWriter.ComputeTargetSize(8000, 1000);
        Assert.Equal(1920, w);
        Assert.Equal(240, h);
    }

    [Fact]
    public void ComputeTargetSize_RoundsDownToEven()
    {
        var (w, h) = FrameSequenceVideoWriter.ComputeTargetSize(801, 601);
        Assert.Equal(800, w);
        Assert.Equal(600, h);
    }

    [Fact]
    public void ComputeTargetSize_RespectsCustomCaps()
    {
        var (w, h) = FrameSequenceVideoWriter.ComputeTargetSize(4000, 3000, 1280, 720);
        Assert.Equal(960, w);
        Assert.Equal(720, h);
    }

    [Fact]
    public void ClampFps_ClampsTo4To20AndSnapsToInteger()
    {
        Assert.Equal(4.0, FrameSequenceVideoWriter.ClampFps(0));
        Assert.Equal(4.0, FrameSequenceVideoWriter.ClampFps(3.4));
        Assert.Equal(8.0, FrameSequenceVideoWriter.ClampFps(7.6));
        Assert.Equal(20.0, FrameSequenceVideoWriter.ClampFps(100));
        Assert.Equal(FrameSequenceVideoWriter.DefaultFps, FrameSequenceVideoWriter.ClampFps(double.NaN));
        Assert.Equal(FrameSequenceVideoWriter.DefaultFps, FrameSequenceVideoWriter.ClampFps(double.PositiveInfinity));
    }

    [Fact]
    public void ComputeTargetSize_RejectsNonPositiveInput()
    {
        Assert.ThrowsAny<Exception>(() => FrameSequenceVideoWriter.ComputeTargetSize(0, 100));
    }
}
