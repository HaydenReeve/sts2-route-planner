using System.Linq;

using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

public sealed class MoveClockTests
{
    private const string HERE = "here";
    private const double FRAME = 0.0625;

    private readonly MoveClock clock = new();

    [Fact]
    public void MovesOnceAfterHalfASecond()
    {
        FramesUntilMove(HERE).ShouldBe(8);
        FramesUntilMove(HERE).ShouldBeNull();
        FramesUntilMove("next").ShouldBe(8);
    }

    [Fact]
    public void NeverMovesWhileThePlayerCannot()
    {
        Enumerable.Range(0, 100).ShouldAllBe(_ => !clock.Tick(FRAME, HERE, false));
        clock.IsWaiting.ShouldBeFalse();
    }

    [Fact]
    public void StartsOverWhenThePlayerCouldNotMoveForAMoment()
    {
        Wait(7);
        clock.Tick(FRAME, HERE, false).ShouldBeFalse();
        FramesUntilMove(HERE).ShouldBe(8);
    }

    [Fact]
    public void StaysAfterAStopUntilTheNextRoom()
    {
        Wait(5);
        clock.Settle(HERE);

        clock.IsWaiting.ShouldBeFalse();
        FramesUntilMove(HERE).ShouldBeNull();
        FramesUntilMove("next").ShouldBe(8);
    }

    [Fact]
    public void StaysAfterAStopBeforeTheWait()
    {
        clock.Settle(HERE);
        FramesUntilMove(HERE).ShouldBeNull();
    }

    [Fact]
    public void WaitsTwoSecondsAfterARestartUntilTheNextRoom()
    {
        Wait(7);
        clock.Restart();
        FramesUntilMove(HERE).ShouldBe(32);
        FramesUntilMove("next").ShouldBe(8);
    }

    [Theory]
    [InlineData(false, 32)]
    [InlineData(true, 8)]
    public void MovesAfterAStopOnceThePlayerPlansAgain(bool drawn, int frames)
    {
        Wait(5);
        clock.Settle(HERE);
        clock.Resume(drawn);

        FramesUntilMove(HERE).ShouldBe(frames);
    }

    [Fact]
    public void ShowsTheCountdownEvenAfterALongFrame()
    {
        clock.Tick(30, HERE, true).ShouldBeFalse();
        clock.Share.ShouldBe(0.2f, 0.001);
    }

    private void Wait(int frames)
    {
        for (int i = 0; i < frames; i++)
            clock.Tick(FRAME, HERE, true).ShouldBeFalse();
    }

    private int? FramesUntilMove(string place)
    {
        for (int frame = 1; frame <= 100; frame++)
        {
            if (clock.Tick(FRAME, place, true))
                return frame;
        }

        return null;
    }
}
