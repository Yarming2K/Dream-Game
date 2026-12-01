using System;
using System.Collections.Generic;
using System.Linq;

namespace DreamGame.Core;

/// <summary>
/// A design's class: how big it is for its kind (a size class) and what it's for (a role), both worked out from
/// its parts, put together into a name ("Medium tank", "Missile corvette", "Light attack helicopter"). The player
/// can rename the role (<see cref="Blueprint.Role"/>); the size class always comes from the design.
/// </summary>
public sealed class DesignClass
{
    public MobilityMode Mode;

    /// <summary>Index into the size ladder for its kind (0 is the smallest), and that size's name.</summary>
    public int Size;
    public string SizeName;

    /// <summary>What it's for, as worked out from its parts ("Tank", "Fighter", "Flak site"), and what it's called (the player's name if they gave one).</summary>
    public string AutoRole;
    public string Role;

    /// <summary>The whole class name, as shown in the builder and on the fleet screens.</summary>
    public string Name;

    /// <summary>Its outline in meters: length (front to back), width (side to side; an aircraft's span), height; and its mass in tonnes.</summary>
    public float LengthM, WidthM, HeightM, MassT;

    public override string ToString() => Name;
}

/// <summary>Size ladders for every kind of design and the rules that pick a role from the parts.</summary>
public static class Classes
{
    /// <summary>One rung of a size ladder: its name and the most it can be (tonnes or meters, as the ladder measures).</summary>
    public readonly record struct Rung(string Name, float UpTo);

    /// <summary>Land vehicles by weight (t): a scout car is light, a battle tank medium, a siege carrier heavy.</summary>
    public static readonly Rung[] Land =
    {
        new("Light", 15), new("Medium", 45), new("Heavy", 100), new("Super-heavy", 1000), new("Colossal", float.MaxValue),
    };

    /// <summary>Ships by length (m), the way navies name their hulls.</summary>
    public static readonly Rung[] Ships =
    {
        new("Patrol boat", 40), new("Corvette", 100), new("Frigate", 140), new("Destroyer", 180), new("Cruiser", 240),
        new("Capital ship", float.MaxValue),
    };

    /// <summary>Submarines by length (m).</summary>
    public static readonly Rung[] Submarines = { new("Coastal", 40), new("Patrol", 90), new("Fleet", float.MaxValue) };

    /// <summary>Aircraft, helicopters and drones by weight (t).</summary>
    public static readonly Rung[] Aircraft = { new("Light", 5), new("Medium", 20), new("Heavy", 60), new("Very heavy", float.MaxValue) };

    /// <summary>Airships by length (m).</summary>
    public static readonly Rung[] Airships = { new("Small", 30), new("Medium", 120), new("Giant", float.MaxValue) };

    /// <summary>Buildings by the ground they cover (m²).</summary>
    public static readonly Rung[] Buildings = { new("Small", 120), new("Medium", 400), new("Large", 1500), new("Huge", float.MaxValue) };

    public static Rung[] Ladder(MobilityMode m) => m switch
    {
        MobilityMode.Ground => Land,
        MobilityMode.Ship => Ships,
        MobilityMode.Submarine => Submarines,
        MobilityMode.Airship => Airships,
        MobilityMode.Building => Buildings,
        _ => Aircraft,
    };

    /// <summary>What the ladder for a kind measures, for the panel ("by weight").</summary>
    public static string Measure(MobilityMode m) => m switch
    {
        MobilityMode.Ship or MobilityMode.Submarine or MobilityMode.Airship => "by length",
        MobilityMode.Building => "by the ground it covers",
        _ => "by weight",
    };

    /// <summary>Its outline in meters: length along z, width along x (a plane's span), height along y.</summary>
    public static (float Length, float Width, float Height) Outline(VehicleAnalysis a)
    {
        if (a.Cells.Count == 0) return (0, 0, 0);
        Int3 size = a.Max - a.Min + new Int3(1, 1, 1);
        float cs = Blueprint.CellSize;
        return (size.Z * cs, size.X * cs, size.Y * cs);
    }

    /// <summary>A design's class; its blueprint (if given) supplies its zones (a runway makes a ship a carrier) and the player's role name.</summary>
    public static DesignClass Of(VehicleAnalysis a, Blueprint bp = null)
    {
        string role = bp?.Role;
        (float l, float w, float h) = Outline(a);
        var c = new DesignClass { Mode = a.Mode, LengthM = l, WidthM = w, HeightM = h, MassT = a.MassKg / 1000f };
        float measure = a.Mode switch
        {
            MobilityMode.Ship or MobilityMode.Submarine or MobilityMode.Airship => l,
            MobilityMode.Building => l * w,
            _ => c.MassT,
        };
        Rung[] ladder = Ladder(a.Mode);
        c.Size = Array.FindIndex(ladder, r => measure <= r.UpTo);
        if (c.Size < 0) c.Size = ladder.Length - 1;
        c.SizeName = ladder[c.Size].Name;
        c.AutoRole = AutoRole(a, c.Size, bp?.Zones);
        c.Role = string.IsNullOrWhiteSpace(role) ? c.AutoRole : role.Trim();
        c.Name = Compose(a.Mode, c.Size, c.SizeName, c.Role, c.Role != c.AutoRole);
        return c;
    }

    /// <summary>What a design is for, from its weapons and fittings.</summary>
    public static string AutoRole(VehicleAnalysis a, int size, IReadOnlyList<BlueprintZone> zones = null)
    {
        var guns = a.Guns.Where(g => g.BreechDef?.Breech != null).Select(g => g.BreechDef.Breech).ToList();
        float caliber = guns.Count > 0 ? guns.Max(b => b.CaliberMm) : 0;
        bool antiAir(BreechSpec b) => b.AntiAir || b.PointDefense || b.MaxElevationDeg >= 70f && !b.HighArc && !b.Rocket;
        int aaGuns = guns.Count(antiAir), mainGuns = guns.Count - aaGuns;
        bool artillery = guns.Any(b => b.HighArc), rockets = guns.Any(b => b.Rocket);
        int sams = a.Missiles.Count(m => m.IsVls && m.Vls == VlsLoad.Sam);
        int strike = a.Missiles.Count(m => m.IsVls && m.Vls == VlsLoad.Strike);
        int railMissiles = a.Missiles.Count(m => !m.IsVls);
        int bombs = a.BombRacks.Count;
        FittingCounts k = a.Kit;
        bool console = a.Defs.Values.Any(d => d.Kind == BlockKind.CommandConsole);
        bool radar = a.Defs.Values.Any(d => d.Kind == BlockKind.Radar);
        bool armed = guns.Count > 0 || a.Missiles.Count > 0 || bombs > 0 || a.TorpedoTubes.Count > 0;

        switch (a.Mode)
        {
            case MobilityMode.Ground:
                if (k.DozerBlades > 0) return "Engineer vehicle";
                if (artillery) return "Artillery";
                if (rockets) return "Rocket artillery";
                if (sams > 0 || railMissiles > 0 && mainGuns == 0) return "SAM launcher";
                if (aaGuns > 0 && mainGuns == 0) return "Flak vehicle";
                if (mainGuns > 0)
                {
                    bool turret = a.Guns.Any(g => !antiAir(g.BreechDef.Breech) && g.Section > 0);
                    bool tracked = a.TrackFraction > 0.5f;
                    if (!turret) return tracked ? "Tank destroyer" : "Assault gun";
                    if (!tracked) return size == 0 ? "Scout car" : "Armored car";
                    return "Tank";
                }

                if (k.SupplyCrates > 0) return "Supply truck";
                if (k.Workbenches > 0) return "Repair truck";
                if (console) return "Command vehicle";
                if (radar) return "Radar vehicle";
                return "Transport";

            case MobilityMode.Ship:
                if (Zones.CarriesAircraft(zones)) return "Carrier";
                if (caliber >= 280) return "Battleship";
                if (!armed && k.SupplyCrates > 0) return "Supply ship";
                if (!armed && k.Workbenches > 0) return "Repair ship";
                if (strike + sams >= 4) return "Missile";
                return armed ? "" : "Transport";

            case MobilityMode.Submarine:
                return a.Missiles.Count >= 4 ? "Missile" : "";

            case MobilityMode.Plane:
            case MobilityMode.Hover:
            {
                bool stealth = a.Signature < 0.6f;
                bool drone = a.Seats.Count > 0 && a.Seats.All(s => s.Remote);
                string role;
                if (bombs >= 4 || bombs > 0 && guns.Count == 0 && railMissiles == 0) role = "Bomber";
                else if (bombs > 0) role = "Fighter-bomber";
                else if (guns.Count > 0 || railMissiles > 0) role = "Fighter";
                else if (radar) role = "Recon";
                else role = size >= 2 ? "Transport" : "Utility";
                if (drone) role = armed ? "Combat drone" : "Drone";
                else if (a.Mode == MobilityMode.Hover) role = "VTOL " + role.ToLowerInvariant();
                return stealth && role is "Fighter" or "Bomber" ? "Stealth " + role.ToLowerInvariant() : role;
            }

            case MobilityMode.Helicopter:
                return armed ? "Attack helicopter" : size >= 2 ? "Transport helicopter" : "Utility helicopter";

            case MobilityMode.Airship:
                return bombs > 0 ? "Bomber" : armed ? "Gunship" : "";

            case MobilityMode.Building:
            {
                // What it shelters first (a hangar, a motor pool), then by its biggest gun: a base with a light gun on
                // the roof is still a base.
                if (zones != null && zones.Any(z => z.Kind == ZoneKind.Hangar)) return "Hangar";
                if (zones != null && zones.Any(z => z.Kind == ZoneKind.Runway)) return "Airfield";
                BreechSpec biggest = guns.OrderByDescending(b => b.CaliberMm).FirstOrDefault();
                if (k.Workbenches > 0 && k.SupplyCrates > 0 && caliber < 60 && a.Missiles.Count == 0) return k.Bunks > 0 ? "Base" : "Workshop";
                if (biggest != null && antiAir(biggest)) return caliber >= 100 ? "Flak tower" : "Flak site";
                if (biggest != null && biggest.HighArc) return caliber >= 300 ? "Fortress" : "Artillery site";
                if (guns.Any(b => b.Heavy) || caliber >= 100 || a.Missiles.Count >= 4) return "Fortress";
                if (guns.Count > 0) return "Bunker";
                if (console) return "Command post";
                if (k.SupplyCrates > 0) return "Depot";
                if (k.Workbenches > 0) return "Workshop";
                if (k.Bunks > 0) return "Barracks";
                return "Structure";
            }
        }

        return "";
    }

    /// <summary>The size and the role put into one name, the way each kind is usually spoken of.</summary>
    public static string Compose(MobilityMode mode, int size, string sizeName, string role, bool playersRole)
    {
        string r = role ?? "";
        // Lower-case its first letter in the middle of a name, unless it's an abbreviation (SAM, VTOL).
        string lower = r.Length > 1 && char.IsUpper(r[1]) ? r : r.Length > 0 ? char.ToLowerInvariant(r[0]) + r[1..] : r;
        switch (mode)
        {
            case MobilityMode.Ship:
                // Ships are named for their hull ("Destroyer"); a role goes in front ("Missile corvette"), except the
                // ones that are named for what they carry or fire.
                if (playersRole) return r;
                if (r == "Carrier") return size >= 5 ? "Supercarrier" : size >= 3 ? "Carrier" : "Light carrier";
                if (r == "Battleship") return size >= 5 ? "Battleship" : "Battlecruiser";
                if (r is "Supply ship" or "Repair ship" or "Transport") return r;
                return r.Length > 0 ? $"{r} {char.ToLowerInvariant(sizeName[0]) + sizeName[1..]}" : sizeName;
            case MobilityMode.Submarine:
                return $"{sizeName} {(r.Length > 0 ? lower + " " : "")}submarine";
            case MobilityMode.Airship:
            {
                string s = (size == 1 ? "" : sizeName + " ") + (r.Length > 0 ? lower + " " : "") + "airship";
                return char.ToUpperInvariant(s[0]) + s[1..];
            }
            case MobilityMode.Ground when size == 4 && !playersRole && r == "Tank":
                return "Land battleship";
            case MobilityMode.Plane or MobilityMode.Hover or MobilityMode.Helicopter:
                // A fighter of the usual size is just a fighter; bombers keep "medium" (that's what they're called).
                if (size == 1 && !(lower.Contains("bomber") || lower.Contains("transport"))) return r;
                return $"{sizeName} {lower}";
            default:
                return r.Length > 0 ? $"{sizeName} {lower}" : sizeName;
        }
    }
}
