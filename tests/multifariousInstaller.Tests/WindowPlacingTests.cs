using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Where the application's windows go on monitors with different scaling (TDD 8.1): the arithmetic, which has no
/// window in it.  The monitors are a large one at 225 % as the main monitor, one at 100 % above and to its right, and
/// a laptop's screen.
/// </summary>
public class WindowPlacingTests
{
    private static readonly MonitorPlace Main = new(new PixelRect(0, 0, 3840, 2052), 2.25);
    private static readonly MonitorPlace Upper = new(new PixelRect(2560, -1080, 1920, 1040), 1.0);
    private static readonly MonitorPlace Laptop = new(new PixelRect(0, 0, 1920, 1032), 1.5);

    // A saved place

    [Fact]
    public void APlaceOnItsMonitor_AtTheSameScaling_ComesBackAsItWas()
    {
        var saved = new PixelRect(300, 100, 2655, 1845);

        Assert.Equal(saved, WindowPlacing.Restore(saved, 2.25, [Main, Upper]));
    }

    [Fact]
    public void APlaceOnTheOtherMonitor_ComesBackOnThatMonitor_WhateverTheMainOnesScaling()
    {
        var saved = new PixelRect(2700, -900, 1200, 800);

        Assert.Equal(saved, WindowPlacing.Restore(saved, 1.0, [Main, Upper]));
        Assert.Equal(saved, WindowPlacing.Restore(saved, 1.0, [Upper, Main]));
    }

    [Fact]
    public void AMonitorWhoseScalingChanged_KeepsTheWindowsSizeInScaledUnits()
    {
        // 1000 by 700 at 100 % is 1500 by 1050 at 150 %, which is taller than the screen: it is moved up and cut to it.
        var placed = WindowPlacing.Restore(new PixelRect(100, 100, 1000, 700), 1.0, [Laptop]);

        Assert.Equal(new PixelRect(100, 0, 1500, 1032), placed);
    }

    [Fact]
    public void AMonitorThatHasGone_GivesTheNearest_AtItsScaling_AndInsideIt()
    {
        // 1200 by 800 at 100 % is 2700 by 1800 at 225 %.
        var placed = WindowPlacing.Restore(new PixelRect(2700, -900, 1200, 800), 1.0, [Main]);

        Assert.Equal(new PixelRect(1140, 0, 2700, 1800), placed);
    }

    [Fact]
    public void WithTheMonitorGone_TheNearestOfThoseLeftIsChosen()
    {
        var right = new MonitorPlace(new PixelRect(0, 0, 1920, 1040), 1.0);
        var left = new MonitorPlace(new PixelRect(-1920, 0, 1920, 1040), 1.0);
        var saved = new PixelRect(5000, 200, 800, 600);

        Assert.Equal(new PixelRect(1120, 200, 800, 600), WindowPlacing.Restore(saved, 1.0, [left, right]));
        Assert.Equal(new PixelRect(1120, 200, 800, 600), WindowPlacing.Restore(saved, 1.0, [right, left]));
    }

    [Fact]
    public void APlaceOverTwoMonitors_GoesToTheOneThatHoldsMostOfIt()
    {
        var first = new MonitorPlace(new PixelRect(0, 0, 1920, 1040), 1.0);
        var second = new MonitorPlace(new PixelRect(1920, 0, 1920, 1040), 1.5);

        // 220 of its 800 pixels across are on the first monitor: it is moved wholly onto the second.
        Assert.Equal(new PixelRect(1920, 100, 800, 600), WindowPlacing.Restore(new PixelRect(1700, 100, 800, 600), 1.5, [first, second]));

        // And the other way round.
        Assert.Equal(new PixelRect(1120, 100, 800, 600), WindowPlacing.Restore(new PixelRect(1400, 100, 800, 600), 1.0, [first, second]));
    }

    [Fact]
    public void AWindowLargerThanItsMonitor_IsCutToIt()
    {
        Assert.Equal(Main.Work, WindowPlacing.Restore(new PixelRect(-100, -50, 5000, 3000), 2.25, [Main, Upper]));
    }

    [Theory]
    [InlineData(0, 700, 1.0)]
    [InlineData(1000, 0, 1.0)]
    [InlineData(-1000, 700, 1.0)]
    [InlineData(1000, 700, 0.0)]
    [InlineData(1000, 700, -1.5)]
    [InlineData(1000, 700, double.NaN)]
    [InlineData(1000, 700, double.PositiveInfinity)]
    public void APlaceThatIsNotOne_IsNotRestored(int width, int height, double scale)
    {
        Assert.Null(WindowPlacing.Restore(new PixelRect(100, 100, width, height), scale, [Main]));
    }

    [Fact]
    public void WithNoMonitor_NothingIsRestored()
    {
        Assert.Null(WindowPlacing.Restore(new PixelRect(100, 100, 1000, 700), 1.0, []));
    }

    [Fact]
    public void AMonitorWithNoScaling_LeavesTheSizeAlone()
    {
        var unknown = new MonitorPlace(new PixelRect(0, 0, 1920, 1040), 0);

        Assert.Equal(new PixelRect(100, 100, 1000, 700), WindowPlacing.Restore(new PixelRect(100, 100, 1000, 700), 1.5, [unknown]));
    }

    // A window with no saved place

    [Fact]
    public void AFirstWindow_HasItsSizeAtTheMonitorsScaling_InTheMiddleOfItsArea()
    {
        // 1280 by 820 is that many pixels at 100 %, and 2880 by 1845 at 225 %.
        Assert.Equal(new PixelRect(2880, -970, 1280, 820), WindowPlacing.Centre(1280, 820, Upper));
        Assert.Equal(new PixelRect(480, 103, 2880, 1845), WindowPlacing.Centre(1280, 820, Main));
    }

    [Fact]
    public void AFirstWindow_LargerThanItsMonitor_IsCutToIt()
    {
        // 1280 by 820 at 150 % is 1920 by 1230, on a screen with 1032 pixels of height to use.
        Assert.Equal(new PixelRect(0, 0, 1920, 1032), WindowPlacing.Centre(1280, 820, Laptop));
    }

    [Fact]
    public void AFirstWindow_OnAMonitorWithNoScaling_HasItsSizeInPixels()
    {
        var unknown = new MonitorPlace(new PixelRect(100, 50, 1920, 1040), double.NaN);

        Assert.Equal(new PixelRect(420, 160, 1280, 820), WindowPlacing.Centre(1280, 820, unknown));
    }

    // A window in a working area

    [Fact]
    public void AWindowInsideTheArea_IsLeftWhereItIs()
    {
        var window = new PixelRect(2600, -1000, 900, 640);

        Assert.Equal(window, WindowPlacing.Fit(window, Upper.Work));
    }

    [Theory]
    [InlineData(2400, -1200, 2560, -1080)]
    [InlineData(4000, -300, 3580, -680)]
    [InlineData(3000, -1500, 3000, -1080)]
    [InlineData(2000, -500, 2560, -680)]
    public void AWindowOverAnEdge_IsMovedByTheLeastThatPutsItInside(int left, int top, int fittedLeft, int fittedTop)
    {
        Assert.Equal(new PixelRect(fittedLeft, fittedTop, 900, 640), WindowPlacing.Fit(new PixelRect(left, top, 900, 640), Upper.Work));
    }

    [Fact]
    public void AWindowLargerThanTheArea_IsCutOnThatSideOnly()
    {
        // A dialog at zoom 300 %: wider than the area but not taller, then taller but not wider.
        Assert.Equal(new PixelRect(2560, -1000, 1920, 700), WindowPlacing.Fit(new PixelRect(2300, -1000, 2400, 700), Upper.Work));
        Assert.Equal(new PixelRect(3000, -1080, 1260, 1040), WindowPlacing.Fit(new PixelRect(3000, -1100, 1260, 1090), Upper.Work));
    }

    // The largest a dialog may be

    [Fact]
    public void ADialogsLimit_IsTheWorkingAreaAtTheMonitorsScaling()
    {
        Assert.Equal((1920.0, 1040.0), WindowPlacing.Limit(Upper));
        Assert.Equal((1280.0, 688.0), WindowPlacing.Limit(Laptop));

        var (width, height) = WindowPlacing.Limit(Main);
        Assert.Equal(3840 / 2.25, width, 6);
        Assert.Equal(2052 / 2.25, height, 6);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void AMonitorWithNoScaling_LimitsADialogToItsPixels(double scale)
    {
        Assert.Equal((1920.0, 1040.0), WindowPlacing.Limit(new MonitorPlace(new PixelRect(0, 0, 1920, 1040), scale)));
    }
}
