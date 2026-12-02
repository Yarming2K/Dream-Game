using System.Linq;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The reduced simulation tier (step 3 of the optimization plan in docs/DESIGN.md; switched off unless the game is
/// started with --reduced-tier, until a speed run shows what it saves). An AI ground machine far from the camera stops
/// being a physics body that rolls on its suspension: the physics engine holds it still, and each step it glides along
/// the island's height grid at the speed and turn its driver asks for, tilted to the slope. Its crew, guns, armour and
/// block damage are just as before. It goes back to full physics when the camera comes near, when a blast shoves it
/// hard, when someone takes the wheel, or when the ground ahead is water or too steep, carrying on at the speed it had.
/// Not reduced: ships, aircraft, buildings, and machines with moving parts.
/// </summary>
public partial class VehicleBody
{
    /// <summary>Whether the reduced tier is on (--reduced-tier).</summary>
    public static bool ReducedTier;

    /// <summary>
    /// Reduced beyond this far from the camera; back to full physics within the second (so it doesn't flicker). At 150 m a
    /// tank's suspension rocking by a hand's breadth is under a pixel on screen. (First 300 m: but in the battle drill
    /// everything is within about 280 m of the camera, so almost nothing would have glided.)
    /// </summary>
    public const float ReduceBeyondM = 150f, RestoreWithinM = 120f;

    /// <summary>What the reduced tier did since the last <see cref="Reset"/>, for the speed runs and the glide check.</summary>
    public static class ReducedLog
    {
        public static int Entered, BackNear, BackShove, BackGround, BackHeld, BackOther;
        public static double Metres;
        public static float RideMin = float.MaxValue, RideMax, LongestStuck;

        /// <summary>In the second after going back to full physics as the camera came near: the fastest it moved up or
        /// down (m/s), rocked (radians a second), and how far its height off the ground ended up from where it glided.</summary>
        public static float SettleUpDown, SettleRock, SettleHeight;

        public static void Reset()
        {
            Entered = BackNear = BackShove = BackGround = BackHeld = BackOther = 0;
            Metres = 0;
            RideMin = float.MaxValue;
            RideMax = LongestStuck = SettleUpDown = SettleRock = SettleHeight = 0;
        }
    }

    /// <summary>How many machines are running reduced right now (for the F3 readout and the speed runs).</summary>
    public static int ReducedNow;

    /// <summary>Gliding along the ground instead of simulated (see the class notes).</summary>
    public bool Reduced { get; private set; }

    /// <summary>
    /// How fast it's going: the physics engine's answer, or while reduced the speed it glides at (the engine holds a
    /// reduced machine still, so it would say zero). Use this, not LinearVelocity, to aim off for a machine's movement.
    /// </summary>
    public Vector3 Velocity => Reduced ? _kinVel : LinearVelocity;

    /// <summary>Why a gliding machine is standing still (for the glide check), or null if it's moving.</summary>
    public string WhyStill()
    {
        if (!Reduced || _kinSpeed > 0.3f) return null;
        if (!CanDrive) return "can't drive";
        if (Braking || Throttle <= 0.01f) return "its driver stopped";
        if (_blockedAhead) return "something that isn't a machine in the way";
        if (_followLimit is float l && l < 0.3f) return _followWho ?? "close behind a machine";
        return "pulling away";
    }

    private string _followWho;

    /// <summary>How hard the last blast shoved it (the speed it would give it, m/s), for the glide check.</summary>
    public float LastShoveDv { get; set; }

    private Vector3 _kinVel;
    private float _kinSpeed, _rideHeight, _lookAheadT, _noReduceT, _settleT, _stuckT, _heldT;
    private bool _heldByStill;
    private bool _blockedAhead;
    private float? _followLimit;
    private PhysicsRayQueryParameters3D _aheadQuery;

    private bool MayReduce(bool playerDrives) =>
        ReducedTier && !playerDrives && PlayerSeat == null && _noReduceT <= 0 && !IsNaval && !IsAir && !Analysis.IsBuilding &&
        Wheels.Count > 0 && Analysis.Mode == MobilityMode.Ground && _movers.Length == 0 && WorldQuery.Ground != null;

    /// <summary>
    /// Runs the step reduced if it should be (true: the full drive and suspension are skipped this step), or puts it
    /// back to full physics.
    /// </summary>
    private bool ReducedTick(float dt, bool playerDrives)
    {
        if (_noReduceT > 0) _noReduceT -= dt;
        if (!Reduced) _heldT = 0;
        if (_settleT > 0) WatchSettling(dt);
        if (!ReducedTier && !Reduced) return false;
        float d2 = GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer);
        if (Reduced)
        {
            if (!MayReduce(playerDrives) || d2 < RestoreWithinM * RestoreWithinM)
            {
                bool near = MayReduce(playerDrives);
                Restore();
                if (near)
                {
                    ReducedLog.BackNear++;
                    _settleT = 1f;
                }
                else ReducedLog.BackOther++;
                return false;
            }

            Glide(dt);
            return Reduced;
        }

        // Only once it's settled on the ground: every wheel touching, upright, not rocking.
        if (!MayReduce(playerDrives) || d2 < ReduceBeyondM * ReduceBeyondM || GlobalBasis.Y.Y < 0.9f ||
            AngularVelocity.LengthSquared() > 0.05f || Wheels.Any(w => !w.Contact))
            return false;

        Vector3 at = GlobalPosition;
        _rideHeight = at.Y - WorldQuery.Ground.HeightAt(at.X, at.Z);
        Vector3 fwd = -GlobalBasis.Z;
        _kinSpeed = LinearVelocity.Dot(fwd);
        _kinVel = LinearVelocity;
        _lookAheadT = 0;
        if (Parked) Parked = false;
        FreezeMode = FreezeModeEnum.Kinematic;
        Freeze = true;
        Reduced = true;
        ReducedNow++;
        ReducedLog.Entered++;
        ReducedLog.RideMin = Mathf.Min(ReducedLog.RideMin, _rideHeight);
        ReducedLog.RideMax = Mathf.Max(ReducedLog.RideMax, _rideHeight);
        _stuckT = 0;
        Glide(dt);
        return Reduced;
    }

    /// <summary>Back to a full physics body, moving as it was.</summary>
    private void Restore()
    {
        if (!Reduced) return;
        Reduced = false;
        ReducedNow--;
        Freeze = false;
        LinearVelocity = _kinVel;
        AngularVelocity = Vector3.Zero;
        _stillTime = 0;
    }

    /// <summary>One step along the ground at the speed and turn the driver asks for (the rules: GroundGlide, in Core).</summary>
    private void Glide(float dt)
    {
        Transform3D xf = GlobalTransform;
        var state = new GroundGlide.State { Pos = xf.Origin.N(), Forward = (-xf.Basis.Z).N(), Speed = _kinSpeed, Ride = _rideHeight };

        // Something in the way (another machine, a house): a look ahead four times a second, as far as it'll go in a second.
        _lookAheadT -= dt;
        if (_lookAheadT <= 0)
        {
            _lookAheadT = 0.25f;
            Vector3 flat = -xf.Basis.Z;
            flat.Y = 0;
            float len = Mathf.Abs(_kinSpeed) * 1.5f + 6f;
            _followLimit = null;
            _blockedAhead = false;
            _heldByStill = false;
            if (flat.LengthSquared() > 1e-4f && Throttle > 0.01f)
            {
                flat = flat.Normalized();
                // Another machine ahead: follow it, keeping a few metres back; anything else in the way: stop.
                bool aheadGoing = false;
                if (MachineInPath(xf.Origin, flat, len, out float gap, out float aheadSpeed, out aheadGoing))
                    _followLimit = gap < 3f ? 0f : Mathf.Max(0f, aheadSpeed) + (gap - 3f) * 0.5f;
                _followWho = _aheadWho;
                _blockedAhead = _kinSpeed > 0.2f && SomethingAhead(xf.Origin, flat, Mathf.Abs(_kinSpeed) + 3f);
                // Held up by something that won't move off (a building, a big wreck, a machine not trying to go), as
                // opposed to waiting in a queue behind one that is.
                _heldByStill = _blockedAhead || _followLimit is float fl && fl < 0.3f && !aheadGoing;
            }
        }

        var input = new GroundGlide.Input
        {
            Throttle = Throttle, Steer = Steer, Braking = Braking, CanDrive = CanDrive, TopSpeed = _governor, Blocked = _blockedAhead,
            Limit = _followLimit, PowerKw = UsablePowerKw, MassKg = Mass, Crr = _crr, DragArea = Analysis.DragArea,
        };
        _groundAt ??= (x, z) => WorldQuery.Ground.HeightAt(x, z);
        if (!GroundGlide.Step(ref state, input, _groundAt, Mathf.Max(1.5f, Radius * 0.45f), dt, out System.Numerics.Vector3 up, out System.Numerics.Vector3 along))
        {
            // Water or ground too steep ahead: leave it to the full physics for a while.
            _noReduceT = 5f;
            Restore();
            ReducedLog.BackGround++;
            return;
        }

        Vector3 to = state.Pos.G(), u = up.G(), back = -along.G();
        _kinSpeed = state.Speed;
        _kinVel = (to - xf.Origin) / Mathf.Max(dt, 1e-4f);
        ReducedLog.Metres += (to - xf.Origin).Length();
        // Wanting to go but held up (something in the way): how long, for the glide check.
        bool wants = CanDrive && !Braking && Throttle > 0.01f;
        _stuckT = wants && _kinSpeed < 0.05f ? _stuckT + dt : 0f;
        ReducedLog.LongestStuck = Mathf.Max(ReducedLog.LongestStuck, _stuckT);
        // Held up for five seconds by something that won't move off: back to full physics, which deals with it as any
        // tank would (pushes through, or reports it can't get through). The third glide check had a column waiting
        // for ever behind bits of a wreck in the lane, which a tank on full physics would have shoved aside.
        _heldT = wants && _kinSpeed < 0.05f && _heldByStill ? _heldT + dt : 0f;
        if (_heldT > 5f)
        {
            _heldT = 0;
            _noReduceT = 6f;
            Restore();
            ReducedLog.BackHeld++;
            return;
        }
        SpeedKmh = _kinSpeed * 3.6f;
        // Standing still (stopped to shoot, mostly): left where it is, costing the physics engine nothing.
        if (_kinSpeed == 0 && (!CanDrive || Mathf.Abs(Steer) < 1e-3f) && Mathf.Abs(to.Y - xf.Origin.Y) < 0.01f)
        {
            _kinVel = Vector3.Zero;
            return;
        }

        GlobalTransform = new Transform3D(new Basis(u.Cross(back).Normalized(), u, back), to);
    }

    private System.Func<float, float, float> _groundAt;

    private static readonly System.Collections.Generic.List<IGridHost> NearHosts = new();
    private string _aheadWho;

    /// <summary>
    /// The nearest other machine in its path within the next stretch: ahead of it, within its track's width, with the
    /// gap to it and how fast it's going this way. (A ray straight ahead misses one closing in from the side where two
    /// columns merge: the first glide check had gliding tanks driving into each other there.) Two gliding tanks in each
    /// other's path, meeting side on, would both wait for ever, so the one that came into the world first goes on.
    /// </summary>
    private bool MachineInPath(Vector3 at, Vector3 fwd, float len, out float gap, out float aheadSpeed, out bool aheadGoing)
    {
        gap = float.MaxValue;
        aheadSpeed = 0;
        aheadGoing = false;
        NearHosts.Clear();
        WorldQuery.HostsNear(at + fwd * len * 0.5f, len * 0.5f + Radius * 2f, NearHosts);
        foreach (IGridHost h in NearHosts)
        {
            if (h == this || h.Body is not Node3D b || !IsInstanceValid(b) || h.Model.Blocks.Count == 0) continue;
            // Bits of wreckage much smaller than it are driven over and shoved aside, as on full physics (the solid
            // gliding body pushes them).
            if (h is DebrisBody && h.Radius < Radius * 0.6f) continue;
            float reach = (Radius + h.Radius) * 0.5f;
            if (!InPath(at, fwd, b.GlobalPosition, len + reach, reach * 0.9f)) continue;
            // One already turning out of its way (off to one side, and out of its path in a second's time) isn't waited
            // for, as a driver doesn't brake for a car turning off: the glide check's queues formed behind tanks doing
            // the U-turn at the end of the track.
            if (h is VehicleBody turning && turning.Velocity.LengthSquared() > 0.25f)
            {
                Vector3 off = b.GlobalPosition - at;
                off.Y = 0;
                if (Mathf.Abs(off.Dot(fwd.Cross(Vector3.Up))) > reach * 0.35f &&
                    !InPath(at, fwd, b.GlobalPosition + turning.Velocity * 1f, len + reach, reach * 0.9f))
                    continue;
            }
            // (Only one that's itself trying to go: a wreck, or a tank stopped to shoot, is always waited for. The
            // second glide check had a tank edging into a wreck.)
            if (h is VehicleBody o && o.Reduced && o.CanDrive && !o.Braking && o.Throttle > 0.01f)
            {
                Vector3 ofwd = -o.GlobalBasis.Z;
                ofwd.Y = 0;
                if (ofwd.LengthSquared() > 1e-4f && InPath(o.GlobalPosition, ofwd.Normalized(), at, len + reach, reach * 0.9f) &&
                    GetInstanceId() < o.GetInstanceId())
                    continue;
            }

            Vector3 to = b.GlobalPosition - at;
            to.Y = 0;
            float g = to.Dot(fwd) - reach;
            if (g >= gap) continue;
            gap = g;
            aheadSpeed = h is VehicleBody ov ? ov.Velocity.Dot(fwd) : 0f;
            aheadGoing = h is VehicleBody og && og.CanDrive && !og.Braking && og.Throttle > 0.01f;
            _aheadWho = h is not VehicleBody w ? "close behind a building or wreck"
                : $"close behind a {(w.Reduced ? "gliding" : "full-physics")} machine that's {(w.Velocity.Length() < 0.3f ? "standing" : "moving")}";
        }

        return gap < float.MaxValue;
    }

    /// <summary>Whether a point lies ahead of <paramref name="from"/> along <paramref name="fwd"/>, within a length and a half-width.</summary>
    private static bool InPath(Vector3 from, Vector3 fwd, Vector3 point, float len, float halfWidth)
    {
        Vector3 to = point - from;
        to.Y = 0;
        float along = to.Dot(fwd);
        return along > 0 && along < len && Mathf.Abs(to.Dot(fwd.Cross(Vector3.Up))) < halfWidth;
    }

    /// <summary>Whether a ray ahead at hull height meets anything that isn't the ground.</summary>
    private bool SomethingAhead(Vector3 at, Vector3 fwd, float len)
    {
        Vector3 from = at + Vector3.Up * Mathf.Max(1f, _rideHeight * 0.8f) + fwd * Mathf.Max(1.5f, Radius * 0.55f);
        _aheadQuery ??= new PhysicsRayQueryParameters3D { CollisionMask = GridRegistry.Layers.All, Exclude = OwnRids() };
        _aheadQuery.From = from;
        _aheadQuery.To = from + fwd * len;
        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(_aheadQuery);
        if (hit.Count == 0) return false;
        // (Another machine is followed instead: see MachineInPath.)
        if (HostOf(hit["collider"].AsGodotObject()) != null) return false;
        Vector3 p = hit["position"].AsVector3();
        // (The island itself, met going up a slope, doesn't count.)
        return p.Y > WorldQuery.Ground.HeightAt(p.X, p.Z) + 0.5f;
    }

    /// <summary>A hard shove (a blast nearby) puts a reduced machine back to full physics, so the shove moves it.</summary>
    private void ShovedWhileReduced(float impulse)
    {
        if (!Reduced || impulse / Mathf.Max(Mass, 1f) < 1.5f) return;
        _noReduceT = 4f;
        Restore();
        ReducedLog.BackShove++;
    }

    /// <summary>The second after going back to full physics near the camera: how much it bounced and settled.</summary>
    private void WatchSettling(float dt)
    {
        _settleT -= dt;
        ReducedLog.SettleUpDown = Mathf.Max(ReducedLog.SettleUpDown, Mathf.Abs(LinearVelocity.Y - _kinVel.Y));
        ReducedLog.SettleRock = Mathf.Max(ReducedLog.SettleRock, AngularVelocity.Length());
        if (_settleT > 0 || WorldQuery.Ground == null) return;
        Vector3 at = GlobalPosition;
        ReducedLog.SettleHeight = Mathf.Max(ReducedLog.SettleHeight, Mathf.Abs(at.Y - WorldQuery.Ground.HeightAt(at.X, at.Z) - _rideHeight));
    }

    /// <summary>Leaves the reduced tier on the way out of the world (so the count stays right).</summary>
    private void ForgetReduced()
    {
        if (!Reduced) return;
        Reduced = false;
        ReducedNow--;
    }
}
