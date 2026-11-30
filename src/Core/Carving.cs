using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace DreamGame.Core;

/// <summary>What a cut does to the edge or corner of a box.</summary>
public enum CarveKind
{
    /// <summary>A flat bevel: a slope from one face to the other.</summary>
    Slope,

    /// <summary>A rounded edge (a quarter circle, or a quarter ellipse when the two reaches differ).</summary>
    Round,

    /// <summary>A rounded corner where three rounded edges meet (an eighth of a sphere or ellipsoid).</summary>
    Dome,
}

/// <summary>
/// One cut through one cell of a carved block, in that cell's own frame. A cut belongs to the edge (or corner)
/// of a box drawn round a whole part of a design: <see cref="D1"/>, <see cref="D2"/> (and <see cref="D3"/> for a
/// dome) are the box faces that meet there, pointing out; <see cref="R1"/>... say how far back from each face the
/// cut reaches, in cells; <see cref="K1"/>... how far back this cell sits from each face (0: right against it).
/// So the same cut across many cells makes one smooth slope or curve, however big.
/// </summary>
public readonly struct Carve : IEquatable<Carve>
{
    public readonly CarveKind Kind;
    public readonly Int3 D1, D2, D3;
    public readonly int R1, R2, R3, K1, K2, K3;

    public Carve(CarveKind kind, Int3 d1, Int3 d2, int r1, int r2, int k1, int k2)
    {
        Kind = kind == CarveKind.Dome ? CarveKind.Round : kind;
        D1 = d1;
        D2 = d2;
        D3 = default;
        R1 = r1;
        R2 = r2;
        R3 = 0;
        K1 = k1;
        K2 = k2;
        K3 = 0;
    }

    public Carve(Int3 d1, Int3 d2, Int3 d3, int r1, int r2, int r3, int k1, int k2, int k3)
    {
        Kind = CarveKind.Dome;
        D1 = d1;
        D2 = d2;
        D3 = d3;
        R1 = r1;
        R2 = r2;
        R3 = r3;
        K1 = k1;
        K2 = k2;
        K3 = k3;
    }

    public bool Equals(Carve o) => Kind == o.Kind && D1 == o.D1 && D2 == o.D2 && D3 == o.D3 && R1 == o.R1 && R2 == o.R2 && R3 == o.R3 &&
                                   K1 == o.K1 && K2 == o.K2 && K3 == o.K3;

    public override bool Equals(object obj) => obj is Carve c && Equals(c);
    public override int GetHashCode() => HashCode.Combine(Kind, D1, D2, D3, HashCode.Combine(R1, R2, R3, K1, K2, K3));

    /// <summary>The same cut turned by a block orientation (for a carved block that has been turned).</summary>
    public Carve Turned(int orientation)
    {
        Int3 a = Orientations.Apply(orientation, D1), b = Orientations.Apply(orientation, D2);
        return Kind == CarveKind.Dome
            ? new Carve(a, b, Orientations.Apply(orientation, D3), R1, R2, R3, K1, K2, K3)
            : new Carve(Kind, a, b, R1, R2, K1, K2);
    }

    /// <summary>The mirror image of the cut across the cell's own X = 0 plane.</summary>
    public Carve MirroredX()
    {
        static Int3 M(Int3 d) => new(-d.X, d.Y, d.Z);
        return Kind == CarveKind.Dome ? new Carve(M(D1), M(D2), M(D3), R1, R2, R3, K1, K2, K3) : new Carve(Kind, M(D1), M(D2), R1, R2, K1, K2);
    }
}

/// <summary>
/// Carved shapes: any cell of plain plating cut by the slopes, rounded edges and domes of a box drawn round a
/// part of a design (see <see cref="Carver"/>). A carved cell's shape is the cell cut by every one of its cuts, so
/// it is always one convex piece; the same cut over many cells meets up exactly, cell to cell. Each distinct
/// recipe gets a <see cref="BlockShape"/> number of its own while the game runs, so everything that reads shapes
/// (shells, colliders, the hull surface, the builder) treats carved blocks like any other shape. A carved block's
/// id is its plating's id, a tilde and its recipe's code (<c>armor_heavy~ryZ1100</c>), so blueprints keep them.
/// </summary>
public static class CarvedShapes
{
    /// <summary>Shape numbers from here up are carved shapes (the named shapes sit far below).</summary>
    public const int Base = 1 << 20;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> ByCode = new(StringComparer.Ordinal);
    private static readonly List<string> Codes = new();
    private static readonly List<Carve[]> Recipes = new();

    public static bool IsCarved(BlockShape s) => (int)s >= Base;

    /// <summary>The shape for a recipe code, made the first time it's asked for. False if the code doesn't read.</summary>
    public static bool TryShapeOf(string code, out BlockShape shape)
    {
        shape = BlockShape.Cube;
        if (string.IsNullOrEmpty(code)) return false;
        lock (Gate)
        {
            if (ByCode.TryGetValue(code, out int i))
            {
                shape = (BlockShape)(Base + i);
                return true;
            }
        }

        if (!TryDecode(code, out Carve[] carves)) return false;
        lock (Gate)
        {
            if (!ByCode.TryGetValue(code, out int i))
            {
                i = Codes.Count;
                Codes.Add(code);
                Recipes.Add(carves);
                ByCode[code] = i;
            }

            shape = (BlockShape)(Base + i);
            return true;
        }
    }

    /// <summary>The shape for a set of cuts (in the cell's own frame).</summary>
    public static BlockShape ShapeOf(IEnumerable<Carve> carves)
    {
        TryShapeOf(Encode(carves), out BlockShape s);
        return s;
    }

    public static string CodeOf(BlockShape s)
    {
        lock (Gate) return Codes[(int)s - Base];
    }

    public static Carve[] RecipeOf(BlockShape s)
    {
        lock (Gate) return Recipes[(int)s - Base];
    }

    // ------------------------------------------------------------------ codes

    private const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

    private static char DirChar(Int3 d) => d.X > 0 ? 'x' : d.X < 0 ? 'X' : d.Y > 0 ? 'y' : d.Y < 0 ? 'Y' : d.Z > 0 ? 'z' : 'Z';

    private static bool TryDir(char c, out Int3 d)
    {
        d = c switch
        {
            'x' => new Int3(1, 0, 0), 'X' => new Int3(-1, 0, 0), 'y' => new Int3(0, 1, 0), 'Y' => new Int3(0, -1, 0),
            'z' => new Int3(0, 0, 1), 'Z' => new Int3(0, 0, -1), _ => default,
        };
        return d != default;
    }

    private static string CodeOf(Carve c)
    {
        var sb = new StringBuilder(9);
        sb.Append(c.Kind switch { CarveKind.Slope => 's', CarveKind.Round => 'r', _ => 'd' });
        sb.Append(DirChar(c.D1)).Append(DirChar(c.D2));
        if (c.Kind == CarveKind.Dome) sb.Append(DirChar(c.D3));
        sb.Append(Digits[Math.Clamp(c.R1, 0, 35)]).Append(Digits[Math.Clamp(c.R2, 0, 35)]);
        if (c.Kind == CarveKind.Dome) sb.Append(Digits[Math.Clamp(c.R3, 0, 35)]);
        sb.Append(Digits[Math.Clamp(c.K1, 0, 35)]).Append(Digits[Math.Clamp(c.K2, 0, 35)]);
        if (c.Kind == CarveKind.Dome) sb.Append(Digits[Math.Clamp(c.K3, 0, 35)]);
        return sb.ToString();
    }

    /// <summary>A recipe's code: its cuts' codes in a fixed order, so the same cuts always give the same code.</summary>
    public static string Encode(IEnumerable<Carve> carves) =>
        string.Join(".", carves.Distinct().Select(CodeOf).OrderBy(s => s, StringComparer.Ordinal));

    public static bool TryDecode(string code, out Carve[] carves)
    {
        carves = null;
        var list = new List<Carve>();
        foreach (string part in code.Split('.'))
        {
            if (part.Length < 7) return false;
            bool dome = part[0] == 'd';
            if (!(part[0] is 's' or 'r' or 'd') || part.Length != (dome ? 10 : 7)) return false;
            int n = dome ? 3 : 2;
            var dirs = new Int3[3];
            for (int i = 0; i < n; i++)
                if (!TryDir(part[1 + i], out dirs[i]))
                    return false;
            var nums = new int[6];
            for (int i = 0; i < 2 * n; i++)
            {
                int v = Digits.IndexOf(part[1 + n + i]);
                if (v < 0) return false;
                nums[i] = v;
            }

            // Faces must be different axes, reaches at least a cell.
            if (Dot(dirs[0], dirs[1]) != 0 || (dome && (Dot(dirs[0], dirs[2]) != 0 || Dot(dirs[1], dirs[2]) != 0))) return false;
            for (int i = 0; i < n; i++)
                if (nums[i] < 1)
                    return false;
            list.Add(dome
                ? new Carve(dirs[0], dirs[1], dirs[2], nums[0], nums[1], nums[2], nums[3], nums[4], nums[5])
                : new Carve(part[0] == 's' ? CarveKind.Slope : CarveKind.Round, dirs[0], dirs[1], nums[0], nums[1], nums[2], nums[3]));
        }

        carves = list.ToArray();
        return list.Count > 0;
    }

    private static int Dot(Int3 a, Int3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>The code of a recipe's mirror image across the cell's X = 0 plane.</summary>
    public static string MirrorCodeX(string code) =>
        TryDecode(code, out Carve[] c) ? Encode(c.Select(x => x.MirroredX())) : code;

    /// <summary>The code of a recipe turned by an orientation.</summary>
    public static string TurnedCode(string code, int orientation) =>
        TryDecode(code, out Carve[] c) ? Encode(c.Select(x => x.Turned(orientation))) : code;

    // ------------------------------------------------------------------ geometry

    /// <summary>How many flat facets make up a quarter of a rounded edge as big as <paramref name="reach"/> cells.</summary>
    public static int Facets(int reach) => Math.Clamp(3 + 2 * reach, 4, 12);

    private static Vector3 V(Int3 d) => new(d.X, d.Y, d.Z);
    private static Vector3 Abs(Int3 d) => new(Math.Abs(d.X), Math.Abs(d.Y), Math.Abs(d.Z));

    /// <summary>Every plane of a cut (cell units, the cell spanning -0.5 to 0.5), with the curve each rounded facet follows.</summary>
    public static List<Shapes.Plane> PlanesOf(Carve c)
    {
        var planes = new List<Shapes.Plane>();
        switch (c.Kind)
        {
            case CarveKind.Slope:
            {
                // Kept: u / r1 + v / r2 >= 1, with u, v how far back from each face (u = k1 + 0.5 - p.d1).
                Vector3 n = c.R2 * V(c.D1) + c.R1 * V(c.D2);
                float d = c.R2 * (c.K1 + 0.5f) + c.R1 * (c.K2 + 0.5f) - c.R1 * c.R2;
                planes.Add(new Shapes.Plane(n, d));
                break;
            }

            case CarveKind.Round:
                AddRound(planes, c.D1, c.D2, c.R1, c.R2, c.K1, c.K2);
                break;

            case CarveKind.Dome:
            {
                // The three rounded edges that meet at the corner, so it joins them exactly, then facets of the
                // ellipsoid in between (only where they can't reach those edges' own facets).
                // Every facet shades as the ellipsoid: where the dome meets an edge, the ellipsoid's normal is
                // the edge's own, so the shading carries on smoothly.
                Vector3 center = V(c.D1) * (c.K1 + 0.5f - c.R1) + V(c.D2) * (c.K2 + 0.5f - c.R2) + V(c.D3) * (c.K3 + 0.5f - c.R3);
                Vector3 w = Abs(c.D1) / (c.R1 * c.R1) + Abs(c.D2) / (c.R2 * c.R2) + Abs(c.D3) / (c.R3 * c.R3);
                AddRound(planes, c.D1, c.D2, c.R1, c.R2, c.K1, c.K2, center, w);
                AddRound(planes, c.D1, c.D3, c.R1, c.R3, c.K1, c.K3, center, w);
                AddRound(planes, c.D2, c.D3, c.R2, c.R3, c.K2, c.K3, center, w);
                int m = Math.Min(16, 2 * Facets(Math.Max(c.R1, Math.Max(c.R2, c.R3))));
                float step = MathF.PI / 2 / m;
                int m12 = Facets(Math.Max(c.R1, c.R2)), m13 = Facets(Math.Max(c.R1, c.R3)), m23 = Facets(Math.Max(c.R2, c.R3));
                for (int i = 0; i < m; i++)
                for (int j = 0; j < m; j++)
                {
                    float th = (i + 0.5f) * step, ph = (j + 0.5f) * step;
                    float a = MathF.Cos(ph) * MathF.Cos(th), b = MathF.Cos(ph) * MathF.Sin(th), g = MathF.Sin(ph);
                    // Only facets that stay clear of the three edges' own facets where the dome meets them, so the
                    // dome and its neighbors still meet exactly.
                    if (!ClearOfEdge(a, b, m12) || !ClearOfEdge(a, g, m13) || !ClearOfEdge(b, g, m23)) continue;
                    // Kept: a u / r1 + b v / r2 + g w / r3 >= a + b + g - 1.
                    Vector3 n = a / c.R1 * V(c.D1) + b / c.R2 * V(c.D2) + g / c.R3 * V(c.D3);
                    float d = a / c.R1 * (c.K1 + 0.5f) + b / c.R2 * (c.K2 + 0.5f) + g / c.R3 * (c.K3 + 0.5f) - (a + b + g) + 1f;
                    planes.Add(new Shapes.Plane(n, d, center, w));
                }

                break;
            }
        }

        return planes;
    }

    /// <summary>
    /// Whether a dome facet with normal components (<paramref name="a"/>, <paramref name="b"/>) across a rounded
    /// edge's two faces (in the edge's own scaled frame, where it's a circle) leaves every corner of that edge's
    /// faceted outline whole where the two meet: tangents at the facet middles, corners between them.
    /// </summary>
    private static bool ClearOfEdge(float a, float b, int m)
    {
        float step = MathF.PI / 2 / m;
        float inner = 1f / MathF.Cos(step / 2), end = 1f / MathF.Cos(step / 4);
        for (int k = 0; k <= m; k++)
        {
            // Corners between facets, and the two where the end facets meet the flat faces.
            float ang = k == 0 ? step / 4 : k == m ? MathF.PI / 2 - step / 4 : k * step;
            float r = k == 0 || k == m ? end : inner;
            if (r * (a * MathF.Cos(ang) + b * MathF.Sin(ang)) > 1f - 1e-4f) return false;
        }

        return true;
    }

    private static void AddRound(List<Shapes.Plane> planes, Int3 d1, Int3 d2, int r1, int r2, int k1, int k2,
        Vector3? curveCenter = null, Vector3? curveWeights = null)
    {
        // Tangents to the quarter ellipse centred r1 back from face 1 and r2 back from face 2: kept on the
        // centre's side, (cos t / r1) u + (sin t / r2) v >= cos t + sin t - 1.
        int m = Facets(Math.Max(r1, r2));
        Vector3 center = curveCenter ?? V(d1) * (k1 + 0.5f - r1) + V(d2) * (k2 + 0.5f - r2);
        Vector3 w = curveWeights ?? Abs(d1) / (r1 * r1) + Abs(d2) / (r2 * r2);
        for (int i = 0; i < m; i++)
        {
            float t = (i + 0.5f) * MathF.PI / 2 / m;
            float ca = MathF.Cos(t), sa = MathF.Sin(t);
            Vector3 n = ca / r1 * V(d1) + sa / r2 * V(d2);
            float d = ca / r1 * (k1 + 0.5f) + sa / r2 * (k2 + 0.5f) - ca - sa + 1f;
            planes.Add(new Shapes.Plane(n, d, center, w));
        }
    }

    private static readonly Vector3[] CubeCorners =
    {
        new(-0.5f, -0.5f, -0.5f), new(0.5f, -0.5f, -0.5f), new(-0.5f, 0.5f, -0.5f), new(0.5f, 0.5f, -0.5f),
        new(-0.5f, -0.5f, 0.5f), new(0.5f, -0.5f, 0.5f), new(-0.5f, 0.5f, 0.5f), new(0.5f, 0.5f, 0.5f),
    };

    /// <summary>
    /// The planes of a set of cuts that actually cut this cell (the ones that miss it are dropped). Empty when the
    /// cell is untouched; <paramref name="empty"/> when some cut takes the whole cell away.
    /// </summary>
    public static Shapes.Plane[] CuttingPlanes(IEnumerable<Carve> carves, out bool empty)
    {
        empty = false;
        var kept = new List<Shapes.Plane>();
        foreach (Carve c in carves)
        foreach (Shapes.Plane pl in PlanesOf(c))
        {
            int outside = 0;
            foreach (Vector3 corner in CubeCorners)
                if (Vector3.Dot(pl.N, corner) > pl.D + 1e-4f)
                    outside++;
            if (outside == 8)
            {
                empty = true;
                return Array.Empty<Shapes.Plane>();
            }

            if (outside == 0) continue;
            bool dup = false;
            foreach (Shapes.Plane k in kept)
                if (Vector3.DistanceSquared(k.N, pl.N) < 1e-8f && MathF.Abs(k.D - pl.D) < 1e-5f)
                {
                    dup = true;
                    break;
                }

            if (!dup) kept.Add(pl);
        }

        // Every plane cuts the cell, but together they may still leave nothing.
        if (kept.Count > 0 && Shapes.ClipFaces(kept.ToArray()).Count < 4) empty = true;
        return kept.ToArray();
    }

    /// <summary>A plain name for the builder.</summary>
    public static string NameOf(BlockShape s)
    {
        Carve[] r = RecipeOf(s);
        bool dome = r.Any(c => c.Kind == CarveKind.Dome), round = r.Any(c => c.Kind == CarveKind.Round), slope = r.Any(c => c.Kind == CarveKind.Slope);
        string what = dome ? "rounded corner" : round && slope ? "rounded and sloped" : round ? "rounded edge" : r.Length > 1 ? "sloped corner" : "slope";
        int size = r.Max(c => Math.Max(c.R1, Math.Max(c.R2, c.R3)));
        return $"Carved ({what}, {size * Blueprint.CellSize:0.#} m)";
    }

    /// <summary>
    /// How much drag a carved face at the front or back of a column has, as a share of a flat face: rounded
    /// noses slip through best, long slopes nearly as well, steep bevels least.
    /// </summary>
    public static float Drag(BlockShape s)
    {
        float best = 1f;
        foreach (Carve c in RecipeOf(s))
        {
            float d = c.Kind switch
            {
                CarveKind.Dome => 0.35f,
                CarveKind.Round => 0.45f,
                _ => 0.6f - 0.25f * (1f - MathF.Min(c.R1, c.R2) / (float)MathF.Max(c.R1, c.R2)),
            };
            best = MathF.Min(best, d);
        }

        return best;
    }
}

/// <summary>The twelve edges of a box, each named by the two faces that meet there.</summary>
public static class BoxEdges
{
    public const int Count = 12;

    /// <summary>The two faces (pointing out) at each edge: top edges first, then bottom, then the four upright ones.</summary>
    public static readonly (Int3 A, Int3 B)[] Faces =
    {
        (Int3.Up, Int3.Forward), (Int3.Up, Int3.Back), (Int3.Up, Int3.Left), (Int3.Up, Int3.Right),
        (Int3.Down, Int3.Forward), (Int3.Down, Int3.Back), (Int3.Down, Int3.Left), (Int3.Down, Int3.Right),
        (Int3.Left, Int3.Forward), (Int3.Right, Int3.Forward), (Int3.Left, Int3.Back), (Int3.Right, Int3.Back),
    };

    public static readonly string[] Names =
    {
        "top front", "top back", "top left", "top right", "bottom front", "bottom back", "bottom left", "bottom right",
        "front left", "front right", "back left", "back right",
    };

    public static bool IsTop(int e) => e < 4;
    public static bool IsBottom(int e) => e is >= 4 and < 8;
    public static bool IsUpright(int e) => e >= 8;

    /// <summary>The edge that joins two faces, or -1.</summary>
    public static int Of(Int3 a, Int3 b)
    {
        for (int i = 0; i < Count; i++)
            if ((Faces[i].A == a && Faces[i].B == b) || (Faces[i].A == b && Faces[i].B == a))
                return i;
        return -1;
    }

    /// <summary>The edge across the box from this one, mirrored left to right (top left ↔ top right...).</summary>
    public static int MirroredX(int e)
    {
        static Int3 M(Int3 d) => new(-d.X, d.Y, d.Z);
        return Of(M(Faces[e].A), M(Faces[e].B));
    }
}

/// <summary>How to carve each edge of a box: nothing, a slope or a round, and how far it reaches back from each face.</summary>
public sealed class BoxCarve
{
    public readonly CarveKind?[] Kind = new CarveKind?[BoxEdges.Count];

    /// <summary>How far the cut reaches back from the edge's first face (<see cref="BoxEdges.Faces"/> A): down from the top, in from a side.</summary>
    public readonly int[] ReachA = new int[BoxEdges.Count];

    /// <summary>How far the cut reaches back from the edge's second face (B).</summary>
    public readonly int[] ReachB = new int[BoxEdges.Count];

    public BoxCarve Set(int edge, CarveKind? kind, int reachA, int reachB)
    {
        Kind[edge] = kind;
        ReachA[edge] = Math.Max(1, reachA);
        ReachB[edge] = Math.Max(1, reachB);
        return this;
    }

    /// <summary>Every edge the same: <paramref name="reach"/> back from both faces.</summary>
    public static BoxCarve All(CarveKind kind, int reach, Func<int, bool> which = null)
    {
        var b = new BoxCarve();
        for (int e = 0; e < BoxEdges.Count; e++)
            if (which == null || which(e))
                b.Set(e, kind, reach, reach);
        return b;
    }

    public bool Any => Kind.Any(k => k != null);

    /// <summary>The same carve on the mirror image of the box (left and right swapped).</summary>
    public BoxCarve MirroredX()
    {
        var b = new BoxCarve();
        for (int e = 0; e < BoxEdges.Count; e++)
        {
            int m = BoxEdges.MirroredX(e);
            // The faces swap order when an upright edge mirrors onto its partner? No: A stays left/right, B stays front/back.
            b.Kind[m] = Kind[e];
            b.ReachA[m] = ReachA[e];
            b.ReachB[m] = ReachB[e];
        }

        return b;
    }
}

/// <summary>
/// Carving a box: every plain plating block inside the box is cut to the box's rounded or bevelled edges and
/// corners, so a turret becomes a cast turret, a hull gets a long glacis, a fuselage goes round and a bow comes to
/// a point, whatever their size. Blocks the cut misses are left alone; blocks it takes entirely are removed.
/// </summary>
public static class Carver
{
    /// <summary>A block a carve changes: its new self, or null where the cut takes it away.</summary>
    public readonly record struct Change(Int3 Cell, BlueprintBlock Old, BlueprintBlock New);

    /// <summary>Whether a block can be carved: plain plating (armor, airframe, glazing, concrete...) in a single cell, plain or already carved.</summary>
    public static bool CanCarve(BlockDef def) =>
        def != null && !def.IsMultiCell && def.BaseId != null && BlockModels.IsSurface(def) &&
        (def.Shape == BlockShape.Cube || CarvedShapes.IsCarved(def.Shape));

    /// <summary>The cuts already in a carved block, turned into the grid's frame.</summary>
    private static IEnumerable<Carve> Existing(BlockDef def, int o) =>
        CarvedShapes.IsCarved(def.Shape) ? CarvedShapes.RecipeOf(def.Shape).Select(c => c.Turned(o)) : Enumerable.Empty<Carve>();

    private static int Dot(Int3 a, Int3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>How many cells back from the box's face <paramref name="d"/> the cell sits (0: against it).</summary>
    private static int Back(Int3 c, Int3 d, Int3 min, Int3 max) => Dot(d, Dot(d, new Int3(1, 1, 1)) > 0 ? max : min) - Dot(d, c);

    /// <summary>The cuts the box puts through one cell (in the grid's frame).</summary>
    public static List<Carve> CutsAt(Int3 c, Int3 min, Int3 max, BoxCarve carve)
    {
        var cuts = new List<Carve>();
        var roundAt = new int[BoxEdges.Count];
        for (int e = 0; e < BoxEdges.Count; e++)
        {
            roundAt[e] = -1;
            if (carve.Kind[e] is not CarveKind kind) continue;
            (Int3 a, Int3 b) = BoxEdges.Faces[e];
            int ka = Back(c, a, min, max), kb = Back(c, b, min, max);
            if (ka >= carve.ReachA[e] || kb >= carve.ReachB[e]) continue;
            if (kind == CarveKind.Round) roundAt[e] = cuts.Count;
            cuts.Add(new Carve(kind, a, b, carve.ReachA[e], carve.ReachB[e], ka, kb));
        }

        // Where three rounded edges meet at a corner with the same reach from each face, the corner is a dome.
        foreach (int sx in new[] { -1, 1 })
        foreach (int sy in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            Int3 x = new(sx, 0, 0), y = new(0, sy, 0), z = new(0, 0, sz);
            int eyz = BoxEdges.Of(y, z), eyx = BoxEdges.Of(y, x), exz = BoxEdges.Of(x, z);
            if (roundAt[eyz] < 0 || roundAt[eyx] < 0 || roundAt[exz] < 0) continue;
            int ry = carve.ReachA[eyz], rz = carve.ReachB[eyz];
            int rx = carve.ReachB[eyx];
            if (carve.ReachA[eyx] != ry || carve.ReachA[exz] != rx || carve.ReachB[exz] != rz) continue;
            int kx = Back(c, x, min, max), ky = Back(c, y, min, max), kz = Back(c, z, min, max);
            var dome = new Carve(y, z, x, ry, rz, rx, ky, kz, kx);
            cuts[roundAt[eyz]] = dome;
            cuts[roundAt[eyx]] = dome;
            cuts[roundAt[exz]] = dome;
        }

        return cuts.Distinct().ToList();
    }

    /// <summary>
    /// What carving the box from <paramref name="min"/> to <paramref name="max"/> (cells, inclusive) does to the
    /// design: the blocks it reshapes or removes. Only carvable blocks change.
    /// </summary>
    public static List<Change> Plan(IReadOnlyDictionary<Int3, BlueprintBlock> cells, Int3 min, Int3 max, BoxCarve carve)
    {
        var changes = new List<Change>();
        if (carve == null || !carve.Any) return changes;
        Int3 lo = Int3.Min(min, max), hi = Int3.Max(min, max);
        for (int x = lo.X; x <= hi.X; x++)
        for (int y = lo.Y; y <= hi.Y; y++)
        for (int z = lo.Z; z <= hi.Z; z++)
        {
            var c = new Int3(x, y, z);
            if (!cells.TryGetValue(c, out BlueprintBlock b) || b.Cell != c || !BlockCatalog.TryGet(b.Id, out BlockDef def) || !CanCarve(def)) continue;
            List<Carve> cuts = CutsAt(c, lo, hi, carve);
            if (cuts.Count == 0) continue;
            List<Carve> all = Existing(def, b.O).Concat(cuts).Distinct().ToList();
            Shapes.Plane[] planes = CarvedShapes.CuttingPlanes(all, out bool empty);
            string baseId = def.BaseId ?? def.Id;
            if (empty)
            {
                changes.Add(new Change(c, b, null));
                continue;
            }

            if (planes.Length == 0) continue; // the cuts miss this cell
            string id = baseId + "~" + CarvedShapes.Encode(all);
            // Even a thin sliver is kept: taking it away would leave a step in the curve.
            if (!BlockCatalog.TryGet(id, out _)) continue;
            if (id == b.Id && b.O == 0) continue;
            changes.Add(new Change(c, b, new BlueprintBlock(id, c, 0)));
        }

        return changes;
    }

    /// <summary>Carves a cell map in place (blocks removed or reshaped) and says how many blocks changed.</summary>
    public static int Apply(Dictionary<Int3, BlueprintBlock> cells, Int3 min, Int3 max, BoxCarve carve)
    {
        List<Change> plan = Plan(cells, min, max, carve);
        foreach (Change ch in plan)
        {
            if (ch.New == null) cells.Remove(ch.Cell);
            else cells[ch.Cell] = ch.New;
        }

        return plan.Count;
    }

    /// <summary>
    /// The edges of a box worth carving: where the box's plating meets open air on both faces (not where the
    /// design carries on past the box, like a turret's foot on its hull).
    /// </summary>
    public static bool[] OpenEdges(IReadOnlyDictionary<Int3, BlueprintBlock> cells, Int3 min, Int3 max)
    {
        Int3 lo = Int3.Min(min, max), hi = Int3.Max(min, max);
        var open = new bool[BoxEdges.Count];
        for (int e = 0; e < BoxEdges.Count; e++)
        {
            (Int3 a, Int3 b) = BoxEdges.Faces[e];
            Int3 axis = Cross(a, b);
            Int3 ax = new(Math.Abs(axis.X), Math.Abs(axis.Y), Math.Abs(axis.Z));
            int from = Dot(ax, lo), to = Dot(ax, hi);
            int solid = 0, outside = 0;
            for (int t = from; t <= to; t++)
            {
                // The cell on the edge at this step, if it holds plating.
                Int3 c = Pick(a, b, ax, t, lo, hi);
                if (!cells.TryGetValue(c, out BlueprintBlock blk) || !BlockCatalog.TryGet(blk.Id, out BlockDef d) || !BlockModels.IsSurface(d)) continue;
                solid++;
                if (cells.ContainsKey(c + a) || cells.ContainsKey(c + b)) outside++;
            }

            open[e] = solid > 0 && outside * 2 <= solid;
        }

        return open;
    }

    private static Int3 Pick(Int3 a, Int3 b, Int3 ax, int t, Int3 lo, Int3 hi)
    {
        int Coord(Int3 axis, Int3 dirA, Int3 dirB, int lo1, int hi1)
        {
            if (Dot(axis, dirA) != 0) return Dot(dirA, new Int3(1, 1, 1)) > 0 ? hi1 : lo1;
            if (Dot(axis, dirB) != 0) return Dot(dirB, new Int3(1, 1, 1)) > 0 ? hi1 : lo1;
            return t;
        }

        return new Int3(
            Coord(new Int3(1, 0, 0), a, b, lo.X, hi.X),
            Coord(new Int3(0, 1, 0), a, b, lo.Y, hi.Y),
            Coord(new Int3(0, 0, 1), a, b, lo.Z, hi.Z));
    }

    private static Int3 Cross(Int3 a, Int3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}
