using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace DreamGame.Core;

/// <summary>What a zone is for.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ZoneKind
{
    /// <summary>Aircraft take off and land along it (a flight deck's strip, an airfield's runway).</summary>
    Runway,

    /// <summary>Aircraft park here (a deck park, an apron).</summary>
    Parking,

    /// <summary>Aircraft are kept here under cover (below a flight deck; on the ground a hangar is built over it).</summary>
    Hangar,

    /// <summary>A platform that carries aircraft between a hangar and the deck above it (on vehicles).</summary>
    Lift,

    /// <summary>Helicopters, VTOL aircraft and drones take off and land here.</summary>
    Helipad,

    /// <summary>Land vehicles park here (a vehicle deck; on the ground a motor pool, with a workshop that mends and rearms).</summary>
    VehiclePark,

    /// <summary>Ships tie up here (on the ground only: a quay is built along the water's edge).</summary>
    Berth,
}

/// <summary>
/// An area of a design set aside for other vehicles: a box of clear space (the cells above its floor), which way it
/// points (runways: the way aircraft take off and land; parking: the way noses face), and its kind.
/// </summary>
public sealed class BlueprintZone
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("kind")] public ZoneKind Kind { get; set; }

    /// <summary>The clear space, in cells, both ends included. Its floor is the layer just under <see cref="Y0"/>.</summary>
    [JsonPropertyName("x0")] public int X0 { get; set; }
    [JsonPropertyName("y0")] public int Y0 { get; set; }
    [JsonPropertyName("z0")] public int Z0 { get; set; }
    [JsonPropertyName("x1")] public int X1 { get; set; }
    [JsonPropertyName("y1")] public int Y1 { get; set; }
    [JsonPropertyName("z1")] public int Z1 { get; set; }

    /// <summary>Which way it points: 0 forward (toward −z, the bow), 1 right (+x), 2 back (+z), 3 left (−x).</summary>
    [JsonPropertyName("dir")] public int Dir { get; set; }

    /// <summary>A name the player gave it ("Bow cats"), or null.</summary>
    [JsonPropertyName("name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Name { get; set; }

    [JsonIgnore] public Int3 Min => new(X0, Y0, Z0);
    [JsonIgnore] public Int3 Max => new(X1, Y1, Z1);
    [JsonIgnore] public Int3 Forward => Zones.DirVector(Dir);

    public bool Contains(Int3 c) => c.X >= X0 && c.X <= X1 && c.Y >= Y0 && c.Y <= Y1 && c.Z >= Z0 && c.Z <= Z1;

    public BlueprintZone Clone() => (BlueprintZone)MemberwiseClone();

    public static BlueprintZone Box(ZoneKind kind, Int3 a, Int3 b, int dir = 0) => new()
    {
        Kind = kind, Dir = dir,
        X0 = Math.Min(a.X, b.X), Y0 = Math.Min(a.Y, b.Y), Z0 = Math.Min(a.Z, b.Z),
        X1 = Math.Max(a.X, b.X), Y1 = Math.Max(a.Y, b.Y), Z1 = Math.Max(a.Z, b.Z),
    };
}

/// <summary>A catapult under a runway: where its stroke starts (meters from the runway's start) and how long it is.</summary>
public readonly record struct Catapult(float StartM, float StrokeM);

/// <summary>
/// One zone as it stands on a design (or on the ground): its size in meters, how much its floor holds, what's in the
/// way, the catapults and arrester wires in its floor, and what's wrong with it.
/// </summary>
public sealed class ZoneInfo
{
    public ZoneKind Kind;
    public BlueprintZone Source;

    /// <summary>Its size: along the way it points, across, and the clear height (infinite under open sky).</summary>
    public float LengthM, WidthM, HeightM = float.PositiveInfinity;

    /// <summary>The heaviest single vehicle its floor holds (t), and what the weakest part of the floor is.</summary>
    public float FloorRatingT = float.PositiveInfinity;
    public string WeakestFloor;

    /// <summary>Cells of the floor with nothing under them.</summary>
    public int FloorGaps;

    /// <summary>Berths: the shallowest water in it (m).</summary>
    public float DepthM = float.PositiveInfinity;

    /// <summary>Cells inside the zone taken up by blocks (they're in the way).</summary>
    public List<Int3> Obstacles = new();

    public List<Catapult> Catapults = new();

    /// <summary>Arrester wires: meters from the runway's start (the end aircraft land from).</summary>
    public List<float> Wires = new();

    /// <summary>A hangar with a lift up to a deck zone, a lift joining a hangar to one; true for everything else.</summary>
    public bool Linked = true;

    /// <summary>For a hangar, the lifts that serve it (the smallest platform limits what can get in and out).</summary>
    public List<ZoneInfo> Lifts = new();

    public List<string> Problems = new();

    public string Label => Source?.Name ?? Zones.KindName(Kind);
}

/// <summary>Whether one design fits a zone, how many fit, and for a runway what it takes to fly off and land on it.</summary>
public sealed class ZoneFit
{
    public bool Fits;
    public int Capacity;

    /// <summary>Plain reasons it doesn't fit, or notes on what it needs.</summary>
    public List<string> Reasons = new();

    // Runways.
    public float RunwayM;
    public float TakeoffRunM = float.NaN;
    public float LiftOffKmh = float.NaN;

    /// <summary>The catapult it's launched from (index into the zone's list; -1 for a rolling take-off) and how fast it throws it.</summary>
    public int Catapult = -1;
    public float CatapultKmh = float.NaN;

    /// <summary>The landing it needs (m) and whether it uses the arrester wires.</summary>
    public float LandingM = float.NaN;
    public bool Trapped;

    /// <summary>The weight it was checked at, the most it can take off with here, and how much it must shed to (0 if none).</summary>
    public float MassKg, MaxMassKg, LightenKg;

    /// <summary>What can come off: its fuel and its stores (bombs and missiles).</summary>
    public float FuelKg, StoresKg;

    public string Summary => Fits
        ? Reasons.Count > 0 ? Reasons[0] : Capacity > 1 ? $"Fits {Capacity}" : "Fits"
        : Reasons.Count > 0 ? Reasons[0] : "Doesn't fit";
}

/// <summary>
/// Zones: areas of a design (or of the ground) set aside for other vehicles, and the rules for what fits them.
/// Sizes and weights are hard limits; a runway that's too short can still be used by an aircraft carrying less.
/// </summary>
public static class Zones
{
    /// <summary>Room between parked vehicles, and room either side of a runway past the wingtips (m).</summary>
    public const float ParkingGapM = 1f, RunwayMarginM = 3f;

    /// <summary>A catapult's push: energy for every meter of stroke (J), and the most it accelerates anything (g).</summary>
    public const float CatapultJPerM = 1.0e6f, CatapultMaxG = 4f;

    /// <summary>How far a plane runs out past the first arrester wire it catches (m).</summary>
    public const float ArrestRunoutM = 100f;

    /// <summary>Landing with no wires: touching down at this much over the stall, braking this hard (g), plus the float before the wheels touch (m).</summary>
    public const float TouchdownOverStall = 1.15f, BrakingG = 0.6f, FloatM = 40f;

    /// <summary>Fuel's weight (kg per liter).</summary>
    public const float FuelKgPerL = 0.8f;

    public static Int3 DirVector(int dir) => (((dir % 4) + 4) % 4) switch
    {
        0 => Int3.Forward,
        1 => Int3.Right,
        2 => Int3.Back,
        _ => Int3.Left,
    };

    public static int DirOf(Int3 v) => v == Int3.Forward ? 0 : v == Int3.Right ? 1 : v == Int3.Back ? 2 : v == Int3.Left ? 3 : -1;

    public static string KindName(ZoneKind k) => k switch
    {
        ZoneKind.Runway => "Runway",
        ZoneKind.Parking => "Parking",
        ZoneKind.Hangar => "Hangar",
        ZoneKind.Lift => "Lift",
        ZoneKind.Helipad => "Helipad",
        ZoneKind.VehiclePark => "Vehicle park",
        _ => "Berth",
    };

    /// <summary>What it's for, in a line (the builder's zone panel).</summary>
    public static string KindHelp(ZoneKind k) => k switch
    {
        ZoneKind.Runway => "Aircraft take off and land along it. Catapults in its floor throw them off; arrester wires catch them landing.",
        ZoneKind.Parking => "Aircraft park here.",
        ZoneKind.Hangar => "Aircraft are kept here under cover. On a ship it needs a lift up to the deck.",
        ZoneKind.Lift => "A platform from a hangar up to the deck above it. Draw it from the hangar's floor up through the deck.",
        ZoneKind.Helipad => "Helicopters, VTOL aircraft and drones take off and land here.",
        ZoneKind.VehiclePark => "Land vehicles park here.",
        _ => "Ships tie up here.",
    };

    /// <summary>The kinds the builder offers (berths are for the ground).</summary>
    public static readonly ZoneKind[] OnDesigns =
        { ZoneKind.Runway, ZoneKind.Parking, ZoneKind.Hangar, ZoneKind.Lift, ZoneKind.Helipad, ZoneKind.VehiclePark };

    /// <summary>The kinds you can mark on the ground (a lift needs decks).</summary>
    public static readonly ZoneKind[] OnGround =
        { ZoneKind.Runway, ZoneKind.Parking, ZoneKind.Hangar, ZoneKind.Helipad, ZoneKind.VehiclePark, ZoneKind.Berth };

    /// <summary>What a zone of a kind takes.</summary>
    public static bool Accepts(ZoneKind k, MobilityMode m) => k switch
    {
        ZoneKind.Runway => m is MobilityMode.Plane or MobilityMode.Helicopter or MobilityMode.Hover,
        ZoneKind.Parking or ZoneKind.Hangar or ZoneKind.Lift => m is MobilityMode.Plane or MobilityMode.Helicopter or MobilityMode.Hover,
        ZoneKind.Helipad => m is MobilityMode.Helicopter or MobilityMode.Hover,
        ZoneKind.VehiclePark => m == MobilityMode.Ground,
        _ => m is MobilityMode.Ship or MobilityMode.Submarine,
    };

    private static string AcceptsText(ZoneKind k) => k switch
    {
        ZoneKind.Helipad => "Helicopters, VTOL aircraft and drones only.",
        ZoneKind.VehiclePark => "Land vehicles only.",
        ZoneKind.Berth => "Ships only.",
        _ => "Aircraft only.",
    };

    /// <summary>How much a floor of this block holds under one vehicle (t): the thicker the plate, the more.</summary>
    public static float DeckRatingT(BlockDef d) => MathF.Max(2f, d.ArmorMm * 1.6f);

    /// <summary>Whether a design is set up to fly aircraft from: it has a runway or a hangar.</summary>
    public static bool CarriesAircraft(IEnumerable<BlueprintZone> zones) =>
        zones != null && zones.Any(z => z.Kind is ZoneKind.Runway or ZoneKind.Hangar);

    // ------------------------------------------------------------------ zones on a design

    /// <summary>Every zone on a design as it stands: sizes, floors, what's in the way, catapults, wires and lifts.</summary>
    public static List<ZoneInfo> Analyze(VehicleAnalysis a, IReadOnlyList<BlueprintZone> zones)
    {
        var list = new List<ZoneInfo>();
        if (zones == null) return list;
        foreach (BlueprintZone z in zones) list.Add(Analyze(a, z));

        // Hangars and lifts: a hangar needs a lift that starts at its floor and rises to the floor of a deck zone above.
        bool Touch(BlueprintZone p, BlueprintZone q) =>
            p.X0 <= q.X1 + 1 && q.X0 <= p.X1 + 1 && p.Z0 <= q.Z1 + 1 && q.Z0 <= p.Z1 + 1;
        foreach (ZoneInfo lift in list.Where(i => i.Kind == ZoneKind.Lift))
        {
            BlueprintZone l = lift.Source;
            var hangars = list.Where(i => i.Kind == ZoneKind.Hangar && Touch(i.Source, l) && l.Y0 <= i.Source.Y0 && l.Y1 >= i.Source.Y0).ToList();
            bool deck = list.Any(i => i.Kind is ZoneKind.Runway or ZoneKind.Parking or ZoneKind.Helipad && Touch(i.Source, l)
                                      && l.Y1 >= i.Source.Y0 - 1 && i.Source.Y0 > l.Y0);
            lift.Linked = hangars.Count > 0 && deck;
            if (lift.Linked)
                foreach (ZoneInfo h in hangars) h.Lifts.Add(lift);
            else
                lift.Problems.Add(hangars.Count == 0
                    ? "It doesn't start at a hangar's floor: draw it from the hangar floor up."
                    : "It doesn't reach a deck zone (a runway, parking or a helipad) above.");
        }

        foreach (ZoneInfo h in list.Where(i => i.Kind == ZoneKind.Hangar))
        {
            h.Linked = h.Lifts.Count > 0 || OpensOut(a, h.Source);
            if (!h.Linked) h.Problems.Add("Nothing can get in or out: give it a lift up to the deck, or an open side.");
        }

        return list;
    }

    /// <summary>
    /// Whether the side a hangar points to opens to the outside (a ground-level hangar with its doors open): looking
    /// out from every cell of that side, nothing of the design is in the way.
    /// </summary>
    private static bool OpensOut(VehicleAnalysis a, BlueprintZone z)
    {
        Int3 f = z.Forward;
        int x0 = f.X > 0 ? z.X1 : z.X0, x1 = f.X < 0 ? z.X0 : z.X1;
        int z0 = f.Z > 0 ? z.Z1 : z.Z0, z1 = f.Z < 0 ? z.Z0 : z.Z1;
        for (int x = x0; x <= x1; x++)
        for (int y = z.Y0; y <= z.Y1; y++)
        for (int zz = z0; zz <= z1; zz++)
            for (var c = new Int3(x, y, zz) + f; c.X >= a.Min.X && c.X <= a.Max.X && c.Z >= a.Min.Z && c.Z <= a.Max.Z; c += f)
                if (a.Cells.ContainsKey(c)) return false;
        return true;
    }

    public static ZoneInfo Analyze(VehicleAnalysis a, BlueprintZone z)
    {
        float cs = Blueprint.CellSize;
        Int3 f = z.Forward;
        bool alongZ = f.Z != 0;
        int nx = z.X1 - z.X0 + 1, ny = z.Y1 - z.Y0 + 1, nz = z.Z1 - z.Z0 + 1;
        var info = new ZoneInfo
        {
            Kind = z.Kind, Source = z,
            LengthM = (alongZ ? nz : nx) * cs, WidthM = (alongZ ? nx : nz) * cs, HeightM = ny * cs,
        };

        // Along the zone from its start (the end opposite the way it points), in cells.
        int Along(Int3 c) => f.Z < 0 ? z.Z1 - c.Z : f.Z > 0 ? c.Z - z.Z0 : f.X > 0 ? c.X - z.X0 : z.X1 - c.X;
        int Across(Int3 c) => alongZ ? c.X : c.Z;

        // What's in the way, and the floor under it. A lift's shaft runs down through decks, so it only needs clear
        // space and a floor at its bottom.
        for (int x = z.X0; x <= z.X1; x++)
        for (int y = z.Y0; y <= z.Y1; y++)
        for (int zz = z.Z0; zz <= z.Z1; zz++)
        {
            var c = new Int3(x, y, zz);
            if (a.Cells.ContainsKey(c) && info.Obstacles.Count < 64) info.Obstacles.Add(c);
        }

        var catapultBlocks = new List<(int across, int a0, int a1)>();
        var wireCells = new Dictionary<int, int>();
        for (int x = z.X0; x <= z.X1; x++)
        for (int zz = z.Z0; zz <= z.Z1; zz++)
        {
            var c = new Int3(x, z.Y0 - 1, zz);
            if (!a.Defs.TryGetValue(c, out BlockDef d))
            {
                info.FloorGaps++;
                continue;
            }

            float rating = DeckRatingT(d);
            if (rating < info.FloorRatingT)
            {
                info.FloorRatingT = rating;
                info.WeakestFloor = d.Name;
            }

            if (d.Kind == BlockKind.ArrestingWire)
                wireCells[Along(c)] = wireCells.GetValueOrDefault(Along(c)) + 1;
        }

        // Catapults: every catapult block lying in the floor and pointing the way the runway does; blocks end to end
        // in a row make one catapult.
        var seen = new HashSet<BlueprintBlock>();
        for (int x = z.X0; x <= z.X1; x++)
        for (int zz = z.Z0; zz <= z.Z1; zz++)
        {
            var c = new Int3(x, z.Y0 - 1, zz);
            if (!a.Defs.TryGetValue(c, out BlockDef d) || d.Kind != BlockKind.Catapult) continue;
            BlueprintBlock b = a.Cells[c];
            if (!seen.Add(b) || Orientations.Forward(b.O) != f) continue;
            Int3[] cells = Footprint.CellArray(d, b.Cell, b.O);
            catapultBlocks.Add((Across(c), cells.Min(Along), cells.Max(Along)));
        }

        foreach (var row in catapultBlocks.GroupBy(r => r.across))
        {
            var runs = row.OrderBy(r => r.a0).ToList();
            int start = runs[0].a0, end = runs[0].a1;
            foreach (var r in runs.Skip(1))
            {
                if (r.a0 <= end + 1)
                {
                    end = Math.Max(end, r.a1);
                    continue;
                }

                info.Catapults.Add(new Catapult(start * cs, (end - start + 1) * cs));
                (start, end) = (r.a0, r.a1);
            }

            info.Catapults.Add(new Catapult(start * cs, (end - start + 1) * cs));
        }

        // Catapults side by side (a wide catapult laid two blocks abreast) count once.
        info.Catapults = info.Catapults.Distinct().OrderBy(c => c.StartM).ToList();

        // Arrester wires: a row of wire cells across the runway; a third of its width or more makes a wire.
        int widthCells = alongZ ? nx : nz;
        foreach (var kv in wireCells.OrderBy(kv => kv.Key))
            if (kv.Value >= Math.Max(2, widthCells / 3)) info.Wires.Add(kv.Key * cs);

        // Problems with the zone itself.
        if (info.Obstacles.Count > 0 && z.Kind != ZoneKind.Lift)
        {
            string what = string.Join(", ", info.Obstacles.Select(c => a.Defs[c].Name).Distinct().Take(3));
            info.Problems.Add($"{(info.Obstacles.Count >= 64 ? "64 or more" : info.Obstacles.Count.ToString())} cells are in the way ({what}).");
        }

        int floorCells = nx * nz;
        if (z.Kind == ZoneKind.Lift)
        {
            info.FloorGaps = 0;
            info.Obstacles.Clear();
            for (int x = z.X0; x <= z.X1; x++)
            for (int y = z.Y0; y <= z.Y1; y++)
            for (int zz = z.Z0; zz <= z.Z1; zz++)
                if (a.Defs.TryGetValue(new Int3(x, y, zz), out BlockDef d) && d.Kind != BlockKind.Detail) info.Obstacles.Add(new Int3(x, y, zz));
            if (info.Obstacles.Count > 0)
                info.Problems.Add($"The shaft has {info.Obstacles.Count} cells of deck or parts in it: leave it open, the platform is drawn for you.");
            info.FloorRatingT = float.PositiveInfinity;
            info.WeakestFloor = null;
        }
        else if (info.FloorGaps == floorCells)
            info.Problems.Add("It has no floor: draw it on top of a deck.");
        else if (info.FloorGaps > 0)
            info.Problems.Add($"{info.FloorGaps} cells of its floor are missing.");

        if (z.Kind == ZoneKind.Runway && info.Catapults.Count == 0 && info.Wires.Count == 0 && info.LengthM < 150f)
            info.Problems.Add("Short for a runway: catapults in its floor launch aircraft, and arrester wires catch them landing.");

        return info;
    }

    // ------------------------------------------------------------------ what fits

    /// <summary>A design's outline for parking (m): length, width (a plane's span; a rotor's disc if that's wider), height.</summary>
    public static (float Length, float Width, float Height) ParkingSize(VehicleAnalysis g)
    {
        (float l, float w, float h) = Classes.Outline(g);
        if (g.Thrusters.Any(t => t.Kind == BlockKind.Rotor))
        {
            float disc = 2f * Aero.RotorRadiusM;
            l = MathF.Max(l, disc);
            w = MathF.Max(w, disc);
        }

        return (l, w, h);
    }

    /// <summary>How many of a footprint fit in an area, side by side and nose to tail, either way round.</summary>
    public static int Capacity(float areaL, float areaW, float l, float w, float gap = ParkingGapM)
    {
        int Count(float span, float size) => size <= 0 ? 0 : size > span + 1e-3f ? 0 : (int)MathF.Floor((span + gap + 1e-3f) / (size + gap));
        return Math.Max(Count(areaL, l) * Count(areaW, w), Count(areaL, w) * Count(areaW, l));
    }

    /// <summary>Its fuel and stores (bombs and missiles), the weight that can come off for a short runway (kg).</summary>
    public static (float Fuel, float Stores) Disposable(VehicleAnalysis g)
    {
        float stores = 0;
        foreach (Int3 c in g.Anchors)
            if (g.Defs[c].Kind is BlockKind.BombRack or BlockKind.MissileSeeker or BlockKind.MissileWarhead or BlockKind.MissileMotor or BlockKind.MissileFins)
                stores += g.Defs[c].MassKg;
        return (g.FuelL * FuelKgPerL, stores);
    }

    /// <summary>Whether a design fits a zone (and how many), and for a runway what it needs to take off and land.</summary>
    public static ZoneFit Fit(VehicleAnalysis g, ZoneInfo zone, float? massKg = null)
    {
        var fit = new ZoneFit { MassKg = massKg ?? g.MassKg };
        (fit.FuelKg, fit.StoresKg) = Disposable(g);
        if (!Accepts(zone.Kind, g.Mode))
        {
            fit.Reasons.Add(AcceptsText(zone.Kind));
            return fit;
        }

        (float l, float w, float h) = ParkingSize(g);
        float t = fit.MassKg / 1000f;
        var why = new List<string>();
        if (h > zone.HeightM + 1e-3f) why.Add($"Too tall: {h:0.#} m, and the zone is {zone.HeightM:0.#} m high.");
        if (zone.Kind == ZoneKind.Berth)
        {
            if (g.Water.DraftM + GroundZones.KeelClearanceM > zone.DepthM + 1e-3f)
                why.Add($"Too deep: it draws {g.Water.DraftM:0.#} m, and the berth is {zone.DepthM:0.#} m deep.");
        }
        else if (t > zone.FloorRatingT + 1e-3f)
            why.Add($"Too heavy: {t:0.#} t, and its floor holds {zone.FloorRatingT:0} t{(zone.WeakestFloor != null ? $" (it's {zone.WeakestFloor} in places)" : "")}.");

        if (zone.Kind == ZoneKind.Runway && g.Mode == MobilityMode.Plane)
        {
            fit.Capacity = 1;
            RunwayFit(g, zone, fit, w, why);
        }
        else
        {
            fit.Capacity = zone.Kind is ZoneKind.Runway or ZoneKind.Helipad or ZoneKind.Lift or ZoneKind.Berth
                ? Capacity(zone.LengthM, zone.WidthM, l, w) > 0 ? 1 : 0
                : Capacity(zone.LengthM, zone.WidthM, l, w);
            if (fit.Capacity == 0)
            {
                float most = MathF.Max(zone.LengthM, zone.WidthM), least = MathF.Min(zone.LengthM, zone.WidthM);
                float big = MathF.Max(l, w), small = MathF.Min(l, w);
                why.Add(big > most
                    ? $"Too long: {big:0.#} m, and the zone is {most:0.#} m at most."
                    : $"Too wide: {small:0.#} m, and the zone is {least:0.#} m across.");
            }

            // A hangar is only as good as the lifts that serve it.
            if (zone.Kind == ZoneKind.Hangar && zone.Lifts.Count > 0 &&
                zone.Lifts.All(lift => Capacity(lift.LengthM, lift.WidthM, l, w) == 0 || h > lift.HeightM + 1e-3f))
                why.Add("It fits the hangar but not its lift.");
        }

        fit.Reasons.InsertRange(0, why);
        fit.Fits = why.Count == 0 && (fit.Capacity > 0 || zone.Kind == ZoneKind.Runway);
        if (fit.Fits && zone.Kind != ZoneKind.Runway && fit.Capacity > 1) fit.Reasons.Insert(0, $"Fits {fit.Capacity}.");
        return fit;
    }

    /// <summary>The speed a catapult throws an aircraft to (m/s): its stroke's energy, no more than its hardest push, plus the aircraft's own engines.</summary>
    public static float CatapultSpeedMs(float strokeM, float massKg, float thrustN)
    {
        float cat = MathF.Min(2f * CatapultJPerM * strokeM / massKg, 2f * CatapultMaxG * GunMath.Gravity * strokeM);
        return MathF.Sqrt(cat + 2f * strokeM * MathF.Max(0f, thrustN) / massKg);
    }

    /// <summary>Its lift-off speed at another weight (it goes with the square root of the weight).</summary>
    private static float LiftOffAt(VehicleAnalysis g, float massKg) => g.Air.LiftOffSpeedMs * MathF.Sqrt(massKg / MathF.Max(g.MassKg, 1f));

    /// <summary>
    /// What a plane needs on a runway: from the best catapult, or rolling from the start; the heaviest it can go at;
    /// and its landing, caught by the wires or braking to a stop.
    /// </summary>
    private static void RunwayFit(VehicleAnalysis g, ZoneInfo zone, ZoneFit fit, float span, List<string> why)
    {
        fit.RunwayM = zone.LengthM;
        if (span + RunwayMarginM > zone.WidthM + 1e-3f)
            why.Add($"Too narrow: its wings ({span:0.#} m) need a runway {span + RunwayMarginM:0.#} m wide, and this one is {zone.WidthM:0.#} m.");

        Func<float, float> thrust = g.ThrustCurve ?? (_ => g.Air.StaticThrustN);
        float t0 = thrust(0);

        // The run it needs at a weight: from a catapult if one gets it off (then the rest of the runway past the
        // catapult's end), otherwise rolling from the start.
        (float run, int cat, float catMs, bool ok) Takeoff(float m)
        {
            float lo = LiftOffAt(g, m);
            float roll = Aero.GroundRunM(thrust, m, g.DragArea, g.Air.WingAreaM2, lo);
            (float run, int cat, float catMs, bool ok) best = (roll, -1, float.NaN, roll <= zone.LengthM);
            for (int i = 0; i < zone.Catapults.Count; i++)
            {
                Catapult c = zone.Catapults[i];
                float v = CatapultSpeedMs(c.StrokeM, m, t0);
                float rest = v >= lo ? 0 : Aero.GroundRunM(thrust, m, g.DragArea, g.Air.WingAreaM2, lo, v);
                if (rest > zone.LengthM - (c.StartM + c.StrokeM)) continue;
                if (best.cat < 0 || c.StrokeM + rest < best.run) best = (c.StrokeM + rest, i, v, true);
            }

            return best;
        }

        bool Ok(float m) => Takeoff(m).ok;

        float full = fit.MassKg, lightest = MathF.Max(full - fit.FuelKg * 0.75f - fit.StoresKg, full * 0.4f);
        if (Ok(full)) fit.MaxMassKg = full;
        else if (!Ok(lightest)) fit.MaxMassKg = 0;
        else
        {
            float lo = lightest, hi = full;
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (Ok(mid)) lo = mid;
                else hi = mid;
            }

            fit.MaxMassKg = lo;
        }

        float at = fit.MaxMassKg > 0 ? fit.MaxMassKg : full;
        var (need, catIndex, catMs, _) = Takeoff(at);
        fit.TakeoffRunM = need;
        fit.Catapult = catIndex;
        fit.CatapultKmh = catMs * 3.6f;
        fit.LiftOffKmh = LiftOffAt(g, at) * 3.6f;
        fit.LightenKg = fit.MaxMassKg > 0 ? MathF.Max(0, full - fit.MaxMassKg) : 0;

        if (fit.MaxMassKg <= 0)
        {
            float roll = Takeoff(lightest).run;
            why.Add(float.IsInfinity(roll)
                ? "It can't get up to flying speed on this runway, even light."
                : $"Even light it needs {roll:0} m to take off, and the runway is {zone.LengthM:0} m{(zone.Catapults.Count == 0 ? ": add a catapult" : ": the catapults are too short")}.");
        }
        else if (fit.LightenKg > 1f)
            fit.Reasons.Add($"Too heavy to take off here fully loaded: lighten it by {fit.LightenKg / 1000f:0.0} t " +
                            $"(it carries {fit.FuelKg / 1000f:0.0} t of fuel and {fit.StoresKg / 1000f:0.0} t of stores).");

        // Landing: lighter (most of its fuel burnt, stores gone), caught by the first wire or braking to a stop.
        float landMass = MathF.Max(full - fit.FuelKg * 0.75f - fit.StoresKg, full * 0.4f);
        float touch = TouchdownOverStall * g.Air.StallSpeedMs * MathF.Sqrt(landMass / MathF.Max(g.MassKg, 1f));
        float braking = touch * touch / (2f * BrakingG * GunMath.Gravity) + FloatM;
        fit.LandingM = braking;
        if (zone.Wires.Count > 0 && zone.LengthM - zone.Wires[0] >= ArrestRunoutM && zone.Wires[0] + ArrestRunoutM < braking)
        {
            fit.Trapped = true;
            fit.LandingM = zone.Wires[0] + ArrestRunoutM;
        }

        if (fit.LandingM > zone.LengthM + 1e-3f)
            why.Add(zone.Wires.Count > 0
                ? $"It can't land: the wires leave {zone.LengthM - zone.Wires[0]:0} m to run out, and a trap needs {ArrestRunoutM:0} m."
                : $"It can't land: it needs {fit.LandingM:0} m to stop, and the runway is {zone.LengthM:0} m. Add arrester wires near the end it lands from.");

        if (why.Count == 0)
            fit.Reasons.Insert(0, fit.Catapult >= 0
                ? $"Catapult {fit.Catapult + 1} throws it to {fit.CatapultKmh:0} km/h (it flies at {fit.LiftOffKmh:0}); lands in {fit.LandingM:0} m{(fit.Trapped ? " on the wires" : "")}."
                : $"Takes off in {fit.TakeoffRunM:0} m of {zone.LengthM:0} m; lands in {fit.LandingM:0} m{(fit.Trapped ? " on the wires" : "")}.");
    }
}
