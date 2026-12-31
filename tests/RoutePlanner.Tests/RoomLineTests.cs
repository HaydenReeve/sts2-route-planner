using System.Numerics;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

public sealed class RoomLineTests
{
    [Fact]
    public void KeepsBothRoomsClear()
    {
        RoomLine line = RoomLine.Between(new Vector2(500, 900), new Vector2(620, 740), 48, 48);
        Vector2.Distance(new Vector2(500, 900), line.Start).ShouldBe(48, 0.01);
        Vector2.Distance(new Vector2(620, 740), line.End).ShouldBe(48, 0.01);
    }

    [Fact]
    public void StopsFurtherFromAKeptRoom()
    {
        RoomLine line = RoomLine.Between(new Vector2(500, 900), new Vector2(620, 740), 48, 67);
        Vector2.Distance(new Vector2(500, 900), line.Start).ShouldBe(48, 0.01);
        Vector2.Distance(new Vector2(620, 740), line.End).ShouldBe(67, 0.01);
    }

    [Fact]
    public void KeepsALineBetweenRoomsThatNearlyTouch()
    {
        RoomLine near = RoomLine.Between(new Vector2(0, 0), new Vector2(0, 100), 96, 96);
        Vector2.Distance(near.Start, near.End).ShouldBe(20, 0.01);
        near.End.Y.ShouldBeGreaterThan(near.Start.Y);
    }
}
