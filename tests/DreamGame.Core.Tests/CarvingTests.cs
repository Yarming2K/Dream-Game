using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>Carved shapes (slopes, rounded edges and domes of any size) and the open steel frame members.</summary>
public class CarvingTests
{
    private static Dictionary<Int3, BlueprintBlock> Solid(string id, Int3 min, Int3 max)
    {
        var cells = new Dictionary<Int3, BlueprintBlock>();
        for (int x = min.X; x <= max.X; x++)
        for (int y = min.Y; y <= max.Y; y++)
        for (int z = min.Z; z <= max.Z; z++)
            cells[new Int3(x, y, z)] = new BlueprintBlock(id, new Int3(x, y, z));
        return cells;
    }

    private static BlockShape ShapeOf(BlueprintBlock b) => BlockCatalog.Get(b.Id).Shape;

    private static float VolumeOf(Dictionary<Int3, BlueprintBlock> cells) => cells.Values.Sum(b => Shapes.Volume(ShapeOf(b)));

    [Fact]
    public void A_one_cell_slope_is_the_plain_slope()
    {
        BlockShape s = CarvedShapes.ShapeOf(new[] { new Carve(CarveKind.Slope, Int3.Up, Int3.Forward, 1, 1, 0, 0) });
        Assert.True(CarvedShapes.IsCarved(s));
        Assert.InRange(Shapes.Volume(s), 0.499f, 0.501f);
        foreach (Int3 d in Int3.Directions) Assert.Equal(Shapes.CoversFace(BlockShape.Wedge, 0, d), Shapes.CoversFace(s, 0, d));
        var rng = new Random(2);
        for (int i = 0; i < 500; i++)
        {
            var p = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f);
            if (MathF.Abs(p.Y - p.Z) < 0.01f) continue;
            Assert.Equal(Shapes.Contains(BlockShape.Wedge, p), Shapes.Contains(s, p));
        }
    }

    [Fact]
    public void A_one_cell_round_is_a_quarter_circle_with_smooth_shading()
    {
        BlockShape s = CarvedShapes.ShapeOf(new[] { new Carve(CarveKind.Round, Int3.Up, Int3.Forward, 1, 1, 0, 0) });
        Assert.InRange(Shapes.Volume(s), MathF.PI / 4 - 0.01f, MathF.PI / 4 + 0.02f);
        List<Shapes.Face> curved = Shapes.FacesOf(s).Where(f => f.Normals != null).ToList();
        Assert.NotEmpty(curved);
        foreach (Shapes.Face f in curved)
        foreach (Vector3 n in f.Normals)
        {
            Assert.InRange(n.Length(), 0.99f, 1.01f);
            Assert.True(Vector3.Dot(n, f.Normal) > 0.8f);
            // The normals point up and forward, out of the curve.
            Assert.True(n.Y >= -1e-3f && n.Z <= 1e-3f);
        }
    }

    [Fact]
    public void Codes_read_back_and_mirror_and_turn_consistently()
    {
        var cuts = new[]
        {
            new Carve(CarveKind.Round, Int3.Up, Int3.Left, 3, 2, 1, 0), new Carve(CarveKind.Slope, Int3.Forward, Int3.Right, 1, 4, 0, 2),
            new Carve(Int3.Up, Int3.Forward, Int3.Left, 2, 2, 2, 1, 0, 1),
        };
        string code = CarvedShapes.Encode(cuts);
        Assert.True(CarvedShapes.TryDecode(code, out Carve[] back));
        Assert.Equal(code, CarvedShapes.Encode(back));
        Assert.Equal(code, CarvedShapes.MirrorCodeX(CarvedShapes.MirrorCodeX(code)));
        Assert.NotEqual(code, CarvedShapes.MirrorCodeX(code));
        Assert.False(CarvedShapes.TryDecode("rqq11", out _));
        Assert.False(CarvedShapes.TryDecode("ryy1100", out _)); // two faces on one axis
        Assert.False(CarvedShapes.TryShapeOf("", out _));

        // The mirror image holds exactly the mirrored points.
        Assert.True(CarvedShapes.TryShapeOf(code, out BlockShape s));
        Assert.True(CarvedShapes.TryShapeOf(CarvedShapes.MirrorCodeX(code), out BlockShape m));
        var rng = new Random(9);
        int same = 0, total = 0;
        for (int i = 0; i < 2000; i++)
        {
            var p = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f);
            total++;
            if (Shapes.Contains(s, p, 0) == Shapes.Contains(m, new Vector3(-p.X, p.Y, p.Z), 0)) same++;
        }

        Assert.True(same >= total - 4, $"{total - same} points differ");
    }

    [Fact]
    public void Carved_ids_are_made_on_demand_and_kept_by_blueprints()
    {
        string id = "armor_heavy~" + CarvedShapes.Encode(new[] { new Carve(CarveKind.Round, Int3.Up, Int3.Forward, 2, 2, 0, 1) });
        Assert.True(BlockCatalog.TryGet(id, out BlockDef def));
        BlockDef plain = BlockCatalog.Get("armor_heavy");
        Assert.Equal("armor_heavy", def.BaseId);
        Assert.Equal(plain.ArmorMm, def.ArmorMm);
        Assert.True(def.MassKg < plain.MassKg);
        Assert.Contains("carved", def.Name);
        Assert.Same(def, BlockCatalog.Get(id));
        Assert.DoesNotContain(BlockCatalog.All, d => d.Id == id);

        Assert.False(BlockCatalog.TryGet("armor_heavy~nonsense", out _));
        Assert.False(BlockCatalog.TryGet("engine_small~ryZ1100", out _)); // only plating carves

        var bp = new Blueprint { Name = "t" };
        bp.Blocks.Add(new BlueprintBlock(id, new Int3(1, 2, 3)));
        var problems = new List<string>();
        Blueprint back = Blueprint.FromJson(bp.ToJson(), problems);
        Assert.Empty(problems);
        Assert.Equal(id, Assert.Single(back.Blocks).Id);
    }

    [Fact]
    public void Rounding_every_edge_of_a_cube_of_armor_makes_a_ball()
    {
        // A 4-cell cube, every edge rounded 2 cells back: a sphere of radius 2 cells.
        Dictionary<Int3, BlueprintBlock> cells = Solid("armor_heavy", new Int3(0, 0, 0), new Int3(3, 3, 3));
        int changed = Carver.Apply(cells, new Int3(0, 0, 0), new Int3(3, 3, 3), BoxCarve.All(CarveKind.Round, 2));
        Assert.Equal(56, changed); // the middle eight sit wholly inside the ball
        float v = VolumeOf(cells);
        float ball = 4f / 3f * MathF.PI * 8f;
        Assert.InRange(v, ball * 0.99f, ball * 1.05f);
        // Every cut cell is one dome piece.
        Assert.All(cells.Values.Where(b => ShapeOf(b) != BlockShape.Cube), b => Assert.StartsWith("d", CarvedShapes.CodeOf(ShapeOf(b))));
    }

    [Fact]
    public void A_rounded_box_matches_its_volume_and_its_cells_meet_without_gaps()
    {
        // 6 x 4 x 8 cells, every edge rounded 2 back.
        Int3 min = new(0, 0, 0), max = new(5, 3, 7);
        Dictionary<Int3, BlueprintBlock> cells = Solid("armor_light", min, max);
        Carver.Apply(cells, min, max, BoxCarve.All(CarveKind.Round, 2));
        float a = 6, b = 4, c = 8, r = 2;
        float exact = (a - 2 * r) * (b - 2 * r) * (c - 2 * r) + 2 * r * ((a - 2 * r) * (b - 2 * r) + (b - 2 * r) * (c - 2 * r) + (a - 2 * r) * (c - 2 * r))
                      + MathF.PI * r * r * ((a - 2 * r) + (b - 2 * r) + (c - 2 * r)) + 4f / 3f * MathF.PI * r * r * r;
        Assert.InRange(VolumeOf(cells), exact * 0.995f, exact * 1.03f);
        AssertSeamless(cells);
    }

    [Fact]
    public void Rounds_of_different_sizes_meet_at_their_corners_without_gaps()
    {
        // A turret: the front edges reach 3 back, the rest 2; the corners become ellipsoids.
        Int3 min = new(0, 0, 0), max = new(5, 2, 6);
        Dictionary<Int3, BlueprintBlock> cells = Solid("armor_heavy", min, max);
        BoxCarve carve = BoxCarve.All(CarveKind.Round, 2, e => !BoxEdges.IsBottom(e));
        carve.Set(0, CarveKind.Round, 2, 3).Set(8, CarveKind.Round, 2, 3).Set(9, CarveKind.Round, 2, 3).Set(1, CarveKind.Round, 1, 1);
        Carver.Apply(cells, min, max, carve);
        AssertSeamless(cells);
    }

    /// <summary>Across every face between two cells, a point is solid on one side exactly when it is on the other.</summary>
    private static void AssertSeamless(Dictionary<Int3, BlueprintBlock> cells)
    {
        int mismatch = 0, samples = 0;
        foreach ((Int3 cell, BlueprintBlock blk) in cells)
        foreach (Int3 d in new[] { Int3.Right, Int3.Up, Int3.Back })
        {
            if (!cells.TryGetValue(cell + d, out BlueprintBlock nb)) continue;
            BlockShape sa = ShapeOf(blk), sb = ShapeOf(nb);
            Vector3 n = new(d.X, d.Y, d.Z);
            Vector3 u = d.X != 0 ? Vector3.UnitY : Vector3.UnitX, w = Vector3.Cross(n, u);
            for (int i = 0; i < 12; i++)
            for (int j = 0; j < 12; j++)
            {
                Vector3 p = u * ((i + 0.5f) / 12f - 0.5f) + w * ((j + 0.5f) / 12f - 0.5f);
                bool inA = Shapes.Contains(sa, n * 0.499f + p, 0), inB = Shapes.Contains(sb, -n * 0.499f + p, 0);
                samples++;
                if (inA != inB) mismatch++;
            }
        }

        Assert.True(mismatch <= samples / 2000, $"{mismatch} of {samples} samples disagree across cell faces");
    }

    [Fact]
    public void A_long_glacis_is_one_flat_slope_across_its_cells()
    {
        // A hull 4 wide, 2 high, 6 long; the top front edge sloped 2 down and 4 back.
        Int3 min = new(0, 0, 0), max = new(3, 1, 5);
        Dictionary<Int3, BlueprintBlock> cells = Solid("armor_heavy", min, max);
        var carve = new BoxCarve().Set(0, CarveKind.Slope, 2, 4); // top front: 2 down, 4 back
        Carver.Apply(cells, min, max, carve);
        Vector3 expected = Vector3.Normalize(new Vector3(0, 4, -2));
        int slopes = 0;
        foreach (BlueprintBlock b in cells.Values)
        {
            BlockShape s = ShapeOf(b);
            if (s == BlockShape.Cube) continue;
            Shapes.Face f = Shapes.FacesOf(s).Single(x => x.Side == default);
            Assert.True(Vector3.Distance(f.Normal, expected) < 1e-3f);
            slopes++;
        }

        // Per row across: the top two front cells go entirely; the slope crosses two bottom and two top cells.
        Assert.Equal(4 * 4, slopes);
        Assert.Equal(48 - 8, cells.Count);
        // Steel that's left: the box less the wedge cut off (2 high, 4 back, 4 across, halved).
        Assert.InRange(VolumeOf(cells), 48 - 16 - 0.01f, 48 - 16 + 0.01f);
    }

    [Fact]
    public void Carving_leaves_other_blocks_alone_and_carves_carved_blocks_again()
    {
        Int3 min = new(0, 0, 0), max = new(3, 3, 3);
        Dictionary<Int3, BlueprintBlock> cells = Solid("armor_light", min, max);
        cells[new Int3(0, 3, 0)] = new BlueprintBlock("engine_small", new Int3(0, 3, 0));
        cells[new Int3(3, 3, 0)] = new BlueprintBlock("armor_light_slope", new Int3(3, 3, 0));
        Carver.Apply(cells, min, max, BoxCarve.All(CarveKind.Slope, 1, e => BoxEdges.IsTop(e)));
        Assert.Equal("engine_small", cells[new Int3(0, 3, 0)].Id);
        Assert.Equal("armor_light_slope", cells[new Int3(3, 3, 0)].Id);
        string once = cells[new Int3(1, 3, 0)].Id;
        Assert.StartsWith("armor_light~", once);

        // A second carve on top: the cuts add up.
        Carver.Apply(cells, min, max, BoxCarve.All(CarveKind.Slope, 1, e => BoxEdges.IsUpright(e)));
        string corner = cells[new Int3(0, 3, 3)].Id;
        Assert.Equal(3, CarvedShapes.RecipeOf(BlockCatalog.Get(corner).Shape).Length); // top back, top left, back left
        Assert.Equal(once, cells[new Int3(1, 3, 0)].Id);
    }

    [Fact]
    public void A_turrets_foot_on_its_hull_is_not_an_open_edge()
    {
        Dictionary<Int3, BlueprintBlock> cells = Solid("armor_heavy", new Int3(0, 0, 0), new Int3(7, 1, 9));
        foreach (var kv in Solid("armor_heavy", new Int3(2, 2, 3), new Int3(5, 3, 6))) cells[kv.Key] = kv.Value;
        bool[] open = Carver.OpenEdges(cells, new Int3(2, 2, 3), new Int3(5, 3, 6));
        for (int e = 0; e < BoxEdges.Count; e++)
            Assert.Equal(!BoxEdges.IsBottom(e), open[e]);
    }

    [Fact]
    public void Mirroring_a_carved_block_mirrors_its_cuts()
    {
        string id = "airframe~" + CarvedShapes.Encode(new[] { new Carve(CarveKind.Round, Int3.Up, Int3.Left, 2, 1, 0, 0) });
        BlockDef def = BlockCatalog.Get(id);
        BlockDef m = BlockCatalog.MirrorOf(def, 0, out int mo);
        Assert.Equal(0, mo);
        Carve cut = Assert.Single(CarvedShapes.RecipeOf(m.Shape));
        Assert.Equal(Int3.Right, cut.D2);
        BlockDef plain = BlockCatalog.Get("armor_light_slope");
        Assert.Same(plain, BlockCatalog.MirrorOf(plain, 0, out _));
    }

    [Fact]
    public void Shells_strike_carved_plating_on_its_slope()
    {
        // A one-cell 45 degree bevel, hit straight from the front at mid height: it enters through the slope.
        BlockShape s = CarvedShapes.ShapeOf(new[] { new Carve(CarveKind.Slope, Int3.Up, Int3.Forward, 1, 1, 0, 0) });
        Assert.True(Shapes.Intersect(s, new Vector3(0, 0.1f, -3), Vector3.UnitZ, out float t0, out _, out Vector3 n));
        Assert.InRange(t0, 3.09f, 3.11f);
        Assert.True(Vector3.Distance(n, Vector3.Normalize(new Vector3(0, 1, -1))) < 1e-3f);
    }

    [Fact]
    public void Frame_members_are_open_light_steel_that_shells_can_pass_through()
    {
        foreach (string suffix in new[] { "lattice", "beam", "tube", "brace", "cross" })
        {
            BlockDef d = BlockCatalog.Get("structural_steel_" + suffix);
            Assert.Equal("structural_steel", d.BaseId);
            Assert.True(d.MassKg < BlockCatalog.Get("structural_steel").MassKg / 2, suffix);
            foreach (Int3 dir in Int3.Directions) Assert.False(Shapes.CoversFace(d.Shape, 0, dir), suffix);
        }

        Assert.Equal(6, BlockCatalog.VariantsOf(BlockCatalog.Get("structural_steel")).Count);
        Assert.InRange(Shapes.Volume(BlockShape.Lattice), 0.08f, 0.3f);
        // Straight down the middle of a lattice: nothing to hit. Along a chord: steel.
        Assert.False(Shapes.Intersect(BlockShape.Lattice, new Vector3(0, 0, -3), Vector3.UnitZ, out _, out _, out _));
        Assert.True(Shapes.Intersect(BlockShape.Lattice, new Vector3(0.46f, 0.46f, -3), Vector3.UnitZ, out _, out _, out _));
        // A beam's web and flanges, not the gap beside the web.
        Assert.True(Shapes.Intersect(BlockShape.Beam, new Vector3(0, 0, -3), Vector3.UnitZ, out _, out _, out _));
        Assert.False(Shapes.Intersect(BlockShape.Beam, new Vector3(0.2f, 0, -3), Vector3.UnitZ, out _, out _, out _));
        // The tube shades round.
        Assert.Contains(Shapes.FacesOf(BlockShape.Tube), f => f.Normals != null);
    }
}
