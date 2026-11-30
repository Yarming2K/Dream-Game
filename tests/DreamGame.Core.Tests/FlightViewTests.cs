using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// What the builder's flight view shows: where a plane lifts and pushes, how it stands on its wheels and when it can
/// leave the ground, and which of its faces make its drag. Checked against the Kittiwake's history: its first
/// versions wouldn't take off in the flight checks, and the analysis said nothing.
/// </summary>
public class FlightViewTests
{
    private static Blueprint Edit(Blueprint bp, Action<Dictionary<Int3, BlueprintBlock>> change)
    {
        Dictionary<Int3, BlueprintBlock> cells = bp.Blocks.ToDictionary(b => b.Cell);
        change(cells);
        return Blueprint.FromCellMap(bp.Name, cells.Values);
    }

    private static bool TakeoffWarning(VehicleAnalysis a) =>
        a.Warnings.Any(w => w.Text.Contains("nose wheel") || w.Text.Contains("tail wheel") || w.Text.Contains("Heavy for its wings"));

    [Fact]
    public void The_fighter_lifts_its_nose_before_it_can_fly_and_pushes_through_its_center_of_mass()
    {
        VehicleAnalysis a = VehicleAnalysis.Analyze(ExampleDesigns.Shearwater());
        AirStats s = a.Air;
        Assert.Equal(GearLayout.NoseWheel, s.Gear);
        Assert.True(s.NoseUpSpeedMs < s.StallSpeedMs, $"nose up at {s.NoseUpSpeedMs * 3.6f:0} km/h, stalls at {s.StallSpeedMs * 3.6f:0}");
        Assert.Equal(s.StallSpeedMs, s.LiftOffSpeedMs);
        Assert.InRange(s.TakeoffRunM, 100f, 400f);
        Assert.False(TakeoffWarning(a));
        // Lift a little behind the weight (steady), and the full lift centre agrees with the one along the length.
        Assert.InRange(s.LiftCenter.Z - a.CenterOfMass.Z, 0.2f, 1.5f);
        Assert.Equal(s.LiftCenterZ, s.LiftCenter.Z, 3);
        // One jet pushing forward (−Z) from its nozzle at the tail, level with the centre of mass.
        Assert.Equal(-1f, s.ThrustDir.Z, 3);
        Assert.InRange(s.ThrustPoint.Z, 5.5f, 6.5f);
        Assert.InRange(s.ThrustPoint.Y - a.CenterOfMass.Y, -0.2f, 0.2f);
    }

    [Fact]
    public void Drag_is_counted_face_by_face_and_shared_out_by_what_makes_it()
    {
        VehicleAnalysis a = VehicleAnalysis.Analyze(ExampleDesigns.Shearwater());
        // Every column of the body has a front and a back; the radar nose meets the air at a tenth of a flat face,
        // and the missile rails leave it behind with a flat back.
        Assert.Contains(a.DragFaces, kv => a.Defs[kv.Key].Id == "radome" && Math.Abs(kv.Value.Front - 0.1f) < 1e-3f);
        Assert.Contains(a.DragFaces, kv => a.Defs[kv.Key].Id == "missile_rail" && Math.Abs(kv.Value.Back - 1f) < 1e-3f);
        Assert.Equal(1f, a.DragSources.Sum(d => d.Share), 3);
        Assert.True(a.DragSources.SequenceEqual(a.DragSources.OrderByDescending(d => d.Share)));
        DragSource rails = Assert.Single(a.DragSources, d => d.Label == BlockCatalog.Get("missile_rail").Name && !d.Front);
        Assert.Equal(1f, rails.Factor, 3);
        Assert.Equal(2, rails.Faces);
    }

    [Fact]
    public void Elevators_too_small_to_lift_the_nose_wheel_are_caught()
    {
        // The Kittiwake as it was before its elevators were made two rows deep: in the flight checks it ran down the
        // runway at 250 km/h and never got its nose up.
        Blueprint bp = Edit(ExampleDesigns.Kittiwake(), cells =>
        {
            foreach (BlueprintBlock b in cells.Values.Where(b => b.Id == "control_surface" && b.Z == 12 && b.Y == 5 && b.O == 0).ToList())
                cells[b.Cell] = new BlueprintBlock("wing", b.Cell, 0);
        });
        VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
        Assert.Equal(GearLayout.NoseWheel, a.Air.Gear);
        Assert.True(a.Air.NoseUpSpeedMs > a.Air.StallSpeedMs * 1.3f);
        Assert.True(a.Air.TakeoffRunM > Aero.LongTakeoffRunM);
        Assert.Contains(a.Warnings, w => w.Text.Contains("can't lift the nose wheel"));
        // As built (two rows), it gets off.
        VehicleAnalysis fixedUp = VehicleAnalysis.Analyze(ExampleDesigns.Kittiwake());
        Assert.False(TakeoffWarning(fixedUp));
        Assert.True(fixedUp.Air.TakeoffRunM < Aero.LongTakeoffRunM);
    }

    [Fact]
    public void A_tail_wheel_aircraft_sitting_level_is_caught_and_one_sitting_nose_up_is_not()
    {
        // The Kittiwake's very first wheels: main wheels well forward and a tail wheel at the same height, so it sat
        // level and the wings had no angle to lift it with.
        Blueprint bp = Edit(ExampleDesigns.Kittiwake(), cells =>
        {
            foreach (BlueprintBlock b in cells.Values.Where(b => b.Id.StartsWith("landing_gear")).ToList()) cells.Remove(b.Cell);
            foreach (int s in new[] { -1, 1 }) cells[new Int3(7 * s, 1, -8)] = new BlueprintBlock("landing_gear", new Int3(7 * s, 1, -8), 0);
            cells[new Int3(0, 1, 12)] = new BlueprintBlock("landing_gear_tail", new Int3(0, 1, 12), 0);
        });
        VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
        Assert.Equal(GearLayout.TailWheel, a.Air.Gear);
        Assert.InRange(a.Air.SitAngleDeg, 0f, 2f);
        Assert.Contains(a.Warnings, w => w.Text.Contains("tail wheel"));

        // The Shrike sits about 6° nose up on its tail wheel and flies off that way.
        VehicleAnalysis shrike = VehicleAnalysis.Analyze(ExampleDesigns.Shrike());
        Assert.Equal(GearLayout.TailWheel, shrike.Air.Gear);
        Assert.InRange(shrike.Air.SitAngleDeg, 4f, 9f);
        Assert.False(TakeoffWarning(shrike));
    }

    [Fact]
    public void The_ground_run_grows_with_weight_and_never_ends_without_enough_push()
    {
        float Thrust(float v) => 60000f;
        float light = Aero.GroundRunM(Thrust, 6000f, 1f, 25f, 60f), heavy = Aero.GroundRunM(Thrust, 12000f, 1f, 25f, 60f);
        Assert.True(light > 0 && heavy > light * 1.8f);
        Assert.True(float.IsPositiveInfinity(Aero.GroundRunM(v => 2000f, 12000f, 1f, 25f, 60f)));
        Assert.True(float.IsPositiveInfinity(Aero.GroundRunM(Thrust, 6000f, 1f, 25f, float.PositiveInfinity)));
    }
}
