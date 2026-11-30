using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// Parts that fit: wing roots that meet the body, fins that meet the tailplane, pylons and wheel mounts across the
/// air under a wing panel, canopy sills that follow a rounded fuselage, and a warning for parts that only just touch.
/// </summary>
public class FitTests
{
    private static readonly int Upright = Orientations.RotateAroundZ(0, 1);

    private static Placed P(string id, int o = 0) => new(BlockCatalog.Get(id), o);

    private static System.Func<Int3, Placed> Grid(Dictionary<Int3, BlueprintBlock> cells) =>
        c => cells.TryGetValue(c, out BlueprintBlock b) ? new Placed(BlockCatalog.Get(b.Id), b.O) : default;

    private static Dictionary<Int3, BlueprintBlock> Map(IEnumerable<BlueprintBlock> blocks)
    {
        var map = new Dictionary<Int3, BlueprintBlock>();
        foreach (BlueprintBlock b in blocks)
        foreach (Int3 c in Footprint.Cells(BlockCatalog.Get(b.Id), b.Cell, b.O))
            map[c] = b;
        return map;
    }

    /// <summary>A body five across and four deep, its upper sides rounded two cells each way (the wing's row among them unless it's kept flat).</summary>
    private static Dictionary<Int3, BlueprintBlock> Body(int flatRow)
    {
        var s = new BlueprintShape
        {
            Id = 1, Min = new Int3(-2, 0, -2), Max = new Int3(2, 3, 2), Hollow = false, FlatRow = flatRow,
            Carve = new BoxCarve().Set(2, CarveKind.Round, 2, 2).Set(3, CarveKind.Round, 2, 2),
        };
        return Map(Shaping.Blocks(s, _ => false));
    }

    [Fact]
    public void A_part_on_a_flat_face_touches_and_one_over_a_slope_looks_as_if_it_floats()
    {
        Placed cube = P("armor_light"), slope = P("armor_light_slope"), lamp = P("headlight");
        Assert.Equal(1f, Fit.Touch(lamp, cube, Int3.Down));
        // A slope's top is only its ridge: nothing to stand on.
        Assert.True(Fit.Touch(lamp, slope, Int3.Down) < Fit.MinTouch);

        var blocks = new List<BlueprintBlock>
        {
            new("armor_light", new Int3(0, 0, 0)), new("armor_light", new Int3(1, 0, 0)), new("armor_light", new Int3(2, 0, 0)),
            new("armor_light_slope", new Int3(3, 0, 0)),
            new("headlight", new Int3(0, 1, 0)), new("headlight", new Int3(3, 1, 0)),
        };
        HashSet<Int3> floating = Fit.Floating(Map(blocks), (_, _) => true, null);
        Assert.Equal(new[] { new Int3(3, 1, 0) }, floating);

        // The analysis outlines it and says so.
        VehicleAnalysis a = VehicleAnalysis.Analyze(Blueprint.FromCellMap("Lamp", blocks));
        Assert.Contains(new Int3(3, 1, 0), a.Floating);
        Assert.Contains(a.Warnings, w => w.Text.Contains("only just touches"));
    }

    [Fact]
    public void A_wing_root_gets_fillets_against_a_flat_side_and_runs_on_into_a_curved_one()
    {
        var wingAt = new Int3(3, 2, 0);
        BlockDef wing = BlockCatalog.Get("wing");

        // Kept flat at the wing's row: a fillet above and below the root.
        Dictionary<Int3, BlueprintBlock> flat = Body(flatRow: 2);
        List<ModelPart> parts = Joints.For(wing, wingAt, 0, 76f, Grid(flat));
        Assert.Equal(2, parts.Count(p => p.Prim == Prim.Fillet));

        // Rounded there: no fillets (there's no flat wall), but a stub of panel running on in to meet the curve.
        Dictionary<Int3, BlueprintBlock> round = Body(flatRow: -1);
        Placed side = Grid(round)(new Int3(2, 2, 0));
        Assert.False(Shapes.CoversFace(side.Def.Shape, side.O, Int3.Right));
        Assert.True(Fit.RootDepth(new Placed(wing, 0), Int3.Left, side, out float depth, out _));
        Assert.InRange(depth, 0.01f, 1f);
        parts = Joints.For(wing, wingAt, 0, 76f, Grid(round));
        Assert.DoesNotContain(parts, p => p.Prim == Prim.Fillet);
        ModelPart stub = Assert.Single(parts, p => p.Prim == Prim.Box);
        Assert.True(stub.Transform.Translation.X < -Blueprint.CellSize * 0.5f, "the stub reaches past the panel's own cell");

        // Either way the wing counts as touching the body.
        Assert.True(Fit.Touch(new Placed(wing, 0), side, Int3.Left) >= Fit.MinTouch);
    }

    [Fact]
    public void A_fin_standing_on_a_tailplane_reaches_down_to_it_with_fillets_either_side()
    {
        var cells = new Dictionary<Int3, BlueprintBlock>
        {
            [new Int3(0, 0, 0)] = new("wing", new Int3(0, 0, 0)),
            [new Int3(0, 1, 0)] = new("wing", new Int3(0, 1, 0), Upright),
        };
        Placed fin = P("wing", Upright), tail = P("wing");
        Assert.True(Fit.Touch(fin, tail, Int3.Down) >= Fit.MinTouch);
        Assert.True(Fit.Touch(tail, fin, Int3.Up) >= Fit.MinTouch);

        List<ModelPart> parts = Joints.For(fin.Def, new Int3(0, 1, 0), Upright, 76f, Grid(cells));
        Assert.Single(parts, p => p.Prim == Prim.Box);
        Assert.Equal(2, parts.Count(p => p.Prim == Prim.Fillet));
        // The tailplane, lying across the fin's foot, draws nothing of its own for it.
        Assert.Empty(Joints.For(tail.Def, new Int3(0, 0, 0), 0, 76f, Grid(cells)));

        // Two panels lying flat one above the other don't meet at all.
        Assert.True(Fit.Touch(tail, tail, Int3.Up) < Fit.MinTouch);
    }

    [Fact]
    public void Things_under_a_wing_hang_from_it_on_a_pylon_and_wheels_on_a_mount_that_stays_with_the_body()
    {
        var cells = new Dictionary<Int3, BlueprintBlock>
        {
            [new Int3(0, 1, 0)] = new("wing", new Int3(0, 1, 0)),
            [new Int3(0, 0, 0)] = new("missile_rail", new Int3(0, 0, 0)),
            [new Int3(1, 1, 0)] = new("wing", new Int3(1, 1, 0)),
            [new Int3(1, 0, 0)] = new("landing_gear", new Int3(1, 0, 0)),
        };

        // The panel drops a pylon to the rail under it...
        List<ModelPart> wingParts = Joints.For(BlockCatalog.Get("wing"), new Int3(0, 1, 0), 0, 76f, Grid(cells));
        ModelPart pylon = Assert.Single(wingParts, p => p.Prim == Prim.Bevel);
        Assert.True(pylon.Transform.Translation.Y < 0);
        Assert.True(Fit.Touch(P("missile_rail"), P("wing"), Int3.Up) >= Fit.MinTouch);

        // ...but leaves a wheel's leg to the wheel, which draws a blister fixed to the body (it mustn't spin).
        Assert.DoesNotContain(Joints.For(BlockCatalog.Get("wing"), new Int3(1, 1, 0), 0, 76f, Grid(cells)), p => p.Prim == Prim.Bevel);
        List<ModelPart> gear = Joints.For(BlockCatalog.Get("landing_gear"), new Int3(1, 0, 0), 0, 76f, Grid(cells));
        ModelPart mount = Assert.Single(gear, p => p.Node == Joints.Fixed);
        Assert.True(mount.Transform.Translation.Y > Blueprint.CellSize * 0.5f);
        Assert.True(Fit.Touch(P("landing_gear"), P("wing"), Int3.Up) >= Fit.MinTouch);

        // Under flat plating the leg already reaches it: no mount.
        cells[new Int3(1, 1, 0)] = new BlueprintBlock("airframe", new Int3(1, 1, 0));
        Assert.DoesNotContain(Joints.For(BlockCatalog.Get("landing_gear"), new Int3(1, 0, 0), 0, 76f, Grid(cells)), p => p.Node == Joints.Fixed);
    }

    [Fact]
    public void A_canopy_on_a_rounded_fuselage_gets_a_sill_down_to_the_curve_and_on_a_flat_top_none()
    {
        BlockDef canopy = BlockCatalog.Get("canopy_bubble");
        var anchor = new Int3(0, 2, -1);
        Dictionary<Int3, BlueprintBlock> Fuselage(BoxCarve carve)
        {
            var s = new BlueprintShape { Id = 1, Min = new Int3(-1, 0, -5), Max = new Int3(1, 1, 5), Hollow = false, Carve = carve };
            var map = Map(Shaping.Blocks(s, _ => false));
            foreach (Int3 c in Footprint.Cells(canopy, anchor, 0)) map[c] = new BlueprintBlock(canopy.Id, anchor);
            return map;
        }

        Assert.Empty(Joints.For(canopy, anchor, 0, 76f, Grid(Fuselage(new BoxCarve()))));

        List<ModelPart> sill = Joints.For(canopy, anchor, 0, 76f, Grid(Fuselage(new BoxCarve().Set(2, CarveKind.Round, 1, 1).Set(3, CarveKind.Round, 1, 1))));
        List<ModelPart> slices = sill.Where(p => p.Prim == Prim.Slab).ToList();
        Assert.True(slices.Count >= 12, $"{slices.Count} slices");
        foreach (ModelPart p in slices)
        {
            // Each slice hangs from the canopy's base (the bottom of its cell) down into the fuselage.
            float depth = System.MathF.Abs(p.Transform.M22), top = p.Transform.Translation.Y + depth * 0.5f;
            Assert.InRange(top, -Blueprint.CellSize * 0.5f - 0.01f, -Blueprint.CellSize * 0.5f + 0.02f);
            Assert.InRange(depth, 0.05f, 0.6f);
        }

        // Nothing else but the ramps at its ends where the body falls away.
        Assert.All(sill.Where(p => p.Prim != Prim.Slab), p => Assert.Equal(Prim.Wedge, p.Prim));
    }

    [Fact]
    public void Every_example_design_fits_together()
    {
        foreach (Blueprint bp in ExampleDesigns.All.Concat(ExampleDesigns.Buildings).Concat(ExampleDesigns.Village))
        {
            VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
            Assert.True(a.Floating.Count == 0,
                $"{bp.Name}: " + string.Join(", ", a.Floating.Select(c => a.Cells[c]).Distinct().Select(b => $"{b.Id} at {b.Cell}")));
        }
    }
}
