using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>What a zone marked on the ground is surfaced with.</summary>
public enum GroundSurface
{
    Grass,
    Gravel,
    SteelMatting,
    Concrete,
}

/// <summary>
/// A zone marked on the ground: a rectangle at any heading. Marking it levels the ground under it and lays what it
/// needs (a runway's surface, markings and lights; a hangar; a motor pool's workshop; a quay), see <see cref="GroundZones.Plan"/>.
/// </summary>
public sealed class GroundZone
{
    public ZoneKind Kind;
    public Vector2 Center;

    /// <summary>Which way it points, as a compass bearing in degrees: 0 toward −z, 90 toward +x.</summary>
    public float HeadingDeg;

    /// <summary>Along the way it points, and across.</summary>
    public float LengthM, WidthM;
    public GroundSurface Surface = GroundSurface.Concrete;

    private float Rad => HeadingDeg * MathF.PI / 180f;
    public Vector2 Forward => new(MathF.Sin(Rad), -MathF.Cos(Rad));
    public Vector2 Right => new(MathF.Cos(Rad), MathF.Sin(Rad));
    public Vector2 ToWorld(float along, float across) => Center + Forward * along + Right * across;

    public Vector2 ToLocal(Vector2 p)
    {
        Vector2 d = p - Center;
        return new Vector2(Vector2.Dot(d, Forward), Vector2.Dot(d, Right));
    }

    public bool Contains(Vector2 p, float margin = 0f)
    {
        Vector2 l = ToLocal(p);
        return MathF.Abs(l.X) <= LengthM * 0.5f + margin && MathF.Abs(l.Y) <= WidthM * 0.5f + margin;
    }

    public GroundZone Clone() => (GroundZone)MemberwiseClone();
}

public enum MarkColor
{
    White,
    Yellow,
}

public enum MarkShape
{
    /// <summary>A painted rectangle, <see cref="GroundMark.Length"/> along by <see cref="GroundMark.Width"/> across.</summary>
    Rect,

    /// <summary>A painted ring: radius <see cref="GroundMark.Length"/>, line <see cref="GroundMark.Width"/> wide.</summary>
    Ring,

    /// <summary>Painted letters or numbers <see cref="GroundMark.Length"/> tall, reading toward the zone's front (turned by <see cref="GroundMark.Turn"/> degrees).</summary>
    Text,
}

/// <summary>Paint on a zone, in its own frame (meters along and across from its middle).</summary>
public readonly record struct GroundMark(float Along, float Across, float Length, float Width, MarkColor Color, MarkShape Shape = MarkShape.Rect, string Text = null, float Turn = 0f);

public enum LightColor
{
    White,
    Green,
    Red,
    Blue,
}

/// <summary>A small light set in or beside a zone, in its frame.</summary>
public readonly record struct GroundLight(float Along, float Across, LightColor Color);

/// <summary>A building that comes with a zone: where its middle goes (in the zone's frame) and how far it's turned from the zone's heading.</summary>
public sealed class GroundStructure
{
    public Blueprint Design;
    public float Along, Across;

    /// <summary>Quarter turns from the zone's heading (the design's front, −z, faces the zone's front at 0).</summary>
    public int Quarter;
}

/// <summary>What marking a zone on the ground does: how the ground is levelled, the earth moved, what's painted and built, and what's wrong.</summary>
public sealed class GroundPlan
{
    public GroundZone Zone;

    /// <summary>The sea's height where it was planned.</summary>
    public float SeaLevel;

    /// <summary>The finished ground: this height at the middle, rising this much per meter toward the front (runways can slope a little).</summary>
    public float BaseHeight, Grade;

    /// <summary>Earth to dig out and to bring in (m³), and the deepest cut and highest fill (m).</summary>
    public float CutM3, FillM3, MaxCutM, MaxFillM;

    /// <summary>Berths: the shallowest water in the zone (m).</summary>
    public float DepthM = float.PositiveInfinity;

    /// <summary>Berths: which side the land is on (+1 its right, −1 its left); the quay is built along it.</summary>
    public int LandSide;

    public List<string> Problems = new();
    public ZoneInfo Info;
    public List<GroundMark> Marks = new();
    public List<GroundLight> Lights = new();
    public List<GroundStructure> Structures = new();

    public bool Ok => Problems.Count == 0;

    /// <summary>The finished height at a point inside the zone.</summary>
    public float TargetAt(Vector2 p) => BaseHeight + Grade * Zone.ToLocal(p).X;

    /// <summary>
    /// The ground at a point once the zone is made: its level inside, easing back to the ground as it was across a
    /// shoulder round it; untouched beyond. A berth only levels its quay strip on the land side.
    /// </summary>
    public float LevelledAt(Vector2 p, float current)
    {
        Vector2 l = Zone.ToLocal(p);
        float halfL = Zone.LengthM * 0.5f, halfW = Zone.WidthM * 0.5f;
        float acrossFrom = -halfW, acrossTo = halfW;
        if (Zone.Kind == ZoneKind.Berth)
        {
            // The quay: a strip along the land side, from the water's edge of the zone inland.
            acrossFrom = LandSide > 0 ? halfW : -halfW - GroundZones.QuayDepthM;
            acrossTo = LandSide > 0 ? halfW + GroundZones.QuayDepthM : -halfW;
        }

        float dx = MathF.Max(0, MathF.Abs(l.X) - halfL);
        float dy = MathF.Max(0, MathF.Max(acrossFrom - l.Y, l.Y - acrossTo));
        float outside = MathF.Sqrt(dx * dx + dy * dy);
        if (outside >= GroundZones.ShoulderM) return current;
        float along = Math.Clamp(l.X, -halfL, halfL);
        float target = BaseHeight + Grade * along;
        float t = outside / GroundZones.ShoulderM;
        t = t * t * (3 - 2 * t);
        return target + (current - target) * t;
    }
}

/// <summary>
/// Zones marked on the ground. Mark one and the ground under it is levelled (cut and filled, easing back over a
/// shoulder) and the thing itself appears: a runway's surface, markings and lights; a helipad; an apron with its
/// stands and a fuel and ammunition point; a hangar over it; a motor pool's bays and workshop; a quay.
/// </summary>
public static class GroundZones
{
    /// <summary>Width of the slope that eases levelled ground back into the land round it (m).</summary>
    public const float ShoulderM = 10f;

    /// <summary>Steepest a runway may slope along its length.</summary>
    public const float MaxRunwayGrade = 0.015f;

    /// <summary>More cutting or filling than this anywhere and it can't be made: pick flatter ground (m).</summary>
    public const float MaxEarthworkM = 25f;

    /// <summary>A quay: how far inland it reaches from the berth, and how high its deck stands above the sea.</summary>
    public const float QuayDepthM = 8f, QuayAboveSeaM = 2.5f;

    /// <summary>Water a ship needs under its keel at a berth, past its draft (m).</summary>
    public const float KeelClearanceM = 1f;

    /// <summary>The heaviest single vehicle a surface carries (t).</summary>
    public static float Rating(GroundSurface s) => s switch
    {
        GroundSurface.Grass => 12f,
        GroundSurface.Gravel => 30f,
        GroundSurface.SteelMatting => 40f,
        _ => 200f,
    };

    public static string SurfaceName(GroundSurface s) => s switch
    {
        GroundSurface.Grass => "grass",
        GroundSurface.Gravel => "gravel",
        GroundSurface.SteelMatting => "steel matting",
        _ => "concrete",
    };

    /// <summary>The usual surface, size limits and starting size for each kind (m).</summary>
    public static GroundSurface DefaultSurface(ZoneKind k) => k == ZoneKind.VehiclePark ? GroundSurface.Gravel : GroundSurface.Concrete;

    public static (float MinL, float MaxL, float MinW, float MaxW) Limits(ZoneKind k) => k switch
    {
        ZoneKind.Runway => (80f, 3000f, 12f, 80f),
        ZoneKind.Helipad => (12f, 60f, 12f, 60f),
        ZoneKind.Hangar => (12f, 120f, 12f, 100f),
        ZoneKind.Berth => (20f, 400f, 8f, 60f),
        _ => (10f, 600f, 10f, 600f),
    };

    public static (float L, float W) DefaultSize(ZoneKind k) => k switch
    {
        ZoneKind.Runway => (600f, 30f),
        ZoneKind.Helipad => (20f, 20f),
        ZoneKind.Hangar => (30f, 26f),
        ZoneKind.Parking => (60f, 80f),
        ZoneKind.VehiclePark => (40f, 30f),
        _ => (80f, 20f),
    };

    /// <summary>A hangar's height from its width: room for a fin under an arch-free flat roof (m).</summary>
    public static float HangarHeightM(float width) => MathF.Max(7f, MathF.Min(14f, 4f + width * 0.15f));

    /// <summary>
    /// Works out a zone on the ground: samples the land every <paramref name="sampleM"/> meters, levels it (a flat
    /// plane; runways may slope gently along their length), counts the earth moved, lists what's wrong, and lays
    /// out its paint, lights and buildings.
    /// </summary>
    public static GroundPlan Plan(GroundZone z, Func<float, float, float> heightAt, float seaLevel = 0f, float sampleM = 2f)
    {
        var plan = new GroundPlan { Zone = z, SeaLevel = seaLevel };
        (float minL, float maxL, float minW, float maxW) = Limits(z.Kind);
        z.LengthM = Math.Clamp(z.LengthM, minL, maxL);
        z.WidthM = Math.Clamp(z.WidthM, minW, maxW);
        float halfL = z.LengthM * 0.5f, halfW = z.WidthM * 0.5f;

        // Sample the zone.
        var pts = new List<(float along, float across, float h)>();
        for (float a = -halfL; a <= halfL + 1e-3f; a += sampleM)
        for (float c = -halfW; c <= halfW + 1e-3f; c += sampleM)
        {
            Vector2 p = z.ToWorld(a, c);
            pts.Add((a, c, heightAt(p.X, p.Y)));
        }

        int wet = pts.Count(q => q.h < seaLevel + 0.3f);
        if (z.Kind == ZoneKind.Berth)
        {
            // The ships' water: mostly sea, with land along one side for the quay.
            plan.DepthM = pts.Count > 0 ? pts.Min(q => seaLevel - q.h) : 0;
            float side(int s)
            {
                float sum = 0;
                int n = 0;
                for (float a = -halfL; a <= halfL + 1e-3f; a += sampleM)
                {
                    Vector2 p = z.ToWorld(a, s * (halfW + QuayDepthM * 0.5f));
                    sum += heightAt(p.X, p.Y);
                    n++;
                }

                return sum / Math.Max(n, 1);
            }

            float right = side(1), left = side(-1);
            plan.LandSide = right >= left ? 1 : -1;
            plan.BaseHeight = seaLevel + QuayAboveSeaM;
            if (wet < pts.Count * 0.8f) plan.Problems.Add("A berth is the water ships tie up in: draw it on the sea, beside the shore.");
            else if (MathF.Max(right, left) < seaLevel + 0.5f) plan.Problems.Add("There's no shore beside it for the quay: draw it along the coast.");
            else if (plan.DepthM < 3f) plan.Problems.Add($"Too shallow: {MathF.Max(0, plan.DepthM):0.#} m. Ships need water deeper than they draw.");
        }
        else
        {
            if (wet > pts.Count * 0.02f) plan.Problems.Add("Part of it is in the sea: mark it on dry land.");
            if (z.Kind == ZoneKind.Runway && pts.Count > 1)
            {
                // A straight line along the length, as steep as allowed and no steeper.
                float ma = pts.Average(q => q.along), mh = pts.Average(q => q.h);
                float num = pts.Sum(q => (q.along - ma) * (q.h - mh)), den = pts.Sum(q => (q.along - ma) * (q.along - ma));
                plan.Grade = den > 0 ? Math.Clamp(num / den, -MaxRunwayGrade, MaxRunwayGrade) : 0;
                plan.BaseHeight = pts.Average(q => q.h - plan.Grade * q.along);
            }
            else plan.BaseHeight = pts.Count > 0 ? pts.Average(q => q.h) : 0;

            plan.BaseHeight = MathF.Max(plan.BaseHeight, seaLevel + 1f);
        }

        // Earth moved: inside and across the shoulder.
        float cell = sampleM * sampleM;
        float reach = halfW + (z.Kind == ZoneKind.Berth ? QuayDepthM : 0) + ShoulderM;
        for (float a = -halfL - ShoulderM; a <= halfL + ShoulderM + 1e-3f; a += sampleM)
        for (float c = -reach; c <= reach + 1e-3f; c += sampleM)
        {
            Vector2 p = z.ToWorld(a, c);
            float h = heightAt(p.X, p.Y);
            if (z.Kind == ZoneKind.Berth && h < seaLevel) continue;
            float d = plan.LevelledAt(p, h) - h;
            if (d > 0)
            {
                plan.FillM3 += d * cell;
                plan.MaxFillM = MathF.Max(plan.MaxFillM, d);
            }
            else
            {
                plan.CutM3 -= d * cell;
                plan.MaxCutM = MathF.Max(plan.MaxCutM, -d);
            }
        }

        if (MathF.Max(plan.MaxCutM, plan.MaxFillM) > MaxEarthworkM)
            plan.Problems.Add($"Too much earth to move: up to {MathF.Max(plan.MaxCutM, plan.MaxFillM):0} m of {(plan.MaxCutM >= plan.MaxFillM ? "cutting" : "filling")}. Pick flatter ground.");

        plan.Info = new ZoneInfo
        {
            Kind = z.Kind, LengthM = z.LengthM, WidthM = z.WidthM,
            FloorRatingT = Rating(z.Surface), WeakestFloor = SurfaceName(z.Surface),
            HeightM = z.Kind == ZoneKind.Hangar ? HangarHeightM(z.WidthM) - 0.5f : float.PositiveInfinity,
            DepthM = z.Kind == ZoneKind.Berth ? MathF.Max(0, plan.DepthM) : float.PositiveInfinity,
        };

        Lay(plan);
        return plan;
    }

    /// <summary>The paint, lights and buildings that come with each kind.</summary>
    private static void Lay(GroundPlan plan)
    {
        GroundZone z = plan.Zone;
        float halfL = z.LengthM * 0.5f, halfW = z.WidthM * 0.5f;
        var m = plan.Marks;
        switch (z.Kind)
        {
            case ZoneKind.Runway:
            {
                // Edge stripes, threshold bars and the runway's number at each end, aiming blocks on a long runway,
                // and dashes down the middle; edge lights every 60 m, green across each end.
                foreach (int s in new[] { -1, 1 }) m.Add(new GroundMark(0, s * (halfW - 1f), z.LengthM - 2f, 0.9f, MarkColor.White));
                float bar = MathF.Min(30f, z.LengthM * 0.06f);
                int keys = Math.Clamp((int)(z.WidthM / 4f), 4, 16);
                float pitch = (z.WidthM - 4f) / keys;
                int number = (int)MathF.Round(((z.HeadingDeg % 360f) + 360f) % 360f / 10f);
                if (number == 0) number = 36;
                int back = (number + 17) % 36 + 1;
                foreach (int end in new[] { -1, 1 })
                {
                    float at = end * (halfL - 6f - bar * 0.5f);
                    for (int i = 0; i < keys; i++) m.Add(new GroundMark(at, -halfW + 2f + pitch * (i + 0.5f), bar, pitch * 0.55f, MarkColor.White));
                    // The start end (−along) carries the heading aircraft take off on; the far end the reverse.
                    float numAt = end * (halfL - 6f - bar - 14f);
                    m.Add(new GroundMark(numAt, 0, MathF.Min(18f, z.WidthM * 0.45f), z.WidthM * 0.5f, MarkColor.White, MarkShape.Text,
                        (end < 0 ? number : back).ToString("00"), end < 0 ? 0 : 180));
                    if (z.LengthM >= 600f)
                        foreach (int s in new[] { -1, 1 })
                            m.Add(new GroundMark(end * (halfL - 300f), s * halfW * 0.45f, 45f, MathF.Min(8f, halfW * 0.3f), MarkColor.White));
                }

                float dash = Math.Clamp(z.LengthM / 20f, 6f, 30f), gap = dash * 0.67f;
                float run = halfL - 6f - bar - 30f;
                for (float a = -run; a + dash <= run; a += dash + gap) m.Add(new GroundMark(a + dash * 0.5f, 0, dash, 0.9f, MarkColor.White));
                for (float a = -halfL + 10f; a <= halfL - 10f; a += 60f)
                    foreach (int s in new[] { -1, 1 }) plan.Lights.Add(new GroundLight(a, s * (halfW + 1.5f), LightColor.White));
                foreach (int end in new[] { -1, 1 })
                    for (float c = -halfW + 1f; c <= halfW - 1f; c += 3f) plan.Lights.Add(new GroundLight(end * (halfL + 1f), c, LightColor.Green));
                break;
            }

            case ZoneKind.Helipad:
            {
                float r = MathF.Min(halfL, halfW);
                m.Add(new GroundMark(0, 0, r - 1.2f, 0.6f, MarkColor.White, MarkShape.Ring));
                m.Add(new GroundMark(0, 0, r * 0.42f, 0.45f, MarkColor.Yellow, MarkShape.Ring));
                m.Add(new GroundMark(0, 0, r * 0.5f, r * 0.36f, MarkColor.White, MarkShape.Text, "H"));
                for (int i = 0; i < 8; i++)
                {
                    float a = i * MathF.PI / 4;
                    plan.Lights.Add(new GroundLight(MathF.Cos(a) * (r + 0.6f), MathF.Sin(a) * (r + 0.6f), LightColor.Green));
                }

                // A pair of supply crates beside it, so helicopters set down on it are rearmed and refuelled.
                plan.Structures.Add(new GroundStructure { Design = SupplyPoint(1), Along = 0, Across = halfW + 4f, Quarter = 1 });
                break;
            }

            case ZoneKind.Parking:
            {
                // Stands for aircraft, each with a lead-in line from the front and a number, and supply points along
                // the back so whatever parks on them is rearmed and refuelled.
                (float sl, float sw) = (20f, 20f);
                int across = Math.Max(1, (int)(z.WidthM / sw)), along = Math.Max(1, (int)(z.LengthM / sl));
                float w0 = z.WidthM / across, l0 = z.LengthM / along;
                int n = 0;
                for (int i = 0; i < along; i++)
                for (int j = 0; j < across; j++)
                {
                    float a = -halfL + l0 * (i + 0.5f), c = -halfW + w0 * (j + 0.5f);
                    foreach (int s in new[] { -1, 1 }) m.Add(new GroundMark(a, c + s * (w0 * 0.5f - 0.6f), l0 - 2f, 0.25f, MarkColor.Yellow));
                    m.Add(new GroundMark(a - l0 * 0.15f, c, l0 * 0.7f, 0.25f, MarkColor.Yellow));
                    m.Add(new GroundMark(a + l0 * 0.4f, c, 3f, 2f, MarkColor.Yellow, MarkShape.Text, (++n).ToString()));
                }

                for (float c = -halfW + 12f; c <= halfW - 12f + 1e-3f; c += MathF.Max(24f, (z.WidthM - 24f) / 3f))
                    plan.Structures.Add(new GroundStructure { Design = SupplyPoint(1), Along = -halfL - 3f, Across = c });
                break;
            }

            case ZoneKind.VehiclePark:
            {
                // Bays 5 m wide, driven into from the front, in rows back from the workshop that stands along the back
                // edge facing them; it mends and rearms whatever is parked near it (the first row; more rows are parking).
                const float bayW = 5f, bayL = 10f;
                int bays = Math.Max(1, (int)(z.WidthM / bayW));
                int rows = Math.Max(1, (int)((z.LengthM - 6f) / (bayL + 7f)));
                for (int r = 0; r < rows; r++)
                {
                    float a = -halfL + 2f + bayL * 0.5f + r * (bayL + 7f);
                    for (int b = 0; b <= bays; b++) m.Add(new GroundMark(a, -halfW + b * z.WidthM / bays, bayL, 0.2f, MarkColor.White));
                }

                plan.Structures.Add(new GroundStructure { Design = Workshop(MathF.Min(z.WidthM, 16f)), Along = -halfL - 3.5f, Across = 0, Quarter = 0 });
                break;
            }

            case ZoneKind.Hangar:
                // The hangar itself, its doors facing the zone's front; a lead-in line out of its doors.
                plan.Structures.Add(new GroundStructure { Design = Hangar(z.LengthM, z.WidthM), Along = 0, Across = 0 });
                m.Add(new GroundMark(halfL + 10f, 0, 20f, 0.3f, MarkColor.Yellow));
                break;

            case ZoneKind.Berth:
            {
                // The quay along the land side: its edge painted, with bollards and supply crates along it.
                float edge = plan.LandSide * (halfW + 0.4f);
                m.Add(new GroundMark(0, edge, z.LengthM, 0.3f, MarkColor.Yellow));
                plan.Structures.Add(new GroundStructure
                {
                    Design = Quay(z.LengthM), Along = 0, Across = plan.LandSide * (halfW + QuayDepthM * 0.5f), Quarter = plan.LandSide > 0 ? 3 : 1,
                });
                break;
            }
        }
    }

    // ------------------------------------------------------------------ the buildings that come with zones

    private static int Cells(float m) => Math.Max(2, (int)MathF.Round(m / Blueprint.CellSize));

    /// <summary>
    /// A hangar: corrugated steel walls and roof on a concrete footing, open across its front (−z), lamps under the
    /// roof, and a workbench and supply crates along the back wall so aircraft inside are mended, rearmed and refuelled.
    /// </summary>
    public static Blueprint Hangar(float lengthM, float widthM)
    {
        int lc = Cells(lengthM), wc = Cells(widthM), hc = Cells(HangarHeightM(widthM));
        int x0 = -wc / 2, x1 = x0 + wc - 1, z0 = -lc / 2, z1 = z0 + lc - 1;
        var cells = new Dictionary<Int3, BlueprintBlock>();
        void Put(int x, int y, int z, string id, int o = 0) => cells.TryAdd(new Int3(x, y, z), new BlueprintBlock(id, new Int3(x, y, z), o));
        for (int z = z0; z <= z1; z++)
        {
            Put(x0, 0, z, "foundation");
            Put(x1, 0, z, "foundation");
        }

        for (int x = x0; x <= x1; x++) Put(x, 0, z1, "foundation");
        for (int y = 1; y <= hc; y++)
        {
            for (int z = z0; z <= z1; z++)
            {
                Put(x0, y, z, "corrugated");
                Put(x1, y, z, "corrugated");
            }

            for (int x = x0; x <= x1; x++)
                if (y > hc - 2 || x <= x0 + 1 || x >= x1 - 1) Put(x, y, z0, "corrugated");
            for (int x = x0; x <= x1; x++) Put(x, y, z1, "corrugated");
        }

        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
            Put(x, hc + 1, z, "corrugated");
        for (int x = x0 + 6; x <= x1 - 6; x += 16)
        for (int z = z0 + 8; z <= z1 - 4; z += 16)
            Put(x, hc, z, "lamp", Orientations.RotateAroundX(0, 2));
        // Along the back wall (its blocks are 4×2×2 and 2×2×2, anchored a cell in from their corner).
        Put(x0 + 4, 1, z1 - 2, "workbench");
        Put(x1 - 3, 1, z1 - 2, "supply_crate");
        Put(x1 - 6, 1, z1 - 2, "supply_crate");
        Blueprint bp = Blueprint.FromCellMap("Hangar", cells.Values);
        // Its floor space, open at the front.
        bp.Zones = new List<BlueprintZone> { BlueprintZone.Box(ZoneKind.Hangar, new Int3(x0 + 1, 1, z0), new Int3(x1 - 1, hc, z1 - 4)) };
        return bp;
    }

    /// <summary>A motor pool's workshop: an open-fronted shed with a workbench, supply crates and a lamp (front −z).</summary>
    public static Blueprint Workshop(float widthM)
    {
        int wc = Cells(widthM), lc = 12, hc = 9;
        int x0 = -wc / 2, x1 = x0 + wc - 1, z0 = -lc / 2, z1 = z0 + lc - 1;
        var cells = new Dictionary<Int3, BlueprintBlock>();
        void Put(int x, int y, int z, string id, int o = 0) => cells.TryAdd(new Int3(x, y, z), new BlueprintBlock(id, new Int3(x, y, z), o));
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
            Put(x, 0, z, "foundation");
        for (int y = 1; y <= hc; y++)
        {
            for (int z = z0; z <= z1; z++)
            {
                Put(x0, y, z, "corrugated");
                Put(x1, y, z, "corrugated");
            }

            for (int x = x0; x <= x1; x++) Put(x, y, z1, "corrugated");
        }

        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
            Put(x, hc + 1, z, "corrugated");
        // Bench and crates near the open front, to reach the vehicles parked in front of it.
        Put(x0 + 4, 1, z0 + 2, "workbench");
        Put(x1 - 3, 1, z0 + 2, "supply_crate");
        Put(x1 - 6, 1, z0 + 2, "supply_crate");
        Put(0, hc, 0, "lamp", Orientations.RotateAroundX(0, 2));
        return Blueprint.FromCellMap("Workshop", cells.Values);
    }

    /// <summary>A fuel and ammunition point: <paramref name="pairs"/> pairs of supply crates on a concrete pad.</summary>
    public static Blueprint SupplyPoint(int pairs)
    {
        var cells = new Dictionary<Int3, BlueprintBlock>();
        void Put(int x, int y, int z, string id) => cells.TryAdd(new Int3(x, y, z), new BlueprintBlock(id, new Int3(x, y, z)));
        int w = pairs * 6;
        for (int x = -w / 2; x < w - w / 2; x++)
        for (int z = -3; z <= 2; z++)
            Put(x, 0, z, "foundation");
        for (int i = 0; i < pairs; i++)
        {
            int x = -w / 2 + i * 6 + 1;
            Put(x, 1, -1, "supply_crate");
            Put(x + 3, 1, -1, "supply_crate");
        }

        return Blueprint.FromCellMap("Supply point", cells.Values);
    }

    /// <summary>A quay: a concrete deck along the water (its face at −z), bollards along its edge, supply crates every 25 m, lamps.</summary>
    public static Blueprint Quay(float lengthM)
    {
        int lc = Cells(lengthM), dc = Cells(QuayDepthM);
        int x0 = -lc / 2, x1 = x0 + lc - 1, z0 = -dc / 2, z1 = z0 + dc - 1;
        var cells = new Dictionary<Int3, BlueprintBlock>();
        void Put(int x, int y, int z, string id) => cells.TryAdd(new Int3(x, y, z), new BlueprintBlock(id, new Int3(x, y, z)));
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
            Put(x, 0, z, "foundation");
        for (int x = x0 + 4; x <= x1 - 4; x += 20) Put(x, 1, z0 + 1, "bollard");
        for (int x = x0 + 10; x <= x1 - 4; x += 50) Put(x, 1, z0 + 6, "supply_crate");
        return Blueprint.FromCellMap("Quay", cells.Values);
    }
}
