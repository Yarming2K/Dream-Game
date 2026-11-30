using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

public class HullMesherTests
{
    private const float Cs = Blueprint.CellSize;

    /// <summary>A grid of plain armor cells (material 0), each its own block, plus optional other occupied cells.</summary>
    private sealed class Grid : IHullGrid
    {
        public readonly HashSet<Int3> Armor = new();
        public readonly HashSet<Int3> Other = new();
        public readonly Dictionary<Int3, Int3> CoveredFaces = new();
        public int SurfaceAt(Int3 c) => Armor.Contains(c) ? 0 : -1;
        public int PanelAt(Int3 c) => c.GetHashCode();
        public bool CoversFace(Int3 c, Int3 dir) => Armor.Contains(c) || (CoveredFaces.TryGetValue(c, out Int3 d) && d == dir);
        public bool Occupied(Int3 c) => Armor.Contains(c) || Other.Contains(c);
        public float BevelOf(int material) => 0.022f;
    }

    private static HullMesher.Surface Mesh(Grid g) => HullMesher.Build(g.Armor, g, Cs, weathering: false)[0];

    /// <summary>A grid of real blocks (carved ones too), as the game's grids are.</summary>
    private sealed class BlockGrid : IHullGrid
    {
        public readonly Dictionary<Int3, BlueprintBlock> Cells;
        public BlockGrid(Dictionary<Int3, BlueprintBlock> cells) => Cells = cells;
        private BlockDef Def(Int3 c) => Cells.TryGetValue(c, out BlueprintBlock b) ? BlockCatalog.Get(b.Id) : null;
        public int SurfaceAt(Int3 c) => Def(c) is { } d && BlockModels.IsSurface(d) ? 0 : -1;
        public int PanelAt(Int3 c) => c.GetHashCode();
        public bool CoversFace(Int3 c, Int3 dir) => Def(c) is { } d && Shapes.CoversFace(d.Shape, Cells[c].O, dir);
        public bool Occupied(Int3 c) => Cells.ContainsKey(c);
        public float BevelOf(int material) => 0.022f;

        public BlockShape ShapeAt(Int3 c, out int orientation)
        {
            orientation = Cells.TryGetValue(c, out BlueprintBlock b) ? b.O : 0;
            return Def(c)?.Shape ?? BlockShape.Cube;
        }
    }

    [Fact]
    public void A_carved_ball_is_a_closed_smooth_casting()
    {
        var cells = new Dictionary<Int3, BlueprintBlock>();
        for (int x = 0; x < 6; x++)
        for (int y = 0; y < 6; y++)
        for (int z = 0; z < 6; z++)
            cells[new Int3(x, y, z)] = new BlueprintBlock("armor_heavy", new Int3(x, y, z));
        Carver.Apply(cells, new Int3(0, 0, 0), new Int3(5, 5, 5), BoxCarve.All(CarveKind.Round, 3));
        HullMesher.Surface s = HullMesher.Build(cells.Keys, new BlockGrid(cells), Cs, weathering: false)[0];
        AssertNoHoles(s, new Vector3(1.25f, 1.25f, 1.25f), 1.45f); // cells 0 to 5: centre 2.5 cells, radius 3
        Assert.Equal(s.Positions.Count, s.Curved.Count);
        // All of its outside is curve.
        Assert.True(s.Curved.Count(c => c > 0.5f) > s.Curved.Count * 0.9f);
        // Faces buried between two carved cells are left out: far fewer triangles than every cell drawn whole.
        int all = cells.Values.Sum(b => Shapes.FacesOf(BlockCatalog.Get(b.Id).Shape).Sum(f => f.Points.Count - 2));
        Assert.True(s.Triangles < all * 0.75f, $"{s.Triangles} of {all}");
    }

    /// <summary>
    /// No holes: rays from every side at a curved surface (whose cells each work out their own corners, so edges can
    /// disagree by a hair) all strike the outside of a face first, never the inside of the far wall through a gap.
    /// </summary>
    private static void AssertNoHoles(HullMesher.Surface s, Vector3 center, float radius)
    {
        var rng = new System.Random(7);
        for (int i = 0; i < 3000; i++)
        {
            Vector3 d = Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f));
            Vector3 side = Vector3.Normalize(Vector3.Cross(d, new Vector3(0.3f, 1f, 0.2f)));
            Vector3 up = Vector3.Cross(d, side);
            float a = (float)rng.NextDouble() * 6.283f, r = (float)System.Math.Sqrt(rng.NextDouble()) * radius * 0.95f;
            Vector3 o = center - d * 10f + side * (r * System.MathF.Cos(a)) + up * (r * System.MathF.Sin(a));
            float best = float.MaxValue;
            Vector3 bestN = default;
            for (int t = 0; t < s.Indices.Count; t += 3)
            {
                Vector3 p0 = s.Positions[s.Indices[t]], e1 = s.Positions[s.Indices[t + 1]] - p0, e2 = s.Positions[s.Indices[t + 2]] - p0;
                Vector3 pv = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, pv);
                if (System.MathF.Abs(det) < 1e-12f) continue;
                Vector3 tv = o - p0;
                float u = Vector3.Dot(tv, pv) / det;
                if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(tv, e1);
                float v = Vector3.Dot(d, q) / det;
                if (v < 0 || u + v > 1) continue;
                float dist = Vector3.Dot(e2, q) / det;
                if (dist > 0 && dist < best)
                {
                    best = dist;
                    bestN = Vector3.Cross(e1, e2);
                }
            }

            Assert.True(best < float.MaxValue, $"ray {i} missed the surface entirely");
            Assert.True(Vector3.Dot(bestN, d) < 0, $"ray {i} went through a hole at {o + d * best}");
        }
    }

    /// <summary>
    /// The surface is closed: after splitting every triangle edge at any vertex lying on it (T-junctions
    /// are fine), each piece of edge is crossed the same number of times in each direction.
    /// </summary>
    private static void AssertWatertight(HullMesher.Surface s, float ignoreShorter = 0f)
    {
        static (int, int, int) K(Vector3 p) => ((int)System.MathF.Round(p.X * 10000), (int)System.MathF.Round(p.Y * 10000), (int)System.MathF.Round(p.Z * 10000));
        var verts = s.Positions.Select(K).Distinct().Select(k => new Vector3(k.Item1, k.Item2, k.Item3) / 10000f).ToList();
        var edges = new Dictionary<((int, int, int), (int, int, int)), int>();
        for (int t = 0; t < s.Indices.Count; t += 3)
        {
            Vector3 n = s.Normals[s.Indices[t]];
            Vector3 p0 = s.Positions[s.Indices[t]], p1 = s.Positions[s.Indices[t + 1]], p2 = s.Positions[s.Indices[t + 2]];
            if (Vector3.Cross(p1 - p0, p2 - p0).Length() < 1e-7f) continue;
            for (int i = 0; i < 3; i++)
            {
                Vector3 a = s.Positions[s.Indices[t + i]], b = s.Positions[s.Indices[t + (i + 1) % 3]];
                Vector3 d = b - a;
                float len2 = d.LengthSquared();
                var cuts = new List<float> { 0f, 1f };
                foreach (Vector3 q in verts)
                {
                    float f = Vector3.Dot(q - a, d) / len2;
                    if (f <= 1e-4f || f >= 1 - 1e-4f) continue;
                    if ((a + d * f - q).LengthSquared() < 1e-8f) cuts.Add(f);
                }

                cuts.Sort();
                for (int k = 0; k + 1 < cuts.Count; k++)
                {
                    var key = (K(a + d * cuts[k]), K(a + d * cuts[k + 1]));
                    if (key.Item1 == key.Item2) continue;
                    edges[key] = edges.GetValueOrDefault(key) + 1;
                }
            }
        }

        foreach (((var a, var b), int n) in edges)
        {
            float len = new Vector3(a.Item1 - b.Item1, a.Item2 - b.Item2, a.Item3 - b.Item3).Length() / 10000f;
            if (len < ignoreShorter) continue;
            Assert.True(n == edges.GetValueOrDefault((b, a)), $"open edge {a} -> {b}: {n} vs {edges.GetValueOrDefault((b, a))}");
        }
    }

    private static float Volume(HullMesher.Surface s)
    {
        float v = 0;
        for (int t = 0; t < s.Indices.Count; t += 3)
            v += Vector3.Dot(s.Positions[s.Indices[t]], Vector3.Cross(s.Positions[s.Indices[t + 1]], s.Positions[s.Indices[t + 2]])) / 6f;
        return v;
    }

    [Fact]
    public void ALoneBlockIsAChamferedCube()
    {
        var g = new Grid();
        g.Armor.Add(Int3.Zero);
        HullMesher.Surface s = Mesh(g);
        Assert.Equal(6 * 2 + 12 * 2 + 8, s.Triangles);
        AssertWatertight(s);
        float vol = Volume(s);
        Assert.InRange(vol, Cs * Cs * Cs * 0.97f, Cs * Cs * Cs);
    }

    [Fact]
    public void ChamfersAreMarkedAsEdges()
    {
        var g = new Grid();
        g.Armor.Add(Int3.Zero);
        g.Armor.Add(new Int3(1, 0, 0));
        HullMesher.Surface s = Mesh(g);
        Assert.Equal(s.Positions.Count, s.Edge.Count);
        Assert.Equal(s.Positions.Count, s.Curved.Count);
        // Chamfer strips and corner triangles are marked; the flat faces aren't.
        for (int i = 0; i < s.Positions.Count; i++)
        {
            Vector3 n = s.Normals[i];
            bool flat = MathF.Abs(n.X) > 0.99f || MathF.Abs(n.Y) > 0.99f || MathF.Abs(n.Z) > 0.99f;
            Assert.Equal(flat ? 0f : 1f, s.Edge[i]);
        }
    }

    [Fact]
    public void NeighborsMergeIntoOnePlate()
    {
        var g = new Grid();
        for (int x = 0; x < 4; x++)
        for (int z = 0; z < 3; z++)
            g.Armor.Add(new Int3(x, 0, z));
        HullMesher.Surface s = Mesh(g);
        AssertWatertight(s);
        Assert.InRange(Volume(s), 12 * Cs * Cs * Cs * 0.97f, 12 * Cs * Cs * Cs);
        // No faces inside the plate: every triangle lies on the outside of its 2 m × 1.5 m × 0.5 m box.
        foreach (Vector3 p in s.Positions)
        {
            bool onSkin = p.Y > Cs * 0.5f - 0.03f || p.Y < -Cs * 0.5f + 0.03f || p.X < -Cs * 0.5f + 0.03f || p.X > 3.5f * Cs - 0.03f ||
                          p.Z < -Cs * 0.5f + 0.03f || p.Z > 2.5f * Cs - 0.03f;
            Assert.True(onSkin, $"vertex {p} is inside the plate");
        }

        // A lone block per cell would have taken 12 × 44 triangles.
        Assert.True(s.Triangles < 12 * 44 / 2);
    }

    [Fact]
    public void AnLShapeAndAStepStayClosed()
    {
        var g = new Grid();
        foreach (Int3 c in new[] { new Int3(0, 0, 0), new Int3(1, 0, 0), new Int3(1, 1, 0), new Int3(0, 0, 1), new Int3(2, 1, 0), new Int3(2, 2, 1) })
            g.Armor.Add(c);
        AssertWatertight(Mesh(g));
    }

    [Fact]
    public void TrianglesFaceOutward()
    {
        var g = new Grid();
        g.Armor.Add(Int3.Zero);
        g.Armor.Add(new Int3(0, 1, 0));
        HullMesher.Surface s = Mesh(g);
        for (int t = 0; t < s.Indices.Count; t += 3)
        {
            Vector3 a = s.Positions[s.Indices[t]], b = s.Positions[s.Indices[t + 1]], c = s.Positions[s.Indices[t + 2]];
            Vector3 n = s.Normals[s.Indices[t]];
            Assert.True(Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0);
            // Normals point away from the middle of the two-block column.
            Assert.True(Vector3.Dot((a + b + c) / 3f - new Vector3(0, Cs * 0.5f, 0), n) > 0);
        }
    }

    [Fact]
    public void AFaceAgainstAFullNeighborFaceIsDropped()
    {
        var g = new Grid();
        g.Armor.Add(Int3.Zero);
        g.Other.Add(new Int3(0, 1, 0));
        g.CoveredFaces[new Int3(0, 1, 0)] = new Int3(0, -1, 0);
        HullMesher.Surface s = Mesh(g);
        Assert.DoesNotContain(s.Positions.Select((p, i) => (p, n: s.Normals[i])), x => x.n == Vector3.UnitY);
    }

    [Fact]
    public void CornersCrowdedByNeighborsAreDarker()
    {
        var g = new Grid();
        g.Armor.Add(Int3.Zero);
        g.Other.Add(new Int3(1, 0, 0));
        g.Other.Add(new Int3(1, 1, 0));
        HullMesher.Surface s = Mesh(g);
        // The top face's corners next to the occupied cell above-right are shaded; the far ones aren't.
        var top = Enumerable.Range(0, s.Positions.Count).Where(i => s.Normals[i] == Vector3.UnitY).ToList();
        float near = top.Where(i => s.Positions[i].X > 0).Max(i => s.Shade[i]);
        float far = top.Where(i => s.Positions[i].X < 0).Min(i => s.Shade[i]);
        Assert.True(near < far);
    }

    [Fact]
    public void EveryExampleDesignMeshesClosedAtItsSurfaceBlocks()
    {
        foreach (Blueprint bp in ExampleDesigns.All.Where(b => !b.Name.StartsWith("Colossus")))
        {
            VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
            var surface = new HashSet<Int3>(a.Defs.Where(kv => BlockModels.IsSurface(kv.Value)).Select(kv => kv.Key));
            var g = new Grid();
            foreach (Int3 c in surface) g.Armor.Add(c);
            foreach (Int3 c in a.Defs.Keys) if (!surface.Contains(c)) g.Other.Add(c);
            if (g.Armor.Count == 0) continue;
            HullMesher.Surface s = Mesh(g);
            Assert.True(s.Triangles > 0, bp.Name);
            AssertWatertight(s);
        }
    }

    [Fact]
    public void RandomClumpsAreAlwaysClosed()
    {
        var rng = new System.Random(7);
        for (int trial = 0; trial < 300; trial++)
        {
            var g = new Grid();
            int n = rng.Next(1, 30);
            for (int i = 0; i < n; i++) g.Armor.Add(new Int3(rng.Next(0, 4), rng.Next(0, 4), rng.Next(0, 4)));
            // Some trials have other blocks about that don't merge, and some slope faces.
            for (int i = 0; i < rng.Next(0, 6); i++)
            {
                var c = new Int3(rng.Next(-1, 5), rng.Next(-1, 5), rng.Next(-1, 5));
                if (g.Armor.Contains(c)) continue;
                g.Other.Add(c);
            }

            AssertWatertight(Mesh(g));
        }
    }
}
