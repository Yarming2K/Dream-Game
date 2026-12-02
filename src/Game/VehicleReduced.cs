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

    /// <summary>Reduced beyond this far from the camera; back to full physics within the second (so it doesn't flicker).</summary>
    public const float ReduceBeyondM = 300f, RestoreWithinM = 250f;

    /// <summary>How many machines are running reduced right now (for the F3 readout and the speed runs).</summary>
    public static int ReducedNow;

    /// <summary>Gliding along the ground instead of simulated (see the class notes).</summary>
    public bool Reduced { get; private set; }

    /// <summary>
    /// How fast it's going: the physics engine's answer, or while reduced the speed it glides at (the engine holds a
    /// reduced machine still, so it would say zero). Use this, not LinearVelocity, to aim off for a machine's movement.
    /// </summary>
    public Vector3 Velocity => Reduced ? _kinVel : LinearVelocity;

    private Vector3 _kinVel;
    private float _kinSpeed, _rideHeight, _lookAheadT, _noReduceT;
    private bool _blockedAhead;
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
        if (!ReducedTier && !Reduced) return false;
        float d2 = GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer);
        if (Reduced)
        {
            if (!MayReduce(playerDrives) || d2 < RestoreWithinM * RestoreWithinM)
            {
                Restore();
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
            _blockedAhead = _kinSpeed > 0.2f && flat.LengthSquared() > 1e-4f && SomethingAhead(xf.Origin, flat.Normalized(), Mathf.Abs(_kinSpeed) + 3f);
        }

        var input = new GroundGlide.Input
        {
            Throttle = Throttle, Steer = Steer, Braking = Braking, CanDrive = CanDrive, TopSpeed = _governor, Blocked = _blockedAhead,
        };
        _groundAt ??= (x, z) => WorldQuery.Ground.HeightAt(x, z);
        if (!GroundGlide.Step(ref state, input, _groundAt, Mathf.Max(1.5f, Radius * 0.45f), dt, out System.Numerics.Vector3 up, out System.Numerics.Vector3 along))
        {
            // Water or ground too steep ahead: leave it to the full physics for a while.
            _noReduceT = 5f;
            Restore();
            return;
        }

        Vector3 to = state.Pos.G(), u = up.G(), back = -along.G();
        _kinSpeed = state.Speed;
        _kinVel = (to - xf.Origin) / Mathf.Max(dt, 1e-4f);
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

    /// <summary>Whether a ray ahead at hull height meets anything that isn't the ground.</summary>
    private bool SomethingAhead(Vector3 at, Vector3 fwd, float len)
    {
        Vector3 from = at + Vector3.Up * Mathf.Max(1f, _rideHeight * 0.8f) + fwd * Mathf.Max(1.5f, Radius * 0.55f);
        _aheadQuery ??= new PhysicsRayQueryParameters3D { CollisionMask = GridRegistry.Layers.All, Exclude = OwnRids() };
        _aheadQuery.From = from;
        _aheadQuery.To = from + fwd * len;
        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(_aheadQuery);
        if (hit.Count == 0) return false;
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
    }

    /// <summary>Leaves the reduced tier on the way out of the world (so the count stays right).</summary>
    private void ForgetReduced()
    {
        if (!Reduced) return;
        Reduced = false;
        ReducedNow--;
    }
}
