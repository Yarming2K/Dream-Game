using System;
using System.Collections.Generic;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>What's in a grid cell, for working out how parts meet: the block and how it's turned (Def is null for nothing).</summary>
public readonly record struct Placed(BlockDef Def, int O);

/// <summary>
/// Parts that fit: how neighbouring blocks meet as they're drawn, not just whether the rules join them. Any two
/// neighbours are joined, but a thin wing panel, a skin carved away at the face, or a panel lying a cell above
/// another can leave air between them on screen. This works out how much of the face between two neighbours they
/// both reach (counting the stubs that carry a wing root on to a curved body or across to a fin, see
/// <see cref="Joints"/>), and which parts touch the rest of a design by so little that they look as if they float.
/// </summary>
public static class Fit
{
    /// <summary>Half a wing panel's thickness, in cells (3 cm).</summary>
    public const float PlateHalf = 0.06f;

    /// <summary>The least share of the face between two neighbours that they must both reach to look joined.</summary>
    public const float MinTouch = 0.04f;

    /// <summary>Samples along each side of a face.</summary>
    private const int K = 16;

    private static readonly Dictionary<(string, int, string, int, Int3), float> TouchCache = new();
    private static readonly Dictionary<(string, int, string, int, Int3), (bool, float)> RootCache = new();

    /// <summary>A wing panel or control surface: a thin plate across the middle of its cell (in its own frame, across X and Z).</summary>
    public static bool IsPlate(BlockDef d) => d != null && d.Kind is BlockKind.Wing or BlockKind.ControlSurface;

    /// <summary>Plating drawn as part of the hull surface, in one of the cell shapes (not an open steel member).</summary>
    public static bool IsSkin(BlockDef d) => d != null && BlockModels.IsSurface(d) && !FrameMembers.IsMember(d.Shape);

    /// <summary>
    /// Whether a block lying against the face of a wing panel hangs from it on a pylon (see <see cref="Joints"/>): any
    /// part but plating and other panels.
    /// </summary>
    public static bool Hangs(BlockDef d) => d != null && !IsPlate(d) && !IsSkin(d) && !FrameMembers.IsMember(d.Shape);

    /// <summary>
    /// The air between the top of a wheel's cell and what's above it (m), which its mount fills: half a cell less half a
    /// panel's thickness under a flat wing panel, or up to the surface of plating rounded away underneath (at most a
    /// cell). False when there's nothing to fill (plating flat across its bottom, or nothing there).
    /// </summary>
    public static bool WheelGap(Placed above, out float gap)
    {
        gap = 0;
        if (above.Def == null) return false;
        if (above.Def.Kind == BlockKind.Wing && Parallel(PlateNormal(above.O), Int3.Up))
        {
            gap = (0.5f - PlateHalf) * Blueprint.CellSize;
            return true;
        }

        if (!IsSkin(above.Def) || Shapes.CoversFace(above.Def.Shape, above.O, Int3.Down)) return false;
        float deepest = -1;
        foreach (Vector2 at in new[] { Vector2.Zero, new(0.16f, 0.3f), new(-0.16f, 0.3f), new(0.16f, -0.3f), new(-0.16f, -0.3f) })
        {
            Vector3 o = Orientations.ApplyInverse(above.O, new Vector3(at.X, -0.5f, at.Y));
            Vector3 d = Orientations.ApplyInverse(above.O, Vector3.UnitY);
            if (!Shapes.Intersect(above.Def.Shape, o, d, out float tIn, out float tOut, out _) || tOut <= 0 || tIn > 0.98f)
            {
                if (at == Vector2.Zero) return false;
                continue;
            }

            deepest = MathF.Max(deepest, MathF.Max(0, tIn));
        }

        gap = deepest * Blueprint.CellSize + 0.03f;
        return deepest >= 0;
    }

    /// <summary>How much a pylon from a wing panel counts as touching what hangs from it.</summary>
    public const float PylonTouch = 0.1f;

    /// <summary>Which way a plate faces, in the grid.</summary>
    public static Int3 PlateNormal(int o) => Orientations.Apply(o, Int3.Up);

    private static bool Parallel(Int3 a, Int3 b) => a == b || a == -b;

    private static Int3 Local(int o, Int3 dir)
    {
        Vector3 l = Orientations.ApplyInverse(o, dir.ToVector3());
        return new Int3((int)MathF.Round(l.X), (int)MathF.Round(l.Y), (int)MathF.Round(l.Z));
    }

    /// <summary>
    /// Whether a plate's edge on side <paramref name="side"/> (in its own frame) reaches point <paramref name="p"/> on
    /// that side of its cell (cells, its own frame), thickness aside: a full panel along all four edges; a rounded tip
    /// or a swept edge along the two sides of its square corner (+X and +Z); the two halves of a long edge along
    /// their own (part of their front or back edge only).
    /// </summary>
    private static bool PlateEdgeAt(BlockDef d, Int3 side, Vector3 p)
    {
        if (side.Y != 0) return false;
        if (d.Kind == BlockKind.ControlSurface || d.LiftArea >= 1f) return true;
        bool px = side.X > 0, pz = side.Z > 0, nz = side.Z < 0;
        return d.Id switch
        {
            "wing_taper" => px || pz || (nz && p.X >= 0),
            "wing_taper_tip" => px || (pz && p.X >= 0),
            _ => px || pz,
        };
    }

    /// <summary>
    /// Whether a plate covers a point of its cell's middle plane (cells, its own frame, X and Z from −½ to ½): a full
    /// panel all of it; a rounded tip the quarter disc round its +X +Z corner; a swept edge the triangle on that
    /// corner's side of the diagonal; the halves of a long edge their own sides of its long cut.
    /// </summary>
    public static bool PlateCovers(BlockDef d, float x, float z)
    {
        if (MathF.Abs(x) > 0.5001f || MathF.Abs(z) > 0.5001f) return false;
        if (d.Kind == BlockKind.ControlSurface || d.LiftArea >= 1f) return true;
        return d.Id switch
        {
            "wing_round" => (x - 0.5f) * (x - 0.5f) + (z - 0.5f) * (z - 0.5f) <= 1.0001f,
            "wing_taper" => x >= -(z + 0.5f) * 0.5f - 1e-4f,
            "wing_taper_tip" => x >= (0.5f - z) * 0.5f - 1e-4f,
            _ => x + z >= -1e-4f,
        };
    }

    /// <summary>How much of a plate's edge on that side (its own frame) it runs along: 1, a half, or 0.</summary>
    public static float PlateEdge(BlockDef d, Int3 side)
    {
        int n = 0;
        for (int i = 0; i < K; i++)
        {
            float t = (i + 0.5f) / K - 0.5f;
            Vector3 p = side.X != 0 ? new Vector3(side.X * 0.5f, 0, t) : new Vector3(t, 0, side.Z * 0.5f);
            if (PlateEdgeAt(d, side, p)) n++;
        }

        return n / (float)K;
    }

    /// <summary>Whether a block reaches the face of its cell on side <paramref name="side"/> at <paramref name="q"/> (cells, from the cell's middle, on that face).</summary>
    private static bool Reaches(Placed b, Int3 side, Vector3 q)
    {
        BlockDef d = b.Def;
        if (IsPlate(d))
        {
            Vector3 l = Orientations.ApplyInverse(b.O, q);
            return MathF.Abs(l.Y) <= PlateHalf && PlateEdgeAt(d, Local(b.O, side), l);
        }

        if (IsSkin(d) && d.Shape != BlockShape.Cube)
            return Shapes.Contains(d.Shape, Orientations.ApplyInverse(b.O, q - side.ToVector3() * 0.01f), 1e-3f);
        return true;
    }

    /// <summary>Whether a block fills the whole face of its cell on that side (so anything meets it there).</summary>
    private static bool Full(Placed b, Int3 side) =>
        !IsPlate(b.Def) && (!IsSkin(b.Def) || Shapes.CoversFace(b.Def.Shape, b.O, side));

    /// <summary>
    /// How much of the face between two neighbours both reach, as drawn: from 0 (air between them) to 1 (face to
    /// face). <paramref name="b"/> is in the cell one step <paramref name="dir"/> from <paramref name="a"/>. A wing
    /// panel counts as meeting what its root stub reaches: a curved skin it runs on into, or a panel lying across its
    /// end (a fin standing on a tailplane).
    /// </summary>
    public static float Touch(Placed a, Placed b, Int3 dir)
    {
        if (a.Def == null || b.Def == null) return 0;
        if (Full(a, dir) && Full(b, -dir)) return 1;
        var key = (a.Def.Id, a.O, b.Def.Id, b.O, dir);
        lock (TouchCache)
            if (TouchCache.TryGetValue(key, out float known)) return known;
        float t = Measure(a, b, dir);
        lock (TouchCache) TouchCache[key] = t;
        return t;
    }

    private static float Measure(Placed a, Placed b, Int3 dir)
    {
        if (IsPlate(a.Def) && IsPlate(b.Def))
        {
            bool aCross = Parallel(PlateNormal(a.O), dir), bCross = Parallel(PlateNormal(b.O), dir);
            // (Its stub is drawn only along an edge the panel runs the whole length of.)
            if (bCross && !aCross && a.Def.Kind == BlockKind.Wing) return PlateEdge(a.Def, Local(a.O, dir)) >= 1f ? PlateHalf * 2 : 0;
            if (aCross && !bCross && b.Def.Kind == BlockKind.Wing) return PlateEdge(b.Def, Local(b.O, -dir)) >= 1f ? PlateHalf * 2 : 0;
        }

        // A wheel's mount fills the air up to what's above it; a pylon carries anything else lying against a panel's face.
        if (a.Def.Kind is BlockKind.Wheel or BlockKind.SteerWheel && dir == Int3.Up && WheelGap(b, out _)) return PylonTouch;
        if (b.Def.Kind is BlockKind.Wheel or BlockKind.SteerWheel && dir == Int3.Down && WheelGap(a, out _)) return PylonTouch;
        if (a.Def.Kind == BlockKind.Wing && Parallel(PlateNormal(a.O), dir) && Hangs(b.Def) && !b.Def.IsWheelLike) return PylonTouch;
        if (b.Def.Kind == BlockKind.Wing && Parallel(PlateNormal(b.O), dir) && Hangs(a.Def) && !a.Def.IsWheelLike) return PylonTouch;
        if (a.Def.Kind == BlockKind.Wing && IsSkin(b.Def) && RootDepth(a, dir, b, out _, out float share) && share >= 1f) return PlateHalf * 2;
        if (b.Def.Kind == BlockKind.Wing && IsSkin(a.Def) && RootDepth(b, -dir, a, out _, out float share2) && share2 >= 1f) return PlateHalf * 2;

        Vector3 n = dir.ToVector3();
        Vector3 u = dir.X != 0 ? Vector3.UnitY : Vector3.UnitX;
        Vector3 v = Vector3.Cross(n, u);
        int both = 0;
        for (int i = 0; i < K; i++)
        for (int j = 0; j < K; j++)
        {
            Vector3 t = u * ((i + 0.5f) / K - 0.5f) + v * ((j + 0.5f) / K - 0.5f);
            if (Reaches(a, dir, n * 0.5f + t) && Reaches(b, -dir, -n * 0.5f + t)) both++;
        }

        return both / (float)(K * K);
    }

    /// <summary>
    /// Where a wing panel's root meets a skin beside it that's carved away at the face between them (a body rounded
    /// at the wing's height): how far in the skin's surface lies along the panel's edge, at most a cell, so the root
    /// can run on to meet it. False when the skin fills the face (nothing to bridge) or the panel's line misses most
    /// of it. <paramref name="share"/> is how much of the panel's edge meets the skin that way.
    /// </summary>
    public static bool RootDepth(Placed wing, Int3 dir, Placed skin, out float depth, out float share)
    {
        depth = 0;
        share = 0;
        if (wing.Def == null || skin.Def == null || !IsSkin(skin.Def) || Shapes.CoversFace(skin.Def.Shape, skin.O, -dir)) return false;
        var key = (wing.Def.Id, wing.O, skin.Def.Id, skin.O, dir);
        lock (RootCache)
            if (RootCache.TryGetValue(key, out (bool Ok, float D) known))
            {
                depth = known.D;
                share = known.Ok ? PlateEdge(wing.Def, Local(wing.O, dir)) : 0;
                return known.Ok;
            }

        Int3 side = Local(wing.O, dir);
        Vector3 along = Orientations.Apply(wing.O, side.X != 0 ? Vector3.UnitZ : Vector3.UnitX);
        Vector3 n = dir.ToVector3();
        int reach = 0, hits = 0;
        float deepest = 0;
        for (int i = 0; i < K; i++)
        {
            float t = (i + 0.5f) / K - 0.5f;
            Vector3 onWing = Orientations.ApplyInverse(wing.O, n * 0.5f + along * t);
            if (!PlateEdgeAt(wing.Def, side, onWing)) continue;
            reach++;
            // From the face, in the skin's own frame, straight on into its cell.
            Vector3 o = Orientations.ApplyInverse(skin.O, -n * 0.5f + along * t);
            Vector3 d = Orientations.ApplyInverse(skin.O, n);
            if (!Shapes.Intersect(skin.Def.Shape, o, d, out float tIn, out float tOut, out _) || tOut <= 0 || tIn > 0.98f) continue;
            hits++;
            deepest = MathF.Max(deepest, MathF.Max(0, tIn));
        }

        bool ok = reach > 0 && hits >= reach * 0.6f;
        lock (RootCache) RootCache[key] = (ok, deepest);
        depth = deepest;
        share = ok ? PlateEdge(wing.Def, side) : 0;
        return ok;
    }

    /// <summary>
    /// How far below a point the nearest thing under it is (cells, at most <paramref name="max"/>; null if nothing is
    /// that close): plating to its carved surface, anything else to the top of its cell. <paramref name="p"/> is in
    /// grid cells (a cell's middle at its whole-number coordinates).
    /// </summary>
    public static float? Drop(Func<Int3, Placed> at, Vector3 p, float max)
    {
        int x = (int)MathF.Floor(p.X + 0.5f), z = (int)MathF.Floor(p.Z + 0.5f);
        int y0 = (int)MathF.Floor(p.Y - 1e-4f + 0.5f);
        for (int y = y0; y >= y0 - (int)MathF.Ceiling(max) - 1; y--)
        {
            Placed b = at(new Int3(x, y, z));
            if (b.Def == null || IsPlate(b.Def)) continue;
            float top = MathF.Min(p.Y, y + 0.5f), surface = top;
            if (IsSkin(b.Def) && b.Def.Shape != BlockShape.Cube)
            {
                // Down through the carved shape, in its own frame, from where the line enters its cell.
                Vector3 o = Orientations.ApplyInverse(b.O, new Vector3(p.X - x, top - y, p.Z - z));
                Vector3 d = Orientations.ApplyInverse(b.O, -Vector3.UnitY);
                if (!Shapes.Intersect(b.Def.Shape, o, d, out float tIn, out float tOut, out _) || tOut <= 0) continue;
                surface = top - MathF.Max(0, tIn);
            }

            float drop = p.Y - surface;
            return drop <= max ? drop : null;
        }

        return null;
    }

    /// <summary>
    /// The blocks that the rules join to a design but that touch its main body (its biggest group of blocks that meet
    /// face to face, as drawn) by so little that they look as if they float: every cell of them.
    /// <paramref name="joined"/> says whether the rules join two neighbouring cells; cells in
    /// <paramref name="skip"/> (blocks that aren't attached at all) are left out.
    /// </summary>
    public static HashSet<Int3> Floating(IReadOnlyDictionary<Int3, BlueprintBlock> cells, Func<Int3, Int3, bool> joined, ICollection<Int3> skip)
    {
        var parent = new Dictionary<Int3, Int3>();
        Int3 Find(Int3 x)
        {
            while (parent[x] != x) x = parent[x] = parent[parent[x]];
            return x;
        }

        var defs = new Dictionary<Int3, Placed>();
        foreach ((Int3 c, BlueprintBlock b) in cells)
        {
            if (skip != null && skip.Contains(c) || !BlockCatalog.TryGet(b.Id, out BlockDef d)) continue;
            defs[c] = new Placed(d, b.O);
            parent.TryAdd(b.Cell, b.Cell);
        }

        Int3[] steps = { Int3.Right, Int3.Up, Int3.Back };
        foreach ((Int3 c, Placed p) in defs)
        foreach (Int3 d in steps)
        {
            Int3 n = c + d;
            if (!defs.TryGetValue(n, out Placed q)) continue;
            Int3 ra = cells[c].Cell, rb = cells[n].Cell;
            if (ra == rb || !joined(c, n)) continue;
            Int3 fa = Find(ra), fb = Find(rb);
            if (fa == fb || Touch(p, q, d) < MinTouch) continue;
            parent[fa] = fb;
        }

        var size = new Dictionary<Int3, int>();
        foreach (Int3 c in defs.Keys)
        {
            Int3 r = Find(cells[c].Cell);
            size[r] = size.GetValueOrDefault(r) + 1;
        }

        Int3 main = default;
        int best = -1;
        foreach ((Int3 r, int s) in size)
            if (s > best || s == best && Before(r, main))
            {
                best = s;
                main = r;
            }

        var floating = new HashSet<Int3>();
        foreach (Int3 c in defs.Keys)
            if (Find(cells[c].Cell) != main)
                floating.Add(c);
        return floating;
    }

    private static bool Before(Int3 a, Int3 b) => a.X != b.X ? a.X < b.X : a.Y != b.Y ? a.Y < b.Y : a.Z < b.Z;
}
