using System;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>
/// How a ground machine moves in the reduced simulation tier (see the optimization plan in docs/DESIGN.md): no
/// suspension or wheels, it glides over the ground's heights at the speed and turn its driver asks for, tilted to the
/// slope under its hull, at the height it rode at when it left full physics. Ground too steep or under water ahead
/// hands it back to full physics. The game's far-off battles (the abstract tier) will build on the same.
/// </summary>
public static class GroundGlide
{
    /// <summary>
    /// Speeding up and slowing down (m/s²), and a full-steer turn (radians a second), halving by 15 m/s: as a tracked
    /// machine on full physics turns. (First 2.5 m/s² and 0.55 rad/s: the glide check found gliding tanks lapping at
    /// 13 km/h where the same tanks on full physics did 19.)
    /// </summary>
    public const float Accel = 3f, Brake = 6f, TurnRate = 0.9f;

    /// <summary>Ground lower than this is the sea's edge; a hull tilted further than this (its up's height) is too steep.</summary>
    public const float WaterLine = 0.4f, SteepestUp = 0.82f;

    public struct State
    {
        /// <summary>Where it is (its origin), which way it faces on the flat (unit length), its speed along that.</summary>
        public Vector3 Pos, Forward;

        public float Speed;

        /// <summary>How high its origin rides above the ground.</summary>
        public float Ride;
    }

    /// <summary>What its driver asks for this step.</summary>
    public struct Input
    {
        public float Throttle, Steer, TopSpeed;
        public bool Braking, CanDrive;

        /// <summary>Something in the way ahead: it stops rather than drive through it.</summary>
        public bool Blocked;

        /// <summary>Another machine ahead: no faster than this (m/s), so it follows rather than stopping and starting.</summary>
        public float? Limit;
    }

    /// <summary>
    /// One step. Returns false (and changes nothing) where the ground ahead is water or too steep, to go back to full
    /// physics. <paramref name="up"/> and <paramref name="along"/> are the hull's up and forward on the slope.
    /// </summary>
    public static bool Step(ref State s, in Input input, Func<float, float, float> height, float reach, float dt, out Vector3 up, out Vector3 along)
    {
        float want = input.CanDrive && !input.Braking ? input.Throttle * input.TopSpeed : 0f;
        if (input.Limit is float limit && want > limit) want = Math.Max(0f, limit);
        float speed = MoveToward(s.Speed, want, (want > s.Speed ? Accel : Brake) * dt);
        if (input.Blocked && speed > 0) speed = 0;

        float turn = TurnRate * (1f - 0.5f * Math.Clamp(Math.Abs(speed) / 15f, 0f, 1f));
        float yaw = (input.CanDrive ? -input.Steer : 0f) * turn * dt;
        Vector3 fwd = Vector3.Normalize(Vector3.Transform(Flat(s.Forward), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)));
        Vector3 to = s.Pos + fwd * speed * dt;

        Vector3 right = Vector3.Cross(fwd, Vector3.UnitY);
        float h = height(to.X, to.Z);
        float hf = height(to.X + fwd.X * reach, to.Z + fwd.Z * reach), hb = height(to.X - fwd.X * reach, to.Z - fwd.Z * reach);
        float hr = height(to.X + right.X * reach, to.Z + right.Z * reach), hl = height(to.X - right.X * reach, to.Z - right.Z * reach);
        along = Vector3.Normalize(fwd * 2f * reach + Vector3.UnitY * (hf - hb));
        Vector3 across = Vector3.Normalize(right * 2f * reach + Vector3.UnitY * (hr - hl));
        up = Vector3.Normalize(Vector3.Cross(across, along));
        if (h < WaterLine || up.Y < SteepestUp) return false;

        to.Y = h + s.Ride;
        s.Pos = to;
        s.Forward = fwd;
        s.Speed = speed;
        return true;
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.Y = 0;
        return v.LengthSquared() > 1e-8f ? Vector3.Normalize(v) : -Vector3.UnitZ;
    }

    private static float MoveToward(float from, float to, float delta) =>
        Math.Abs(to - from) <= delta ? to : from + Math.Sign(to - from) * delta;
}
