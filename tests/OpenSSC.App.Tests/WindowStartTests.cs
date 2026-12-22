using Avalonia;
using OpenSSC.Services;

namespace OpenSSC.AppTests;

/// <summary>The arithmetic of where and how large the main window opens.</summary>
public class WindowStartTests
{
    private static readonly Size Usual = new(1120, 800);
    private static readonly Size Minimum = new(820, 540);

    [Theory]
    [InlineData(1920, 1032, 1.0, 1120, 800, 820, 540)]
    [InlineData(1920, 1008, 1.5, 1120, 672, 820, 540)]
    [InlineData(1920, 984, 2.0, 960, 492, 820, 492)]
    [InlineData(1366, 720, 1.0, 1120, 720, 820, 540)]
    [InlineData(1280, 752, 1.75, 731, 429, 731, 429)]
    public void Fits_on_the_screen(int width, int height, double scaling, double w, double h, double minW, double minH)
    {
        var start = WindowStart.For(new ScreenArea(new PixelRect(0, 0, width, height), scaling), Usual, Minimum);

        Assert.Equal(new Size(w, h), start.Size);
        Assert.Equal(new Size(minW, minH), start.Minimum);
        Assert.True(start.Size.Height * scaling <= height);
    }
}
