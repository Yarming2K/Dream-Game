using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Flight deck operations for planes (see <see cref="Zones"/>): a plane standing on a ship's catapult track with its
/// throttle wide open is hooked on and thrown down the track (about 1 MJ of push for every meter of stroke, never more
/// than 4 g); a plane rolling fast across an arrester wire catches it and is pulled to a stop in about 100 m. The
/// deck is found under the plane by one ray a step while it's on the ground; the push and the pull are measured
/// against the ship, so it works under way.
/// </summary>
public partial class VehicleBody
{
    private VehicleBody _deckHost;

    /// <summary>The catapult's direction or the way the plane was rolling when it caught the wire, in the ship's frame.</summary>
    private Vector3 _deckDir;

    /// <summary>Catapult: stroke still to go (m) and its push (m/s²).</summary>
    private float _deckLeft, _deckAccel;
    private bool _trapped;
    private PhysicsRayQueryParameters3D _deckQuery;

    /// <summary>What the deck is doing to the plane, for the HUD ("ON CATAPULT · FULL THROTTLE TO LAUNCH"), or null.</summary>
    public string DeckNote { get; private set; }

    /// <summary>Where the plane was over the ship last step (in the ship's frame), so a fast landing can't skip a wire.</summary>
    private VehicleBody _deckLastHost;
    private Vector3 _deckLast;

    private static Int3 CellAt(Vector3 local) =>
        new(Mathf.RoundToInt(local.X / Conv.CS), Mathf.RoundToInt(local.Y / Conv.CS), Mathf.RoundToInt(local.Z / Conv.CS));

    /// <summary>The ship and deck cell under the plane, and what's there; null if it isn't on a ship.</summary>
    private (VehicleBody Host, Int3 Cell, BlockInstance Block) DeckUnder(Transform3D xf)
    {
        Vector3 from = xf * CenterOfMass, to = from - xf.Basis.Orthonormalized().Y * (CenterOfMass.Y - (Analysis.Min.Y - 1.5f) * Conv.CS + 1f);
        _deckQuery ??= new PhysicsRayQueryParameters3D { CollisionMask = GridRegistry.Layers.All, Exclude = new Godot.Collections.Array<Rid> { GetRid() } };
        _deckQuery.From = from;
        _deckQuery.To = to;
        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(_deckQuery);
        if (hit.Count == 0 || hit["collider"].AsGodotObject() is not VehicleBody host || host.Model == null) return (null, default, null);
        // Just inside the face that was hit, in the ship's own grid.
        Vector3 local = host.GlobalTransform.AffineInverse() * (hit["position"].AsVector3() - hit["normal"].AsVector3() * (Conv.CS * 0.3f));
        Int3 cell = CellAt(local);
        // A wire crossed since the last step counts too (at landing speed the plane covers more than a cell a step).
        if (_deckLastHost == host && _deckLast.DistanceTo(local) < 6f)
        {
            int steps = Mathf.CeilToInt(_deckLast.DistanceTo(local) / (Conv.CS * 0.5f));
            for (int i = 1; i < steps; i++)
            {
                Int3 c = CellAt(_deckLast.Lerp(local, i / (float)steps));
                if (host.Model.Blocks.TryGetValue(c, out BlockInstance w) && w.Alive && w.Def.Kind == BlockKind.ArrestingWire)
                {
                    _deckLast = local;
                    return (host, c, w);
                }
            }
        }

        _deckLastHost = host;
        _deckLast = local;
        return host.Model.Blocks.TryGetValue(cell, out BlockInstance b) && b.Alive ? (host, cell, b) : (host, cell, null);
    }

    /// <summary>One step of deck operations: hooking on to a catapult or catching a wire, then the push or the pull.</summary>
    private void DeckOps(float dt, Transform3D xf, Vector3 vel)
    {
        DeckNote = null;
        if (FlightMode != MobilityMode.Plane) return;
        if (_deckHost != null && (!IsInstanceValid(_deckHost) || !OnGround && !_trapped)) _deckHost = null;
        if (_deckHost != null)
        {
            DeckPull(dt, xf, vel);
            return;
        }

        if (!OnGround)
        {
            _deckLastHost = null;
            return;
        }

        (VehicleBody host, Int3 cell, BlockInstance block) = DeckUnder(xf);
        if (block == null) return;
        Vector3 rel = vel - host.VelocityAt(xf.Origin);
        Basis hb = host.GlobalTransform.Basis.Orthonormalized();
        Vector3 fwd = -xf.Basis.Orthonormalized().Z;

        if (block.Def.Kind == BlockKind.Catapult)
        {
            // The track runs the way its blocks point: count the stroke ahead of us and the whole row.
            Int3 step = Orientations.Forward(block.Orientation);
            int ahead = 0, behind = 0;
            for (Int3 c = cell; IsCatapult(host, c); c += step) ahead++;
            for (Int3 c = cell - step; IsCatapult(host, c); c -= step) behind++;
            if (rel.Length() > 4f) return;
            if (AirThrottle < 0.95f || !CanDrive)
            {
                DeckNote = "ON THE CATAPULT · FULL THROTTLE TO LAUNCH";
                return;
            }

            float stroke = (ahead + behind) * Conv.CS, left = ahead * Conv.CS;
            if (left < 2f) return;
            float vCat2 = Mathf.Min(2f * Zones.CatapultJPerM * stroke / Mass, 2f * Zones.CatapultMaxG * GunMath.Gravity * stroke);
            _deckHost = host;
            _trapped = false;
            _deckDir = step.G().Normalized();
            _deckLeft = left;
            _deckAccel = vCat2 / (2f * stroke);
            Sfx.At(this, xf.Origin, SoundId.RocketLaunch, -2f, 0.55f);
            return;
        }

        if (block.Def.Kind == BlockKind.ArrestingWire && rel.Dot(fwd) > 12f)
        {
            _deckHost = host;
            _trapped = true;
            _deckDir = hb.Inverse() * new Vector3(rel.X, 0, rel.Z).Normalized();
            // The deck crew's signal: throttle back once you're caught.
            SetAirThrottle(0f);
            Sfx.At(this, xf.Origin, SoundId.Clang, -2f, 0.7f);
        }
    }

    private static bool IsCatapult(VehicleBody host, Int3 c) =>
        host.Model.Blocks.TryGetValue(c, out BlockInstance b) && b.Alive && b.Def.Kind == BlockKind.Catapult;

    private void DeckPull(float dt, Transform3D xf, Vector3 vel)
    {
        Vector3 dir = (_deckHost.GlobalTransform.Basis.Orthonormalized() * _deckDir).Normalized();
        Vector3 rel = vel - _deckHost.VelocityAt(xf.Origin);
        float along = rel.Dot(dir);
        if (_trapped)
        {
            // Caught: about 3 g, easing off as it slows, until it's standing on the deck.
            if (along < 1.5f)
            {
                _deckHost = null;
                return;
            }

            DeckNote = "TRAPPED";
            float a = Mathf.Clamp(along * along / (2f * (Zones.ArrestRunoutM - 20f)), 6f, 3f * GunMath.Gravity);
            ApplyCentralForce(-dir * a * Mass);
            return;
        }

        // On the catapult: the shuttle pushes along the track and holds it straight on it.
        DeckNote = "LAUNCH";
        ApplyCentralForce(dir * _deckAccel * Mass);
        Vector3 up = _deckHost.GlobalTransform.Basis.Orthonormalized().Y;
        Vector3 side = rel - dir * along - up * rel.Dot(up);
        ApplyCentralForce(-side * Mass * 6f);
        _deckLeft -= Mathf.Max(0, along) * dt;
        if (_deckLeft <= 0) _deckHost = null;
    }
}
