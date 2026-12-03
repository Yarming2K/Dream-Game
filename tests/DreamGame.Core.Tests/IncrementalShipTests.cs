using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// A big ship's buoyancy, holes and turret weights followed block by block as blocks come and go (a battleship firing a
/// missile, or losing a block to a hit, used to count all its 150,000 cells again: 50 ms in one go).
/// </summary>
public class IncrementalShipTests
{
    private static Dictionary<Int3, BlockDef> Box(int sx, int sy, int sz)
    {
        var cells = new Dictionary<Int3, BlockDef>();
        BlockDef d = BlockCatalog.Get("armor_light");
        for (int x = 0; x < sx; x++)
        for (int y = 0; y < sy; y++)
        for (int z = 0; z < sz; z++)
            if (x == 0 || y == 0 || z == 0 || x == sx - 1 || y == sy - 1 || z == sz - 1) cells[new Int3(x, y, z)] = d;
        return cells;
    }

    private static IEnumerable<(Int3, float)> Solids(IEnumerable<KeyValuePair<Int3, BlockDef>> cells) =>
        cells.Select(kv => (kv.Key, kv.Value.Displacement * Hydro.CellVolume));

    [Fact]
    public void Taking_cells_away_one_by_one_floats_the_same_as_counting_again()
    {
        var hull = Box(12, 6, 30);
        List<Compartment> comps = Hydro.FindCompartments(hull);
        var followed = new FloatModel(Solids(hull), comps, 2);
        var gone = hull.Keys.Where(c => c.Y == 0 && c.Z < 8).Concat(hull.Keys.Where(c => c.X == 0 && c.Y < 3)).Distinct().ToList();
        foreach (Int3 c in gone) followed.ChangeSolid(c, hull[c].Displacement * Hydro.CellVolume, -1);
        // One comes back (welded).
        followed.ChangeSolid(gone[3], hull[gone[3]].Displacement * Hydro.CellVolume, +1);

        var left = hull.Where(kv => !gone.Contains(kv.Key) || kv.Key == gone[3]).ToList();
        var recount = new FloatModel(Solids(hull), comps, 2);
        recount.SetSolids(Solids(left));
        Assert.Equal(recount.Bricks.Count, followed.Bricks.Count);
        for (int i = 0; i < recount.Bricks.Count; i++)
        {
            Assert.Equal(recount.Bricks[i].Solid, followed.Bricks[i].Solid, 3);
            Assert.Equal(recount.Bricks[i].Bulk, followed.Bricks[i].Bulk, 3);
        }
    }

    [Fact]
    public void Given_its_holes_the_breach_check_matches_looking_over_the_whole_design()
    {
        var hull = Box(6, 5, 10);
        var alive = new HashSet<Int3>(hull.Keys);
        var holes = new List<Int3> { new(0, 1, 4), new(5, 3, 7) };
        foreach (Int3 h in holes) alive.Remove(h);

        List<Compartment> scanned = Hydro.FindCompartments(hull);
        Hydro.UpdateBreaches(scanned, hull, c => alive.Contains(c) && hull[c].Watertight);
        List<Compartment> given = Hydro.FindCompartments(hull);
        var map = given.SelectMany(c => c.Cells.Select(cell => (cell, c))).ToDictionary(x => x.cell, x => x.c);
        Hydro.UpdateBreaches(given, hull, holes, c => map.GetValueOrDefault(c));

        Assert.Equal(scanned.Select(c => (c.Breached, c.Holes)), given.Select(c => (c.Breached, c.Holes)));
        Assert.True(given[0].Breached);
        Assert.Equal(2, given[0].Holes);
    }

    [Fact]
    public void The_grid_keeps_each_sections_weight_and_says_what_came_and_went()
    {
        var m = new GridModel();
        m.Sections.Add(new Section { Id = 1, Kind = SectionKind.Turret, Parent = 0 });
        BlockDef armor = BlockCatalog.Get("armor_light");
        var heard = new List<(BlockInstance, int)>();
        m.Tallied += (b, sign) => heard.Add((b, sign));

        m.Add(armor, new Int3(0, 0, 0), 0);
        BlockInstance t1 = m.Add(armor, new Int3(0, 1, 0), 0, 1);
        m.Add(armor, new Int3(1, 1, 0), 0, 1);
        Assert.Equal(armor.MassKg, m.SectionMassKg(0), 3);
        Assert.Equal(armor.MassKg * 2, m.SectionMassKg(1), 3);

        m.Remove(t1);
        Assert.Equal(armor.MassKg, m.SectionMassKg(1), 3);
        Assert.Equal(m.TotalMassKg(), m.SectionMassKg(0) + m.SectionMassKg(1), 3);
        Assert.Equal(4, heard.Count);
        Assert.Equal((t1, -1), heard[3]);
    }
}

/// <summary>Every vehicle of a design gets its own compartments (the drill's copies shared one set: one holed, all flooded).</summary>
public class OwnCompartmentsTests
{
    [Fact]
    public void Water_let_into_one_copy_stays_out_of_its_sister()
    {
        VehicleAnalysis design = VehicleAnalysis.Analyze(ExampleDesigns.Corsair());
        Assert.NotEmpty(design.Compartments);
        VehicleAnalysis one = design.ForOneVehicle(), two = design.ForOneVehicle();

        one.Compartments[0].Water = 5f;
        one.Compartments[0].Breached = true;
        one.Compartments[0].HoleCells.Add(new Int3(1, 2, 3));

        Assert.Equal(0f, two.Compartments[0].Water);
        Assert.False(two.Compartments[0].Breached);
        Assert.Empty(two.Compartments[0].HoleCells);
        Assert.Equal(0f, design.Compartments[0].Water);
        // The rest is the design's, shared and unchanged.
        Assert.Same(design.Defs, two.Defs);
        Assert.Equal(design.Compartments.Select(c => c.CapacityM3), two.Compartments.Select(c => c.CapacityM3));
        Assert.Equal(design.Compartments[0].Cells, two.Compartments[0].Cells);
    }
}
