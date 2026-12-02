using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Flying. Every wing panel and control surface makes its own lift and drag where it sits, so a plane's
/// stability comes from its shape and it stalls if it's slow or pitched up too far. On top of that sit
/// forgiving pilot assists: planes fly toward where the mouse points (the "instructor"), helicopters and
/// drones hold their height and stop when you let go, and airships hold the height you order.
/// </summary>
public partial class VehicleBody
{
    public sealed class SurfaceRt
    {
        public SurfaceInfo Info;
        public BlockInstance Block;
        public Node3D Flap;
        public Vector3 Local, Normal, Chord;
        public float Deflection;
        public bool Alive = true;
        public bool MainWing;
    }

    public sealed class ThrusterRt
    {
        public ThrusterInfo Info;
        public BlockInstance Block;
        public Node3D Spinner, Flame, Petals;
        public Vector3 Local, Dir;

        /// <summary>A swivelling nozzle: where its petals and flame sit at rest (block frame), its pitch and yaw axes in that frame, and how far behind the center of mass it is.</summary>
        public Vector3 PetalsRest, FlameRest, PitchAxis, YawAxis;
        public float Arm;

        /// <summary>Push it gave last tick (N).</summary>
        public float Push;

        /// <summary>A jet's figures now: a built jet's change as its parts are shot off.</summary>
        public JetStats Jet;

        /// <summary>How hot it runs, as a share of its limit (see <see cref="EngineHeat"/>), and damage it has done itself not yet applied.</summary>
        public float Heat, HeatDamage;
        public bool Alive = true;
        public float Output;
        public float Spin;
        public bool Afterburner;
        public Quaternion NozzleTurn = Quaternion.Identity;

        /// <summary>The afterburner's flame coming in and dying away (0 to 1), not at once.</summary>
        public float BurnerLevel;
    }

    public readonly List<SurfaceRt> AirSurfaces = new();
    public readonly List<ThrusterRt> AirThrusters = new();

    public bool IsAir => Analysis.IsAir;

    /// <summary>How it's flying right now. VTOL designs switch between hovering and wing-borne flight (V).</summary>
    public MobilityMode FlightMode { get; private set; }

    /// <summary>The throttle lever for planes (0 to 1). It stays where you leave it.</summary>
    public float AirThrottle { get; private set; }

    /// <summary>True while a plane's jets have their afterburners lit (throttle all the way open).</summary>
    public bool Afterburning { get; private set; }

    public float AirspeedKmh { get; private set; }
    public float AltitudeM { get; private set; }
    public float HeightAboveGroundM { get; private set; }
    public float ClimbRate { get; private set; }
    public bool Stalled { get; private set; }
    public float AngleOfAttackDeg { get; private set; }
    public bool OnGround { get; private set; }
    public float LiftOutput { get; private set; }

    /// <summary>Airships and hovering aircraft hold this height (meters above the sea) when nobody is climbing.</summary>
    public float HoldAltitude { get; private set; } = float.NaN;
    public int BombsLeft => Model.Instances.Count(b => b.Alive && b.Def.Kind == BlockKind.BombRack && b.AmmoUnits >= 1f);
    /// <summary>Missiles ready to fire (a box launcher counts each loaded canister).</summary>
    public int MissilesReady => Analysis.Missiles.Where(MissileReady)
        .Sum(m => m.IsVls && Model.Blocks.TryGetValue(m.Rail, out BlockInstance b) ? Mathf.Max(1, (int)b.AmmoUnits) : 1);
    public bool CanSwitchVtol => Analysis.Mode == MobilityMode.Hover && Analysis.Air.WingAreaM2 > 4f &&
                                 AirThrusters.Any(t => t.Alive && t.Info.Direction.Y == 0 && t.Info.Kind is BlockKind.AirPropeller or BlockKind.JetEngine);

    // AI patrols (target aircraft fly circuits).
    public bool Patrols;
    public Vector3 PatrolCenter;
    public float PatrolRadius = 220f;
    public float PatrolAltitude = 150f;

    private Vector3 _inertia = Vector3.One;
    private float _authPitch, _authRoll, _authYaw;
    private float _gasLiftN;
    private Vector3 _gasCenter;
    private float _gasTrim = 1f;
    private float _sideArea, _topArea;
    private float _soundLoad;
    private float _missileWait = 4f;
    private float _rebuildTimer;
    private bool _hasAirParts;
    private bool _trimSet;
    private float _pitchTrim;

    /// <summary>What the controls last asked of the swivelling nozzles (-1 to 1).</summary>
    private float _nozzlePitch, _nozzleYaw;

    /// <summary>Weapons bay doors, and until when they stay open (seconds of game time).</summary>
    private readonly List<(BlockInstance block, Node3D door)> _bayDoors = new();
    private double _bayOpenUntil;
    private float _bayOpen;

    private void SetupAir()
    {
        FlightMode = Analysis.Mode;
        foreach (SurfaceInfo s in Analysis.Surfaces)
        {
            if (!Model.Blocks.TryGetValue(s.Cell, out BlockInstance b)) continue;
            Vector3 n = Orientations.Up(s.Orientation).G();
            AirSurfaces.Add(new SurfaceRt
            {
                Info = s, Block = b, Local = Conv.CellPos(s.Cell), Normal = n, Chord = Aero.ChordOf(s.Orientation).G(),
                Flap = View.VisualOf(b)?.GetNodeOrNull<Node3D>("Flap"),
                MainWing = s.Role == SurfaceRole.Wing && Mathf.Abs(n.Y) > 0.9f,
            });
        }

        foreach (ThrusterInfo t in Analysis.Thrusters)
        {
            if (!Model.Blocks.TryGetValue(t.Cell, out BlockInstance b)) continue;
            // A built jet's flame comes out of its nozzle, at the back of the line.
            Node3D flameAt = View.VisualOf(t.Built && Model.Blocks.TryGetValue(t.FlameCell, out BlockInstance nozzle) ? nozzle : b);
            var rt = new ThrusterRt
            {
                Info = t, Block = b, Local = Conv.CellPos(t.Cell), Dir = t.Direction.G(), Jet = t.Jet,
                Spinner = View.VisualOf(b)?.GetNodeOrNull<Node3D>("Spinner"),
                Flame = flameAt?.GetNodeOrNull<Node3D>("Flame"),
                Petals = flameAt?.GetNodeOrNull<Node3D>("Petals"),
            };
            if (rt.Petals != null) rt.PetalsRest = rt.Petals.Position;
            if (rt.Flame != null) rt.FlameRest = rt.Flame.Position;
            if (t.Jet.VectorDeg > 0 && Model.Blocks.TryGetValue(t.Built ? t.FlameCell : t.Cell, out BlockInstance noz))
            {
                // The vehicle's right and up axes in the nozzle block's own frame, to swing it about.
                int o = noz.Orientation;
                static int Dot(Int3 a, Int3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
                Vector3 R(Int3 v) => new(Dot(v, Orientations.Right(o)), Dot(v, Orientations.Up(o)), -Dot(v, Orientations.Forward(o)));
                rt.PitchAxis = R(Int3.Right);
                rt.YawAxis = R(Int3.Up);
            }

            AirThrusters.Add(rt);
        }

        // Weapons bay doors, which open while a missile beside them launches.
        foreach (BlockInstance b in Model.Instances)
            if (b.Def.Id == "bay_door" && View.VisualOf(b)?.GetNodeOrNull<Node3D>("Door") is { } door)
                _bayDoors.Add((b, door));

        _hasAirParts = AirSurfaces.Count > 0 || AirThrusters.Count > 0 || Analysis.GasCells > 0;
        var side = new HashSet<(int, int)>();
        var top = new HashSet<(int, int)>();
        foreach ((Int3 c, BlockDef d) in Analysis.Defs)
        {
            if (d.IsLiftingSurface) continue;
            side.Add((c.Y, c.Z));
            top.Add((c.X, c.Z));
        }

        _sideArea = side.Count * Aero.PanelArea;
        _topArea = top.Count * Aero.PanelArea;
    }

    /// <summary>After damage or repair: what still works, and how hard the controls can turn it.</summary>
    private void RefreshAir()
    {
        if (!_hasAirParts) return;
        Vector3 com = CenterOfMass;
        Vector3 inertia = Vector3.Zero;
        float gas = 0;
        Vector3 gasSum = Vector3.Zero;
        foreach (BlockInstance b in Model.Instances)
        {
            if (!b.Alive) continue;
            Vector3 r = Conv.CellPos(b.Cell) - com;
            float m = b.Def.MassKg;
            inertia += new Vector3(r.Y * r.Y + r.Z * r.Z, r.X * r.X + r.Z * r.Z, r.X * r.X + r.Y * r.Y) * m;
            if (b.Def.LiftKg > 0)
            {
                gas += b.Def.LiftKg;
                gasSum += Conv.CellPos(b.Cell) * b.Def.LiftKg;
            }
        }

        float floor = Mass * 0.5f;
        _inertia = new Vector3(Mathf.Max(inertia.X, floor), Mathf.Max(inertia.Y, floor), Mathf.Max(inertia.Z, floor));
        _gasLiftN = gas * GunMath.Gravity;
        _gasCenter = gas > 0 ? gasSum / gas : com;
        if (!_trimSet && _gasLiftN > 0)
        {
            // Start balanced, so an airship neither shoots up nor sinks the moment it appears.
            _trimSet = true;
            _gasTrim = Mathf.Clamp(Mass * GunMath.Gravity / _gasLiftN, Aero.GasTrimMin, Aero.GasTrimMax);
        }

        _authPitch = _authRoll = _authYaw = 0;
        float perQ = Aero.PanelArea * Aero.LiftSlope * Aero.ControlThrow;
        foreach (SurfaceRt s in AirSurfaces)
        {
            s.Alive = Model.Blocks.TryGetValue(s.Info.Cell, out BlockInstance b) && b == s.Block && b.Alive;
            if (!s.Alive) continue;
            Vector3 r = s.Local - com;
            switch (s.Info.Role)
            {
                case SurfaceRole.Elevator: _authPitch += perQ * s.Info.Area * Mathf.Abs(r.Z); break;
                case SurfaceRole.Aileron: _authRoll += perQ * s.Info.Area * Mathf.Abs(r.X); break;
                case SurfaceRole.Rudder: _authYaw += perQ * s.Info.Area * Mathf.Abs(r.Z); break;
                case SurfaceRole.Elevon:
                    // (Mixed: part of its throw pitches, part rolls. With no rudder at all, they also split open top
                    // and bottom on one side as drag rudders, like a flying wing's, to turn it.)
                    _authPitch += perQ * s.Info.Area * Mathf.Abs(r.Z) * 0.7f;
                    _authRoll += perQ * s.Info.Area * Mathf.Abs(r.X) * 0.7f;
                    if (!Analysis.Surfaces.Any(x => x.Role == SurfaceRole.Rudder)) _authYaw += perQ * s.Info.Area * Mathf.Abs(r.X) * Aero.DragRudderShare;
                    break;
            }
        }

        foreach (ThrusterRt t in AirThrusters)
        {
            t.Alive = Model.Blocks.TryGetValue(t.Info.Cell, out BlockInstance b) && b == t.Block && b.Alive;
            t.Arm = Mathf.Abs(Conv.CellPos(t.Info.Built ? t.Info.FlameCell : t.Info.Cell).Z - com.Z);
            if (!t.Alive || !t.Info.Built) continue;
            // A built jet runs on whatever's left of its line, from the core out to the first part shot away:
            // lose a compressor stage and it's weaker, lose the intake or nozzle and it stops.
            t.Jet = JetDesign.Compute(t.Block.Def, StillThere(t.Info.Front), StillThere(t.Info.Back), out _, out bool runs, t.Info.IntakeBlocked);
            t.Alive = runs;
        }
    }

    private List<BlockDef> StillThere(List<Int3> line)
    {
        var defs = new List<BlockDef>();
        foreach (Int3 c in line)
        {
            if (!Model.Blocks.TryGetValue(c, out BlockInstance b) || !b.Alive) break;
            defs.Add(b.Def);
        }

        return defs;
    }

    public void SetAirThrottle(float value) => AirThrottle = Mathf.Clamp(value, 0, 1);

    /// <summary>VTOL: switch between hovering on the lift fans and flying on the wings.</summary>
    public bool ToggleVtol()
    {
        if (!CanSwitchVtol) return false;
        FlightMode = FlightMode == MobilityMode.Plane ? MobilityMode.Hover : MobilityMode.Plane;
        if (FlightMode == MobilityMode.Plane) AirThrottle = Mathf.Max(AirThrottle, 0.8f);
        HoldAltitude = AltitudeM;
        return true;
    }

    // ---------- Physics ----------

    private void AirTick(float dt, bool playerFlies)
    {
        if (!_hasAirParts) return;
        Transform3D xf = GlobalTransform;
        Basis basis = xf.Basis.Orthonormalized();
        Vector3 fwd = -basis.Z, up = basis.Y, right = basis.X;
        Vector3 comW = xf * CenterOfMass;
        Vector3 vel = LinearVelocity, ang = AngularVelocity;
        AltitudeM = comW.Y;
        ClimbRate = vel.Y;
        AirspeedKmh = vel.Length() * 3.6f;
        MeasureHeight(comW);
        if (float.IsNaN(HoldAltitude)) HoldAltitude = AltitudeM;

        if (!IsAir)
        {
            SurfaceForces(xf, basis, comW, vel, ang, out _);
            return;
        }

        SurfaceForces(xf, basis, comW, vel, ang, out float alpha);
        AngleOfAttackDeg = Mathf.RadToDeg(alpha);
        Stalled = FlightMode == MobilityMode.Plane && !OnGround && vel.Length() > 8f && Aero.IsStalled(alpha);
        BodyDrag(basis, vel);

        // Who's flying: the player's keys, or the AI pilot holding course.
        if (!playerFlies) AiPilot(dt, comW, fwd);
        else if (FlightMode == MobilityMode.Plane) AirThrottle = Mathf.Clamp(AirThrottle + Throttle * dt * 0.6f, 0, 1);

        bool canRun = CanDrive;
        switch (FlightMode)
        {
            case MobilityMode.Plane:
                PlaneThrust(dt, xf, basis, vel, canRun);
                DeckOps(dt, xf, vel);
                if (playerFlies && PlayerInput.Direct) DirectControl(basis, vel);
                else PlaneControl(basis, vel, alpha);
                break;
            case MobilityMode.Helicopter:
            case MobilityMode.Hover:
                HoverControl(dt, xf, basis, vel, canRun);
                break;
            case MobilityMode.Airship:
                AirshipControl(dt, xf, basis, vel, canRun);
                break;
        }

        if (_gasLiftN > 0) ApplyForce(Vector3.Up * _gasLiftN * _gasTrim, xf * _gasCenter - xf.Origin);
        JetHeatTick(dt);
        AnimateAir(dt);
    }

    /// <summary>Emergency power: 15% more push from every jet, but they heat up (see <see cref="EngineHeat"/>).</summary>
    public bool EmergencyPower { get; private set; }

    /// <summary>The hottest working jet, as a share of its limit.</summary>
    public float HottestJet { get; private set; }

    public bool HasJets => AirThrusters.Any(t => t.Alive && t.Info.Kind == BlockKind.JetEngine);

    /// <summary>Swivelling nozzles still working.</summary>
    public bool HasVectoring => AirThrusters.Any(t => t.Alive && t.Jet.VectorDeg > 0);

    /// <summary>Weapons bay doors, and whether they're open now.</summary>
    public bool HasBayDoors => _bayDoors.Count > 0;
    public bool BayOpen => _bayOpen > 0.1f;

    public bool ToggleEmergencyPower()
    {
        if (!HasJets) return false;
        EmergencyPower = !EmergencyPower;
        return true;
    }

    /// <summary>A jet's push now: its figures, emergency power, and what its heat leaves it.</summary>
    private float JetPush(ThrusterRt t, float throttle, float speedMs, bool burner) =>
        t.Jet.Thrust(throttle, speedMs, burner) * (EmergencyPower ? EngineHeat.EmergencyThrust : 1f) * EngineHeat.ThrustFactor(t.Heat);

    private float JetFuel(ThrusterRt t, float throttle, bool burner) =>
        t.Jet.FuelPerSecond(throttle, burner) * (EmergencyPower ? EngineHeat.EmergencyThrust : 1f);

    /// <summary>Jets heat toward where their throttle and emergency power settle them; too hot, they hurt themselves.</summary>
    private void JetHeatTick(float dt)
    {
        float hottest = 0;
        foreach (ThrusterRt t in AirThrusters)
        {
            if (t.Info.Kind != BlockKind.JetEngine) continue;
            float load = t.Alive && CanDrive ? t.Output : 0f;
            t.Heat = EngineHeat.Step(t.Heat, EngineHeat.Settles(load, EmergencyPower, EngineHeat.Shortfall(t.Jet)), dt);
            if (!t.Alive) continue;
            hottest = Mathf.Max(hottest, t.Heat);
            t.HeatDamage += EngineHeat.DamagePerSecond(t.Heat) * dt;
            // Applied in lumps, so a shell-sized hit can start a fire.
            if (t.HeatDamage < 6f) continue;
            float hurt = t.HeatDamage;
            t.HeatDamage = 0;
            Combat.Instance?.DamageBlock(this, t.Block, hurt);
        }

        HottestJet = hottest;
        // The AI never runs its engines into the red.
        if (EmergencyPower && PlayerSeat == null) EmergencyPower = false;
    }

    /// <summary>Height above whatever is underneath (ground, sea or a structure).</summary>
    private void MeasureHeight(Vector3 comW)
    {
        PhysicsDirectSpaceState3D space = GetWorld3D().DirectSpaceState;
        // (One query kept and reused: a new one every step was garbage for .NET to clean up.)
        _heightQuery ??= new PhysicsRayQueryParameters3D { CollisionMask = GridRegistry.Layers.World | GridRegistry.Layers.Structures, Exclude = OwnRids() };
        _heightQuery.From = comW;
        _heightQuery.To = comW + Vector3.Down * 600f;
        Godot.Collections.Dictionary hit = space.IntersectRay(_heightQuery);
        float ground = hit.Count > 0 ? hit["position"].AsVector3().Y : -600f;
        float bottom = CenterOfMass.Y - (Analysis.Min.Y - 0.5f) * Conv.CS;
        HeightAboveGroundM = Mathf.Max(0, comW.Y - Mathf.Max(ground, Ocean.Level) - bottom);
        OnGround = Wheels.Any(w => w.Contact) || HeightAboveGroundM < 0.35f;
    }

    /// <summary>Lift and drag on every wing panel and control surface, applied where each one is.</summary>
    private void SurfaceForces(Transform3D xf, Basis basis, Vector3 comW, Vector3 vel, Vector3 ang, out float meanAlpha)
    {
        meanAlpha = 0;
        int wings = 0;
        Vector3 force = Vector3.Zero, torque = Vector3.Zero;
        float area = Aero.PanelArea;
        foreach (SurfaceRt s in AirSurfaces)
        {
            if (!s.Alive) continue;
            Vector3 p = xf * s.Local;
            Vector3 n = basis * s.Normal, c = basis * s.Chord;
            Vector3 r = p - comW;
            Vector3 v = vel + ang.Cross(r);
            Vector3 span = n.Cross(c);
            Vector3 vp = v - span * v.Dot(span);
            float sp2 = vp.LengthSquared();
            if (sp2 < 4f) continue;
            float speed = Mathf.Sqrt(sp2);
            Vector3 vhat = vp / speed;
            float alpha = Mathf.Atan2(-v.Dot(n), v.Dot(c));
            if (s.MainWing)
            {
                meanAlpha += alpha;
                wings++;
            }

            float cl = Aero.LiftCoefficient(alpha), cd = Aero.DragCoefficient(alpha, cl);
            float q = 0.5f * Aero.AirDensity * sp2 * area * s.Info.Area;
            Vector3 liftDir = n - vhat * vhat.Dot(n);
            Vector3 f = -vhat * (q * cd);
            if (liftDir.LengthSquared() > 1e-4f) f += liftDir.Normalized() * (q * cl);
            force += f;
            torque += r.Cross(f);
        }

        if (wings > 0) meanAlpha /= wings;
        ApplyCentralForce(force);
        ApplyTorque(torque);
    }

    /// <summary>Drag on the body itself, by direction: nose-on it's sleek, side-on and flat-on it's a slab.</summary>
    private void BodyDrag(Basis basis, Vector3 vel)
    {
        Vector3 fwd = -basis.Z, up = basis.Y, right = basis.X;
        float vf = vel.Dot(fwd), vs = vel.Dot(right), vu = vel.Dot(up);
        float k = 0.5f * Aero.AirDensity;
        float topCd = FlightMode == MobilityMode.Plane ? 0.15f : 0.8f;
        ApplyCentralForce(-(fwd * (Analysis.DragArea * vf * Mathf.Abs(vf)) + right * (_sideArea * 0.6f * vs * Mathf.Abs(vs)) +
                            up * (_topArea * topCd * vu * Mathf.Abs(vu))) * k);
    }

    private IEnumerable<ThrusterRt> Pushers => AirThrusters.Where(t => t.Alive && t.Info.Direction.Y == 0 && t.Info.Kind is BlockKind.AirPropeller or BlockKind.JetEngine);

    private IEnumerable<ThrusterRt> Lifters => AirThrusters.Where(t => t.Alive &&
        (t.Info.Kind == BlockKind.Rotor || (t.Info.Direction == Int3.Up && t.Info.Kind is BlockKind.LiftFan or BlockKind.JetEngine)));

    /// <summary>Power shared between everything the engines turn that's working right now.</summary>
    private float PowerShare(int using_) => using_ > 0 ? UsablePowerKw * 1000f / using_ : 0;

    private void PlaneThrust(float dt, Transform3D xf, Basis basis, Vector3 vel, bool canRun)
    {
        float cmd = canRun ? AirThrottle : 0f;
        var pushers = Pushers.ToList();
        int props = pushers.Count(t => t.Info.Kind == BlockKind.AirPropeller);
        int jets = pushers.Count - props;
        float share = PowerShare(props);
        bool burner = cmd >= Aero.AfterburnerThrottle && jets > 0;
        float jetFuel = 0;
        foreach (ThrusterRt t in pushers)
        {
            Vector3 dir = (basis * t.Dir).Normalized();
            bool jet = t.Info.Kind == BlockKind.JetEngine;
            float along = Mathf.Max(vel.Dot(dir), 0);
            float thrust = jet ? JetPush(t, cmd, along, burner) : Aero.PropThrust(share * cmd, along, Aero.DiskArea(BladeRadius(t)));
            t.Output = cmd;
            t.Push = thrust;
            t.Afterburner = jet && burner && t.Jet.HasAfterburner;
            if (jet) jetFuel += JetFuel(t, cmd, burner);
            ApplyForce(dir * thrust, xf * t.Local - xf.Origin);
        }

        foreach (ThrusterRt t in Lifters)
        {
            t.Output = 0;
            t.Afterburner = false;
        }

        // Afterburners drink fuel several times faster.
        BurnFuel(dt, cmd, jetFuel);
        Afterburning = burner;
        _soundLoad = burner ? 1.12f : cmd;
    }

    private static float BladeRadius(ThrusterRt t) => t.Info.BladeRadiusM > 0 ? t.Info.BladeRadiusM : Aero.PropRadiusM;

    /// <summary>
    /// Thrust vectoring: the turning force the swivelling nozzles can add in pitch and in yaw right now (N·m), from
    /// what each one is pushing and how far behind the center of mass it is.
    /// </summary>
    private (float pitch, float yaw) VectorAuthority()
    {
        float pitch = 0, yaw = 0;
        foreach (ThrusterRt t in AirThrusters)
        {
            if (!t.Alive || t.Jet.VectorDeg <= 0) continue;
            float m = t.Push * Mathf.Sin(Mathf.DegToRad(t.Jet.VectorDeg)) * t.Arm;
            pitch += m;
            if (t.Jet.VectorYaw) yaw += m;
        }

        return (pitch, yaw);
    }

    /// <summary>Burns the engines' fuel at <paramref name="engineLoad"/>, plus what the jets use (litres a second).</summary>
    private void BurnFuel(float dt, float engineLoad, float jetLps)
    {
        float burn = PowerKw * Mathf.Clamp(engineLoad, 0, 1) * Mobility.FuelPerKwSecond + jetLps;
        FuelL = Mathf.Max(0, FuelL - burn * dt);
    }

    /// <summary>Angular velocity in the body's own axes: x pitches the nose up, y yaws it left, z rolls right.</summary>
    private Vector3 BodyRates(Basis basis)
    {
        Vector3 w = basis.Inverse() * AngularVelocity;
        return new Vector3(w.X, w.Y, -w.Z);
    }

    /// <summary>
    /// Pushes the turn rate about one axis toward what's wanted, never harder than <paramref name="authority"/>.
    /// Planes use a stiff <paramref name="gain"/>: they have to hold the nose up against their own stability.
    /// </summary>
    private void Turn(Vector3 axisWorld, float wantRate, float rate, float inertia, float authority, float gain = 5f)
    {
        float torque = Mathf.Clamp((wantRate - rate) * inertia * gain, -authority, authority);
        ApplyTorque(axisWorld * torque);
    }

    /// <summary>
    /// The instructor: banks toward where you're pointing and pulls the nose round onto it, levels the wings
    /// when you're on target, and won't pull into a stall. How hard it can turn is set by the control surfaces
    /// and the airspeed.
    /// </summary>
    private void PlaneControl(Basis basis, Vector3 vel, float alpha)
    {
        Vector3 fwd = -basis.Z, up = basis.Y, right = basis.X;
        Vector3 d = PlayerInput.AimDir.LengthSquared() > 0.5f ? PlayerInput.AimDir.Normalized() : new Vector3(fwd.X, 0, fwd.Z).Normalized();
        float tx = d.Dot(right), ty = d.Dot(up), tz = d.Dot(fwd);
        float off = Mathf.Acos(Mathf.Clamp(tz, -1, 1));
        float bank = Mathf.Atan2(-right.Y, up.Y);

        // Point the flight path (not just the nose) at the target: the nose rides a little above it. A target
        // behind is always reached by pulling round, never by pushing over.
        float pitchErr = tz >= 0 ? Mathf.Atan2(ty, tz) + Mathf.Clamp(alpha, 0, 0.25f) : (ty >= -0.3f ? 1.2f : -1.2f);
        pitchErr = Mathf.Clamp(pitchErr, -1.2f, 1.2f);
        float yawErr = Mathf.Atan2(tx, Mathf.Max(tz, 0.1f));
        // Bank toward the side the target is on, more the further off it is, but only as steeply as the wings can
        // hold the weight up at this speed (so a hard turn pulls round instead of rolling into a dive). Wings
        // level when the target is close to the nose, or straight above or below it.
        float speedNow = vel.Length();
        float maxLoad = 0.5f * Aero.AirDensity * speedNow * speedNow * Analysis.Air.WingAreaM2 * Aero.MaxLift * 0.85f /
                        Mathf.Max(Mass * GunMath.Gravity, 1f);
        float bankCap = Mathf.Clamp(Mathf.Acos(Mathf.Clamp(1f / Mathf.Max(maxLoad * 0.85f, 1f), 0, 1)), 0.26f, 1.13f);
        if (tz < 0 && Mathf.Abs(tx) < 0.05f) tx = 0.3f; // straight behind: turn right
        float lateral = tz < 0 ? 1f : Mathf.Abs(tx) / Mathf.Max(Mathf.Sqrt(tx * tx + ty * ty), 1e-3f);
        float wantBank = Mathf.Clamp(bank + 2f * tx, -bankCap, bankCap) * Mathf.SmoothStep(0.1f, 0.5f, lateral);
        float w = Mathf.SmoothStep(0.03f, 0.17f, off);
        float rollErr = Mathf.Lerp(0, wantBank, w) - bank;

        float airspeed = Mathf.Max(vel.Length(), 1f);
        // In a banked turn the wings have to pull harder just to hold height.
        float turnPull = airspeed > 20f && !OnGround ? Mathf.Clamp(GunMath.Gravity / airspeed * Mathf.Abs(Mathf.Sin(bank) * Mathf.Tan(Mathf.Clamp(bank, -1.13f, 1.13f))), 0, 0.5f) : 0;
        // A slow trim takes out the last bit of error, so level means level.
        _pitchTrim = OnGround ? 0 : Mathf.Clamp(_pitchTrim + pitchErr * 0.8f * (float)GetPhysicsProcessDeltaTime(), -0.4f, 0.4f);
        float pitchRate = Mathf.Clamp(pitchErr * 2.5f, -1f, 1f) + turnPull + _pitchTrim;
        float stallEdge = Aero.StallAngle * 0.85f;
        if (!OnGround && alpha > stallEdge - 0.05f) pitchRate = Mathf.Min(pitchRate, (stallEdge - alpha) * 4f);
        float rollRate = Mathf.Clamp(rollErr * 3f, -2.2f, 2.2f) + Steer * 2f;
        float yawRate = -Mathf.Clamp(yawErr * 1.2f, -0.4f, 0.4f);

        float speed = Mathf.Max(vel.Dot(fwd), 0);
        float q = 0.5f * Aero.AirDensity * speed * speed;
        float wash = AirThrottle * 0.15f;
        Vector3 rates = BodyRates(basis);
        (float vecPitch, float vecYaw) = VectorAuthority();
        Turn(right, pitchRate, rates.X, _inertia.X, q * _authPitch + vecPitch + _inertia.X * (0.05f + wash), 20f);
        if (!OnGround) Turn(fwd, rollRate, rates.Z, _inertia.Z, q * _authRoll + _inertia.Z * 0.05f, 20f);
        Turn(up, yawRate, rates.Y, _inertia.Y, q * _authYaw + vecYaw + _inertia.Y * (0.05f + wash), 20f);

        // Control surfaces swing to match (for looks).
        float pitchCmd = Mathf.Clamp((pitchRate - rates.X) * 2f, -1, 1);
        float rollCmd = Mathf.Clamp((rollRate - rates.Z) * 2f, -1, 1);
        float yawCmd = Mathf.Clamp((yawRate - rates.Y) * 2f, -1, 1);
        _nozzlePitch = pitchCmd;
        _nozzleYaw = yawCmd;
        foreach (SurfaceRt s in AirSurfaces)
        {
            Vector3 r = s.Local - CenterOfMass;
            s.Deflection = s.Info.Role switch
            {
                SurfaceRole.Elevator => -pitchCmd * Mathf.Sign(r.Z),
                SurfaceRole.Aileron => -rollCmd * Mathf.Sign(r.X),
                SurfaceRole.Rudder => yawCmd * Mathf.Sign(r.Z),
                SurfaceRole.Elevon => Mathf.Clamp(-pitchCmd * Mathf.Sign(r.Z) - rollCmd * Mathf.Sign(r.X), -1, 1),
                _ => 0,
            } * Aero.ControlThrow;
        }
    }

    /// <summary>
    /// Direct control: the stick and rudder move the control surfaces and the plane does what it's told and nothing
    /// more. The stick sets how fast the nose pitches and the wings roll (held at what you set, steady when you centre it);
    /// how hard you can pull is limited by speed (about 9 g, so tighter turns slow) and by how much bite the surfaces
    /// have (sluggish when slow). Nothing levels the wings or stops a stall: pull too hard too slow and it stalls.
    /// </summary>
    private void DirectControl(Basis basis, Vector3 vel)
    {
        Vector3 fwd = -basis.Z, up = basis.Y, right = basis.X;
        Vector2 stick = PlayerInput.Stick;
        float airspeed = Mathf.Max(vel.Dot(fwd), 0f);
        float pitchMax = Mathf.Clamp(9f * GunMath.Gravity / Mathf.Max(airspeed, 25f), 0.3f, 1.8f);
        float pitchRate = stick.Y * pitchMax;
        float rollRate = stick.X * 3.4f;
        float yawRate = -PlayerInput.Rudder * 0.5f;
        float q = 0.5f * Aero.AirDensity * airspeed * airspeed;
        float wash = AirThrottle * 0.15f;
        Vector3 rates = BodyRates(basis);
        (float vecPitch, float vecYaw) = VectorAuthority();
        // A softer grip than the instructor's: the plane takes a moment to answer, more so when slow.
        Turn(right, pitchRate, rates.X, _inertia.X, q * _authPitch + vecPitch + _inertia.X * (0.05f + wash), 9f);
        if (!OnGround) Turn(fwd, rollRate, rates.Z, _inertia.Z, q * _authRoll + _inertia.Z * 0.05f, 9f);
        Turn(up, yawRate, rates.Y, _inertia.Y, q * _authYaw + vecYaw + _inertia.Y * (0.05f + wash), 9f);

        float pitchCmd = Mathf.Clamp(stick.Y, -1, 1), rollCmd = Mathf.Clamp(stick.X, -1, 1), yawCmd = Mathf.Clamp(-PlayerInput.Rudder, -1, 1);
        _nozzlePitch = pitchCmd;
        _nozzleYaw = yawCmd;
        foreach (SurfaceRt s in AirSurfaces)
        {
            Vector3 r = s.Local - CenterOfMass;
            s.Deflection = s.Info.Role switch
            {
                SurfaceRole.Elevator => -pitchCmd * Mathf.Sign(r.Z),
                SurfaceRole.Aileron => -rollCmd * Mathf.Sign(r.X),
                SurfaceRole.Rudder => yawCmd * Mathf.Sign(r.Z),
                SurfaceRole.Elevon => Mathf.Clamp(-pitchCmd * Mathf.Sign(r.Z) - rollCmd * Mathf.Sign(r.X), -1, 1),
                _ => 0,
            } * Aero.ControlThrow;
        }
    }

    /// <summary>
    /// Helicopters and drones: W / S and A / D set the speed you want to go, and it tilts to get there and
    /// stops when you let go; Space and C climb and descend, otherwise it holds its height; it turns to face
    /// where you look.
    /// </summary>
    private void HoverControl(float dt, Transform3D xf, Basis basis, Vector3 vel, bool canRun)
    {
        Vector3 fwd = -basis.Z, up = basis.Y, right = basis.X;
        Vector3 hf = new Vector3(fwd.X, 0, fwd.Z);
        hf = hf.LengthSquared() > 1e-4f ? hf.Normalized() : Vector3.Forward;
        Vector3 hr = hf.Cross(Vector3.Up);

        // Lift: hold height unless told to climb or sink, and ease down near the ground.
        float maxV = Mathf.Max(Analysis.Air.TopSpeedMs * 0.9f, 15f);
        if (Mathf.Abs(PlayerInput.Lift) > 0.01f) HoldAltitude = AltitudeM;
        float wantUp = Mathf.Abs(PlayerInput.Lift) > 0.01f ? PlayerInput.Lift * 7f : Mathf.Clamp((HoldAltitude - AltitudeM) * 0.8f, -3f, 3f);
        if (HeightAboveGroundM < 4f && wantUp < -1.5f) wantUp = -1.5f;
        float accel = Mathf.Clamp((wantUp - vel.Y) * 2.5f, -6f, 6f);
        float gas = _gasLiftN * _gasTrim;
        float need = (Mass * (GunMath.Gravity + accel) - gas) / Mathf.Max(up.Y, 0.5f);

        var lifters = Lifters.ToList();
        int powered = lifters.Count(t => t.Info.Kind != BlockKind.JetEngine);
        float share = PowerShare(powered);
        float cap = 0;
        foreach (ThrusterRt t in lifters)
            cap += t.Info.Kind == BlockKind.JetEngine ? JetPush(t, 1f, 0f, false)
                : Aero.RotorThrust(share, Aero.DiskArea(t.Info.Kind == BlockKind.Rotor ? Aero.RotorRadiusM : Aero.FanRadiusM));
        if (!canRun) cap = 0;
        float thrust = Mathf.Clamp(need, 0, cap);
        // Sat on the ground with nobody asking to climb: idle, and don't try to tilt.
        bool parked = OnGround && Mathf.Abs(PlayerInput.Lift) < 0.01f && HoldAltitude <= AltitudeM + 0.3f && vel.Y < 0.5f && HeightAboveGroundM < 0.6f;
        if (parked) thrust = Mathf.Min(thrust, Mass * GunMath.Gravity * 0.6f);
        LiftOutput = cap > 0 ? thrust / cap : 0;
        ApplyCentralForce(up * thrust);
        foreach (ThrusterRt t in lifters) t.Output = LiftOutput;
        BurnFuel(dt, LiftOutput, lifters.Where(t => t.Info.Kind == BlockKind.JetEngine).Sum(t => JetFuel(t, LiftOutput, false)));
        _soundLoad = Mathf.Max(LiftOutput, 0.3f);

        // Any forward propellers or jets help it along when moving forward.
        foreach (ThrusterRt t in Pushers)
        {
            float cmd = canRun ? Mathf.Max(Throttle, 0) : 0;
            Vector3 dir = (basis * t.Dir).Normalized();
            float push = t.Info.Kind == BlockKind.JetEngine ? JetPush(t, cmd, Mathf.Max(vel.Dot(dir), 0), false)
                : Aero.PropThrust(share * cmd, Mathf.Max(vel.Dot(dir), 0), Aero.DiskArea(BladeRadius(t)));
            t.Output = cmd;
            ApplyCentralForce(dir * push);
        }

        // Tilt to reach the speed asked for.
        float wantF = Throttle * maxV, wantS = Steer * Mathf.Min(maxV, 14f);
        float pitchWant = parked ? 0 : -Mathf.Clamp((wantF - vel.Dot(hf)) * 0.05f, -0.38f, 0.38f);
        float bankWant = parked ? 0 : Mathf.Clamp((wantS - vel.Dot(hr)) * 0.06f, -0.35f, 0.35f);
        float pitch = Mathf.Asin(Mathf.Clamp(fwd.Y, -1, 1));
        float bank = Mathf.Atan2(-right.Y, up.Y);

        // Turn to face where the camera looks (the AI pilot keeps its heading).
        float yawRate = 0;
        Vector3 look = PlayerInput.AimDir;
        look.Y = 0;
        if (look.LengthSquared() > 0.1f)
        {
            float err = hf.SignedAngleTo(look.Normalized(), Vector3.Up);
            yawRate = Mathf.Clamp(err * 2f, -1.1f, 1.1f);
        }

        Vector3 rates = BodyRates(basis);
        float authority = canRun ? 1f : 0.15f;
        Turn(right, Mathf.Clamp((pitchWant - pitch) * 3f, -1.2f, 1.2f), rates.X, _inertia.X, _inertia.X * 3f * authority);
        Turn(fwd, Mathf.Clamp((bankWant - bank) * 3f, -1.5f, 1.5f), rates.Z, _inertia.Z, _inertia.Z * 3f * authority);
        float yawNow = AngularVelocity.Y;
        float yawTorque = Mathf.Clamp((yawRate - yawNow) * _inertia.Y * 4f, -_inertia.Y * 1.5f * authority, _inertia.Y * 1.5f * authority);
        ApplyTorque(Vector3.Up * yawTorque);
    }

    /// <summary>Airships: the telegraph sets the propellers, A / D turn it, and the gas is vented or topped up to hold the height you order.</summary>
    private void AirshipControl(float dt, Transform3D xf, Basis basis, Vector3 vel, bool canRun)
    {
        Vector3 fwd = -basis.Z, up = basis.Y, right = basis.X;
        float cmd = canRun ? TelegraphThrottle[Telegraph] : 0f;
        var pushers = Pushers.ToList();
        float share = PowerShare(pushers.Count(t => t.Info.Kind == BlockKind.AirPropeller));
        foreach (ThrusterRt t in pushers)
        {
            Vector3 dir = (basis * t.Dir).Normalized();
            float thrust = t.Info.Kind == BlockKind.JetEngine ? JetPush(t, Mathf.Max(cmd, 0), Mathf.Max(vel.Dot(dir), 0), false)
                : Aero.PropThrust(share * Mathf.Abs(cmd), Mathf.Max(vel.Dot(dir) * Mathf.Sign(cmd), 0), Aero.DiskArea(Aero.PropRadiusM)) * Mathf.Sign(cmd);
            t.Output = Mathf.Abs(cmd);
            ApplyForce(dir * thrust, xf * t.Local - xf.Origin);
        }

        BurnFuel(dt, Mathf.Abs(cmd), pushers.Where(t => t.Info.Kind == BlockKind.JetEngine).Sum(t => JetFuel(t, Mathf.Max(cmd, 0), false)));
        _soundLoad = Mathf.Abs(cmd);

        if (Mathf.Abs(PlayerInput.Lift) > 0.01f) HoldAltitude += PlayerInput.Lift * 4f * dt;
        float wantUp = Mathf.Clamp((HoldAltitude - AltitudeM) * 0.25f, -3f, 3f);
        float accel = (wantUp - vel.Y) * 1.2f;
        float trim = _gasLiftN > 0 ? Mass * (GunMath.Gravity + accel) / _gasLiftN : 1f;
        _gasTrim = Mathf.MoveToward(_gasTrim, Mathf.Clamp(trim, Aero.GasTrimMin, Aero.GasTrimMax), dt * 0.25f);
        LiftOutput = _gasTrim;

        Vector3 rates = BodyRates(basis);
        float q = 0.5f * Aero.AirDensity * vel.LengthSquared();
        Turn(up, -Steer * 0.16f, rates.Y, _inertia.Y, _inertia.Y * 0.08f + q * _authYaw);
        float pitch = Mathf.Asin(Mathf.Clamp(fwd.Y, -1, 1)), bank = Mathf.Atan2(-right.Y, up.Y);
        Turn(right, -pitch * 1.5f, rates.X, _inertia.X, _inertia.X * 0.4f);
        Turn(fwd, -bank * 1.5f, rates.Z, _inertia.Z, _inertia.Z * 0.4f);
    }

    /// <summary>
    /// The AI pilot: target planes fly a circuit; anything that can hover holds its height and heading; a
    /// plane the player has left flies straight and level.
    /// </summary>
    private void AiPilot(float dt, Vector3 comW, Vector3 fwd)
    {
        var c = new VehicleControls { AimDir = new Vector3(fwd.X, 0, fwd.Z).Normalized() };
        VehicleBody target = FlightMode == MobilityMode.Plane ? PilotTarget(dt, comW) : null;
        if (target != null)
        {
            c.AimDir = AvoidGround(comW, AttackRun(dt, comW, fwd, target));
            AirThrottle = Mathf.MoveToward(AirThrottle, 1f, dt * 0.5f);
        }
        else if (FlightMode == MobilityMode.Plane)
        {
            _extendLeft = 0f;
            if (Patrols)
            {
                Vector3 r = comW - PatrolCenter;
                r.Y = 0;
                float dist = Mathf.Max(r.Length(), 1f);
                Vector3 rh = r / dist;
                Vector3 tangent = Vector3.Up.Cross(rh);
                Vector3 h = (tangent - rh * Mathf.Clamp((dist - PatrolRadius) / PatrolRadius * 2f, -0.6f, 0.6f)).Normalized();
                float climb = Mathf.Clamp((PatrolAltitude - comW.Y) * 0.01f, -0.25f, 0.25f);
                c.AimDir = (h + Vector3.Up * climb).Normalized();
            }

            c.AimDir = AvoidGround(comW, c.AimDir);
            AirThrottle = Mathf.MoveToward(AirThrottle, Patrols ? 0.75f : Mathf.Max(AirThrottle, 0.6f), dt * 0.5f);
        }

        c.Aim = comW + c.AimDir * 500f;
        c.HasAim = PlayerInput.HasAim;
        if (PlayerSeat != null)
        {
            // The player is aboard in another seat: keep their aim for the guns.
            c.Aim = PlayerInput.Aim;
            c.Fire = PlayerInput.Fire;
        }

        PlayerInput = c;
        Throttle = 0;
        Steer = 0;
    }

    // ------------------------------------------------------------------ vapor

    private MeshInstance3D _vapor;
    private ShaderMaterial _vaporMat;
    private float _vaporShown;

    private const string VaporCode = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, unshaded, depth_draw_never, shadows_disabled;

uniform float strength = 0.0;

void fragment() {
	// Along the cone: a sharp front edge (the shock), thinning out behind. (A CylinderMesh lays its side over the top
	// half of UV space, 0 at the narrow front to 0.5 at the back, so double it to run 0 to 1; before, the fade
	// behind never happened and the cloud ended in a hard edge.)
	float along = UV.y * 2.0;
	float fade = smoothstep(0.0, 0.12, along) * (1.0 - smoothstep(0.45, 1.0, along));
	float n = (sin(UV.x * 41.0 + TIME * 23.0) * 0.5 + 0.5) * (sin(UV.x * 97.0 - TIME * 31.0 + along * 12.0) * 0.5 + 0.5);
	float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.4);
	float flick = 0.8 + 0.2 * sin(TIME * 47.0);
	ALBEDO = vec3(0.95, 0.97, 1.0);
	ALPHA = strength * fade * (0.3 + 0.7 * rim) * (0.55 + 0.45 * n) * flick * 0.85;
}
";

    /// <summary>
    /// A vapor cone: close to the speed of sound (Mach 0.9 to 1.1) a cone of cloud stands round the plane, sharp at its
    /// front and fading behind, flickering as the shock moves. Pulling hard at speed wrings fainter vapor out of the air too.
    /// </summary>
    private void UpdateVapor(float dt)
    {
        if (FlightMode != MobilityMode.Plane) return;
        float speed = LinearVelocity.Length(), mach = speed / 340f;
        float want = Mathf.SmoothStep(0.9f, 0.97f, mach) * (1f - Mathf.SmoothStep(1.03f, 1.12f, mach));
        want = Mathf.Max(want, 0.4f * Mathf.SmoothStep(8f, 14f, AngleOfAttackDeg) * Mathf.SmoothStep(160f, 230f, speed));
        if (OnGround) want = 0f;
        _vaporShown = Mathf.MoveToward(_vaporShown, want, dt * 3f);
        if (_vaporShown < 0.01f)
        {
            if (_vapor != null) _vapor.Visible = false;
            return;
        }

        if (_vapor == null)
        {
            // Round the whole plane at its widest, the narrow end forward.
            float span = (Analysis.Max.X - Analysis.Min.X + 1) * Conv.CS, height = (Analysis.Max.Y - Analysis.Min.Y + 1) * Conv.CS;
            float r = Mathf.Max(span * 0.42f, height * 0.6f);
            _vaporMat = new ShaderMaterial { Shader = new Shader { Code = VaporCode } };
            _vapor = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r * 0.5f, BottomRadius = r * 1.15f, Height = r * 1.4f, CapTop = false, CapBottom = false, RadialSegments = 36, Rings = 3 },
                MaterialOverride = _vaporMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Rotation = new Vector3(-Mathf.Pi * 0.5f, 0, 0), Position = CenterOfMass + new Vector3(0, 0, r * 0.2f),
            };
            AddChild(_vapor);
        }

        _vapor.Visible = true;
        _vaporMat.SetShaderParameter("strength", _vaporShown);
    }

    // ------------------------------------------------------------------ the AI pilot in a fight

    private VehicleBody _pilotTarget;
    private float _pilotRetarget, _pilotMissileWait, _extendLeft;
    private Vector3 _extendDir;

    /// <summary>
    /// Who the AI pilot goes after: what it was ordered to attack, otherwise (with its crew cleared to fight) the nearest
    /// enemy it can see within 4 km. Planes with nothing to shoot with don't go looking.
    /// </summary>
    private VehicleBody PilotTarget(float dt, Vector3 comW)
    {
        if (Order == OrderKind.Attack && OrderTarget != null && IsInstanceValid(OrderTarget) && OrderTarget.Model.Blocks.Count > 0) return OrderTarget;
        bool armed = Guns.Exists(g => g.Alive) || MissilesReady > 0 || BombsLeft > 0;
        if (!AiCrewActive || Roe == Engagement.HoldFire || !armed || !CrewAboardAny) return null;
        _pilotRetarget -= dt;
        bool valid = _pilotTarget != null && IsInstanceValid(_pilotTarget) && _pilotTarget.IsInsideTree() && _pilotTarget.Model.Blocks.Count > 0;
        if (_pilotRetarget > 0f && valid) return _pilotTarget;
        _pilotRetarget = 1.5f;
        VehicleBody best = null;
        float bestD = 4000f;
        if (!TargetBook.Off)
        {
            // Nearest first from the shared picture (see TargetBook): the first one in sight is the one.
            TargetBook.EnemiesNear(Faction, comW, bestD, _found);
            foreach ((float _, TargetGrid<VehicleBody>.Entry e) in _found)
            {
                VehicleBody v = e.Item;
                if (v == this || !IsInstanceValid(v) || v.Model.Blocks.Count == 0) continue;
                if (Roe == Engagement.ReturnFire && v != LastAttacker) continue;
                if (!WorldQuery.LineClear(this, comW, e.Pos.G(), this, v)) continue;
                best = v;
                break;
            }

            return _pilotTarget = best;
        }

        foreach (IGridHost h in GridRegistry.Hosts)
        {
            if (h is not VehicleBody v || v == this || !IsInstanceValid(v) || v.Faction == Faction || v.Model.Blocks.Count == 0) continue;
            if (Roe == Engagement.ReturnFire && v != LastAttacker) continue;
            Vector3 p = v.GlobalTransform * v.CenterOfMass;
            float d = p.DistanceTo(comW);
            if (d >= bestD || !WorldQuery.LineClear(this, comW, p, this, v)) continue;
            bestD = d;
            best = v;
        }

        return _pilotTarget = best;
    }

    /// <summary>
    /// One attack: against aircraft, lead pursuit (guns when lined up, radar missiles in a cone ahead, breaking away when
    /// too close); against anything on the ground, a diving pass from height (guns, rockets and missiles on the way down,
    /// bombs let go when they'd land on it), pulling out, extending away and coming round again.
    /// </summary>
    private Vector3 AttackRun(float dt, Vector3 comW, Vector3 fwd, VehicleBody t)
    {
        Vector3 tp = t.GlobalTransform * t.CenterOfMass;
        bool air = t.IsAir && !t.OnGround;
        Vector3 to = tp - comW;
        float dist = to.Length();
        GunRt gun = Guns.FirstOrDefault(g => g.Alive && g.Info.GunSection >= 0);
        float shell = gun == null ? 800f : gun.Info.BreechDef.Breech.Beam ? 100000f : gun.Stats.MuzzleVelocity;
        Vector3 lead = GunMath.LeadTarget(comW.N(), tp.N(), (t.LinearVelocity - LinearVelocity).N(), shell).G();
        float tof = comW.DistanceTo(lead) / shell;
        lead += Vector3.Up * (0.5f * GunMath.Gravity * tof * tof);
        Vector3 want = (lead - comW).Normalized();

        if (_extendLeft > 0f)
        {
            // Extending after a pass: away and climbing, then round again.
            _extendLeft -= dt;
            return (_extendDir + Vector3.Up * 0.3f).Normalized();
        }

        float agl = HeightAboveGroundM;
        if (!air)
        {
            // Come in high, dive from 1.6 km, pull out 300 m short or 90 m above the ground.
            if (dist > 1600f && agl < 350f) want = (Flat(to).Normalized() + Vector3.Up * 0.3f).Normalized();
            if (dist < 300f || (agl < 90f && want.Y < 0f)) Extend(fwd, 6f);
        }
        else if (dist < 150f && to.Dot(t.LinearVelocity - LinearVelocity) < 0f)
        {
            // About to overshoot or collide: break away and come round.
            Extend(fwd + Flat(to.Cross(Vector3.Up)).Normalized() * 0.6f, 3f);
        }

        if (Roe == Engagement.HoldFire) return want;
        float off = Mathf.RadToDeg(fwd.AngleTo(want));
        if (gun != null && off < 3f && dist < (air ? 1100f : 1500f))
            foreach (GunRt g in Guns)
            {
                if (!g.Alive || g.ReloadLeft > 0f || g.Info.GunSection < 0) continue;
                (Vector3 muzzle, Vector3 dir) = Muzzle(g);
                if (Mathf.RadToDeg(dir.AngleTo((lead - muzzle).Normalized())) < 2.5f) FireGun(g, false, AmmoFor(g));
            }

        _pilotMissileWait -= dt;
        if (_pilotMissileWait <= 0f && MissilesReady > 0 && off < 25f && dist > 500f && dist < (air ? 5000f : 4000f))
            _pilotMissileWait = FireMissile(false, tp, m => air == (m.Stats.Seeker == SeekerKind.Radar)) ? 5f : 1f;

        if (!air && BombsLeft > 0 && dist < 1500f && BombImpact(GetWorld3D().DirectSpaceState) is Vector3 hit && Flat(hit - tp).Length() < 25f)
            DropBomb(false);
        return want;
    }

    private void Extend(Vector3 dir, float seconds)
    {
        Vector3 h = Flat(dir);
        _extendDir = h.LengthSquared() > 1e-4f ? h.Normalized() : Flat(-GlobalBasis.Z).Normalized();
        _extendLeft = seconds;
    }

    /// <summary>
    /// Keeps an AI plane off the ground: looking a few seconds ahead along its flight path, it pulls up if it would come
    /// within 70 m of the ground or sea, and won't point down when already low.
    /// </summary>
    private Vector3 AvoidGround(Vector3 comW, Vector3 aim)
    {
        if (WorldQuery.Ground == null || OnGround) return aim;
        Vector3 v = LinearVelocity;
        float worst = float.MaxValue;
        for (int i = 1; i <= 4; i++)
        {
            Vector3 p = comW + v * (i * 1.2f);
            worst = Mathf.Min(worst, p.Y - Mathf.Max(WorldQuery.Ground.HeightAt(p.X, p.Z), Ocean.Level));
        }

        if (worst < 70f || HeightAboveGroundM < 60f)
        {
            Vector3 h = Flat(-GlobalBasis.Z);
            return (h.Normalized() + Vector3.Up * 1.3f).Normalized();
        }

        if (HeightAboveGroundM < 140f && aim.Y < 0f) aim = new Vector3(aim.X, 0.05f, aim.Z).Normalized();
        return aim;
    }

    private void AnimateAir(float dt)
    {
        UpdateVapor(dt);
        if (_bayDoors.Count > 0)
        {
            // The bay doors snap open for a launch and close behind it.
            bool open = Time.GetTicksMsec() / 1000.0 < _bayOpenUntil;
            _bayOpen = Mathf.MoveToward(_bayOpen, open ? 1f : 0f, dt * 5f);
            foreach ((BlockInstance b, Node3D door) in _bayDoors)
                if (b.Alive && IsInstanceValid(door)) door.Rotation = new Vector3(0, 0, _bayOpen * 1.75f);
        }

        foreach (ThrusterRt t in AirThrusters)
        {
            if (t.Flame != null && IsInstanceValid(t.Flame))
            {
                // A jet's flame grows with its output, flickers, and stretches out long and bright on afterburner.
                float o = t.Alive && CanDrive ? Mathf.Clamp(t.Output, 0, 1) : 0f;
                t.Flame.Visible = o > 0.03f;
                if (t.Flame.Visible)
                {
                    float flicker = 0.95f + 0.1f * GD.Randf();
                    t.BurnerLevel = Mathf.MoveToward(t.BurnerLevel, t.Afterburner ? 1f : 0f, dt * 2.5f);
                    float b = t.BurnerLevel;
                    float len = (0.3f + 0.7f * o) * (1f + 1.8f * b) * flicker;
                    float wide = (0.6f + 0.4f * o) * (1f + 0.25f * b);
                    t.Flame.Scale = new Vector3(wide, wide, len);
                    Exhaust.Drive(t.Flame, o, b);
                    // A variable nozzle's petals open wide for the afterburner.
                    if (t.Petals != null && IsInstanceValid(t.Petals)) t.Petals.Scale = new Vector3(1f + 0.18f * b, 1f + 0.18f * b, 1f);
                }

                // A swivelling nozzle turns with the controls (down to lift the nose, aside to swing it), its flame with it.
                if (t.Jet.VectorDeg > 0 && t.Petals != null && IsInstanceValid(t.Petals))
                {
                    float max = Mathf.DegToRad(t.Jet.VectorDeg);
                    var turn = new Quaternion(t.PitchAxis.Normalized(), _nozzlePitch * max);
                    if (t.Jet.VectorYaw) turn *= new Quaternion(t.YawAxis.Normalized(), -_nozzleYaw * max);
                    t.NozzleTurn = t.NozzleTurn.Slerp(turn, Mathf.Clamp(dt * 6f, 0, 1));
                    Vector3 sc = t.Petals.Scale;
                    t.Petals.Quaternion = t.NozzleTurn;
                    t.Petals.Scale = sc;
                    Vector3 fs = t.Flame.Scale;
                    t.Flame.Position = t.PetalsRest + t.NozzleTurn * (t.FlameRest - t.PetalsRest);
                    t.Flame.Quaternion = t.NozzleTurn;
                    t.Flame.Scale = fs;
                }
            }

            if (t.Spinner == null || !IsInstanceValid(t.Spinner)) continue;
            float rate = t.Alive && CanDrive ? (t.Info.Kind == BlockKind.Rotor ? 22f : 55f) * Mathf.Max(t.Output, 0.25f) : 0f;
            t.Spin = Mathf.Wrap(t.Spin + rate * dt, 0, Mathf.Tau);
            if (UpClose) t.Spinner.Rotation = t.Info.Kind == BlockKind.Rotor ? new Vector3(0, t.Spin, 0) : new Vector3(0, 0, t.Spin);
        }

        foreach (SurfaceRt s in AirSurfaces)
        {
            if (!UpClose) break;
            if (s.Flap == null || !IsInstanceValid(s.Flap)) continue;
            float now = s.Flap.Rotation.X;
            s.Flap.Rotation = new Vector3(Mathf.Lerp(now, s.Deflection, Mathf.Min(1f, dt * 10f)), 0, 0);
        }

        // The bombs hanging on the racks, shown while there's one to drop (only when it's near enough to see them).
        // Looking through every block of the aircraft for its racks, and each bomb's node up by name, every step was
        // a good part of the aircraft's cost in the battle drill.
        if (!UpClose || Analysis.BombRacks.Count == 0) return;
        if (_payloads == null || _payloadsAt != Model.Blocks.Count)
        {
            _payloadsAt = Model.Blocks.Count;
            _payloads = new List<(BlockInstance, Node3D)>();
            foreach (Int3 c in Analysis.BombRacks)
                if (Model.Blocks.TryGetValue(c, out BlockInstance rack) && View.VisualOf(rack)?.GetNodeOrNull<Node3D>("Payload") is { } node)
                    _payloads.Add((rack, node));
        }

        foreach ((BlockInstance rack, Node3D payload) in _payloads)
            if (IsInstanceValid(payload)) payload.Visible = rack.Alive && rack.AmmoUnits >= 1f;
    }

    private List<(BlockInstance, Node3D)> _payloads;
    private int _payloadsAt;

    /// <summary>Puts an aircraft level in the air, keeping its heading (and enough speed to fly, for planes).</summary>
    private void RecoverInAir()
    {
        Vector3 f = -GlobalTransform.Basis.Z;
        f.Y = 0;
        float yaw = f.LengthSquared() > 0.001f ? Mathf.Atan2(-f.X, -f.Z) : 0;
        var basis = new Basis(Vector3.Up, yaw);
        Teleport(new Transform3D(basis, GlobalPosition + Vector3.Up * 2f));
        AngularVelocity = Vector3.Zero;
        LinearVelocity = FlightMode == MobilityMode.Plane
            ? -basis.Z * Mathf.Max(LinearVelocity.Length(), Analysis.Air.StallSpeedMs * 1.4f)
            : Vector3.Zero;
        HoldAltitude = AltitudeM;
    }

    // ---------- Bombs and missiles ----------

    /// <summary>Drops one bomb, from the rack nearest the middle.</summary>
    public bool DropBomb(bool byPlayer)
    {
        if (Combat.Instance == null) return false;
        BlockInstance rack = Model.Instances
            .Where(b => b.Alive && b.Def.Kind == BlockKind.BombRack && b.AmmoUnits >= 1f)
            .OrderBy(b => Mathf.Abs(b.Cell.X)).ThenBy(b => b.Cell.X).FirstOrDefault();
        if (rack == null) return false;
        rack.AmmoUnits = 0;
        Vector3 at = View.BlockWorldPos(rack) + GlobalTransform.Basis.Y * -0.3f;
        Combat.Instance.DropBomb(this, at, LinearVelocity, byPlayer);
        Sfx.At(GetParent<Node3D>(), at, SoundId.Remove, -2f, 0.6f, 8f, delayByDistance: false);
        return true;
    }

    /// <summary>Where a bomb dropped now would land (for the bombsight), or null if none are loaded.</summary>
    public Vector3? BombImpact(PhysicsDirectSpaceState3D space)
    {
        // An AI crew asks several times a second as it lines up: the answer holds for a quarter second. (The player's
        // bombsight is worked out every time.)
        ulong now = Time.GetTicksMsec();
        if (PlayerSeat == null && now - _bombImpactMs < 250) return _bombImpact;
        _bombImpactMs = now;
        return _bombImpact = WorkOutBombImpact(space);
    }

    private PhysicsRayQueryParameters3D _bombQuery, _heightQuery;
    private ulong _bombImpactMs;
    private Vector3? _bombImpact;

    private Vector3? WorkOutBombImpact(PhysicsDirectSpaceState3D space)
    {
        BlockInstance rack = null;
        foreach (Int3 c in Analysis.BombRacks)
            if (Model.Blocks.TryGetValue(c, out BlockInstance b) && b.Alive && b.AmmoUnits >= 1f)
            {
                rack = b;
                break;
            }

        if (rack == null) return null;
        Vector3 p = View.BlockWorldPos(rack), v = LinearVelocity;
        _bombQuery ??= new PhysicsRayQueryParameters3D { CollisionMask = GridRegistry.Layers.All, Exclude = OwnRids() };
        HeightField ground = WorldQuery.Ground;
        const float step = 0.1f;
        for (int i = 0; i < 400; i++)
        {
            float speed = v.Length();
            v += Vector3.Down * GunMath.Gravity * step;
            v *= Mathf.Max(0, 1f - Aero.BombDragK * speed * step);
            Vector3 next = p + v * step;
            // High above the ground and the sea there's nothing to hit: the island's height grid says how high that is,
            // and only the last 60 m (buildings, ships, vehicles, the ground itself) asks the physics engine. Asking it
            // for all of up to 400 steps, for every bomber lining up, was 3% of the big drill.
            bool low = ground == null || next.Y - Mathf.Max(ground.HeightAt(next.X, next.Z), Ocean.Level) < 60f;
            if (low)
            {
                _bombQuery.From = p;
                _bombQuery.To = next;
                Godot.Collections.Dictionary hit = space.IntersectRay(_bombQuery);
                if (hit.Count > 0) return hit["position"].AsVector3();
            }

            if (p.Y > Ocean.Level && next.Y <= Ocean.Level) return p.Lerp(next, (p.Y - Ocean.Level) / (p.Y - next.Y));
            p = next;
        }

        return null;
    }

    private bool MissileReady(MissileInfo m)
    {
        if (!m.Valid) return false;
        if (m.IsVls) return Model.Blocks.TryGetValue(m.Rail, out BlockInstance cell) && cell.Alive && cell.AmmoUnits >= 1f;
        return m.Parts.Count > 0 && Model.Blocks.TryGetValue(m.Rail, out BlockInstance rail) && rail.Alive &&
               m.Parts.All(c => Model.Blocks.TryGetValue(c, out BlockInstance b) && b.Alive);
    }

    /// <summary>Whether any vertical launch cells hold air-defense missiles (its crew then watch the sky further out).</summary>
    public bool HasSams => Analysis.Missiles.Any(m => m.Vls == VlsLoad.Sam);

    /// <summary>
    /// Launches one missile. Its parts leave the vehicle and fly as the missile; supply points build new ones.
    /// With an enemy aircraft near the crosshair, a radar-guided one goes first; otherwise one that flies to the crosshair.
    /// </summary>
    public bool FireMissile(bool byPlayer, Vector3? aim, System.Func<MissileInfo, bool> suits = null)
    {
        if (Combat.Instance == null) return false;
        var ready = Analysis.Missiles.Where(x => MissileReady(x) && (suits == null || suits(x))).ToList();
        // A cruise missile needs a spot to fly to.
        if (!aim.HasValue) ready.RemoveAll(x => x.Stats.Seeker == SeekerKind.Navigation);
        if (ready.Count == 0) return false;
        Vector3 eye = GlobalTransform * CenterOfMass;
        bool airLock = aim.HasValue && RadarLock(eye, (aim.Value - eye).Normalized(), Faction, 25f, 6000f) != null;
        MissileInfo m = ready.Where(x => (x.Stats.Seeker == SeekerKind.Radar) == airLock).OrderBy(x => x.Rail.X).FirstOrDefault() ??
                        ready.OrderBy(x => x.Rail.X).First();
        if (m.IsVls) return FireFromCell(m, byPlayer, aim);

        Transform3D sec = View.SectionGlobal(m.Section);
        Vector3 f = m.Forward.G();
        Vector3 dir = (sec.Basis * f).Normalized();
        Vector3 center = sec * (Conv.CellPos(m.Rail) + f * Conv.CS * (m.Parts.Count + 1) * 0.5f);

        if (_bayDoors.Count > 0) _bayOpenUntil = Time.GetTicksMsec() / 1000.0 + 1.6;
        var visual = new Node3D { Name = "Missile" };
        for (int i = 0; i < m.Parts.Count; i++)
        {
            BlockInstance b = Model.Blocks[m.Parts[i]];
            Node3D part = BlockVisuals.Create(b.Def);
            part.Position = new Vector3(0, 0, -((i + 1) - (m.Parts.Count + 1) * 0.5f) * Conv.CS);
            visual.AddChild(part);
            Model.Remove(b);
            View.RemoveBlock(b);
        }

        VehicleBody target = null;
        if (m.Stats.Seeker == SeekerKind.Radar)
        {
            Vector3 look = aim.HasValue ? (aim.Value - center).Normalized() : dir;
            target = RadarLock(center, look, Faction, 25f, 4000f);
        }

        Combat.Instance.LaunchMissile(this, center, dir, LinearVelocity, m.Stats, byPlayer, visual, target);
        RefreshStats();
        return true;
    }

    /// <summary>
    /// Fires the missile in a vertical launch cell straight up out of the deck, or the next one in a box
    /// launcher out of its canister's mouth, along the raised box.
    /// </summary>
    private bool FireFromCell(MissileInfo m, bool byPlayer, Vector3? aim)
    {
        BlockInstance cell = Model.Blocks[m.Rail];
        Transform3D sec = View.SectionGlobal(m.Section);
        Vector3 up = (sec.Basis * m.Forward.G()).Normalized();
        Vector3 at = sec * Conv.CellPos(m.Rail) + up * 1.6f;
        bool box = cell.Def.LaunchTiltDeg > 0;
        if (box)
        {
            int i = BoxLauncher.Next((int)cell.AmmoUnits);
            up = (sec.Basis * BoxLauncher.AxisOnVehicle(cell.Def, cell.Orientation).G()).Normalized();
            at = sec * BoxLauncher.MouthOnVehicle(cell.Def, m.Rail, cell.Orientation, i).G() + up * 0.8f;
        }
        VehicleBody target = null;
        Vector3? goal = null;
        if (m.Vls == VlsLoad.Strike)
        {
            goal = aim;
            target = EnemyNear(aim.Value, 25f);
        }
        else if (aim.HasValue) target = RadarLock(at, (aim.Value - at).Normalized(), Faction, 30f, 6000f);

        cell.AmmoUnits = box ? Mathf.Floor(cell.AmmoUnits) - 1f : 0f;
        ShowCellHatch(cell, false);
        Combat.Instance.LaunchMissile(this, at, up, LinearVelocity, m.Stats, byPlayer, Combat.VlsMissileVisual(m.Vls), target, goal, vertical: true);
        return true;
    }

    /// <summary>The enemy vehicle nearest a point, within <paramref name="radius"/> of its edge (null if none).</summary>
    private VehicleBody EnemyNear(Vector3 point, float radius)
    {
        var near = new List<IGridHost>();
        WorldQuery.HostsNear(point, radius + 40f, near);
        VehicleBody best = null;
        float bestD = float.MaxValue;
        foreach (IGridHost h in near)
        {
            if (h is not VehicleBody v || v.Faction == Faction || v.Model.Blocks.Count == 0) continue;
            float d = (v.GlobalTransform * v.CenterOfMass).DistanceTo(point) - v.Radius;
            if (d > radius || d >= bestD) continue;
            bestD = d;
            best = v;
        }

        return best;
    }

    /// <summary>
    /// A loaded launch cell shows its closed hatch; an empty one shows the open well. A box launcher shows the
    /// cover on each canister that still holds a missile.
    /// </summary>
    private void ShowCellHatch(BlockInstance cell, bool loaded)
    {
        if (cell.Def.LaunchTiltDeg > 0)
        {
            Node3D v = View.VisualOf(cell);
            for (int i = 0; i < BoxLauncher.Canisters; i++)
                if (v?.GetNodeOrNull<Node3D>($"Cap{i}") is Node3D cap) cap.Visible = i < (int)cell.AmmoUnits;
            return;
        }

        Node3D hatch = View.VisualOf(cell)?.GetNodeOrNull<Node3D>("Payload");
        if (hatch != null) hatch.Visible = loaded;
    }

    /// <summary>The enemy aircraft closest to a line of sight, within a cone.</summary>
    public static VehicleBody RadarLock(Vector3 from, Vector3 look, int faction, float coneDeg, float range)
    {
        VehicleBody best = null;
        float bestAngle = Mathf.DegToRad(coneDeg);
        foreach (IGridHost h in GridRegistry.Hosts)
        {
            if (h is not VehicleBody v || v.Faction == faction || !v.IsAir || v.Model.Blocks.Count == 0 || v.OnGround) continue;
            Vector3 to = v.GlobalTransform * v.CenterOfMass - from;
            // (A stealthy aircraft is only picked up from much closer.)
            if (to.Length() > Stealth.SpotRangeM(range, v.Analysis.Signature)) continue;
            float a = look.AngleTo(to);
            if (a >= bestAngle) continue;
            bestAngle = a;
            best = v;
        }

        return best;
    }

    /// <summary>Where an optically guided missile from this vehicle should fly right now.</summary>
    public Vector3? GuidancePoint(bool byPlayer)
    {
        if (byPlayer) return PlayerSeat != null && PlayerInput.HasAim ? PlayerInput.Aim : null;
        if (_aiVehicleTarget != null && IsInstanceValid(_aiVehicleTarget)) return _aiVehicleTarget.GlobalTransform * _aiVehicleTarget.CenterOfMass;
        return _aiCharacterTarget is { Targetable: true } ch ? ch.AimCenter : null;
    }

    /// <summary>The AI crew fires missiles at what its gunner is shooting at.</summary>
    private void AiMissiles(float dt)
    {
        if (!AiCrewActive || PlayerSeat != null || MissilesReady == 0 || Roe == Engagement.HoldFire) return;
        _missileWait -= dt;
        if (_missileWait > 0) return;
        _missileWait = 7f;
        // Aircraft first (for the air-defense missiles), then whatever the gunners are shooting at.
        VehicleBody air = AaTargetValid() ? _aaTarget : null;
        VehicleBody other = _aiVehicleTarget != null && IsInstanceValid(_aiVehicleTarget) && _aiVehicleTarget.Model.Blocks.Count > 0 ? _aiVehicleTarget : null;
        foreach (VehicleBody target in new[] { air, other })
        {
            if (target == null) continue;
            Vector3 to = target.GlobalTransform * target.CenterOfMass;
            float d = GlobalPosition.DistanceTo(to);
            if (FireMissile(false, to, m => MissileSuits(m, target, d))) return;
        }
    }

    /// <summary>Whether a missile is the right one for a target this far away.</summary>
    private static bool MissileSuits(MissileInfo m, VehicleBody target, float d) => m.Stats.Seeker switch
    {
        SeekerKind.Radar => target.IsAir && !target.OnGround && d < (m.IsVls ? 6000f : 3000f),
        SeekerKind.Navigation => !target.IsAir && d > 400f && d < m.Stats.RangeM * 0.9f,
        // Top attack is for armor on the ground, from far enough off to climb and dive.
        SeekerKind.TopAttack => !target.IsAir && d > 250f && d < 2500f,
        _ => d < 1500f,
    };

    /// <summary>At a supply point: hang new bombs and build new missiles onto empty rails, a part at a time.</summary>
    private bool ResupplyOrdnance(float dt)
    {
        bool changed = false;
        foreach (BlockInstance b in Model.Instances)
        {
            // (A box launcher holds several missiles, loaded one at a time.)
            float full = b.Def.Kind == BlockKind.VlsCell ? Mathf.Max(1, b.Def.AmmoUnits) : 1f;
            if (!b.Alive || b.Def.Kind is not (BlockKind.BombRack or BlockKind.VlsCell) || b.AmmoUnits >= full) continue;
            float was = b.AmmoUnits;
            b.AmmoUnits = Mathf.Min(full, b.AmmoUnits + dt / (b.Def.Kind == BlockKind.VlsCell ? 4f : 3f));
            if (b.Def.Kind == BlockKind.VlsCell && (int)b.AmmoUnits > (int)was) ShowCellHatch(b, true);
            changed = true;
        }

        _rebuildTimer -= dt;
        if (_rebuildTimer > 0) return changed;
        foreach (MissileInfo m in Analysis.Missiles.Where(m => m.Valid))
        {
            Int3? next = m.Parts.Cast<Int3?>().FirstOrDefault(c => !Model.Blocks.ContainsKey(c.Value));
            if (next == null || !TryRebuild(next.Value)) continue;
            _rebuildTimer = 0.4f;
            return true;
        }

        return changed;
    }
}
