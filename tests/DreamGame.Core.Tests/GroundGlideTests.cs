using System;
using System.Numerics;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>Far-off ground machines in the reduced tier: gliding over the ground at the speed and turn asked for.</summary>
public class GroundGlideTests
{
    private const float Dt = 1f / 60f;

    private static GroundGlide.State At(float x, float z, float ride = 1.2f) =>
        new() { Pos = new Vector3(x, 0, z), Forward = -Vector3.UnitZ, Speed = 0, Ride = ride };

    private static GroundGlide.Input Drive(float throttle = 1f, float steer = 0f) =>
        new() { Throttle = throttle, Steer = steer, TopSpeed = 12f, CanDrive = true };

    private static void Run(ref GroundGlide.State s, GroundGlide.Input input, Func<float, float, float> ground, float seconds)
    {
        for (int i = 0; i < seconds * 60; i++) Assert.True(GroundGlide.Step(ref s, input, ground, 2.5f, Dt, out _, out _));
    }

    [Fact]
    public void On_the_flat_it_speeds_up_to_what_the_throttle_asks_and_rides_at_its_height()
    {
        var s = At(0, 0);
        Run(ref s, Drive(0.5f), (_, _) => 10f, 10f);
        Assert.Equal(6f, s.Speed, 3);
        Assert.Equal(11.2f, s.Pos.Y, 3);
        Assert.Equal(0f, s.Pos.X, 3);
        Assert.True(s.Pos.Z < -40f);
    }

    [Fact]
    public void Braking_stops_it_and_something_in_the_way_stops_it_at_once()
    {
        var s = At(0, 0);
        Run(ref s, Drive(), (_, _) => 5f, 6f);
        Run(ref s, Drive() with { Braking = true }, (_, _) => 5f, 3f);
        Assert.Equal(0f, s.Speed, 3);
        Run(ref s, Drive(), (_, _) => 5f, 3f);
        Assert.True(GroundGlide.Step(ref s, Drive() with { Blocked = true }, (_, _) => 5f, 2.5f, Dt, out _, out _));
        Assert.Equal(0f, s.Speed);
    }

    [Fact]
    public void With_its_drive_given_it_cruises_where_its_engine_can_hold_it_not_at_the_governor()
    {
        // A 30 t tank with 400 kW on tracks: on full physics, at 0.8 throttle, its engine holds it well under 65 km/h.
        var s = At(0, 0);
        var input = Drive(0.8f) with { TopSpeed = 65f / 3.6f, PowerKw = 400f, MassKg = 30000f, Crr = 0.06f, DragArea = 6f };
        float cruise = Mobility.TopSpeed(30000f, 400f * 0.8f * GroundGlide.PowerShare, 0.06f, 6f, 65f);
        // It creeps up to its cruising speed (the push hardly beats the resistance near it) and never passes it.
        for (int i = 0; i < 120 * 60; i++)
        {
            Assert.True(GroundGlide.Step(ref s, input, (_, _) => 5f, 2.5f, Dt, out _, out _));
            Assert.True(s.Speed <= cruise + 0.01f);
        }

        Assert.True(s.Speed > cruise - 0.5f, $"{s.Speed * 3.6f:0.0} of {cruise * 3.6f:0.0} km/h");
        Assert.True(cruise < 65f / 3.6f * 0.8f, $"{cruise * 3.6f:0} km/h");
    }

    [Fact]
    public void Behind_another_machine_it_slows_to_its_speed_instead_of_stopping()
    {
        var s = At(0, 0);
        Run(ref s, Drive(), (_, _) => 5f, 6f);
        Assert.True(s.Speed > 10f);
        Run(ref s, Drive() with { Limit = 4f }, (_, _) => 5f, 3f);
        Assert.Equal(4f, s.Speed, 3);
        Run(ref s, Drive() with { Limit = 0f }, (_, _) => 5f, 1f);
        Assert.Equal(0f, s.Speed, 3);
    }

    [Fact]
    public void Full_steer_right_turns_it_right_at_about_a_tanks_pivot()
    {
        var s = At(0, 0);
        Run(ref s, Drive(0f, 1f), (_, _) => 5f, 1f);
        float turned = MathF.Atan2(s.Forward.X, -s.Forward.Z);
        Assert.Equal(GroundGlide.TurnRate, turned, 2);
        Assert.Equal(0f, s.Speed);
    }

    [Fact]
    public void On_a_slope_the_hull_tilts_with_the_ground()
    {
        var s = At(0, 0);
        // Rising 1 in 5 going north (towards -z).
        Assert.True(GroundGlide.Step(ref s, Drive(), (x, z) => 20f - z * 0.2f, 2.5f, Dt, out Vector3 up, out Vector3 along));
        Assert.True(along.Y > 0.15f);
        Assert.True(up.Z > 0.15f);
        Assert.Equal(1f, Vector3.Dot(Vector3.Cross(up, along), Vector3.Cross(up, along)), 3);
        Assert.Equal(0f, Vector3.Dot(up, along), 3);
    }

    [Fact]
    public void Water_or_a_cliff_ahead_hands_it_back_to_full_physics_without_moving_it()
    {
        var s = At(0, 0);
        GroundGlide.State before = s;
        Assert.False(GroundGlide.Step(ref s, Drive(), (_, _) => 0f, 2.5f, Dt, out _, out _));
        Assert.Equal(before.Pos, s.Pos);
        Assert.False(GroundGlide.Step(ref s, Drive(), (x, z) => 20f - z * 1.5f, 2.5f, Dt, out _, out _));
    }
}
