using System;
using System.Collections.Generic;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>
/// Pieces that show how parts hold together, worked out from what's next to each block, so a design
/// reads as one machine however odd it is: an axle from every wheel to whatever it hangs from, a
/// collar where every gun barrel leaves its breech or armor, a curved fillet where a wing or fin meets
/// the body or another panel (and a stub carrying its root on to a body that curves away, or across to a
/// fin standing on it), and under a canopy a sill that follows the fuselage down when its top is rounded.
/// Parts are in the block's own frame (centered on its anchor cell, unturned), drawn with the block's own parts.
/// </summary>
public static class Joints
{
    private const float H = Blueprint.CellSize * 0.5f;
    private static readonly Quaternion AlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
    private static readonly Quaternion AlongZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);

    private static ModelPart Cyl(float r, float h, Paint p, Vector3 pos, Quaternion rot, int sides = 12) => new()
    {
        Prim = Prim.Cylinder, Size = new Vector3(r, h, r), Detail = sides, Paint = p, Node = -1,
        Transform = Matrix4x4.CreateFromQuaternion(rot) * Matrix4x4.CreateTranslation(pos),
    };

    private static ModelPart Bevel(Vector3 size, float chamfer, Paint p, Vector3 pos) => new()
    {
        Prim = Prim.Bevel, Size = size, Detail = chamfer, Paint = p, Node = -1, Transform = Matrix4x4.CreateTranslation(pos),
    };

    /// <summary>A box of any size from the one unit box mesh (scaled), so pieces sized to fit don't each need a mesh.</summary>
    private static ModelPart Slab(Vector3 size, Paint p, Vector3 pos) => new()
    {
        Prim = Prim.Box, Size = Vector3.One, Paint = p, Node = -1,
        Transform = Matrix4x4.CreateScale(size) * Matrix4x4.CreateTranslation(pos),
    };

    /// <summary>
    /// A fillet in the inside corner where a panel meets a wall: its corner line at <paramref name="corner"/>, one leg
    /// along the panel (<paramref name="onPanel"/>), the other up the wall (<paramref name="onWall"/>), as long as <paramref name="length"/>.
    /// </summary>
    private static ModelPart Fillet(float r, float length, Paint p, Vector3 corner, Vector3 onPanel, Vector3 onWall)
    {
        Vector3 z = Vector3.Cross(onPanel, onWall);
        var m = new Matrix4x4(onPanel.X, onPanel.Y, onPanel.Z, 0, onWall.X, onWall.Y, onWall.Z, 0, z.X, z.Y, z.Z, 0, corner.X, corner.Y, corner.Z, 1);
        return new ModelPart { Prim = Prim.Fillet, Size = new Vector3(r, r, length), Paint = p, Node = -1, Transform = m };
    }

    private static ModelPart Torus(float ring, float tube, Paint p, Vector3 pos, Quaternion rot) => new()
    {
        Prim = Prim.Torus, Size = new Vector3(ring, tube, 0), Paint = p, Node = -1,
        Transform = Matrix4x4.CreateFromQuaternion(rot) * Matrix4x4.CreateTranslation(pos),
    };

    /// <summary>Whether a block is something a part can hang from (not another wheel or a cosmetic bit).</summary>
    private static bool Holds(BlockDef d) => d != null && !d.IsWheelLike && d.Kind != BlockKind.Detail;

    /// <summary>
    /// The <see cref="ModelPart.Node"/> of a joining piece that stays fixed to the body while its block moves (a
    /// wheel's mount, which mustn't spin or spring with the wheel): drawn with the body, not the moving block.
    /// </summary>
    public const int Fixed = -2;

    /// <summary>A wing panel's root fillet radius against a body, and where it meets another panel (m).</summary>
    public const float RootFillet = 0.1f, PanelFillet = 0.07f;

    /// <summary>Whether a block's joining pieces change with its neighbors other than plating (so it's redrawn when they change).</summary>
    public static bool Fits(BlockDef d) => d != null && (d.Kind == BlockKind.Wing || d.IsWheelLike || IsCanopy(d));

    private static bool IsCanopy(BlockDef d) => d.Kind == BlockKind.Fairing && d.Id.StartsWith("canopy", StringComparison.Ordinal);

    /// <summary>
    /// The joining pieces for one block. <paramref name="at"/> says what's in a grid cell (null for nothing);
    /// <paramref name="orientation"/> is how the block is turned.
    /// </summary>
    public static List<ModelPart> For(BlockDef def, Int3 cell, int orientation, float caliberMm, Func<Int3, Placed> at)
    {
        var parts = new List<ModelPart>();
        switch (def.Kind)
        {
            case BlockKind.Wheel:
            case BlockKind.SteerWheel:
            {
                // The axle runs along the wheel's X: a stub out to each side that has something to hang from.
                float r = def.WheelRadiusM;
                foreach (int side in new[] { -1, 1 })
                {
                    Int3 dir = Orientations.Apply(orientation, new Int3(side, 0, 0));
                    if (!Holds(at(cell + dir).Def)) continue;
                    parts.Add(Cyl(r * 0.17f, 0.11f, Paint.Steel, new Vector3(side * (H - 0.045f), 0, 0), AlongX, 10));
                    parts.Add(Cyl(r * 0.36f, 0.025f, Paint.Dark, new Vector3(side * (H - 0.012f), 0, 0), AlongX, 12));
                    parts.Add(Cyl(r * 0.24f, 0.03f, Paint.Dark, new Vector3(side * 0.19f, 0, 0), AlongX, 10));
                }

                WheelMount(parts, cell, orientation, at);
                break;
            }

            case BlockKind.Barrel:
            {
                // The first barrel of a gun (nothing barrel-like behind it) gets a collar at its root.
                Int3 back = Orientations.Apply(orientation, new Int3(0, 0, 1));
                BlockDef behind = at(cell + back).Def;
                if (behind != null && behind.Kind is BlockKind.Barrel or BlockKind.MuzzleBrake) break;
                float br = BlockModels.BarrelRadius(caliberMm);
                parts.Add(Cyl(MathF.Min(br * 1.9f, H * 0.95f), 0.07f, Paint.SelfDark, new Vector3(0, 0, H - 0.035f), AlongZ, 20));
                parts.Add(Torus(MathF.Min(br * 1.9f, H * 0.95f), 0.012f, Paint.Steel, new Vector3(0, 0, H - 0.075f), AlongZ));
                parts.Add(Cyl(br * 1.25f, 0.06f, Paint.Self, new Vector3(0, 0, H - 0.1f), AlongZ, 20));
                break;
            }

            case BlockKind.Wing:
                WingRoots(parts, def, cell, orientation, at);
                break;

            case BlockKind.Fairing when IsCanopy(def):
                CanopySill(parts, def, cell, orientation, at);
                break;
        }

        return parts;
    }

    /// <summary>Half a wing panel's thickness (m).</summary>
    private const float T = Fit.PlateHalf * Blueprint.CellSize;

    /// <summary>
    /// Where a wing panel's full edges meet something: against a flat side (a body, the top of a fuselage under a fin),
    /// a curved fillet each side of the panel; against a side that curves away at the panel's height, a stub of panel
    /// running on in to meet it; against another panel lying across its end (a fin standing on a tailplane, a
    /// tailplane meeting a twin fin), a stub across to it and a smaller fillet each side.
    /// </summary>
    private static void WingRoots(List<ModelPart> parts, BlockDef def, Int3 cell, int o, Func<Int3, Placed> at)
    {
        var me = new Placed(def, o);

        // Something lying against the panel's face (a missile or bomb rack under it, a pod on top) hangs from it on a
        // pylon across the half cell between them. (A wheel under it draws its own mount: see WheelMount.)
        foreach (int sy in new[] { -1, 1 })
        {
            Placed n = at(cell + Orientations.Apply(o, new Int3(0, sy, 0)));
            if (!Fit.Hangs(n.Def) || n.Def.IsWheelLike) continue;
            float h = H - T + 0.012f, y = sy * (T + h * 0.5f - 0.006f);
            // (The whole cell long, so a row of them under a missile or a pod makes one pylon.)
            parts.Add(Bevel(new Vector3(0.05f, h, Full * 0.995f), 0.012f, Paint.Self, new Vector3(0, y, 0)));
        }

        foreach (Int3 side in new[] { Int3.Right, Int3.Left, Int3.Back, Int3.Forward })
        {
            if (Fit.PlateEdge(def, side) < 1f) continue;
            Int3 dir = Orientations.Apply(o, side);
            Placed n = at(cell + dir);
            if (n.Def == null) continue;
            Vector3 s = side.ToVector3();
            bool alongX = side.Z != 0;
            Vector3 Size(float l) => alongX ? new Vector3(Full, 2 * T, l) : new Vector3(l, 2 * T, Full);
            if (Fit.IsSkin(n.Def))
            {
                if (Shapes.CoversFace(n.Def.Shape, n.O, -dir) && FilletSpan(def, side, RootFillet, out float mid, out float len))
                {
                    foreach (float sy in new[] { 1f, -1f })
                        parts.Add(Fillet(RootFillet, len, Paint.Self, s * H + Along(side, mid) + new Vector3(0, sy * T, 0), -s, new Vector3(0, sy, 0)));
                }
                else if (Fit.RootDepth(me, dir, n, out float depth, out _))
                {
                    float l = depth * Blueprint.CellSize + 0.03f;
                    if (l > 0.04f) parts.Add(Slab(Size(l), Paint.Self, s * (H + l * 0.5f)));
                }
            }
            else if (Fit.IsPlate(n.Def) && Fit.PlateNormal(n.O) is var nn && (nn == dir || nn == -dir))
            {
                parts.Add(Slab(Size(H), Paint.Self, s * (H + H * 0.5f)));
                // (On the stub, which runs the edge's whole length, so the fillets do too.)
                if (n.Def.Kind == BlockKind.Wing && n.Def.LiftArea >= 1f)
                    foreach (float sy in new[] { 1f, -1f })
                        parts.Add(Fillet(PanelFillet, Full, Paint.Self, s * (Full - T) + new Vector3(0, sy * T, 0), -s, new Vector3(0, sy, 0)));
            }
        }
    }

    private const float Full = Blueprint.CellSize;

    /// <summary>A point <paramref name="t"/> metres along a panel's edge on that side (along Z for a ±X edge, along X for a ±Z one).</summary>
    private static Vector3 Along(Int3 side, float t) => side.X != 0 ? new Vector3(0, 0, t) : new Vector3(t, 0, 0);

    /// <summary>
    /// Where along a panel's edge a fillet of radius <paramref name="r"/> fits: where the panel is at least that wide
    /// in from the edge (a swept or rounded tip narrows to nothing). The span's middle and length, in metres along it.
    /// </summary>
    private static bool FilletSpan(BlockDef def, Int3 side, float r, out float mid, out float len)
    {
        const int n = 20;
        float lo = float.MaxValue, hi = float.MinValue, inward = r / Full;
        for (int i = 0; i <= n; i++)
        {
            float t = -H + i * Full / n;
            float x = side.X != 0 ? side.X * (0.5f - inward) : t / Full, z = side.X != 0 ? t / Full : side.Z * (0.5f - inward);
            if (!Fit.PlateCovers(def, x, z) || !Fit.PlateCovers(def, side.X != 0 ? side.X * 0.5f : x, side.X != 0 ? z : side.Z * 0.5f)) continue;
            lo = MathF.Min(lo, t);
            hi = MathF.Max(hi, t);
        }

        mid = (lo + hi) * 0.5f;
        len = hi - lo;
        return len > r;
    }

    /// <summary>
    /// A wheel's leg reaches the top of its cell. Where what's above leaves air there (a wing panel across the middle
    /// of its cell, a nacelle rounded away underneath), a blister fixed to the body fills the gap, for the leg to hang
    /// from and fold up into. Wheels hang straight down whichever way they were placed, so this looks straight up.
    /// </summary>
    private static void WheelMount(List<ModelPart> parts, Int3 cell, int o, Func<Int3, Placed> at)
    {
        if (!Fit.WheelGap(at(cell + Int3.Up), out float gap) || gap < 0.03f) return;
        float h = gap + 0.012f;
        Vector3 Local(Vector3 v) => Orientations.ApplyInverse(o, v);
        Vector3 x = Local(Vector3.UnitX), y = Local(Vector3.UnitY), z = Local(Vector3.UnitZ), c = Local(new Vector3(0, H + h * 0.5f - 0.006f, 0));
        parts.Add(new ModelPart
        {
            Prim = Prim.Bevel, Size = new Vector3(0.22f, h, 0.36f), Detail = 0.04f, Paint = Paint.Self, Node = Fixed,
            Transform = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, c.X, c.Y, c.Z, 1),
        });
    }

    /// <summary>
    /// The half-width of a canopy's glass where it meets the fuselage (m), at <paramref name="z"/> metres from the
    /// middle of its box (front toward −Z), following each canopy's model: the bubbles' two overlapping egg shapes and
    /// their sill rails, the dart's point and rails, the framed hood's straight sides.
    /// </summary>
    public static float CanopyHalfWidth(BlockDef def, float z)
    {
        float ez = def.Size.Z * Blueprint.CellSize, w = 0;
        void Egg(float zc, float a, float b)
        {
            float u = (z - zc) / b;
            if (u * u < 1) w = MathF.Max(w, a * MathF.Sqrt(1 - u * u));
        }

        void Rails(float z0, float z1, float a)
        {
            if (z >= z0 && z <= z1) w = MathF.Max(w, a);
        }

        switch (def.Id)
        {
            case "canopy_stealth":
                Egg(0, 0.46f, 0.49f * ez);
                Rails(-0.245f * ez, 0.36f * ez, 0.485f);
                break;
            case "canopy_highback":
                Rails(-0.475f * ez, 0.475f * ez, 0.395f);
                break;
            case "canopy_framed":
                Egg(-0.06f * ez, 0.4f, 0.4f * ez);
                Egg(0.12f * ez, 0.33f, 0.36f * ez);
                Rails(-0.43f * ez, 0.43f * ez, 0.4f);
                break;
            default:
                Egg(-0.13f * ez, 0.5f, 0.37f * ez);
                Egg(0, 0.43f, 0.5f * ez);
                Rails(-0.4f * ez, 0.44f * ez, 0.495f);
                break;
        }

        return w;
    }

    /// <summary>
    /// A canopy sits on the fuselage's top. Where that top is rounded off under its edges, a sill of the fuselage's own
    /// skin fills in under the glass, down to wherever the curve has got to, slice by slice along it, its sides leaning
    /// in like a fairing; and where the body falls away ahead of the glass or behind it (a nose curving down), the sill
    /// slopes down to meet it rather than ending in a wall.
    /// </summary>
    private static void CanopySill(List<ModelPart> parts, BlockDef def, Int3 cell, int o, Func<Int3, Placed> at)
    {
        if (Orientations.Up(o) != Int3.Up) return;
        Vector3 mid = Footprint.LocalCenter(def) * Blueprint.CellSize;
        float ez = def.Size.Z * Blueprint.CellSize, baseY = mid.Y - def.Size.Y * Blueprint.CellSize * 0.5f;
        int n = def.Size.Z * 4;
        float len = ez / n;

        // How far below the canopy's base the body is, the deepest anywhere across (at most a cell), or −1 for nothing there.
        float DropAt(float w, params float[] zs)
        {
            float drop = -1;
            foreach (float px in new[] { -w, -0.5f * w, 0, 0.5f * w, w })
            foreach (float pz in zs)
            {
                Vector3 p = cell.ToVector3() + Orientations.Apply(o, new Vector3(px, baseY, pz + mid.Z) / Blueprint.CellSize);
                if (Fit.Drop(at, p, 1f) is float d) drop = MathF.Max(drop, d * Blueprint.CellSize);
            }

            return drop;
        }

        var drops = new float[n];
        var widths = new float[n];
        int first = -1, last = -1;
        for (int i = 0; i < n; i++)
        {
            float z = -ez * 0.5f + (i + 0.5f) * len;
            widths[i] = CanopyHalfWidth(def, z);
            drops[i] = widths[i] < 0.05f ? -1 : DropAt(widths[i], z - len * 0.5f, z, z + len * 0.5f);
            // (Deeper than that, the glass is hanging out over a steep curve, and filling it would stand the canopy
            // on a pedestal: it's left as built.)
            if (drops[i] < 0.015f || drops[i] > MaxSill) continue;
            if (first < 0) first = i;
            last = i;
            float h = drops[i] + 0.05f;
            parts.Add(Tapered(new Vector3(2 * widths[i], h, len * 1.02f), 0.8f, new Vector3(0, baseY + 0.005f - h * 0.5f, z + mid.Z)));
        }

        if (first < 0) return;
        foreach ((int i, float s) in new[] { (first, -1f), (last, 1f) })
        {
            if (drops[i] < 0.05f) continue;
            float end = -ez * 0.5f + (s < 0 ? i : i + 1) * len, ramp = Math.Clamp(drops[i] * 1.5f, 0.1f, 0.45f);
            // As wide as the glass where the sill ends (narrower toward a pointed windscreen), sloping down to wherever
            // the body has got to at its far end.
            float w = MathF.Max(0.05f, CanopyHalfWidth(def, end) * 0.9f), far = DropAt(w, end + s * ramp);
            if (far > MaxSill * 1.5f) continue;
            float h = MathF.Max(drops[i], far) + 0.05f;
            parts.Add(Ramp(new Vector3(2 * w, h, ramp), s, new Vector3(0, baseY + 0.005f, end + mid.Z)));
        }
    }

    /// <summary>The deepest a canopy's sill goes (m): a body falling away further than that under the glass is left open.</summary>
    public const float MaxSill = 0.3f;

    /// <summary>A slab of the given size whose bottom is narrowed across (by <paramref name="taper"/>), from the one unit slab mesh.</summary>
    private static ModelPart Tapered(Vector3 size, float taper, Vector3 pos) => new()
    {
        Prim = Prim.Slab, Size = Vector3.One, Detail = taper, Detail2 = 1f, Paint = Paint.Self, Node = -1,
        // (The slab narrows toward its +Y end: turned over, that's its bottom.)
        Transform = Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationZ(MathF.PI) * Matrix4x4.CreateTranslation(pos),
    };

    /// <summary>
    /// A ramp from the edge <paramref name="top"/> (its top, middle of its width) sloping down and away along Z
    /// (toward −Z for <paramref name="dir"/> −1, +Z for +1), size.Z long and size.Y deep, from the one wedge mesh.
    /// </summary>
    private static ModelPart Ramp(Vector3 size, float dir, Vector3 top)
    {
        // The wedge fills its half cell where y ≤ z: high at its +Z end. Turned round for a ramp toward +Z.
        Matrix4x4 m = Matrix4x4.CreateScale(size.X / H / 2, size.Y / H / 2, size.Z / H / 2);
        if (dir > 0) m *= Matrix4x4.CreateRotationY(MathF.PI);
        return new ModelPart
        {
            Prim = Prim.Wedge, Size = Vector3.One, Paint = Paint.Self, Node = -1,
            Transform = m * Matrix4x4.CreateTranslation(top + new Vector3(0, -size.Y * 0.5f, dir * size.Z * 0.5f)),
        };
    }
}
