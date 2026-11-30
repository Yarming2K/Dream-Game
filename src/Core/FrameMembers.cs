using System;
using System.Collections.Generic;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>
/// Open steel structure: girders, beams, struts and braces, each a few straight bars of steel (convex pieces, as
/// <see cref="Shapes"/> describes every shape). Unrotated, a member runs front to back (along Z), so a row of them
/// makes one long member; turn it to stand it up. Shells only hit the bars, not the gaps between them.
/// </summary>
public static class FrameMembers
{
    /// <summary>How thick a lattice's bars are, in cells (4.5 cm).</summary>
    public const float LatticeBar = 0.09f;

    private static readonly Dictionary<BlockShape, Shapes.Plane[][]> Cache = new();

    public static bool IsMember(BlockShape s) => s is BlockShape.Lattice or BlockShape.Beam or BlockShape.Tube or BlockShape.Brace or BlockShape.Cross;

    /// <summary>The pieces of a frame member, or null for any other shape.</summary>
    public static Shapes.Plane[][] PiecesOf(BlockShape s)
    {
        if (!IsMember(s)) return null;
        lock (Cache)
        {
            if (Cache.TryGetValue(s, out Shapes.Plane[][] p)) return p;
            p = s switch
            {
                BlockShape.Lattice => Lattice(),
                BlockShape.Beam => Beam(),
                BlockShape.Tube => Tube(),
                BlockShape.Cross => new[]
                {
                    Bar(new Vector3(0, -0.5f, -0.5f), new Vector3(0, 0.5f, 0.5f), Vector3.UnitX, 0.12f, 0.12f),
                    Bar(new Vector3(0, -0.5f, 0.5f), new Vector3(0, 0.5f, -0.5f), Vector3.UnitX, 0.12f, 0.12f),
                },
                _ => new[] { Bar(new Vector3(0, -0.5f, -0.5f), new Vector3(0, 0.5f, 0.5f), Vector3.UnitX, 0.12f, 0.12f) },
            };
            Cache[s] = p;
            return p;
        }
    }

    /// <summary>A box from <paramref name="min"/> to <paramref name="max"/> (only the sides inside the cell need planes).</summary>
    private static Shapes.Plane[] Box(Vector3 min, Vector3 max)
    {
        var planes = new List<Shapes.Plane>();
        if (max.X < 0.5f) planes.Add(new Shapes.Plane(Vector3.UnitX, max.X));
        if (min.X > -0.5f) planes.Add(new Shapes.Plane(-Vector3.UnitX, -min.X));
        if (max.Y < 0.5f) planes.Add(new Shapes.Plane(Vector3.UnitY, max.Y));
        if (min.Y > -0.5f) planes.Add(new Shapes.Plane(-Vector3.UnitY, -min.Y));
        if (max.Z < 0.5f) planes.Add(new Shapes.Plane(Vector3.UnitZ, max.Z));
        if (min.Z > -0.5f) planes.Add(new Shapes.Plane(-Vector3.UnitZ, -min.Z));
        return planes.ToArray();
    }

    /// <summary>
    /// A straight bar of rectangular section from <paramref name="a"/> to <paramref name="b"/> (running on to the
    /// cell's sides), <paramref name="thick"/> across along <paramref name="across"/> and <paramref name="wide"/> the
    /// other way. Its ends are trimmed square to the bar where they'd poke past those points.
    /// </summary>
    private static Shapes.Plane[] Bar(Vector3 a, Vector3 b, Vector3 across, float thick, float wide)
    {
        Vector3 dir = Vector3.Normalize(b - a);
        Vector3 u = Vector3.Normalize(across - dir * Vector3.Dot(across, dir));
        Vector3 v = Vector3.Cross(dir, u);
        Vector3 mid = (a + b) / 2;
        float half = Vector3.Distance(a, b) / 2;
        return new[]
        {
            new Shapes.Plane(u, Vector3.Dot(u, mid) + thick / 2), new Shapes.Plane(-u, -Vector3.Dot(u, mid) + thick / 2),
            new Shapes.Plane(v, Vector3.Dot(v, mid) + wide / 2), new Shapes.Plane(-v, -Vector3.Dot(v, mid) + wide / 2),
            new Shapes.Plane(dir, Vector3.Dot(dir, mid) + half), new Shapes.Plane(-dir, -Vector3.Dot(dir, mid) + half),
        };
    }

    /// <summary>
    /// A lattice girder: a steel chord along each of the four edges running front to back, a square frame of bars
    /// at the back end (so a row has one every cell), and a diagonal across each side between them.
    /// </summary>
    private static Shapes.Plane[][] Lattice()
    {
        const float t = LatticeBar, h = 0.5f, i = h - t;
        var pieces = new List<Shapes.Plane[]>();
        // Chords.
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sy in new[] { -1f, 1f })
            pieces.Add(Box(new Vector3(sx > 0 ? i : -h, sy > 0 ? i : -h, -h), new Vector3(sx > 0 ? h : -i, sy > 0 ? h : -i, h)));
        // The square frame at the back, between the chords.
        pieces.Add(Box(new Vector3(-i, i, i), new Vector3(i, h, h)));
        pieces.Add(Box(new Vector3(-i, -h, i), new Vector3(i, -i, h)));
        pieces.Add(Box(new Vector3(-h, -i, i), new Vector3(-i, i, h)));
        pieces.Add(Box(new Vector3(i, -i, i), new Vector3(h, i, h)));
        // A diagonal across each side, from the front of one chord to the back of the other.
        float m = h - t / 2;
        pieces.Add(Bar(new Vector3(-m, m, -h), new Vector3(m, m, i), Vector3.UnitY, t, t));
        pieces.Add(Bar(new Vector3(m, -m, -h), new Vector3(-m, -m, i), Vector3.UnitY, t, t));
        pieces.Add(Bar(new Vector3(-m, -m, -h), new Vector3(-m, m, i), Vector3.UnitX, t, t));
        pieces.Add(Bar(new Vector3(m, m, -h), new Vector3(m, -m, i), Vector3.UnitX, t, t));
        return pieces.ToArray();
    }

    /// <summary>An I-beam: a web standing upright between a flange top and bottom, the full height of the cell.</summary>
    private static Shapes.Plane[][] Beam()
    {
        const float h = 0.5f, f = 0.08f, web = 0.06f, flange = 0.3f;
        // Each flange in three: over the web, and either side of it, so every face is either wholly against
        // another piece or wholly in the open (a face's middle decides whether it's drawn).
        var pieces = new List<Shapes.Plane[]>();
        foreach ((float y0, float y1) in new[] { (h - f, h), (-h, -h + f) })
        {
            pieces.Add(Box(new Vector3(-flange, y0, -h), new Vector3(-web, y1, h)));
            pieces.Add(Box(new Vector3(-web, y0, -h), new Vector3(web, y1, h)));
            pieces.Add(Box(new Vector3(web, y0, -h), new Vector3(flange, y1, h)));
        }

        pieces.Add(Box(new Vector3(-web, -h + f, -h), new Vector3(web, h - f, h)));
        return pieces.ToArray();
    }

    /// <summary>A round steel tube (eight-sided, shaded round) through the middle of the cell.</summary>
    private static Shapes.Plane[][] Tube()
    {
        const float r = 0.16f;
        var planes = new List<Shapes.Plane>();
        for (int k = 0; k < 8; k++)
        {
            float a = k * MathF.PI / 4 + MathF.PI / 8;
            planes.Add(new Shapes.Plane(new Vector3(MathF.Cos(a), MathF.Sin(a), 0), r));
        }

        return new[] { planes.ToArray() };
    }
}
