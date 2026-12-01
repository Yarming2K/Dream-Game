using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>What a control surface does, worked out from where it sits and which way it faces.</summary>
public enum SurfaceRole
{
    /// <summary>A plain wing panel: lift only.</summary>
    Wing,
    Aileron,
    Elevator,
    Rudder,

    /// <summary>
    /// On a tailless aircraft (a delta or a flying wing, with no tailplane or canard to pitch it), the control surfaces
    /// along the trailing edge do both jobs, mixed: they pitch by how far behind the center of mass they are and roll by
    /// how far out.
    /// </summary>
    Elevon,
}

public enum SeekerKind
{
    /// <summary>No seeker: an unguided rocket.</summary>
    None,

    /// <summary>Flies to wherever the crew is aiming (TV or laser guided). Works against anything.</summary>
    Optical,

    /// <summary>Locks on to the nearest enemy aircraft in front of it and chases it. Ignores ground targets.</summary>
    Radar,

    /// <summary>Flies itself to a spot on the ground picked when it's fired (cruise missiles).</summary>
    Navigation,

    /// <summary>Like <see cref="Optical"/>, but it climbs on the way and dives onto the target from above, where armor is thinnest.</summary>
    TopAttack,
}

/// <summary>A lifting surface: a wing panel or a control surface.</summary>
public sealed class SurfaceInfo
{
    public Int3 Cell;
    public int Orientation;
    public SurfaceRole Role;
    public bool Control;

    /// <summary>Its lifting area as a share of a full square panel (a swept edge has half).</summary>
    public float Area = 1f;
}

/// <summary>Something that pushes: an air propeller, a jet, a rotor or a lift fan.</summary>
public sealed class ThrusterInfo
{
    public Int3 Cell;
    public BlockKind Kind;
    public int Orientation;

    /// <summary>Which way it pushes, in the design's frame (rotors push along their up axis).</summary>
    public Int3 Direction;

    /// <summary>Jets: what it does (the ready-made block's figures, or those of a jet built from parts).</summary>
    public JetStats Jet;

    /// <summary>A jet built from parts: where its flame comes out (the nozzle), and its parts from the core forward and backward.</summary>
    public Int3 FlameCell;
    public List<Int3> Front, Back;
    public bool Built => Front != null;

    /// <summary>A built jet whose intake has a block right in front of it.</summary>
    public bool IntakeBlocked;

    /// <summary>Propellers, rotors and lift fans: how far the blades reach (meters).</summary>
    public float BladeRadiusM;
}

/// <summary>A jet built from parts in a line through a Jet Core (see <see cref="JetDesign"/>).</summary>
public sealed class BuiltJet
{
    public Int3 Core;
    public Int3 Forward;
    public int Section;
    public readonly List<Int3> Front = new(), Back = new();
    public JetStats Stats;
    public bool Runs;
    public string Problem;
    public bool IntakeBlocked;
}

public struct MissileStats
{
    public float MassKg;
    public float ThrustN;
    public float BurnS;
    public float Damage;
    public float RadiusM;

    /// <summary>Hardest turn the fins can pull (m/s²). Zero means it can't steer.</summary>
    public float MaxTurnAccel;
    public SeekerKind Seeker;

    /// <summary>Speed when the motor burns out (m/s), and roughly how far it reaches.</summary>
    public float BurnoutSpeed;
    public float RangeM;

    /// <summary>How long it flies before it gives up and goes off (0: the usual <see cref="Aero.MissileLifeS"/>).</summary>
    public float LifeS;
}

/// <summary>A missile on a rail: the parts lined up in front of the rail are the missile.</summary>
public sealed class MissileInfo
{
    public Int3 Rail;
    public Int3 Forward;
    public int Section;

    /// <summary>The missile's parts, from the rail outward (so the last one is the nose).</summary>
    public readonly List<Int3> Parts = new();
    public MissileStats Stats;
    public bool Valid;
    public string Problem;

    /// <summary>A vertical launch cell (at <see cref="Rail"/>, firing along <see cref="Forward"/>) instead of a missile built on a rail.</summary>
    public VlsLoad Vls;
    public bool IsVls => Vls != VlsLoad.None;
}

public struct AirStats
{
    public float WingAreaM2;
    public float StallSpeedMs;
    public float TopSpeedMs;
    public float StaticThrustN;

    /// <summary>Most upward push from rotors, lift fans and upward jets together (N).</summary>
    public float HoverThrustN;
    public float GasLiftKg;

    /// <summary>Where the horizontal surfaces lift, along the length (meters, design frame), and how far behind the center of mass that is.</summary>
    public float LiftCenterZ;
    public float StaticMarginM;

    /// <summary>The most the elevators can pitch the wings up against the plane's own stability (degrees).</summary>
    public float MaxPitchDeg;
    public bool HasRoll, HasPitch, HasYaw;

    /// <summary>
    /// Thrust vectoring: the most turning force (N·m) the swivelling nozzles can put on the plane in pitch, with all
    /// its jets at full dry push, and whether they swivel side to side (yaw) as well.
    /// </summary>
    public float VectorPitchNm;
    public bool VectorYaw;
    public bool CanFly;
    public int Bombs;

    /// <summary>How much less drag its body has than a box of the same outline (0 for a brick, 0.4 for a well-shaped one).</summary>
    public float Streamlining;

    /// <summary>Where the horizontal surfaces lift on average (meters, design frame).</summary>
    public Vector3 LiftCenter;

    /// <summary>Where the forward engines and propellers push on average (meters), and which way (unit; zero with none).</summary>
    public Vector3 ThrustPoint, ThrustDir;

    /// <summary>How it stands on its wheels for take-off.</summary>
    public GearLayout Gear;

    /// <summary>
    /// The speed (m/s) it lifts off at: its stall speed, or later if the elevators can't raise the nose wheel by then
    /// (or, on a tail wheel, if the angle it sits at gives too little lift). Infinity if it never can.
    /// </summary>
    public float LiftOffSpeedMs;

    /// <summary>On a nose wheel: the speed (m/s) at which the elevators can lift the nose off the ground.</summary>
    public float NoseUpSpeedMs;

    /// <summary>On a tail wheel: the angle it sits at on the ground, nose up (degrees).</summary>
    public float SitAngleDeg;

    /// <summary>Its take-off run (m) to its lift-off speed, on full power; infinity if it can't get up to it.</summary>
    public float TakeoffRunM;
}

/// <summary>How an aircraft stands on its wheels.</summary>
public enum GearLayout
{
    /// <summary>No wheels, or no steering wheel to tell.</summary>
    None,

    /// <summary>A steering wheel ahead of the center of mass: it sits level and the elevators lift the nose to take off.</summary>
    NoseWheel,

    /// <summary>A steering wheel behind: it sits nose up on its tail wheel and flies off at that angle.</summary>
    TailWheel,
}

/// <summary>One kind of face that meets the air at the front or back of the body, and its share of the body's drag.</summary>
public sealed class DragSource
{
    public string Label;
    public bool Front;

    /// <summary>Share of the body's drag (0 to 1), and its faces' drag against a flat face (1).</summary>
    public float Share, Factor;
    public int Faces;
}

/// <summary>Flying: lift and drag of wing panels, propellers and rotors, gas cells, bombs and missiles.</summary>
public static class Aero
{
    public const float AirDensity = 1.225f;
    public static readonly float PanelArea = Blueprint.CellSize * Blueprint.CellSize;

    /// <summary>Lift per radian of angle of attack, and the most lift a panel makes before it stalls.</summary>
    public const float LiftSlope = 4.8f;
    public const float MaxLift = 1.4f;
    public static readonly float StallAngle = MaxLift / LiftSlope;

    /// <summary>How far control surfaces swing (radians).</summary>
    public const float ControlThrow = 0.35f;

    /// <summary>
    /// On an aircraft with no rudder, elevons split open as drag rudders: they turn it with this share of the force
    /// they'd give as ailerons (drag is weaker than lift).
    /// </summary>
    public const float DragRudderShare = 0.35f;

    public const float PropRadiusM = 1.3f;
    public const float RotorRadiusM = 4.5f;
    public const float FanRadiusM = 1.0f;
    public const float PropEfficiency = 0.8f;

    /// <summary>Rotors and fans don't turn all their power into lift (the "figure of merit").</summary>
    public const float LiftEfficiency = 0.7f;

    /// <summary>Drag a spinning rotor or fan adds when flying along (m², drag coefficient included).</summary>
    public const float RotorDragArea = 2.5f, FanDragArea = 0.6f;

    public const float JetThrustN = 16000f;
    public const float JetFuelPerSecond = 0.9f;

    /// <summary>Afterburner (throttle all the way open): this much more thrust from every jet, for this much more fuel.</summary>
    public const float AfterburnerThrust = 1.6f, AfterburnerFuel = 3.5f;

    /// <summary>The throttle at and above which jets light their afterburners.</summary>
    public const float AfterburnerThrottle = 0.98f;

    /// <summary>A jet's thrust at a throttle setting (afterburner at full).</summary>
    public static float JetThrust(float throttle) => JetThrustN * throttle * (throttle >= AfterburnerThrottle ? AfterburnerThrust : 1f);

    /// <summary>
    /// What one gas cell holds up. Far more than real gas would at this size (a real half-meter cell of
    /// helium lifts about 0.15 kg), so airships stay a buildable size.
    /// </summary>
    public const float GasCellLiftKg = 20f;

    /// <summary>Airships hold their height by venting and topping up gas: they can trim lift between these.</summary>
    public const float GasTrimMin = 0.6f, GasTrimMax = 1f;

    public const float BombDamage = 1600f;
    public const float BombRadiusM = 6.5f;
    public const float BombDragK = 0.00005f;

    public static float DiskArea(float radius) => MathF.PI * radius * radius;

    /// <summary>
    /// Which way air runs across a lifting panel turned by <paramref name="orientation"/>: nose to tail for any panel
    /// lying flat or standing upright along the aircraft (however it's turned: a cut-edge piece can lie with its own
    /// axes any way round), and the panel's own forward axis only for one standing across the airflow.
    /// </summary>
    public static Int3 ChordOf(int orientation) =>
        Orientations.Up(orientation).Z == 0 ? new Int3(0, 0, -1) : Orientations.Forward(orientation);

    /// <summary>A top-attack missile dives once it's this close (horizontally) to its target, and climbs no higher than this above it.</summary>
    public const float TopAttackDiveM = 120f, TopAttackCeilingM = 150f;

    /// <summary>
    /// Where a top-attack missile steers: well out, at a point high above the target (it climbs as it closes), then,
    /// once within <see cref="TopAttackDiveM"/>, straight at the target, so it comes down on the roof.
    /// </summary>
    public static Vector3 TopAttackAim(Vector3 missile, Vector3 target)
    {
        float flat = new Vector2(target.X - missile.X, target.Z - missile.Z).Length();
        if (flat <= TopAttackDiveM) return target;
        return target + Vector3.UnitY * MathF.Min(flat * 0.6f, TopAttackCeilingM);
    }

    /// <summary>Drag of the body per cell of its outline seen end-on (m², coefficient included), for a flat front and back.</summary>
    public static readonly float BodyDragPerCell = PanelArea * 0.35f;

    /// <summary>How much the front and the back of the body count toward its drag (they add to 1).</summary>
    public const float NoseShare = 0.6f, TailShare = 0.4f;

    /// <summary>
    /// How much drag the face a column of blocks meets the air with makes, against a flat face (1). A slope or a
    /// rounded nose lets the air slide past; at the back, a tapering tail lets it close up behind instead of leaving
    /// a wake.
    /// </summary>
    /// <summary>A takeoff run longer than this (meters) earns a design a warning.</summary>
    public const float LongTakeoffRunM = 600f;

    /// <summary>
    /// The flight controls' pitch authority at any speed, as a share of the pitch inertia (N·m per kg·m²) with the
    /// throttle open: VehicleAir's floor of 0.05 plus 0.15 of slipstream at full throttle.
    /// </summary>
    public const float LowSpeedPitchAssist = 0.2f;

    /// <summary>How far a landing gear leg stretches out before its wheel leaves the ground (m).</summary>
    public const float GearTravelM = 0.3f;

    /// <summary>Rolling resistance of landing gear on a runway, as a share of the weight on the wheels.</summary>
    public const float GroundRolling = 0.02f;

    /// <summary>
    /// How far a plane runs on full power to reach <paramref name="liftOffMs"/>: its push at each speed, less its drag
    /// (body and wings, sitting level) and the wheels' rolling resistance, stepped up a metre a second at a time.
    /// Infinity if it stops gaining speed first.
    /// </summary>
    public static float GroundRunM(Func<float, float> thrustAt, float massKg, float bodyDragArea, float wingArea, float liftOffMs, float fromMs = 0f)
    {
        if (float.IsInfinity(liftOffMs) || massKg <= 0) return float.PositiveInfinity;
        float run = 0;
        for (float v = fromMs + 0.5f; v < liftOffMs; v += 1f)
        {
            float q = 0.5f * AirDensity * v * v;
            float accel = (thrustAt(v) - q * (bodyDragArea + wingArea * DragCoefficient(0f, 0f))) / massKg - GroundRolling * GunMath.Gravity;
            if (accel < 0.05f) return float.PositiveInfinity;
            run += v / accel;
        }

        return run;
    }

    /// <summary>
    /// Roughly how far a plane runs along the ground before it lifts off: speeding up from a standstill to its
    /// stall speed on three quarters of its standing push, less rolling friction. Infinite if it can't speed up.
    /// </summary>
    public static float TakeoffRunM(float stallMs, float staticThrustN, float massKg)
    {
        float accel = staticThrustN * 0.75f / MathF.Max(massKg, 1f) - 0.05f * GunMath.Gravity;
        return accel <= 0.1f ? float.PositiveInfinity : stallMs * stallMs / (2f * accel);
    }

    /// <summary>
    /// Drag of a block's face at the end of a column of the body, as a share of a flat face: its own figure if it
    /// has one (nose cones, canopies), otherwise by what it is (air runs into a jet intake and out of a nozzle,
    /// and slides off a missile's pointed seeker), otherwise by its shape.
    /// </summary>
    public static float FaceDrag(BlockDef def, bool flatFace) =>
        def.DragFace >= 0 ? def.DragFace : def.Kind switch
        {
            BlockKind.JetIntake => 0.35f,
            BlockKind.JetNozzle => 0.5f,
            BlockKind.MissileSeeker => 0.3f,
            _ => FaceDrag(def.Shape, flatFace),
        };

    public static float FaceDrag(BlockShape shape, bool flatFace) => flatFace ? 1f : CarvedShapes.IsCarved(shape) ? CarvedShapes.Drag(shape) : shape switch
    {
        BlockShape.Wedge => 0.5f,
        BlockShape.ShallowLow or BlockShape.ShallowHigh => 0.4f,
        BlockShape.Corner => 0.4f,
        BlockShape.InnerCorner => 0.75f,
        BlockShape.Round => 0.55f,
        BlockShape.Octagon => 0.7f,
        BlockShape.Half => 0.8f,
        _ => 0.9f,
    };

    /// <summary>Lift coefficient of a panel at angle of attack <paramref name="alpha"/> (radians): straight up to the stall, then it falls away.</summary>
    public static float LiftCoefficient(float alpha)
    {
        float a = MathF.Abs(alpha);
        if (a > MathF.PI / 2) a = MathF.PI - a;
        float cl = a <= StallAngle
            ? LiftSlope * a
            : MathF.Max(MaxLift - 1.6f * (a - StallAngle), 0.9f * MathF.Sin(2f * a));
        return MathF.Sign(alpha) * MathF.Sign(MathF.Cos(alpha)) * cl;
    }

    public static float DragCoefficient(float alpha, float cl)
    {
        float s = MathF.Sin(alpha);
        return 0.02f + 0.045f * cl * cl + (MathF.Abs(alpha) > StallAngle ? 1.1f * s * s : 0f);
    }

    public static bool IsStalled(float alpha) => MathF.Abs(alpha) > StallAngle && MathF.Abs(alpha) < MathF.PI - StallAngle;

    /// <summary>Thrust (N) of a propeller turning <paramref name="powerW"/> watts at an airspeed: strong when slow, fading as it goes faster.</summary>
    public static float PropThrust(float powerW, float airspeed, float diskArea)
    {
        if (powerW <= 0) return 0;
        float p = powerW * PropEfficiency;
        float stat = MathF.Pow(2f * AirDensity * diskArea * p * p, 1f / 3f);
        return MathF.Min(stat, p / MathF.Max(airspeed, 1f));
    }

    /// <summary>Upward thrust (N) of a rotor or fan hovering on <paramref name="powerW"/> watts.</summary>
    public static float RotorThrust(float powerW, float diskArea) =>
        powerW <= 0 ? 0 : LiftEfficiency * MathF.Pow(2f * AirDensity * diskArea * powerW * powerW, 1f / 3f);

    /// <summary>Slowest speed the wings can hold the weight up at (m/s).</summary>
    public static float StallSpeed(float massKg, float wingArea) =>
        wingArea <= 0 ? float.PositiveInfinity : MathF.Sqrt(2f * massKg * GunMath.Gravity / (AirDensity * wingArea * MaxLift));

    /// <summary>Drag (N) in level flight at <paramref name="speed"/>: the body pushing through the air, plus what it costs the wings to hold the weight up.</summary>
    public static float LevelDrag(float speed, float massKg, float wingArea, float bodyDragArea)
    {
        float q = 0.5f * AirDensity * speed * speed;
        if (q < 1e-3f) return 0;
        float cl = wingArea > 0 ? MathF.Min(massKg * GunMath.Gravity / (q * wingArea), MaxLift) : 0;
        return q * (bodyDragArea + wingArea * DragCoefficient(cl / LiftSlope, cl));
    }

    /// <summary>Top speed in level flight (m/s): where thrust runs out against drag.</summary>
    public static float TopSpeed(Func<float, float> thrustAt, float massKg, float wingArea, float bodyDragArea)
    {
        float best = 0;
        for (float v = 5f; v <= 700f; v += 1f)
        {
            if (thrustAt(v) < LevelDrag(v, massKg, wingArea, bodyDragArea)) break;
            best = v;
        }

        return best;
    }

    /// <summary>Works out what a missile built from these parts (rail outward, nose last) can do.</summary>
    public static MissileStats Missile(IReadOnlyList<BlockDef> parts)
    {
        var s = new MissileStats();
        int motors = 0, warheads = 0, fins = 0;
        foreach (BlockDef d in parts)
        {
            s.MassKg += d.MassKg;
            switch (d.Kind)
            {
                case BlockKind.MissileMotor: motors++; break;
                case BlockKind.MissileWarhead: warheads++; break;
                case BlockKind.MissileFins: fins++; break;
                case BlockKind.MissileSeeker: s.Seeker = d.Seeker; break;
            }
        }

        s.ThrustN = 6000f * motors;
        s.BurnS = motors > 0 ? 2.2f + 0.8f * (motors - 1) : 0;
        s.Damage = 650f * warheads;
        s.RadiusM = warheads > 0 ? 2.6f + 0.6f * (warheads - 1) : 0;
        s.MaxTurnAccel = s.Seeker == SeekerKind.None ? 0 : MathF.Min(60f * fins, 300f);
        float mass = MathF.Max(s.MassKg, 1f);
        s.BurnoutSpeed = s.ThrustN / mass * s.BurnS * 0.85f;
        s.RangeM = s.BurnoutSpeed * (s.BurnS * 0.5f + 5f);
        return s;
    }

    /// <summary>The missile inside a vertical launch cell.</summary>
    public static MissileStats VlsMissile(VlsLoad load)
    {
        MissileStats s = load switch
        {
            // A cruise missile: a long, steady burn at a bit under the speed of sound, and a warhead the size of a bomb load.
            VlsLoad.Strike => new MissileStats
            {
                MassKg = 900, ThrustN = 15000, BurnS = 55, Damage = 4200, RadiusM = 11f, MaxTurnAccel = 70f,
                Seeker = SeekerKind.Navigation, LifeS = 75f,
            },
            // A fast interceptor: a short, hard burn and fins that pull tight turns.
            VlsLoad.Sam => new MissileStats
            {
                MassKg = 220, ThrustN = 30000, BurnS = 5, Damage = 1100, RadiusM = 5f, MaxTurnAccel = 320f,
                Seeker = SeekerKind.Radar, LifeS = 25f,
            },
            _ => new MissileStats(),
        };
        if (s.MassKg <= 0) return s;
        float accel = s.ThrustN / s.MassKg;
        // Drag caps its speed: it settles where thrust and drag balance.
        s.BurnoutSpeed = MathF.Min(accel * s.BurnS, MathF.Sqrt(accel / MissileDragK));
        s.RangeM = s.BurnoutSpeed * (s.BurnS * 0.85f + 5f);
        return s;
    }

    /// <summary>Drag on a missile in flight: v' = -k v².</summary>
    public const float MissileDragK = 0.00025f;

    public const float MissileLifeS = 15f;
}
