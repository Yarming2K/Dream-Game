using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DreamGame.Core;

/// <summary>
/// A shape: a box of plating kept as one thing you can keep changing (a fuselage, a strake, a nose, a hull), not a
/// heap of separate blocks. It's the box, the plating it's made of, how its edges are carved (see
/// <see cref="BoxCarve"/>), whether it's hollow, a row left flat for wings to attach to, and whether it's built on
/// both sides. Its blocks are made from it (<see cref="Shaping.Blocks"/>) and carry its id, so changing the shape
/// remakes them, leaving everything else alone: the parts inside stay where they are and the skin wraps round them.
/// </summary>
public sealed class BlueprintShape
{
    [JsonPropertyName("id")] public int Id { get; set; }

    /// <summary>The plating it's made of (any block that carves: armor, airframe, glazing, concrete...).</summary>
    [JsonPropertyName("block")] public string Block { get; set; } = "airframe";

    [JsonPropertyName("x0")] public int X0 { get; set; }
    [JsonPropertyName("y0")] public int Y0 { get; set; }
    [JsonPropertyName("z0")] public int Z0 { get; set; }
    [JsonPropertyName("x1")] public int X1 { get; set; }
    [JsonPropertyName("y1")] public int Y1 { get; set; }
    [JsonPropertyName("z1")] public int Z1 { get; set; }

    /// <summary>The edges, three numbers each in <see cref="BoxEdges"/> order: 0 uncut, 1 round, 2 bevel; then the two reaches.</summary>
    [JsonPropertyName("edges")] public int[] Edges { get; set; } = new int[BoxEdges.Count * 3];

    /// <summary>A skin one block thick round whatever's inside, instead of solid through.</summary>
    [JsonPropertyName("hollow")] public bool Hollow { get; set; } = true;

    /// <summary>
    /// A row (its height, y) left uncarved the whole length, so wings and strakes attached along it meet a flat
    /// side; or -1 for none.
    /// </summary>
    [JsonPropertyName("flat")] public int FlatRow { get; set; } = -1;

    /// <summary>Built again on the other side, mirrored (left and right), when the box is off to one side.</summary>
    [JsonPropertyName("mirror")] public bool Mirror { get; set; }

    [JsonIgnore]
    public Int3 Min
    {
        get => new(X0, Y0, Z0);
        set => (X0, Y0, Z0) = (value.X, value.Y, value.Z);
    }

    [JsonIgnore]
    public Int3 Max
    {
        get => new(X1, Y1, Z1);
        set => (X1, Y1, Z1) = (value.X, value.Y, value.Z);
    }

    [JsonIgnore] public Int3 Size => Max - Min + new Int3(1, 1, 1);

    /// <summary>The carve its edges describe.</summary>
    [JsonIgnore]
    public BoxCarve Carve
    {
        get
        {
            var c = new BoxCarve();
            int[] e = Edges ?? new int[BoxEdges.Count * 3];
            for (int i = 0; i < BoxEdges.Count && i * 3 + 2 < e.Length; i++)
                if (e[i * 3] is 1 or 2) c.Set(i, e[i * 3] == 1 ? CarveKind.Round : CarveKind.Slope, e[i * 3 + 1], e[i * 3 + 2]);
            return c;
        }
        set
        {
            Edges = new int[BoxEdges.Count * 3];
            for (int i = 0; i < BoxEdges.Count; i++)
            {
                if (value.Kind[i] is not CarveKind k) continue;
                Edges[i * 3] = k == CarveKind.Slope ? 2 : 1;
                Edges[i * 3 + 1] = value.ReachA[i];
                Edges[i * 3 + 2] = value.ReachB[i];
            }
        }
    }

    public BlueprintShape Clone()
    {
        var s = (BlueprintShape)MemberwiseClone();
        s.Edges = (int[])(Edges ?? new int[BoxEdges.Count * 3]).Clone();
        return s;
    }
}

/// <summary>Making a shape's blocks, remaking them when it changes, and baking it into plain blocks.</summary>
public static class Shaping
{
    /// <summary>The biggest a shape's box may be along any side (cells).</summary>
    public const int MaxSide = 96;

    /// <summary>The boxes a shape fills, each with its carve: its own, and its mirror image if it's mirrored and off to one side.</summary>
    public static List<(Int3 Min, Int3 Max, BoxCarve Carve)> Boxes(BlueprintShape s)
    {
        var list = new List<(Int3, Int3, BoxCarve)> { (s.Min, s.Max, s.Carve) };
        if (s.Mirror && (s.Max.X < 0 || s.Min.X > 0))
            list.Add((new Int3(-s.Max.X, s.Min.Y, s.Min.Z), new Int3(-s.Min.X, s.Max.Y, s.Max.Z), s.Carve.MirroredX()));
        return list;
    }

    /// <summary>
    /// The shape's blocks: its box filled with its plating wherever <paramref name="taken"/> says the cell is free
    /// (the parts inside stay where they are), carved (but for its flat row), then hollowed if it's hollow: every
    /// block hidden on all six sides (by the shape's own plating, or by what's inside it) is left out, so only a
    /// skin is left. Each block carries the shape's id.
    /// </summary>
    public static List<BlueprintBlock> Blocks(BlueprintShape s, Func<Int3, bool> taken)
    {
        var all = new List<BlueprintBlock>();
        if (!BlockCatalog.TryGet(s.Block, out BlockDef plating) || !Carver.CanCarve(plating)) return all;
        foreach ((Int3 lo, Int3 hi, BoxCarve carve) in Boxes(s))
        {
            Int3 size = hi - lo + new Int3(1, 1, 1);
            if (size.X > MaxSide || size.Y > MaxSide || size.Z > MaxSide || size.X < 1 || size.Y < 1 || size.Z < 1) continue;
            var cells = new Dictionary<Int3, BlueprintBlock>();
            bool Inside(Int3 c) => c.X >= lo.X && c.Y >= lo.Y && c.Z >= lo.Z && c.X <= hi.X && c.Y <= hi.Y && c.Z <= hi.Z;
            for (int x = lo.X; x <= hi.X; x++)
            for (int y = lo.Y; y <= hi.Y; y++)
            for (int z = lo.Z; z <= hi.Z; z++)
            {
                var c = new Int3(x, y, z);
                if (!taken(c)) cells[c] = new BlueprintBlock(s.Block, c) { Shape = s.Id };
            }

            // Carve every row but the flat one: the cuts are worked out from the whole box, so the curve is the same.
            var cut = cells.Where(kv => kv.Key.Y != s.FlatRow).ToDictionary(kv => kv.Key, kv => kv.Value);
            Carver.Apply(cut, lo, hi, carve);
            foreach (Int3 c in cells.Keys.ToList())
            {
                if (c.Y == s.FlatRow) continue;
                if (cut.TryGetValue(c, out BlueprintBlock b)) cells[c] = new BlueprintBlock(b.Id, c, b.O) { Shape = s.Id };
                else cells.Remove(c);
            }

            if (s.Hollow)
            {
                // Hidden on all six sides: each neighbour is inside the box and either the shape's own plating that
                // covers the face between them, or something else that's inside (a part, an engine, a tank).
                bool Covers(Int3 c, Int3 dir)
                {
                    Int3 n = c + dir;
                    if (!Inside(n)) return false;
                    if (cells.TryGetValue(n, out BlueprintBlock nb)) return Shapes.CoversFace(BlockCatalog.Get(nb.Id).Shape, nb.O, -dir);
                    return taken(n);
                }

                var hidden = new List<Int3>();
                foreach ((Int3 c, BlueprintBlock b) in cells)
                    if (BlockCatalog.Get(b.Id).Shape == BlockShape.Cube && Int3.Directions.All(d => Covers(c, d)))
                        hidden.Add(c);
                foreach (Int3 c in hidden) cells.Remove(c);
            }

            all.AddRange(cells.Values);
        }

        return all;
    }

    /// <summary>A change to a design's cells: what was in the cell, and what is now (either may be null).</summary>
    public readonly record struct CellChange(Int3 Cell, BlueprintBlock Before, BlueprintBlock After);

    /// <summary>
    /// Remakes a shape's blocks in a design: takes away every block it made before, then makes them again from the
    /// shape as it is now. Everything else is left where it is. Says what changed, cell by cell.
    /// </summary>
    public static List<CellChange> Remake(Dictionary<Int3, BlueprintBlock> cells, BlueprintShape s)
    {
        var changes = new List<CellChange>();
        foreach ((Int3 c, BlueprintBlock b) in cells.Where(kv => kv.Value.Shape == s.Id && kv.Value.Cell == kv.Key).ToList())
        {
            cells.Remove(c);
            changes.Add(new CellChange(c, b, null));
        }

        foreach (BlueprintBlock b in Blocks(s, c => cells.ContainsKey(c)))
        {
            cells[b.Cell] = b;
            changes.Add(new CellChange(b.Cell, null, b));
        }

        return changes;
    }

    /// <summary>Takes a shape's blocks out of a design (to delete the shape), saying what changed.</summary>
    public static List<CellChange> Clear(Dictionary<Int3, BlueprintBlock> cells, int shapeId)
    {
        var changes = new List<CellChange>();
        foreach ((Int3 c, BlueprintBlock b) in cells.Where(kv => kv.Value.Shape == shapeId && kv.Value.Cell == kv.Key).ToList())
        {
            cells.Remove(c);
            changes.Add(new CellChange(c, b, null));
        }

        return changes;
    }

    /// <summary>Bakes a shape into plain blocks: the same blocks, no longer remade when the shape changes.</summary>
    public static List<CellChange> Bake(Dictionary<Int3, BlueprintBlock> cells, int shapeId)
    {
        var changes = new List<CellChange>();
        foreach ((Int3 c, BlueprintBlock b) in cells.Where(kv => kv.Value.Shape == shapeId && kv.Value.Cell == kv.Key).ToList())
        {
            var plain = new BlueprintBlock(b.Id, c, b.O);
            cells[c] = plain;
            changes.Add(new CellChange(c, b, plain));
        }

        return changes;
    }

    /// <summary>A sensible first carve for a new shape of this size: every edge rounded a third of the way in, at most 4.</summary>
    public static BoxCarve DefaultCarve(Int3 size)
    {
        int down = Math.Clamp(size.Y / 3, 1, 4), across = Math.Clamp(Math.Min(size.X, size.Z) / 3, 1, 4);
        var c = new BoxCarve();
        for (int e = 0; e < BoxEdges.Count; e++)
            c.Set(e, CarveKind.Round, BoxEdges.IsUpright(e) ? across : down, across);
        return c;
    }
}
