using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>What the battle royale's view is given, and how it follows what flies.</summary>
public class RoyaleViewTests
{
    private static readonly RiderNow Still = new(false, 0, 100, 100);

    [Fact]
    public void AnOpeningReadsBackAsItWasPacked()
    {
        var picture = new RacerSprite(2, 2, [1, 2, 0x7FFF], [0, 1, 2, 3]);
        var icon = new RacerSprite(1, 1, [5], [1]);
        var opening = new RoyaleOpening(1000, 5, true, new ElectrodePictures(picture, icon),
            [new RacerLook("KAI", picture, icon, RacerSprite.Empty, picture), new RacerLook("RENA", icon, icon, icon, icon)]);
        var (me, read) = RoyaleOpening.Unpack(RoyaleOpening.For(1, opening.Pack()));
        Assert.Equal((1, 1000, 5, true), (me, read.Health, read.DivesHeld, read.HasRamps));
        AssertSame(picture, read.Electrode.Follower);
        AssertSame(icon, read.Electrode.Icon);
        Assert.Equal(["KAI", "RENA"], read.Riders.Select(rider => rider.Name));
        AssertSame(picture, read.Riders[0].Behind);
        AssertSame(picture, read.Riders[0].Diver);
        AssertSame(icon, read.Riders[1].Front);
    }

    private static void AssertSame(RacerSprite sent, RacerSprite read)
    {
        Assert.Equal((sent.Width, sent.Height), (read.Width, read.Height));
        Assert.Equal(sent.Colors, read.Colors);
        Assert.Equal(sent.Pixels, read.Pixels);
    }

    [Fact]
    public void AThrowIsTheSameOneFromFrameToFrameAndKnowsWhoseItIs()
    {
        var flights = new Flights();
        var thrown = flights.Follow(Frame(10, Still with { Doing = RiderDoing.ThrewNow }, new Thing(ThingKind.ThrownBall, 110, 100), new Thing(ThingKind.ThrownBall, 300, 300)), 0);
        Assert.Equal([true, false], thrown.Flights.Select(flight => flight.IsMine));
        // The first is gone, the other flew on, and there is a new one beside it that isn't the player's
        var later = flights.Follow(Frame(12, Still, new Thing(ThingKind.FlyingElectrode, 309, 300), new Thing(ThingKind.ThrownBall, 309, 300)), 0);
        Assert.Equal([ThingKind.FlyingElectrode, ThingKind.ThrownBall], later.Flights.Select(flight => flight.Kind));
        Assert.NotEqual(thrown.Flights[1].Id, later.Flights[0].Id);
        Assert.Equal(thrown.Flights[1] with { X = 309 }, later.Flights[1]);
        Assert.Equal((12, false), (later.Flights[0].Since, later.Flights[0].IsMine));
    }

    [Fact]
    public void AThrowThatIsGoneLeavesItsNameToNoneNearby()
    {
        var flights = new Flights();
        int others = Assert.Single(flights.Follow(Frame(10, Still, new Thing(ThingKind.ThrownBall, 128, 100)), 0).Flights).Id;
        var both = flights.Follow(Frame(12, Still with { Doing = RiderDoing.ThrewNow }, new Thing(ThingKind.ThrownBall, 112, 100), new Thing(ThingKind.ThrownBall, 118, 100)), 0).Flights;
        Assert.Equal((true, others, false), (both[0].IsMine, both[1].Id, both[1].IsMine));
        // The player's is gone, and the other passes a pixel from where it was
        var left = Assert.Single(flights.Follow(Frame(13, Still, new Thing(ThingKind.ThrownBall, 113, 100)), 0).Flights);
        Assert.Equal((others, false), (left.Id, left.IsMine));
        // After a long gap nobody can say which is which
        Assert.NotEqual(others, Assert.Single(flights.Follow(Frame(60, Still, new Thing(ThingKind.ThrownBall, 113, 100)), 0).Flights).Id);
    }

    [Fact]
    public void AFrameSentAgainChangesNothing()
    {
        var flights = new Flights();
        var frame = Frame(10, Still, new Thing(ThingKind.ThrownBall, 100, 100), new Thing(ThingKind.ThrownBall, 105, 100), new Thing(ThingKind.ThrownBall, 110, 100));
        var first = flights.Follow(frame, 0).Flights;
        Assert.Equal(first, flights.Follow(frame, 0).Flights);
        Assert.Equal(first, flights.Follow(frame, 0).Flights);
    }

    [Fact]
    public void WhatFloatsIsNotFollowed() =>
        Assert.Empty(new Flights().Follow(Frame(1, Still, new Thing(ThingKind.ThrownElectrode, 1, 1), new Thing(ThingKind.Ball, 2, 2)), 0).Flights);

    private static RoyaleFrame Frame(int clock, RiderNow rider, params Thing[] things) => new(RacePhase.Racing, clock, 0, 0, default, default, [rider], things, []);
}
