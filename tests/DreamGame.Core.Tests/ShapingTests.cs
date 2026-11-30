using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// Shapes you keep changing: a box of plating, carved and hollow, remade from its settings whenever they change,
/// leaving the parts inside it (and everything else) where they are.
/// </summary>
public class ShapingTests
{
    private static BlueprintShape Body(int id = 1) => new()
    {
        Id = id, Block = "airframe", Min = new Int3(-2, 1, -6), Max = new Int3(2, 4, 6),
        Carve = new BoxCarve().Set(2, CarveKind.Round, 2, 2).Set(3, CarveKind.Round, 2, 2).Set(6, CarveKind.Round, 1, 1).Set(7, CarveKind.Round, 1, 1)
            .Set(0, CarveKind.Round, 1, 3).Set(1, CarveKind.Round, 1, 3),
    };

    private static bool Inside(Int3 c, BlueprintShape s) =>
        c.X >= s.Min.X && c.Y >= s.Min.Y && c.Z >= s.Min.Z && c.X <= s.Max.X && c.Y <= s.Max.Y && c.Z <= s.Max.Z;

    [Fact]
    public void A_shape_is_a_carved_skin_round_an_empty_middle()
    {
        BlueprintShape s = Body();
        List<BlueprintBlock> blocks = Shaping.Blocks(s, _ => false);
        Assert.All(blocks, b => Assert.Equal(1, b.Shape));
        Assert.All(blocks, b => Assert.True(Inside(b.Cell, s)));
        // Carved round, not a box: well over a hundred carved blocks, its upper corners cut down to slivers.
        Assert.True(blocks.Count(b => b.Id.Contains('~')) > 100);
        Assert.Contains(blocks, b => b.Cell == new Int3(-2, 4, 0) && b.Id.Contains('~'));
        // Hollow: far fewer blocks than the solid box (5 × 4 × 13 = 260), and the middle is empty.
        Assert.True(blocks.Count < 200, $"{blocks.Count} blocks");
        Assert.DoesNotContain(blocks, b => b.Cell == new Int3(0, 2, 0));
        // But no hole in the skin: every block left out of the box is either cut away by the carve (outside the
        // curve) or hidden on all six sides by plating that covers them.
        var map = blocks.ToDictionary(b => b.Cell);
        var solid = Shaping.Blocks(new BlueprintShape { Id = 1, Block = s.Block, Min = s.Min, Max = s.Max, Edges = s.Edges, Hollow = false }, _ => false)
            .ToDictionary(b => b.Cell);
        foreach (Int3 gone in solid.Keys.Where(c => !map.ContainsKey(c)))
            foreach (Int3 d in Int3.Directions)
            {
                Int3 n = gone + d;
                Assert.True(map.TryGetValue(n, out BlueprintBlock nb) && Shapes.CoversFace(BlockCatalog.Get(nb.Id).Shape, nb.O, -d) || solid.ContainsKey(n) && !map.ContainsKey(n),
                    $"{gone} shows through toward {n}");
            }
    }

    [Fact]
    public void Remaking_a_stretched_shape_leaves_the_parts_inside_and_everything_else_alone()
    {
        BlueprintShape s = Body();
        var cells = new Dictionary<Int3, BlueprintBlock>();
        // An engine inside the body and a wing beside it, placed before the shape.
        var engine = new BlueprintBlock("jet_core", new Int3(0, 2, 0));
        var wing = new BlueprintBlock("wing", new Int3(3, 2, 0));
        cells[engine.Cell] = engine;
        cells[wing.Cell] = wing;
        Shaping.Remake(cells, s);
        Assert.Same(engine, cells[engine.Cell]);
        Assert.Same(wing, cells[wing.Cell]);
        int before = cells.Values.Count(b => b.Shape == 1);

        // Stretch it two cells back: the old blocks go, the new ones fill the longer box, the parts stay.
        s.Max = s.Max + new Int3(0, 0, 2);
        List<Shaping.CellChange> changes = Shaping.Remake(cells, s);
        Assert.NotEmpty(changes);
        Assert.Same(engine, cells[engine.Cell]);
        Assert.Same(wing, cells[wing.Cell]);
        Assert.Contains(cells.Values, b => b.Shape == 1 && b.Z == 8);
        Assert.True(cells.Values.Count(b => b.Shape == 1) > before);
        Assert.All(cells.Values.Where(b => b.Shape == 1), b => Assert.True(Inside(b.Cell, s)));
    }

    [Fact]
    public void The_flat_row_is_left_uncarved_for_wings_to_attach_to()
    {
        BlueprintShape s = Body();
        s.Carve = Shaping.DefaultCarve(s.Size);
        s.FlatRow = 2;
        List<BlueprintBlock> blocks = Shaping.Blocks(s, _ => false);
        Assert.All(blocks.Where(b => b.Y == 2), b => Assert.Equal("airframe", b.Id));
        Assert.Contains(blocks, b => b.Y == 2 && b.X == 2 && b.Z == 0);
        Assert.Contains(blocks, b => b.Y != 2 && b.Id.Contains('~'));
    }

    [Fact]
    public void A_mirrored_shape_is_built_on_both_sides()
    {
        var strake = new BlueprintShape
        {
            Id = 2, Block = "airframe", Min = new Int3(3, 2, -4), Max = new Int3(4, 2, 2), Mirror = true, Hollow = false,
            Carve = new BoxCarve().Set(3, CarveKind.Round, 1, 1).Set(7, CarveKind.Round, 1, 1).Set(9, CarveKind.Slope, 2, 6),
        };
        var right = Shaping.Blocks(strake, _ => false).Where(b => b.X > 0).ToDictionary(b => b.Cell);
        var left = Shaping.Blocks(strake, _ => false).Where(b => b.X < 0).ToDictionary(b => b.Cell);
        Assert.Equal(right.Count, left.Count);
        foreach ((Int3 c, BlueprintBlock b) in right)
        {
            BlueprintBlock m = left[new Int3(-c.X, c.Y, c.Z)];
            Assert.Equal(b.Id.Contains('~'), m.Id.Contains('~'));
        }

        // A shape across the middle is its own mirror image: built once.
        BlueprintShape body = Body();
        body.Mirror = true;
        Assert.Equal(Shaping.Blocks(Body(), _ => false).Count, Shaping.Blocks(body, _ => false).Count);
    }

    [Fact]
    public void Shapes_and_their_blocks_are_saved_and_baking_makes_plain_blocks()
    {
        BlueprintShape s = Body(7);
        var cells = new Dictionary<Int3, BlueprintBlock>();
        Shaping.Remake(cells, s);
        Blueprint bp = Blueprint.FromCellMap("Shaped", cells.Values);
        bp.Shapes = new List<BlueprintShape> { s };
        Blueprint back = Blueprint.FromJson(bp.ToJson());
        BlueprintShape t = Assert.Single(back.Shapes);
        Assert.Equal(s.Min, t.Min);
        Assert.Equal(s.Max, t.Max);
        Assert.Equal(s.Edges, t.Edges);
        Assert.Equal(cells.Count, back.Blocks.Count(b => b.Shape == 7));

        // Blocks of a shape that isn't in the file load as plain blocks.
        back.Shapes = null;
        Assert.All(Blueprint.FromJson(back.ToJson()).Blocks, b => Assert.Equal(0, b.Shape));

        List<Shaping.CellChange> baked = Shaping.Bake(cells, 7);
        Assert.Equal(cells.Count, baked.Count);
        Assert.All(cells.Values, b => Assert.Equal(0, b.Shape));
    }
}
