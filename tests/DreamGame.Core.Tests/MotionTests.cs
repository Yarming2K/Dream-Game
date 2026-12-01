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

/// <summary>How the design analysis splits off what's built on a moving part.</summary>
public class MoverSectionTests
{
    private static Blueprint Make(params (string id, int x, int y, int z, int o)[] blocks)
    {
        var bp = new Blueprint { Name = "test" };
        foreach ((string id, int x, int y, int z, int o) in blocks) bp.Blocks.Add(new BlueprintBlock(id, new Int3(x, y, z), o));
        return bp;
    }

    private static (string, int, int, int, int)[] Floor(int y = 0)
    {
        var list = new System.Collections.Generic.List<(string, int, int, int, int)>();
        for (int x = -1; x <= 1; x++)
        for (int z = -1; z <= 1; z++)
            list.Add(("armor_light", x, y, z, 0));
        return list.ToArray();
    }

    [Fact]
    public void What_is_built_on_a_hinge_becomes_its_own_section()
    {
        var blocks = Floor().Concat(new[] { ("hinge", 0, 1, 0, 0), ("armor_light", 0, 2, 0, 0), ("armor_light", 1, 2, 0, 0), ("armor_light", -1, 2, 0, 0) }).ToArray();
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(blocks));
        MoverInfo m = Assert.Single(a.Movers);
        Assert.Null(m.Stuck);
        Assert.Equal("Hinge 1", m.Name);
        Assert.Equal(3, m.Cells);
        Assert.Equal(SectionKind.Mover, a.Sections[m.Section].Kind);
        Assert.Equal(0, m.Parent);
        Assert.Equal(m.Section, a.SectionOf[new Int3(1, 2, 0)]);
        Assert.Equal(0, a.SectionOf[new Int3(0, 1, 0)]);
        Assert.Equal(new Vector3(0, 1, 0), m.Pivot);
        Assert.Equal(Vector3.UnitX, m.Axis);
    }

    [Fact]
    public void A_part_whose_load_is_also_joined_to_the_rest_cant_move()
    {
        // The door on the hinge also touches a post standing on the floor.
        var blocks = Floor().Concat(new[] { ("hinge", 0, 1, 0, 0), ("armor_light", 0, 2, 0, 0), ("armor_light", 1, 2, 0, 0), ("armor_light", 1, 1, 0, 0) }).ToArray();
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(blocks));
        MoverInfo m = Assert.Single(a.Movers);
        Assert.NotNull(m.Stuck);
        Assert.Equal(-1, m.Section);
        Assert.Contains(a.Warnings, w => w.Text.Contains("can't move"));
    }

    [Fact]
    public void A_part_can_ride_on_another_part()
    {
        // A turntable carrying a block with a hinge on top, and a plate on the hinge.
        var blocks = Floor().Concat(new[] { ("turntable", 0, 1, 0, 0), ("armor_light", 0, 2, 0, 0), ("hinge", 0, 3, 0, 0), ("armor_light", 0, 4, 0, 0) }).ToArray();
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(blocks));
        Assert.Equal(2, a.Movers.Count);
        MoverInfo turn = a.Movers[0], hinge = a.Movers[1];
        Assert.Equal("Turntable 1", turn.Name);
        Assert.Equal(0, turn.Parent);
        Assert.Equal(turn.Section, hinge.Parent);
        Assert.Equal(turn.Section, a.SectionOf[new Int3(0, 3, 0)]);
        Assert.Equal(hinge.Section, a.SectionOf[new Int3(0, 4, 0)]);
        Assert.True(hinge.Section > turn.Section);
    }

    [Fact]
    public void A_lift_rail_carries_what_is_built_on_its_carriage()
    {
        // A wall, the rail against it (its back to the wall), and a platform in front of the carriage at the bottom, out
        // past the floor's edge (resting on the floor, it would be joined to the rest and couldn't move).
        var list = Floor().Where(c => c.Item4 >= 0).ToList();
        for (int y = 1; y <= 4; y++) list.Add(("armor_light", 0, y, 1, 0));
        list.Add(("lift_rail", 0, 2, 0, 0)); // covers y 1..4
        list.Add(("armor_light", 0, 1, -1, 0));
        list.Add(("armor_light", 0, 1, -2, 0));
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(list.ToArray()));
        MoverInfo m = Assert.Single(a.Movers);
        Assert.Null(m.Stuck);
        Assert.Equal(2, m.Cells);
        Assert.Equal(Vector3.UnitY, m.Axis);
    }

    [Fact]
    public void A_part_knows_what_it_carries_and_wont_move_too_much()
    {
        // A light hinge (2 t) under one plate is fine; under a slab of heavy armor it's overloaded.
        var light = Floor().Concat(new[] { ("hinge", 0, 1, 0, 0), ("armor_light", 0, 2, 0, 0) }).ToArray();
        MoverInfo ok = Assert.Single(VehicleAnalysis.Analyze(Make(light)).Movers);
        Assert.Equal(BlockCatalog.Get("armor_light").MassKg, ok.CarriedKg, 1);
        Assert.False(ok.Overloaded);

        var slab = Floor().Concat(new[] { ("hinge", 0, 1, 0, 0) }).ToList();
        for (int x = -2; x <= 2; x++)
        for (int z = -2; z <= 2; z++)
            slab.Add(("armor_heavy", x, 2, z, 0));
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(slab.ToArray()));
        MoverInfo heavy = Assert.Single(a.Movers);
        Assert.True(heavy.CarriedKg > heavy.Def.Motion.LoadKg);
        Assert.True(heavy.Overloaded);
        Assert.Contains(a.Warnings, w => w.Text.Contains("won't budge"));
    }

    [Fact]
    public void What_rides_on_a_part_counts_for_the_part_under_it_too()
    {
        var blocks = Floor().Concat(new[] { ("turntable", 0, 1, 0, 0), ("armor_light", 0, 2, 0, 0), ("hinge", 0, 3, 0, 0), ("armor_light", 0, 4, 0, 0) }).ToArray();
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(blocks));
        float plate = BlockCatalog.Get("armor_light").MassKg, hinge = BlockCatalog.Get("hinge").MassKg;
        Assert.Equal(plate * 2 + hinge, a.Movers[0].CarriedKg, 1);
        Assert.Equal(plate, a.Movers[1].CarriedKg, 1);
    }

    [Fact]
    public void Two_things_on_one_big_turntable_both_ride_it()
    {
        // Two posts on a large turntable, not touching each other: each is held by the turntable, neither is loose.
        var list = new System.Collections.Generic.List<(string, int, int, int, int)>();
        for (int x = -2; x <= 2; x++)
        for (int z = -2; z <= 2; z++)
            list.Add(("armor_light", x, 0, z, 0));
        list.Add(("turntable_large", 0, 1, 0, 0));
        list.Add(("armor_light", -1, 2, -1, 0));
        list.Add(("armor_light", 1, 2, 1, 0));
        VehicleAnalysis a = VehicleAnalysis.Analyze(Make(list.ToArray()));
        MoverInfo m = Assert.Single(a.Movers);
        Assert.Null(m.Stuck);
        Assert.Equal(2, m.Cells);
        Assert.Empty(a.Disconnected);

        // In the game, shooting one post off leaves the other on the turntable.
        GridModel g = GridModel.FromAnalysis(a);
        Assert.True(g.AreJoined(g.Blocks[new Int3(1, 2, 1)], new Int3(1, 2, 1), g.Blocks[new Int3(1, 1, 1)], new Int3(1, 1, 1)));
        Assert.True(g.AreJoined(g.Blocks[new Int3(-1, 2, -1)], new Int3(-1, 2, -1), g.Blocks[new Int3(-1, 1, -1)], new Int3(-1, 1, -1)));
    }

    [Fact]
    public void The_Mule_has_every_kind_of_moving_part_working()
    {
        Blueprint bp = ExampleDesigns.Mule();
        VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
        Assert.Equal(4, a.Movers.Count);
        Assert.All(a.Movers, m => Assert.Null(m.Stuck));
        Assert.All(a.Movers, m => Assert.False(m.Overloaded));
        Assert.Contains(a.Movers, m => m.Def.Id == "piston");
        Assert.Contains(a.Movers, m => m.Def.Id == "turntable");
        Assert.Equal(2, a.Movers.Count(m => m.Def.Id == "hinge"));
        Assert.Empty(a.Disconnected);

        // The boom's hinge rides on the turntable.
        MoverInfo turn = a.Movers.Single(m => m.Def.Id == "turntable");
        MoverInfo boom = a.Movers.Single(m => m.Anchor == new Int3(0, 5, 1));
        Assert.Equal(turn.Section, boom.Parent);

        var controls = Controls.For(a, bp).Where(c => c.MoverIndex >= 0).ToList();
        Assert.Equal(4, controls.Count);
        Assert.Empty(Controls.Clashes(bp, Controls.For(a, bp)));
    }

    [Fact]
    public void Each_moving_part_gets_a_control_with_its_own_keys()
    {
        var blocks = Floor().Concat(new[]
        {
            ("hinge", 0, 1, 0, 0), ("armor_light", 0, 2, 0, 0),
            ("turntable", 1, 1, 1, 0), ("armor_light", 1, 2, 1, 0),
        }).ToArray();
        Blueprint bp = Make(blocks);
        VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
        var movers = Controls.For(a, bp).Where(c => c.MoverIndex >= 0).ToList();
        Assert.Equal(2, movers.Count);
        ControlDef hinge = movers.Single(c => c.Name == "Hinge 1"), turn = movers.Single(c => c.Name == "Turntable 1");
        Assert.Equal("Moving parts", hinge.Category);
        Assert.Equal(ControlUse.Toggle, hinge.Use);
        Assert.Equal(new[] { "Key4" }, Controls.KeysOf(bp, hinge, 0));
        Assert.Equal(ControlUse.TwoKeys, turn.Use);
        Assert.Equal(new[] { "Bracketleft" }, Controls.KeysOf(bp, turn, 0));
        Assert.Equal(new[] { "Bracketright" }, Controls.KeysOf(bp, turn, 1));
        Assert.Empty(Controls.Clashes(bp, Controls.For(a, bp)));

        // Two keys for the hinge: its key becomes the "over" one, and it's saved with the design.
        Controls.SetMode(bp, hinge, ControlUse.TwoKeys);
        Blueprint back = Blueprint.FromJson(bp.ToJson());
        ControlDef again = Controls.For(VehicleAnalysis.Analyze(back), back).Single(c => c.Name == "Hinge 1");
        Assert.Equal(ControlUse.TwoKeys, again.Use);
        Assert.Equal(2, again.Actions.Length);
        Assert.Equal(new[] { "Key4" }, Controls.KeysOf(back, again, 1));
        Assert.Empty(Controls.KeysOf(back, again, 0));
    }
}
