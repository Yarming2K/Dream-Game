using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>The shared picture of where every machine is, that crews pick targets from.</summary>
public class TargetGridTests
{
    private static TargetGrid<string> Battle()
    {
        var g = new TargetGrid<string>(250f);
        g.Add("blue tank", 0, new Vector3(0, 0, 0), false);
        g.Add("red tank near", 1, new Vector3(100, 0, 0), false);
        g.Add("red tank far", 1, new Vector3(900, 0, 300), false);
        g.Add("red plane overhead", 1, new Vector3(0, 400, 0), true);
        g.Add("red tank out of reach", 1, new Vector3(5000, 0, -5000), false);
        g.Add("green truck", 2, new Vector3(-300, 0, 50), false);
        return g;
    }

    [Fact]
    public void Enemies_in_reach_come_nearest_first_and_never_your_own_side()
    {
        var found = new List<(float, TargetGrid<string>.Entry)>();
        Battle().EnemiesNear(Vector3.Zero, 1000f, 0, found);
        Assert.Equal(new[] { "red tank near", "green truck", "red plane overhead", "red tank far" }, found.Select(f => f.Item2.Item));
        Assert.Equal(100f, found[0].Item1, 2);
        Assert.True(found.Single(f => f.Item2.Item == "red plane overhead").Item2.Air);
    }

    [Fact]
    public void Reach_counts_height_too()
    {
        var found = new List<(float, TargetGrid<string>.Entry)>();
        Battle().EnemiesNear(Vector3.Zero, 350f, 0, found);
        Assert.DoesNotContain(found, f => f.Item2.Item == "red plane overhead");
    }

    [Fact]
    public void A_wide_reach_finds_the_same_as_looking_square_by_square()
    {
        var g = new TargetGrid<int>(50f);
        var r = new System.Random(3);
        for (int i = 0; i < 400; i++) g.Add(i, i % 3, new Vector3(r.Next(-2000, 2000), r.Next(0, 300), r.Next(-2000, 2000)), false);
        var near = new List<(float, TargetGrid<int>.Entry)>();
        var wide = new List<(float, TargetGrid<int>.Entry)>();
        g.EnemiesNear(new Vector3(100, 0, -40), 300f, 1, near);
        g.EnemiesNear(new Vector3(100, 0, -40), 30000f, 1, wide);
        var expected = wide.Where(w => w.Item1 <= 300f).Select(w => w.Item2.Item).ToList();
        Assert.Equal(expected, near.Select(n => n.Item2.Item).ToList());
        Assert.All(near, n => Assert.NotEqual(1, n.Item2.Faction));
    }

    [Fact]
    public void Cleared_it_finds_nothing_until_filled_again()
    {
        TargetGrid<string> g = Battle();
        g.Clear();
        var found = new List<(float, TargetGrid<string>.Entry)>();
        g.EnemiesNear(Vector3.Zero, 10000f, 0, found);
        Assert.Empty(found);
        g.Add("red tank", 1, new Vector3(10, 0, 10), false);
        g.EnemiesNear(Vector3.Zero, 100f, 0, found);
        Assert.Single(found);
    }
}
