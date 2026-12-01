using System;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// The moving parts (hinges, pistons and rams, lift rails, turntables, winches, pulley heads, cargo hooks): each has
/// the motion its kind calls for, a model with the node that carries what's built on it, and poses that move that node
/// the right way.
/// </summary>
public class MotionTests
{
    private static readonly string[] Movers = { "hinge", "hinge_heavy", "piston", "ram_heavy", "lift_rail", "turntable", "turntable_large", "winch", "pulley" };

    [Fact]
    public void Every_moving_part_is_in_the_moving_category_with_a_motion()
    {
        foreach (string id in Movers.Append("cargo_hook"))
        {
            BlockDef d = BlockCatalog.Get(id);
            Assert.Equal("Moving", d.Category);
            if (id != "cargo_hook") Assert.NotNull(d.Motion);
        }

        Assert.Contains("Moving", BlockCatalog.Categories);
    }

    [Fact]
    public void Parts_that_carry_a_section_have_the_node_for_it()
    {
        foreach (string id in new[] { "hinge", "hinge_heavy", "piston", "ram_heavy", "lift_rail", "turntable", "turntable_large" })
            Assert.Contains(BlockModels.For(BlockCatalog.Get(id)).Nodes, n => n.Name == MotionSpec.Node);
        Assert.Contains(BlockModels.For(BlockCatalog.Get("winch")).Nodes, n => n.Name == "Drum");
        Assert.Contains(BlockModels.For(BlockCatalog.Get("pulley")).Nodes, n => n.Name == "Sheave");
    }

    [Fact]
    public void A_hinge_swings_its_top_round_the_pin()
    {
        MotionSpec m = BlockCatalog.Get("hinge").Motion;
        Vector3 top = Vector3.Transform(new Vector3(0, 0.25f, 0), m.Pose(MotionSpec.Node, 90));
        Assert.Equal(0f, top.Y, 3);
        Assert.Equal(0.25f, top.Z, 3);
        Assert.Equal(Matrix4x4.Identity, m.Pose("Other", 90));
    }

    [Fact]
    public void A_rams_tubes_each_slide_out_their_share()
    {
        MotionSpec m = BlockCatalog.Get("ram_heavy").Motion;
        Assert.Equal(3, m.Stages);
        Assert.Equal(3f, m.Pose(MotionSpec.Node, 3f).M42, 3);
        Assert.Equal(0.75f, m.Pose("Stage1", 3f).M42, 3);
        Assert.Equal(2.25f, m.Pose("Stage3", 3f).M42, 3);
    }

    [Fact]
    public void A_turntable_turns_all_the_way_round_and_a_hinge_does_not()
    {
        Assert.True(BlockCatalog.Get("turntable").Motion.Endless);
        Assert.False(BlockCatalog.Get("hinge").Motion.Endless);
        Vector3 front = Vector3.Transform(new Vector3(0, 0, -1), BlockCatalog.Get("turntable").Motion.Pose(MotionSpec.Node, 90));
        Assert.Equal(-1f, front.X, 3);
    }

    [Fact]
    public void A_winch_drum_turns_with_the_cable_it_pays_out()
    {
        MotionSpec m = BlockCatalog.Get("winch").Motion;
        // One drum's round of cable turns it once.
        float round = MathF.Tau * m.DrumRadius;
        Matrix4x4 p = m.Pose("Drum", round);
        Assert.Equal(1f, p.M22, 3);
        Assert.Equal(1f, p.M33, 3);
    }

    [Fact]
    public void A_lift_rails_carriage_stays_on_its_rail()
    {
        BlockDef d = BlockCatalog.Get("lift_rail");
        BlockModel model = BlockModels.For(d);
        Vector3 at = model.Nodes.First(n => n.Name == MotionSpec.Node).Position;
        float half = d.Size.Y * Blueprint.CellSize * 0.5f, centre = Footprint.LocalCenter(d).Y * Blueprint.CellSize;
        // The carriage is 0.46 m tall: at the bottom and at the top of its travel it's inside the rail's ends.
        Assert.True(at.Y - 0.23f >= centre - half - 1e-3f);
        Assert.True(at.Y + d.Motion.Max + 0.23f <= centre + half + 1e-3f);
    }
}
