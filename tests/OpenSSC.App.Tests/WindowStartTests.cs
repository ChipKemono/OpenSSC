using Avalonia;
using OpenSSC.Services;

namespace OpenSSC.AppTests;

/// <summary>The arithmetic of where and how large the main window opens.</summary>
public class WindowStartTests
{
    private static readonly Size Usual = new(1120, 800);
    private static readonly Size Minimum = new(820, 540);

    /// <summary>1920 × 1080 at 100%, with the taskbar at the bottom.</summary>
    private static readonly ScreenArea Main = new(new PixelRect(0, 0, 1920, 1032), 1);

    /// <summary>A 4K screen at 200% to the left of it, so its positions are negative.</summary>
    private static readonly ScreenArea Left = new(new PixelRect(-3840, -400, 3840, 2064), 2);

    [Theory]
    [InlineData(1920, 1032, 1.0, 1120, 800, 820, 540)]
    [InlineData(1920, 1008, 1.5, 1120, 672, 820, 540)]
    [InlineData(1920, 984, 2.0, 960, 492, 820, 492)]
    [InlineData(1366, 720, 1.0, 1120, 720, 820, 540)]
    [InlineData(1400, 700, 1.75, 800, 400, 800, 400)]
    public void The_first_time_it_is_in_the_middle_and_fits_on_the_screen(
        int width, int height, double scaling, double w, double h, double minW, double minH)
    {
        var screen = new ScreenArea(new PixelRect(100, 50, width, height), scaling);

        var start = WindowStart.For(null, [Main, screen], screen, Usual, Minimum);

        Assert.Equal(new Size(w, h), start.Size);
        Assert.Equal(new Size(minW, minH), start.Minimum);
        Assert.False(start.Maximised);
        Assert.Equal(100 + (width - w * scaling) / 2, start.Position.X, tolerance: 1);
        Assert.Equal(50 + (height - h * scaling) / 2, start.Position.Y, tolerance: 1);
    }

    [Theory]
    [InlineData(300, 200, 1000, 700)]
    [InlineData(-3000, -350, 1300, 900)]  // on the left screen, 2600 pixels wide
    [InlineData(-7, 0, 967, 1039)]        // snapped to the left half: the invisible borders stick out
    [InlineData(1500, 400, 1000, 700)]    // partly off the right edge, where the user put it
    [InlineData(300, 990, 1000, 700)]     // only the title bar is on the screen
    public void It_opens_where_it_was(int x, int y, double width, double height)
    {
        var last = new WindowPlacement(x, y, width, height, Maximised: false);

        var start = WindowStart.For(last, [Main, Left], Main, Usual, Minimum);

        Assert.Equal(new WindowStart(new Size(width, height), Minimum, new PixelPoint(x, y), false), start);
    }

    [Theory]
    [InlineData(-3000, -350)]              // its screen was unplugged
    [InlineData(1800, 200)]                // too little of it to take hold of
    [InlineData(300, 1020)]
    [InlineData(300, -300)]                // the title bar is above the screen
    [InlineData(int.MaxValue, int.MinValue)]
    public void It_opens_in_the_middle_when_its_place_is_not_on_a_screen(int x, int y)
    {
        var last = new WindowPlacement(x, y, 1000, 700, Maximised: true);

        var start = WindowStart.For(last, [Main], Main, Usual, Minimum);

        Assert.Equal(new WindowStart(new Size(1000, 700), Minimum, new PixelPoint(460, 166), Maximised: true), start);
    }

    [Fact]
    public void It_gets_smaller_when_its_screen_now_has_less_room()
    {
        var last = new WindowPlacement(200, 100, 1600, 900, Maximised: false);
        var now = Main with { Scaling = 2 };

        var start = WindowStart.For(last, [now], now, Usual, Minimum);

        Assert.Equal(new WindowStart(new Size(960, 516), new Size(820, 516), new PixelPoint(0, 0), false), start);
    }

    /// <summary>It can be lower than the usual minimum there, and must not move every time it opens.</summary>
    [Fact]
    public void It_stays_in_place_on_a_screen_smaller_than_the_usual_minimum()
    {
        var small = new ScreenArea(new PixelRect(0, 0, 1920, 984), 2);
        var last = new WindowPlacement(40, 0, 900, 492, Maximised: false);

        var start = WindowStart.For(last, [small], small, Usual, Minimum);

        Assert.Equal(new WindowStart(new Size(900, 492), new Size(820, 492), new PixelPoint(40, 0), false), start);
    }

    [Theory]
    [InlineData(-600, false)] // 400 of its 1000 pixels are on the main screen
    [InlineData(-300, true)]
    public void Between_two_screens_it_belongs_to_the_one_with_most_of_it(int x, bool onMain)
    {
        // The left screen has room for 900 × 500 only.
        var left = new ScreenArea(new PixelRect(-1800, 0, 1800, 1000), 2);
        var last = new WindowPlacement(x, 100, onMain ? 1000 : 500, 700, Maximised: false);

        var start = WindowStart.For(last, [left, Main], Main, Usual, Minimum);

        Assert.Equal(onMain ? Minimum : new Size(820, 500), start.Minimum);
    }

    [Theory]
    [InlineData(0, 0, 820, 540)]
    [InlineData(-5, -5, 820, 540)]
    [InlineData(1e300, 1e300, 1920, 1032)]
    public void Impossible_sizes_from_a_changed_file_do_no_harm(double width, double height, double w, double h)
    {
        var start = WindowStart.For(new WindowPlacement(0, 0, width, height, false), [Main], Main, Usual, Minimum);
        Assert.Equal(new Size(w, h), start.Size);
    }
}
