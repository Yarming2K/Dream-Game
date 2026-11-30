using System;
using System.Collections.Generic;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>
/// The shapes a one-cell block can take, each described once as convex pieces cut out of the cell by flat
/// planes. Everything that cares about shape reads this: shells (where they strike and at what angle),
/// colliders, the hull surface mesher, the block models and the builder. Coordinates are in cell units,
/// the cell spanning -0.5 to 0.5 on each axis, unrotated (forward is -Z, up is +Y).
/// </summary>
public static class Shapes
{
    /// <summary>A half-space: points with N · p ≤ D are inside.</summary>
    public readonly struct Plane
    {
        public readonly Vector3 N;
        public readonly float D;

        /// <summary>
        /// For a facet of a curve (a rounded edge or dome): the curve's centre and, per axis, 1 / radius² (0 along
        /// an axis it doesn't curve in). The surface normal anywhere on the facet is then the curve's own, so
        /// facets shade as one smooth surface. Zero weights: a flat face.
        /// </summary>
        public readonly Vector3 CurveCenter, CurveWeights;

        public Plane(Vector3 n, float d)
        {
            float len = n.Length();
            N = n / len;
            D = d / len;
            CurveCenter = CurveWeights = Vector3.Zero;
        }

        public Plane(Vector3 n, float d, Vector3 curveCenter, Vector3 curveWeights) : this(n, d)
        {
            CurveCenter = curveCenter;
            CurveWeights = curveWeights;
        }

        public bool Curved => CurveWeights != Vector3.Zero;

        /// <summary>The smooth surface normal at a point on this plane (its own normal for a flat face).</summary>
        public Vector3 NormalAt(Vector3 p)
        {
            if (!Curved) return N;
            Vector3 g = CurveWeights * (p - CurveCenter);
            float len = g.Length();
            if (len < 1e-6f) return N;
            g /= len;
            // Never bend more than ~60 degrees off the facet (guards odd corners).
            return Vector3.Dot(g, N) > 0.5f ? g : N;
        }

        public bool Inside(Vector3 p, float eps = 1e-4f) => Vector3.Dot(N, p) <= D + eps;
    }

    /// <summary>One face of a shape's mesh: a convex polygon, wound counter-clockwise seen from outside.</summary>
    public sealed class Face
    {
        public Vector3 Normal;
        public readonly List<Vector3> Points = new();

        /// <summary>The cell side this face lies flat on (±X, ±Y, ±Z as a unit step), or zero for a slanted face.</summary>
        public Int3 Side;

        /// <summary>For a facet of a curve: the smooth normal at each point (null on flat faces).</summary>
        public List<Vector3> Normals;
    }

    private static readonly Plane[] CubePlanes =
    {
        new(Vector3.UnitX, 0.5f), new(-Vector3.UnitX, 0.5f), new(Vector3.UnitY, 0.5f),
        new(-Vector3.UnitY, 0.5f), new(Vector3.UnitZ, 0.5f), new(-Vector3.UnitZ, 0.5f),
    };

    private static readonly Dictionary<BlockShape, Plane[][]> PieceCache = new();
    private static readonly Dictionary<BlockShape, List<Face>> FaceCache = new();
    private static readonly Dictionary<BlockShape, float> VolumeCache = new();
    private static readonly Dictionary<BlockShape, bool[]> CoverCache = new();

    /// <summary>A plain name for the builder.</summary>
    public static string NameOf(BlockShape s) => CarvedShapes.IsCarved(s) ? CarvedShapes.NameOf(s) : s switch
    {
        BlockShape.Cube => "Cube",
        BlockShape.Wedge => "Slope",
        BlockShape.ShallowLow => "Shallow slope (low half)",
        BlockShape.ShallowHigh => "Shallow slope (high half)",
        BlockShape.Corner => "Outer corner",
        BlockShape.InnerCorner => "Inner corner",
        BlockShape.Round => "Rounded edge",
        BlockShape.Half => "Half block",
        BlockShape.Plate => "Plate",
        BlockShape.Octagon => "Octagon (round section)",
        BlockShape.Lattice => "Lattice girder",
        BlockShape.Beam => "I-beam",
        BlockShape.Tube => "Tube strut",
        BlockShape.Brace => "Diagonal brace",
        BlockShape.Cross => "Cross brace",
        _ => s.ToString(),
    };

    /// <summary>
    /// The convex pieces of a shape, each as the planes that cut it out of the cube (the cube's own six
    /// faces always apply too). A shape is the union of its pieces.
    /// </summary>
    public static Plane[][] PiecesOf(BlockShape s)
    {
        lock (PieceCache)
        {
            if (PieceCache.TryGetValue(s, out Plane[][] p)) return p;
            p = Build(s);
            PieceCache[s] = p;
            return p;
        }
    }

    private static Plane[][] Build(BlockShape s)
    {
        if (CarvedShapes.IsCarved(s)) return new[] { CarvedShapes.CuttingPlanes(CarvedShapes.RecipeOf(s), out _) };
        Plane[][] frame = FrameMembers.PiecesOf(s);
        if (frame != null) return frame;
        switch (s)
        {
            case BlockShape.Wedge:
                // Solid where y ≤ z: the slope faces forward and up.
                return new[] { new[] { new Plane(new Vector3(0, 1, -1), 0) } };
            case BlockShape.ShallowLow:
                // Half as steep, the bottom half of a two-block slope: rises from nothing at the front to half
                // height at the back.
                return new[] { new[] { new Plane(new Vector3(0, 1, -0.5f), -0.25f) } };
            case BlockShape.ShallowHigh:
                // The top half: half height at the front, full at the back.
                return new[] { new[] { new Plane(new Vector3(0, 1, -0.5f), 0.25f) } };
            case BlockShape.Corner:
                // Where a front slope meets a side slope going round the outside of a corner.
                return new[] { new[] { new Plane(new Vector3(0, 1, -1), 0), new Plane(new Vector3(-1, 1, 0), 0) } };
            case BlockShape.InnerCorner:
                // Where two slopes meet going round the inside of a corner.
                return new[] { new[] { new Plane(new Vector3(0, 1, -1), 0) }, new[] { new Plane(new Vector3(-1, 1, 0), 0) } };
            case BlockShape.Round:
            {
                // A quarter round: the front top edge rounded off with a radius of the whole cell, in four facets.
                var planes = new List<Plane>();
                const int facets = 4;
                for (int i = 0; i < facets; i++)
                {
                    float a0 = i * MathF.PI / 2 / facets, a1 = (i + 1) * MathF.PI / 2 / facets;
                    // Points on the arc centered on the back bottom edge (y = -0.5, z = 0.5), radius 1.
                    var p0 = new Vector2(-0.5f + MathF.Sin(a0), 0.5f - MathF.Cos(a0));
                    var p1 = new Vector2(-0.5f + MathF.Sin(a1), 0.5f - MathF.Cos(a1));
                    // Outward normal of the chord in (y, z).
                    var e = p1 - p0;
                    var n = new Vector2(-e.Y, e.X);
                    if (Vector2.Dot(n, (p0 + p1) / 2 - new Vector2(-0.5f, 0.5f)) < 0) n = -n;
                    planes.Add(new Plane(new Vector3(0, n.X, n.Y), Vector2.Dot(n, p0), new Vector3(0, -0.5f, 0.5f), new Vector3(0, 1, 1)));
                }

                return new[] { planes.ToArray() };
            }

            case BlockShape.Half:
                return new[] { new[] { new Plane(Vector3.UnitY, 0) } };
            case BlockShape.Plate:
                // A quarter-cell plate against the back face: skirts, fins, bulkheads, gun shields.
                return new[] { new[] { new Plane(-Vector3.UnitZ, -0.25f) } };
            case BlockShape.Octagon:
            {
                // An eight-sided section along Z: pipes, funnels, round turrets and hulls.
                // A regular octagon: the diagonal sides are as far out as the straight ones.
                float d = 0.5f * MathF.Sqrt(2);
                return new[]
                {
                    new[]
                    {
                        new Plane(new Vector3(1, 1, 0), d), new Plane(new Vector3(1, -1, 0), d),
                        new Plane(new Vector3(-1, 1, 0), d), new Plane(new Vector3(-1, -1, 0), d),
                    },
                };
            }

            default:
                return new[] { Array.Empty<Plane>() };
        }
    }

    /// <summary>Whether a point (cell units, unrotated) is inside the shape.</summary>
    public static bool Contains(BlockShape s, Vector3 p, float eps = 1e-4f)
    {
        foreach (Plane c in CubePlanes)
            if (!c.Inside(p, eps)) return false;
        foreach (Plane[] piece in PiecesOf(s))
        {
            bool inside = true;
            foreach (Plane pl in piece)
                if (!pl.Inside(p, eps))
                {
                    inside = false;
                    break;
                }

            if (inside) return true;
        }

        return false;
    }

    /// <summary>How much of the cell the shape fills (0 to 1).</summary>
    public static float Volume(BlockShape s)
    {
        lock (VolumeCache)
        {
            if (VolumeCache.TryGetValue(s, out float v)) return v;
            if (PiecesOf(s).Length == 1)
            {
                // One convex piece: exact, from its faces (the divergence theorem).
                v = 0;
                foreach (Face f in FacesOf(s))
                for (int i = 1; i + 1 < f.Points.Count; i++)
                    v += Vector3.Dot(f.Points[0], Vector3.Cross(f.Points[i], f.Points[i + 1])) / 6f;
                VolumeCache[s] = v = MathF.Max(0f, v);
                return v;
            }

            // Samples offset differently on each axis, so none sit exactly on a slope.
            const int n = 32;
            int inside = 0;
            for (int x = 0; x < n; x++)
            for (int y = 0; y < n; y++)
            for (int z = 0; z < n; z++)
                if (Contains(s, new Vector3((x + 0.5f) / n - 0.5f, (y + 0.31f) / n - 0.5f, (z + 0.73f) / n - 0.5f), 0f))
                    inside++;
            v = inside / (float)(n * n * n);
            VolumeCache[s] = v;
            return v;
        }
    }

    private static readonly Int3[] Sides =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
    };

    private static int SideIndex(Int3 d) => d.X != 0 ? (d.X > 0 ? 0 : 1) : d.Y != 0 ? (d.Y > 0 ? 2 : 3) : d.Z > 0 ? 4 : 5;

    /// <summary>
    /// Whether the shape fills the whole of its cell's face on side <paramref name="dir"/> (in the grid, after
    /// turning by <paramref name="orientation"/>), so whatever is next to it there can't be seen.
    /// </summary>
    public static bool CoversFace(BlockShape s, int orientation, Int3 dir)
    {
        if (s == BlockShape.Cube) return true;
        Vector3 l = Orientations.ApplyInverse(orientation, new Vector3(dir.X, dir.Y, dir.Z));
        var local = new Int3((int)MathF.Round(l.X), (int)MathF.Round(l.Y), (int)MathF.Round(l.Z));
        bool[] covers;
        lock (CoverCache)
        {
            if (!CoverCache.TryGetValue(s, out covers))
            {
                covers = new bool[6];
                for (int i = 0; i < 6; i++) covers[i] = FaceFull(s, Sides[i]);
                CoverCache[s] = covers;
            }
        }

        return covers[SideIndex(local)];
    }

    /// <summary>
    /// Whether the shape fills a whole side of its cell. For one convex piece, exactly: its face on that side has
    /// the whole side's area (a sliver missing at a corner would otherwise show as a pinhole in the hull). Otherwise
    /// it samples the side finely: full if every sample is inside.
    /// </summary>
    private static bool FaceFull(BlockShape s, Int3 side)
    {
        if (PiecesOf(s).Length == 1)
        {
            float area = 0;
            foreach (Face f in FacesOf(s))
            {
                if (f.Side != side) continue;
                for (int i = 1; i + 1 < f.Points.Count; i++)
                    area += Vector3.Cross(f.Points[i] - f.Points[0], f.Points[i + 1] - f.Points[0]).Length() / 2;
            }

            return area > 1f - 1e-4f;
        }

        Vector3 n = new(side.X, side.Y, side.Z);
        Vector3 u = side.X != 0 ? Vector3.UnitY : Vector3.UnitX;
        Vector3 v = Vector3.Cross(n, u);
        const int k = 9;
        for (int i = 0; i < k; i++)
        for (int j = 0; j < k; j++)
        {
            Vector3 p = n * 0.5f + u * ((i / (float)(k - 1) - 0.5f) * 0.98f) + v * ((j / (float)(k - 1) - 0.5f) * 0.98f);
            if (!Contains(s, p, 1e-3f)) return false;
        }

        return true;
    }

    /// <summary>The corners of one convex piece (for collision shapes).</summary>
    public static List<Vector3> Corners(Plane[] piece)
    {
        var all = new List<Plane>(CubePlanes);
        all.AddRange(piece);
        var pts = new List<Vector3>();
        for (int a = 0; a < all.Count; a++)
        for (int b = a + 1; b < all.Count; b++)
        for (int c = b + 1; c < all.Count; c++)
        {
            if (!Intersect(all[a], all[b], all[c], out Vector3 p)) continue;
            bool inside = true;
            foreach (Plane pl in all)
                if (!pl.Inside(p, 1e-4f))
                {
                    inside = false;
                    break;
                }

            if (!inside) continue;
            bool dup = false;
            foreach (Vector3 q in pts)
                if (Vector3.DistanceSquared(p, q) < 1e-8f)
                {
                    dup = true;
                    break;
                }

            if (!dup) pts.Add(p);
        }

        return pts;
    }

    private static bool Intersect(Plane a, Plane b, Plane c, out Vector3 p)
    {
        p = default;
        Vector3 bc = Vector3.Cross(b.N, c.N);
        float det = Vector3.Dot(a.N, bc);
        if (MathF.Abs(det) < 1e-6f) return false;
        p = (a.D * bc + b.D * Vector3.Cross(c.N, a.N) + c.D * Vector3.Cross(a.N, b.N)) / det;
        return true;
    }

    /// <summary>
    /// The faces of a shape's surface (cell units, unrotated), each a convex polygon. Faces lying flat on a
    /// cell side say which side, so neighbors can hide them. Faces of different pieces that end up inside
    /// another piece are left out where they're wholly inside.
    /// </summary>
    public static List<Face> FacesOf(BlockShape s)
    {
        lock (FaceCache)
        {
            if (FaceCache.TryGetValue(s, out List<Face> f)) return f;
            if (CarvedShapes.IsCarved(s))
            {
                // Carved shapes can have many planes: cut the cube down plane by plane instead.
                FaceCache[s] = f = ClipFaces(PiecesOf(s)[0]);
                return f;
            }

            f = new List<Face>();
            Plane[][] pieces = PiecesOf(s);
            foreach (Plane[] piece in pieces)
            {
                List<Vector3> corners = Corners(piece);
                var all = new List<Plane>(CubePlanes);
                all.AddRange(piece);
                foreach (Plane pl in all)
                {
                    var on = new List<Vector3>();
                    foreach (Vector3 c in corners)
                        if (MathF.Abs(Vector3.Dot(pl.N, c) - pl.D) < 1e-4f) on.Add(c);
                    if (on.Count < 3) continue;
                    Vector3 mid = Vector3.Zero;
                    foreach (Vector3 c in on) mid += c;
                    mid /= on.Count;

                    // Skip faces of one piece buried inside another.
                    if (pieces.Length > 1 && BuriedInOther(s, piece, mid + pl.N * 0.01f)) continue;

                    Vector3 u = Vector3.Normalize(on[0] - mid), w = Vector3.Cross(pl.N, u);
                    on.Sort((p, q) => MathF.Atan2(Vector3.Dot(p - mid, w), Vector3.Dot(p - mid, u))
                        .CompareTo(MathF.Atan2(Vector3.Dot(q - mid, w), Vector3.Dot(q - mid, u))));
                    var face = new Face { Normal = pl.N };
                    face.Points.AddRange(on);
                    if (pl.Curved)
                    {
                        face.Normals = new List<Vector3>(on.Count);
                        foreach (Vector3 q in on) face.Normals.Add(pl.NormalAt(q));
                    }
                    else if ((s == BlockShape.Octagon || s == BlockShape.Tube) && MathF.Abs(pl.N.Z) < 1e-3f)
                    {
                        // A round section: shaded as a cylinder, not eight flat sides.
                        face.Normals = new List<Vector3>(on.Count);
                        foreach (Vector3 q in on) face.Normals.Add(Vector3.Normalize(new Vector3(q.X, q.Y, 0)));
                    }
                    foreach (Int3 side in Sides)
                        if (Vector3.Dot(pl.N, new Vector3(side.X, side.Y, side.Z)) > 0.999f && MathF.Abs(pl.D - 0.5f) < 1e-4f)
                            face.Side = side;
                    f.Add(face);
                }
            }

            FaceCache[s] = f;
            return f;
        }
    }

    /// <summary>
    /// The faces of the cube cut down by planes, one at a time: each face is clipped, and each cut leaves a new
    /// face where it went through. Fast however many planes there are; empty if the planes leave nothing.
    /// </summary>
    public static List<Face> ClipFaces(Plane[] planes)
    {
        const float eps = 1e-6f;
        var faces = new List<(List<Vector3> pts, Plane pl, Int3 side)>();
        for (int i = 0; i < 6; i++)
        {
            Int3 side = Sides[i];
            Vector3 n = new(side.X, side.Y, side.Z);
            Vector3 u = side.X != 0 ? Vector3.UnitY : side.Y != 0 ? Vector3.UnitZ : Vector3.UnitX;
            Vector3 v = Vector3.Cross(n, u);
            var pts = new List<Vector3> { n * 0.5f - u * 0.5f - v * 0.5f, n * 0.5f + u * 0.5f - v * 0.5f, n * 0.5f + u * 0.5f + v * 0.5f, n * 0.5f - u * 0.5f + v * 0.5f };
            faces.Add((pts, CubePlanes[i], side));
        }

        foreach (Plane pl in planes)
        {
            var next = new List<(List<Vector3>, Plane, Int3)>(faces.Count + 1);
            var cap = new List<Vector3>();
            foreach ((List<Vector3> pts, Plane fp, Int3 side) in faces)
            {
                var kept = new List<Vector3>(pts.Count + 2);
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 a = pts[i], b = pts[(i + 1) % pts.Count];
                    float da = Vector3.Dot(pl.N, a) - pl.D, db = Vector3.Dot(pl.N, b) - pl.D;
                    if (da <= eps)
                    {
                        kept.Add(a);
                        if (da >= -eps) cap.Add(a);
                    }

                    if ((da < -eps && db > eps) || (da > eps && db < -eps))
                    {
                        Vector3 x = a + (b - a) * (da / (da - db));
                        kept.Add(x);
                        cap.Add(x);
                    }
                }

                if (kept.Count >= 3) next.Add((kept, fp, side));
            }

            faces = next;
            if (faces.Count == 0) return new List<Face>();
            var uniq = new List<Vector3>();
            foreach (Vector3 q in cap)
            {
                bool dup = false;
                foreach (Vector3 r in uniq)
                    if (Vector3.DistanceSquared(q, r) < 1e-10f)
                    {
                        dup = true;
                        break;
                    }

                if (!dup) uniq.Add(q);
            }

            if (uniq.Count >= 3)
            {
                Vector3 mid = Vector3.Zero;
                foreach (Vector3 q in uniq) mid += q;
                mid /= uniq.Count;
                Vector3 u = Vector3.Normalize(uniq[0] - mid), w = Vector3.Cross(pl.N, u);
                uniq.Sort((p, q) => MathF.Atan2(Vector3.Dot(p - mid, w), Vector3.Dot(p - mid, u))
                    .CompareTo(MathF.Atan2(Vector3.Dot(q - mid, w), Vector3.Dot(q - mid, u))));
                faces.Add((uniq, pl, default));
            }
        }

        var result = new List<Face>(faces.Count);
        foreach ((List<Vector3> pts, Plane pl, Int3 side) in faces)
        {
            // Drop points that collapsed onto their neighbor, then slivers with no area.
            var clean = new List<Vector3>(pts.Count);
            foreach (Vector3 q in pts)
                if (clean.Count == 0 || Vector3.DistanceSquared(clean[^1], q) > 1e-10f)
                    clean.Add(q);
            if (clean.Count > 1 && Vector3.DistanceSquared(clean[0], clean[^1]) <= 1e-10f) clean.RemoveAt(clean.Count - 1);
            if (clean.Count < 3) continue;
            Vector3 area = Vector3.Zero;
            for (int i = 1; i + 1 < clean.Count; i++) area += Vector3.Cross(clean[i] - clean[0], clean[i + 1] - clean[0]);
            if (area.Length() < 1e-9f) continue;
            // Wind counter-clockwise seen from outside.
            if (Vector3.Dot(area, pl.N) < 0) clean.Reverse();
            var face = new Face { Normal = pl.N, Side = side };
            face.Points.AddRange(clean);
            if (pl.Curved)
            {
                face.Normals = new List<Vector3>(clean.Count);
                foreach (Vector3 q in clean) face.Normals.Add(pl.NormalAt(q));
            }

            result.Add(face);
        }

        return result;
    }

    /// <summary>Every corner of a shape's surface (for collision outlines).</summary>
    public static List<Vector3> CornersOf(BlockShape s)
    {
        var pts = new List<Vector3>();
        foreach (Face f in FacesOf(s))
        foreach (Vector3 p in f.Points)
        {
            bool dup = false;
            foreach (Vector3 q in pts)
                if (Vector3.DistanceSquared(p, q) < 1e-8f)
                {
                    dup = true;
                    break;
                }

            if (!dup) pts.Add(p);
        }

        return pts;
    }

    private static bool BuriedInOther(BlockShape s, Plane[] own, Vector3 p)
    {
        foreach (Plane[] piece in PiecesOf(s))
        {
            if (piece == own) continue;
            bool inside = true;
            foreach (Plane c in CubePlanes)
                if (!c.Inside(p, 0)) inside = false;
            foreach (Plane pl in piece)
                if (!pl.Inside(p, 0)) inside = false;
            if (inside) return true;
        }

        return false;
    }

    /// <summary>A ray against a shape in cell units, unrotated: where it enters and leaves, and the entry normal.</summary>
    public static bool Intersect(BlockShape s, Vector3 o, Vector3 d, out float tEnter, out float tExit, out Vector3 nEnter)
    {
        tEnter = float.PositiveInfinity;
        tExit = float.NegativeInfinity;
        nEnter = Vector3.Zero;
        bool any = false;
        foreach (Plane[] piece in PiecesOf(s))
        {
            float t0 = float.NegativeInfinity, t1 = float.PositiveInfinity;
            Vector3 n0 = Vector3.Zero;
            bool ok = true;
            foreach (Plane pl in CubePlanes)
                if (!Clip(pl, o, d, ref t0, ref t1, ref n0))
                {
                    ok = false;
                    break;
                }

            if (ok)
                foreach (Plane pl in piece)
                    if (!Clip(pl, o, d, ref t0, ref t1, ref n0))
                    {
                        ok = false;
                        break;
                    }

            if (!ok || t1 < 0) continue;
            any = true;
            if (t0 < tEnter)
            {
                tEnter = t0;
                nEnter = n0;
            }

            tExit = MathF.Max(tExit, t1);
        }

        return any;
    }

    private static bool Clip(Plane pl, Vector3 o, Vector3 d, ref float t0, ref float t1, ref Vector3 n0)
    {
        float denom = Vector3.Dot(pl.N, d);
        float num = pl.D - Vector3.Dot(pl.N, o);
        if (MathF.Abs(denom) < 1e-9f) return num >= 0;
        float t = num / denom;
        if (denom < 0)
        {
            if (t > t0)
            {
                t0 = t;
                n0 = pl.N;
            }
        }
        else if (t < t1)
        {
            t1 = t;
        }

        return t0 <= t1;
    }
}
