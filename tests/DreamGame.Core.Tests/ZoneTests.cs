using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// Classes and zones: a design's size class and role worked out from its parts; areas of a design (or of the ground)
/// set aside for other vehicles, what fits them, and what a runway takes with catapults and arrester wires.
/// </summary>
public class ZoneTests
{
    private static Blueprint Example(string name) => ExampleDesigns.All.Concat(ExampleDesigns.Buildings).First(b => b.Name.StartsWith(name));
    private static VehicleAnalysis Analyze(string name) => VehicleAnalysis.Analyze(Example(name));

    [Fact]
    public void Example_designs_get_sensible_classes()
    {
        var expected = new Dictionary<string, string>
        {
            ["Warden"] = "Medium tank", ["Jackal"] = "Light scout car", ["Bulwark"] = "Medium tank destroyer",
            ["Hailstorm"] = "Light rocket artillery", ["Juggernaut"] = "Heavy artillery", ["Skyguard"] = "Light flak vehicle",
            ["Corsair"] = "Patrol boat", ["Trident"] = "Missile corvette", ["Barracuda"] = "Coastal submarine",
            ["Kittiwake"] = "Medium bomber", ["Shearwater"] = "Fighter", ["Nightjar"] = "Stealth fighter", ["Falcon"] = "Light fighter",
            ["Kestrel"] = "Light fighter-bomber", ["Hornet"] = "Light attack helicopter", ["Wasp"] = "Light combat drone",
            ["Pillbox"] = "Small bunker", ["Flak nest"] = "Small flak site", ["Outpost"] = "Medium base", ["Mortar battery"] = "Medium artillery site",
        };
        foreach ((string name, string cls) in expected)
        {
            Blueprint bp = Example(name);
            Assert.Equal(cls, Classes.Of(VehicleAnalysis.Analyze(bp), bp).Name);
        }

        DesignClass warden = Classes.Of(Analyze("Warden"));
        Assert.Equal("Medium", warden.SizeName);
        Assert.Equal("Tank", warden.AutoRole);
        Assert.InRange(warden.MassT, 15f, 45f);
    }

    [Fact]
    public void A_players_role_name_replaces_the_role_but_the_size_stays_worked_out()
    {
        Blueprint warden = Example("Warden").Clone();
        warden.Role = "Breakthrough tank";
        DesignClass c = Classes.Of(VehicleAnalysis.Analyze(warden), warden);
        Assert.Equal("Medium breakthrough tank", c.Name);
        Assert.Equal("Tank", c.AutoRole);

        // Ships take the player's name as it is.
        Blueprint trident = Example("Trident").Clone();
        trident.Role = "Escort";
        Assert.Equal("Escort", Classes.Of(VehicleAnalysis.Analyze(trident), trident).Name);

        // A runway on a ship makes it a carrier.
        trident.Role = null;
        trident.Zones = new List<BlueprintZone> { BlueprintZone.Box(ZoneKind.Runway, new Int3(-2, 30, 40), new Int3(2, 40, 80)) };
        Assert.Equal("Light carrier", Classes.Of(VehicleAnalysis.Analyze(trident), trident).Name);
    }

    // ------------------------------------------------------------------ zones on a design

    /// <summary>
    /// A flat steel deck <paramref name="width"/> by <paramref name="length"/> cells, with a runway zone over all of it
    /// pointing forward (−z): a catapult down its middle from the back (<paramref name="catapultCells"/> long, a multiple of 8)
    /// and arrester wires across it near the back, a few meters apart.
    /// </summary>
    private static Blueprint Deck(int width, int length, int catapultCells, int wires, string floor = "armor_heavy")
    {
        var cells = new Dictionary<Int3, BlueprintBlock>();
        for (int x = 0; x < width; x++)
        for (int z = 0; z < length; z++)
            cells[new Int3(x, 0, z)] = new BlueprintBlock(floor, new Int3(x, 0, z));
        int cx = width / 2;
        for (int k = 0; k < catapultCells / 8; k++)
        {
            int zs = length - 8 * (k + 1);
            for (int z = zs; z < zs + 8; z++) cells.Remove(new Int3(cx, 0, z));
            // An 8-long block covers its anchor −3 to +4.
            cells[new Int3(cx, 0, zs + 3)] = new BlueprintBlock("catapult", new Int3(cx, 0, zs + 3));
        }

        for (int w = 0; w < wires; w++)
        {
            int z = length - 1 - 24 - 8 * w;
            for (int x = 0; x < width; x++)
                if (x != cx || catapultCells == 0)
                    cells[new Int3(x, 0, z)] = new BlueprintBlock("arrester_wire", new Int3(x, 0, z));
        }

        Blueprint bp = Blueprint.FromCellMap("Deck", cells.Values);
        bp.Zones = new List<BlueprintZone> { BlueprintZone.Box(ZoneKind.Runway, new Int3(0, 1, 0), new Int3(width - 1, 24, length - 1)) };
        return bp;
    }

    private static ZoneInfo Zone(Blueprint bp, int i = 0) => Zones.Analyze(VehicleAnalysis.Analyze(bp), bp.Zones)[i];

    [Fact]
    public void A_runway_finds_its_catapults_wires_floor_and_whatever_is_in_the_way()
    {
        Blueprint bp = Deck(60, 400, 96, 4);
        bp.Blocks.Add(new BlueprintBlock("antenna", new Int3(5, 1, 100)));
        ZoneInfo info = Zone(bp);

        Assert.Equal(200f, info.LengthM, 2);
        Assert.Equal(30f, info.WidthM, 2);
        Catapult cat = Assert.Single(info.Catapults);
        Assert.Equal(0f, cat.StartM, 2);
        Assert.Equal(48f, cat.StrokeM, 2);
        Assert.Equal(4, info.Wires.Count);
        Assert.Equal(12f, info.Wires[0], 2);
        Assert.Contains(new Int3(5, 1, 100), info.Obstacles);
        Assert.Contains(info.Problems, p => p.Contains("in the way"));
        // A heavy steel deck (and the catapult and wires in it) holds far more than any aircraft.
        Assert.True(info.FloorRatingT > 100f);
    }

    [Fact]
    public void A_catapult_throws_a_jet_off_a_short_deck_and_the_wires_catch_it_landing()
    {
        VehicleAnalysis sw = Analyze("Shearwater");

        // 100 m with nothing in the deck: too short to roll off fully loaded, and nowhere near long enough to stop.
        ZoneFit bare = Zones.Fit(sw, Zone(Deck(40, 200, 0, 0)));
        Assert.False(bare.Fits, string.Join(" ", bare.Reasons));
        Assert.Contains(bare.Reasons, r => r.Contains("can't land"));

        // 150 m with a 48 m catapult and four wires: it flies off and comes back.
        ZoneFit fit = Zones.Fit(sw, Zone(Deck(40, 300, 96, 4)));
        Assert.True(fit.Fits, string.Join(" ", fit.Reasons));
        Assert.Equal(0, fit.Catapult);
        Assert.True(fit.CatapultKmh > fit.LiftOffKmh);
        Assert.True(fit.Trapped);
        Assert.Equal(12f + Zones.ArrestRunoutM, fit.LandingM, 1);
        Assert.Equal(0f, fit.LightenKg);
        Assert.StartsWith("Catapult 1 throws it", fit.Summary);

        // The catapult's push: no more than 4 g however light, less for a heavier load.
        float light = Zones.CatapultSpeedMs(48f, 2000f, 0f), heavy = Zones.CatapultSpeedMs(48f, 60000f, 0f);
        Assert.Equal(MathF.Sqrt(2f * 4f * GunMath.Gravity * 48f), light, 1);
        Assert.True(heavy < light);
    }

    [Fact]
    public void A_runway_too_short_for_a_full_load_still_takes_a_lighter_one()
    {
        VehicleAnalysis sw = Analyze("Shearwater");
        // Its full run on a long runway, then a runway a little shorter than that.
        ZoneFit open = Zones.Fit(sw, Zone(Deck(40, 1200, 0, 4)));
        Assert.True(open.Fits);
        int cells = (int)(open.TakeoffRunM * 0.85f / Blueprint.CellSize);
        ZoneFit fit = Zones.Fit(sw, Zone(Deck(40, cells, 0, 4)));
        Assert.True(fit.Fits, string.Join(" ", fit.Reasons));
        Assert.True(fit.LightenKg > 0 && fit.LightenKg <= fit.FuelKg + fit.StoresKg, $"lighten {fit.LightenKg}");
        Assert.True(fit.MaxMassKg < sw.MassKg);
        Assert.Contains(fit.Reasons, r => r.Contains("lighten it by"));

        // A third of that and no catapult: even empty it can't get up.
        ZoneFit tiny = Zones.Fit(sw, Zone(Deck(40, cells / 3, 0, 4)));
        Assert.False(tiny.Fits);
        Assert.Contains(tiny.Reasons, r => r.Contains("add a catapult"));

        // Wings wider than the runway (less a margin) don't go.
        ZoneFit narrow = Zones.Fit(sw, Zone(Deck(20, 1200, 0, 4)));
        Assert.False(narrow.Fits);
        Assert.Contains(narrow.Reasons, r => r.StartsWith("Too narrow"));
    }

    private static Blueprint Floor(int width, int length, int height, ZoneKind kind, string floor = "armor_heavy")
    {
        var blocks = new List<BlueprintBlock>();
        for (int x = 0; x < width; x++)
        for (int z = 0; z < length; z++)
            blocks.Add(new BlueprintBlock(floor, new Int3(x, 0, z)));
        Blueprint bp = Blueprint.FromCellMap("Floor", blocks);
        bp.Zones = new List<BlueprintZone> { BlueprintZone.Box(kind, new Int3(0, 1, 0), new Int3(width - 1, height, length - 1)) };
        return bp;
    }

    [Fact]
    public void Parking_counts_how_many_fit_and_says_why_one_does_not()
    {
        VehicleAnalysis sw = Analyze("Shearwater");
        // 24 m across by 30 m: two abreast, two deep (14.5 × 10.5 m each, a meter between them).
        ZoneFit four = Zones.Fit(sw, Zone(Floor(48, 60, 16, ZoneKind.Parking)));
        Assert.True(four.Fits);
        Assert.Equal(4, four.Capacity);
        Assert.Equal("Fits 4.", four.Summary);

        ZoneFit narrow = Zones.Fit(sw, Zone(Floor(16, 60, 16, ZoneKind.Parking)));
        Assert.False(narrow.Fits);
        Assert.StartsWith("Too wide", narrow.Reasons[0]);

        ZoneFit low = Zones.Fit(sw, Zone(Floor(48, 60, 4, ZoneKind.Parking)));
        Assert.Contains(low.Reasons, r => r.StartsWith("Too tall"));

        ZoneFit thin = Zones.Fit(sw, Zone(Floor(48, 60, 16, ZoneKind.Parking, "airframe")));
        Assert.Contains(thin.Reasons, r => r.StartsWith("Too heavy") && r.Contains("Airframe"));

        Assert.Equal("Aircraft only.", Zones.Fit(Analyze("Warden"), Zone(Floor(48, 60, 16, ZoneKind.Parking))).Reasons.Single());
        Assert.True(Zones.Fit(Analyze("Warden"), Zone(Floor(48, 60, 16, ZoneKind.VehiclePark))).Capacity >= 4);
    }

    [Fact]
    public void Helipads_take_helicopters_and_count_the_rotor_disc()
    {
        VehicleAnalysis hornet = Analyze("Hornet");
        Assert.True(Zones.ParkingSize(hornet).Width >= 2f * Aero.RotorRadiusM);
        Assert.False(Zones.Fit(hornet, Zone(Floor(14, 14, 10, ZoneKind.Helipad))).Fits);
        Assert.True(Zones.Fit(hornet, Zone(Floor(24, 24, 10, ZoneKind.Helipad))).Fits);
        Assert.StartsWith("Helicopters", Zones.Fit(Analyze("Shearwater"), Zone(Floor(60, 60, 10, ZoneKind.Helipad))).Reasons[0]);
    }

    [Fact]
    public void A_hangar_needs_a_lift_up_to_the_deck_and_the_lift_limits_what_gets_in()
    {
        // A hangar deck at y 0 with walls round it, a flight deck at y 12 with a hole for a lift, parking on top.
        var cells = new Dictionary<Int3, BlueprintBlock>();
        void Put(int x, int y, int z, string id) => cells[new Int3(x, y, z)] = new BlueprintBlock(id, new Int3(x, y, z));
        for (int x = -1; x <= 48; x++)
        for (int z = -1; z <= 80; z++)
        {
            Put(x, 0, z, "armor_heavy");
            bool hole = x >= 0 && x < 16 && z >= 0 && z < 16;
            if (!hole) Put(x, 12, z, "armor_heavy");
            if (x == -1 || x == 48 || z == -1 || z == 80)
                for (int y = 1; y < 12; y++) Put(x, y, z, "armor_light");
        }

        Blueprint bp = Blueprint.FromCellMap("Two decks", cells.Values);
        bp.Zones = new List<BlueprintZone>
        {
            BlueprintZone.Box(ZoneKind.Hangar, new Int3(0, 1, 16), new Int3(47, 11, 79)),
            BlueprintZone.Box(ZoneKind.Parking, new Int3(0, 13, 16), new Int3(47, 24, 79)),
        };
        VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
        ZoneInfo hangar = Zones.Analyze(a, bp.Zones)[0];
        Assert.False(hangar.Linked);
        Assert.Contains(hangar.Problems, p => p.Contains("lift"));

        // A lift 8 m square through the hole: the hangar is joined to the deck, but a Shearwater is too big for the lift.
        bp.Zones.Add(BlueprintZone.Box(ZoneKind.Lift, new Int3(0, 1, 0), new Int3(15, 12, 15)));
        List<ZoneInfo> zones = Zones.Analyze(a, bp.Zones);
        hangar = zones[0];
        Assert.True(hangar.Linked);
        Assert.True(zones[2].Linked, string.Join(" ", zones[2].Problems));
        ZoneFit fit = Zones.Fit(Analyze("Shearwater"), hangar);
        Assert.False(fit.Fits);
        Assert.Contains(fit.Reasons, r => r.Contains("not its lift"));

        // The Hornet fits the lift (its rotor folded in the disc count is still 9 m: too big too); the Wasp drone does.
        Assert.True(Zones.Fit(Analyze("Wasp"), hangar).Fits);
    }

    [Fact]
    public void The_Trident_carries_a_drone_pad_too_small_for_a_helicopter()
    {
        Blueprint trident = Example("Trident");
        ZoneInfo pad = Assert.Single(Zones.Analyze(VehicleAnalysis.Analyze(trident), trident.Zones));
        Assert.Empty(pad.Problems);
        Assert.Equal("Drone pad", pad.Label);
        Assert.True(Zones.Fit(Analyze("Wasp"), pad).Fits);
        Assert.StartsWith("Too wide", Zones.Fit(Analyze("Hornet"), pad).Reasons[0]);
        Assert.Equal("Missile corvette", Classes.Of(VehicleAnalysis.Analyze(trident), trident).Name);
    }

    [Fact]
    public void Zones_and_roles_are_saved_with_the_design()
    {
        Blueprint bp = Deck(20, 40, 16, 1);
        bp.Role = "Training deck";
        bp.Zones[0].Name = "Bow cats";
        bp.Zones.Add(new BlueprintZone { Kind = ZoneKind.Parking, X0 = 5, X1 = 1, Y1 = 3, Z1 = 3 });
        string json = bp.ToJson();
        Assert.Contains("\"kind\":\"Runway\"", json);

        Blueprint back = Blueprint.FromJson(json);
        BlueprintZone z = Assert.Single(back.Zones);
        Assert.Equal(ZoneKind.Runway, z.Kind);
        Assert.Equal("Bow cats", z.Name);
        Assert.Equal((bp.Zones[0].Min, bp.Zones[0].Max), (z.Min, z.Max));
        Assert.Equal("Training deck", back.Role);
        Assert.Equal(back.Zones[0].Z1, back.Clone().Zones[0].Z1);
        Assert.Null(Blueprint.FromJson(new Blueprint { Name = "x" }.ToJson()).Zones);
    }

    // ------------------------------------------------------------------ zones on the ground

    private static HeightField Field(Func<float, float, float> h, float size = 1600f, float spacing = 2f)
    {
        int n = (int)(size / spacing) + 1;
        var heights = new float[n * n];
        var origin = new Vector2(-size / 2, -size / 2);
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
            heights[z * n + x] = h(origin.X + x * spacing, origin.Y + z * spacing);
        return new HeightField(n, n, spacing, origin, heights, -200f);
    }

    [Fact]
    public void A_runway_marked_on_a_slope_is_levelled_to_a_gentle_grade_and_painted()
    {
        // Ground rising 4% to the east; a runway heading east (090).
        HeightField field = Field((x, z) => 40f + 0.04f * x);
        var zone = new GroundZone { Kind = ZoneKind.Runway, Center = Vector2.Zero, HeadingDeg = 90f, LengthM = 600f, WidthM = 30f };
        GroundPlan plan = GroundZones.Plan(zone, field.HeightAt);
        Assert.True(plan.Ok, string.Join(" ", plan.Problems));
        Assert.Equal(GroundZones.MaxRunwayGrade, plan.Grade, 4);
        Assert.Equal(40f, plan.BaseHeight, 1);
        Assert.True(plan.CutM3 > 0 && plan.FillM3 > 0);
        Assert.Contains(plan.Marks, m => m.Shape == MarkShape.Text && m.Text == "09");
        Assert.Contains(plan.Marks, m => m.Shape == MarkShape.Text && m.Text == "27");
        Assert.Contains(plan.Lights, l => l.Color == LightColor.Green);

        var earth = new Earthworks(field);
        (float cut, float fill) = earth.Level(plan);
        Assert.True(cut > 0 && fill > 0);
        Assert.Equal(40f + 0.015f * 250f, field.HeightAt(250f, 0f), 1);
        Assert.Equal(40f - 0.015f * 250f, field.HeightAt(-250f, 5f), 1);
        // Untouched beyond the shoulder.
        Assert.Equal(40f + 0.04f * 100f, field.HeightAt(100f, 40f), 2);
        Assert.True(earth.HasDirty);

        // The finished runway: a Shearwater takes off and lands on 600 m of concrete.
        Assert.True(Zones.Fit(Analyze("Shearwater"), plan.Info).Fits);
    }

    [Fact]
    public void Ground_zones_keep_out_of_the_sea_and_off_cliffs()
    {
        HeightField coast = Field((x, z) => x < 0 ? 10f : -15f);
        var wet = new GroundZone { Kind = ZoneKind.Helipad, Center = new Vector2(0, 0), LengthM = 30, WidthM = 30 };
        Assert.Contains(GroundZones.Plan(wet, coast.HeightAt).Problems, p => p.Contains("sea"));

        HeightField cliff = Field((x, z) => MathF.Max(0f, x) * 0.6f + 5f);
        var steep = new GroundZone { Kind = ZoneKind.Runway, Center = new Vector2(150, 0), HeadingDeg = 90, LengthM = 400, WidthM = 30 };
        Assert.Contains(GroundZones.Plan(steep, cliff.HeightAt).Problems, p => p.StartsWith("Too much earth"));
    }

    [Fact]
    public void A_hangar_or_motor_pool_marked_on_the_ground_comes_with_a_working_building()
    {
        HeightField flat = Field((x, z) => 20f);
        GroundPlan hangar = GroundZones.Plan(new GroundZone { Kind = ZoneKind.Hangar, LengthM = 30, WidthM = 26 }, flat.HeightAt);
        GroundStructure shed = Assert.Single(hangar.Structures);
        VehicleAnalysis a = VehicleAnalysis.Analyze(shed.Design);
        Assert.True(a.IsBuilding);
        Assert.True(a.Kit.Workbenches > 0 && a.Kit.SupplyCrates > 0);
        Assert.Equal("Large hangar", Classes.Of(a, shed.Design).Name);
        Assert.True(Assert.Single(Zones.Analyze(a, shed.Design.Zones)).Linked);
        ZoneFit sw = Zones.Fit(Analyze("Shearwater"), hangar.Info);
        Assert.True(sw.Fits, string.Join(" ", sw.Reasons));
        Assert.Equal(4, sw.Capacity);

        GroundPlan park = GroundZones.Plan(new GroundZone { Kind = ZoneKind.VehiclePark, LengthM = 40, WidthM = 30, Surface = GroundSurface.Gravel }, flat.HeightAt);
        VehicleAnalysis workshop = VehicleAnalysis.Analyze(Assert.Single(park.Structures).Design);
        Assert.True(workshop.IsBuilding && workshop.Kit.Workbenches > 0);
        Assert.Contains(park.Marks, m => m.Color == MarkColor.White);
        Assert.True(Zones.Fit(Analyze("Warden"), park.Info).Capacity >= 4);
        // Gravel holds a medium tank but not the siege mortar carrier.
        Assert.False(Zones.Fit(Analyze("Juggernaut"), park.Info).Fits);

        GroundPlan apron = GroundZones.Plan(new GroundZone { Kind = ZoneKind.Parking, LengthM = 60, WidthM = 80 }, flat.HeightAt);
        Assert.Contains(apron.Marks, m => m.Shape == MarkShape.Text && m.Text == "12");
        Assert.All(apron.Structures, s => Assert.True(VehicleAnalysis.Analyze(s.Design).Kit.SupplyCrates > 0));
    }

    [Fact]
    public void A_berth_is_drawn_on_deep_water_along_a_shore_and_gets_a_quay()
    {
        // Land to the west at 6 m, the sea floor 14 m down to the east.
        HeightField coast = Field((x, z) => x < 0 ? 6f : -14f);
        var berth = new GroundZone { Kind = ZoneKind.Berth, Center = new Vector2(12, 0), HeadingDeg = 0, LengthM = 90, WidthM = 20 };
        GroundPlan plan = GroundZones.Plan(berth, coast.HeightAt);
        Assert.True(plan.Ok, string.Join(" ", plan.Problems));
        Assert.Equal(-1, plan.LandSide);
        Assert.Equal(14f, plan.DepthM, 1);
        Assert.True(VehicleAnalysis.Analyze(Assert.Single(plan.Structures).Design).Kit.SupplyCrates > 0);
        Assert.True(Zones.Fit(Analyze("Corsair"), plan.Info).Fits);
        Assert.StartsWith("Ships only", Zones.Fit(Analyze("Warden"), plan.Info).Reasons[0]);

        // The quay strip is raised to its deck height; the water is left alone.
        new Earthworks(coast).Level(plan);
        Assert.Equal(GroundZones.QuayAboveSeaM, coast.HeightAt(-4f, 0f), 1);
        Assert.Equal(-14f, coast.HeightAt(12f, 0f), 1);

        HeightField shallow = Field((x, z) => x < 0 ? 6f : -2f);
        Assert.Contains(GroundZones.Plan(berth.Clone(), shallow.HeightAt).Problems, p => p.StartsWith("Too shallow"));
    }
}
