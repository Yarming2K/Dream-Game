using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>How a vehicle's instruments are drawn while you drive it.</summary>
public enum OverlayStyle
{
    /// <summary>Whatever its cockpit comes with.</summary>
    Auto,

    /// <summary>Nothing boxed in: speed, height and heading on one ring round the aim point, weapons in a line under it.</summary>
    Ring,

    /// <summary>Smoked-glass panels floating beside the vehicle: flight or drive data, weapons, systems, damage, radar.</summary>
    Glass,

    /// <summary>Green symbology over the view: heading, speed and height tapes, pitch ladder, lock box.</summary>
    FighterHud,

    /// <summary>A reflector gunsight and a period instrument panel.</summary>
    Gauges,

    /// <summary>Compass with hull and turret, damage diagram, ammo cards, crew: land vehicles and ships.</summary>
    Tactical,

    /// <summary>The original text panels in the corners.</summary>
    Classic,
}

/// <summary>Which overlay a vehicle shows, and what each style is.</summary>
public static class Overlays
{
    /// <summary>The styles the game draws so far; any other shows as <see cref="OverlayStyle.Ring"/> until it's built.</summary>
    public static readonly OverlayStyle[] Built = { OverlayStyle.Ring, OverlayStyle.Glass, OverlayStyle.Classic };

    /// <summary>Every style a player can pick, in the order the pickers list them.</summary>
    public static readonly OverlayStyle[] Choices =
        { OverlayStyle.Auto, OverlayStyle.Ring, OverlayStyle.Glass, OverlayStyle.FighterHud, OverlayStyle.Gauges, OverlayStyle.Tactical, OverlayStyle.Classic };

    public static bool IsBuilt(OverlayStyle s) => Array.IndexOf(Built, s) >= 0;

    public static string Name(OverlayStyle s) => s switch
    {
        OverlayStyle.Auto => "From the cockpit",
        OverlayStyle.Ring => "Ring",
        OverlayStyle.Glass => "Glass",
        OverlayStyle.FighterHud => "Fighter HUD",
        OverlayStyle.Gauges => "Gauges",
        OverlayStyle.Tactical => "Tactical",
        _ => "Classic",
    };

    public static string Describe(OverlayStyle s) => s switch
    {
        OverlayStyle.Auto => "Whatever the cockpit comes with: the Stealth Canopy brings the Ring, the Bubble and Tandem the Fighter HUD, the framed canopies Gauges, and seats in land vehicles and ships Tactical. Styles not built yet show as the Ring.",
        OverlayStyle.Ring => "Nothing boxed in: speed, height and heading on one ring round the aim point, weapons in a line under it, contacts round its edge. A missile coming at you lights up the ring on its side; damage shows for a moment after a hit.",
        OverlayStyle.Glass => "Smoked-glass panels floating beside the vehicle: speed and heading, weapons, systems, throttle and fuel, damage, radar, and a card on the target you're locked on.",
        OverlayStyle.FighterHud => "Green symbology over the view: heading, speed and height tapes, a pitch ladder and the lock box. Not built yet: shows as the Ring for now.",
        OverlayStyle.Gauges => "A reflector gunsight and a period instrument panel. Not built yet: shows as the Ring for now.",
        OverlayStyle.Tactical => "A compass with hull and turret, damage diagram, ammo cards and crew. Not built yet: shows as the Ring for now.",
        _ => "The original text panels in the corners, with every key spelled out.",
    };

    /// <summary>The id a design stores (null for <see cref="OverlayStyle.Auto"/>).</summary>
    public static string Id(OverlayStyle s) => s == OverlayStyle.Auto ? null : s.ToString().ToLowerInvariant();

    public static OverlayStyle FromId(string id)
    {
        foreach (OverlayStyle s in Choices)
            if (string.Equals(Id(s), id, StringComparison.OrdinalIgnoreCase)) return s;
        return OverlayStyle.Auto;
    }

    /// <summary>The style a design's cockpit comes with.</summary>
    public static OverlayStyle CockpitDefault(IEnumerable<string> blockIds)
    {
        var ids = new HashSet<string>(blockIds);
        if (ids.Contains("canopy_stealth")) return OverlayStyle.Ring;
        if (ids.Contains("canopy_bubble") || ids.Contains("canopy_tandem")) return OverlayStyle.FighterHud;
        if (ids.Contains("canopy_framed") || ids.Contains("canopy_highback")) return OverlayStyle.Gauges;
        return OverlayStyle.Tactical;
    }

    /// <summary>The style a design asks for: its own pick, or its cockpit's.</summary>
    public static OverlayStyle Chosen(Blueprint bp)
    {
        OverlayStyle pick = FromId(bp?.Overlay);
        return pick != OverlayStyle.Auto ? pick : CockpitDefault(bp?.Blocks.Select(b => b.Id) ?? Enumerable.Empty<string>());
    }

    /// <summary>What actually shows: <see cref="Chosen"/>, or the Ring while that style isn't built yet.</summary>
    public static OverlayStyle Shown(Blueprint bp) => Shown(Chosen(bp));

    public static OverlayStyle Shown(OverlayStyle s) => IsBuilt(s) ? s : OverlayStyle.Ring;
}

/// <summary>The instruments' arithmetic: compass headings, radar plots, fuel endurance and the damage map.</summary>
public static class Instruments
{
    /// <summary>
    /// A compass heading in degrees (0 to 360) for a direction in the world: north is −Z (the way designs face
    /// when placed), east is +X.
    /// </summary>
    public static float Heading(Vector3 dir)
    {
        float deg = MathF.Atan2(dir.X, -dir.Z) * 180f / MathF.PI;
        return (deg % 360f + 360f) % 360f;
    }

    /// <summary>The signed difference from heading <paramref name="from"/> to <paramref name="to"/>, −180 to 180 (positive: to the right).</summary>
    public static float Turn(float from, float to) => ((to - from) % 360f + 540f) % 360f - 180f;

    /// <summary>
    /// Where a contact sits on a forward radar arc: x from −1 (far left edge) to 1 (far right), y from 0 (here) to 1 (the
    /// arc's range). Null if it's behind the arc's edges or out of range.
    /// </summary>
    public static Vector2? RadarPlot(Vector3 here, float headingDeg, Vector3 contact, float rangeM, float halfArcDeg)
    {
        Vector3 d = contact - here;
        float dist = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        if (dist > rangeM || dist < 1e-3f) return null;
        float off = Turn(headingDeg, Heading(d));
        if (MathF.Abs(off) > halfArcDeg) return null;
        float a = off * MathF.PI / 180f, r = dist / rangeM;
        return new Vector2(MathF.Sin(a) * r / MathF.Sin(halfArcDeg * MathF.PI / 180f), MathF.Cos(a) * r);
    }

    /// <summary>Minutes the fuel lasts at a burn rate (litres a second); infinite when nothing's burning.</summary>
    public static float FuelMinutes(float fuelL, float litresPerSecond) =>
        litresPerSecond <= 1e-4f ? float.PositiveInfinity : fuelL / litresPerSecond / 60f;

    /// <summary>One column of a vehicle seen from above: how many blocks it had, and how many are still there.</summary>
    public readonly record struct DamageColumn(int X, int Z, int Cells, int Alive)
    {
        public float Health => Cells > 0 ? (float)Alive / Cells : 0f;
    }

    /// <summary>
    /// A design's columns seen from above, worked out once (a battleship has 150,000 cells), so the damage map can be
    /// counted again quickly after hits: <see cref="Map"/> gives what <see cref="DamageMap"/> would, from the cells still there.
    /// </summary>
    public sealed class DamageColumns
    {
        private readonly int _minX, _minZ, _w, _d, _count;
        private readonly int[] _total, _alive;

        public DamageColumns(IEnumerable<Int3> designCells)
        {
            var cells = designCells as ICollection<Int3> ?? new List<Int3>(designCells);
            if (cells.Count == 0)
            {
                _total = _alive = Array.Empty<int>();
                return;
            }

            int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
            foreach (Int3 c in cells)
            {
                minX = Math.Min(minX, c.X);
                maxX = Math.Max(maxX, c.X);
                minZ = Math.Min(minZ, c.Z);
                maxZ = Math.Max(maxZ, c.Z);
            }

            (_minX, _minZ, _w, _d) = (minX, minZ, maxX - minX + 1, maxZ - minZ + 1);
            _total = new int[_w * _d];
            _alive = new int[_w * _d];
            foreach (Int3 c in cells)
                if (_total[Index(c)]++ == 0) _count++;
        }

        private int Index(Int3 c)
        {
            int x = c.X - _minX, z = c.Z - _minZ;
            return x < 0 || z < 0 || x >= _w || z >= _d ? -1 : z * _w + x;
        }

        /// <summary>The map from the cells still standing (any order), front to back and left to right.</summary>
        public List<DamageColumn> Map(IEnumerable<Int3> aliveCells)
        {
            Array.Clear(_alive);
            foreach (Int3 c in aliveCells)
            {
                int i = Index(c);
                if (i >= 0) _alive[i]++;
            }

            var list = new List<DamageColumn>(_count);
            for (int z = 0; z < _d; z++)
            for (int x = 0; x < _w; x++)
            {
                int i = z * _w + x;
                if (_total[i] > 0) list.Add(new DamageColumn(x + _minX, z + _minZ, _total[i], Math.Min(_alive[i], _total[i])));
            }

            return list;
        }
    }

    /// <summary>The vehicle seen from above, column by column, for a damage diagram that fits any design.</summary>
    public static List<DamageColumn> DamageMap(IEnumerable<(Int3 cell, bool alive)> cells)
    {
        var cols = new Dictionary<(int, int), (int cells, int alive)>();
        foreach ((Int3 c, bool alive) in cells)
        {
            cols.TryGetValue((c.X, c.Z), out var v);
            cols[(c.X, c.Z)] = (v.cells + 1, v.alive + (alive ? 1 : 0));
        }

        return cols.Select(kv => new DamageColumn(kv.Key.Item1, kv.Key.Item2, kv.Value.cells, kv.Value.alive))
            .OrderBy(c => c.Z).ThenBy(c => c.X).ToList();
    }
}
