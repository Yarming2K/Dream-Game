using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// A drivable vehicle built from a blueprint. Suspension, grip and steering are simulated per wheel with
/// raycasts (so wheels and tracks behave the same whatever the design); turrets traverse toward the aim
/// point and guns elevate with automatic drop compensation.
/// </summary>
public partial class VehicleBody : RigidBody3D, IGridHost
{
    public sealed class WheelRt
    {
        public BlockInstance Block;
        public Node3D Visual;
        public Vector3 Mount;
        public float Radius;
        public float Rest;
        public BlockKind Kind;
        public bool LeftSide;
        public float Offset;
        public float Compression;
        public float Spin;
        public float SteerAngle;
        public bool Contact;
        public Vector3 HitPos;
        public Vector3 HitNormal;

        /// <summary>Landing gear: folds away in flight. Its leg (on the "Strut" node) stays upright while the wheel turns.</summary>
        public bool Retracts;
        public Node3D Strut;
    }

    public sealed class GunRt
    {
        public GunInfo Info;

        /// <summary>Position in the design's gun list (used to find who fires it).</summary>
        public int Index;
        public BlockInstance Breech;
        public GunStats Stats;
        public int Barrels;
        public bool HasBrake;
        public bool Alive = true;
        public float ReloadLeft;
        public float Pitch;
        public float ElevSpeedRad;
        public float AimError;

        /// <summary>How far a big breech reaches forward of its anchor cell (0 for ordinary breeches).</summary>
        public int BreechReach;

        /// <summary>True while its own ship is in the way of its line of fire (it holds fire).</summary>
        public bool Masked;

        /// <summary>Energy weapons: waiting for the capacitors to hold a shot's worth.</summary>
        public bool Charging;

        /// <summary>A mortar's charge for its current target: the muzzle speed it loads (0 = full charge).</summary>
        public float Lob;

        /// <summary>Heavy weapons: waiting for the vehicle to stop and brace.</summary>
        public bool NeedsBrace;

        /// <summary>Rocket launchers: rockets still to go in this salvo, and the time to the next.</summary>
        public int SalvoLeft;
        public float SalvoTimer;
        public bool SalvoByPlayer;

        // Who controls it and whether the player directs it, worked out once per physics step.
        internal int CrewStamp = -1;
        internal SeatRt Controller;
        internal bool Directed;
        public string Label => Info.Label;

        /// <summary>From the breech's anchor to the end of the barrel, in cells.</summary>
        public float MuzzleDistanceCells => BreechReach + Barrels + (HasBrake ? 1 : 0) + 0.5f;
    }

    public sealed class TurretRt
    {
        public int Section;
        public Vector3 PivotLocal;
        public float Angle;
        public float SpeedRad;
        public GunRt Lead;
    }

    public GridModel Model { get; private set; }
    public GridView View { get; private set; }
    public PhysicsBody3D Body => this;
    public KeepRule Keep => Analysis.IsBuilding ? KeepRule.Anchored : KeepRule.DriverSeat;
    public float Radius { get; private set; }

    /// <summary>
    /// Its outline seen from above, in its own frame and in metres: x across, y along its length (the front is at
    /// low y). Unlike <see cref="Radius"/>, which allows for every way its turrets could turn, this is its real size.
    /// </summary>
    public Rect2 Plan => new(new Vector2(Analysis.Min.X - 0.5f, Analysis.Min.Z - 0.5f) * Conv.CS,
        new Vector2(Analysis.Max.X - Analysis.Min.X + 1, Analysis.Max.Z - Analysis.Min.Z + 1) * Conv.CS);

    public Blueprint Blueprint { get; private set; }

    /// <summary>The overlay style picked for this vehicle (Auto: whatever its cockpit comes with), and the one that shows.</summary>
    public OverlayStyle Overlay { get; set; }
    public OverlayStyle OverlayShown => Overlays.Shown(Overlay == OverlayStyle.Auto ? Overlays.CockpitDefault(Blueprint.Blocks.Select(b => b.Id)) : Overlay);
    public VehicleAnalysis Analysis { get; private set; }
    public string DisplayName => Blueprint.Name;
    /// <summary>0 is the player's side; anything else is hostile to it.</summary>
    public int Faction;

    public bool IsPlayers => Faction == 0;

    // What the driver is doing this tick (from the player's input, or held still).
    public float Throttle;
    public float Steer;

    /// <summary>Landing gear comes down below this height above the ground.</summary>
    private const float GearDownM = 8f;

    /// <summary>Seconds for landing gear to fold up or come down.</summary>
    private const float GearSwingS = 1.6f;

    /// <summary>How far the landing gear is down: 1 down and locked, 0 folded away.</summary>
    private float _gear = 1f;

    /// <summary>Landing gear that folds away, and whether it's down now.</summary>
    public bool HasRetractingGear => Analysis.Wheels.Any(w => Analysis.Defs[w.Cell].Retracts);
    public bool GearDown => _gear > 0.5f;
    public bool Braking = true;

    public float PowerKw { get; private set; }
    public float FuelL { get; private set; }
    public float FuelCapacityL { get; private set; }
    public bool DriverAlive { get; private set; } = true;
    public float SpeedKmh { get; private set; }
    public AmmoType SelectedAmmo { get; private set; } = AmmoType.AP;
    public bool CanDrive => DriverAlive && FuelL > 0 && (IsAir
        ? UsablePowerKw > 0 || AirThrusters.Any(t => t.Alive && t.Info.Kind == BlockKind.JetEngine)
        : UsablePowerKw > 0 && (Wheels.Count > 0 || PropsAlive > 0));
    public bool HasLiveEngine => PowerKw > 0;

    public readonly List<WheelRt> Wheels = new();
    public readonly List<GunRt> Guns = new();
    public readonly List<TurretRt> Turrets = new();

    /// <summary>Raised for big moments: "Driver knocked out!", "Engine destroyed", ...</summary>
    public event Action<string> Status;

    private void StatusNow(string text) => Status?.Invoke(text);

    /// <summary>Raised each time a gun fires (camera kick, HUD).</summary>
    public event Action<GunRt> Fired;

    private float _crr;
    private float _governor;

    /// <summary>How many of its wheels are tracks (worked out when first needed; -1 until then, and again when wheels change).</summary>
    private int _trackWheels = -1;
    private float _k;
    private float _c;
    private float _yawInertia;
    private bool _hadEngine = true;
    private readonly RandomNumberGenerator _rng = new();
    private AudioStreamPlayer3D _engineSound;

    // Parking: an AI vehicle sitting still with its brakes on is frozen in place, so it costs the physics
    // engine nothing and needs no suspension rays, until something moves it.
    public bool Parked { get; private set; }
    private float _stillTime;
    private PhysicsRayQueryParameters3D _wheelQuery;
    private readonly List<IGridHost> _nearby = new();

    /// <summary>How often the gunners think and aim, by distance from the camera: every step close up, less often far away.</summary>
    private int _thinkEvery = 1;
    private int _tick;

    /// <summary>Spreads crews' thinking over the steps, so they don't all think on the same one.</summary>
    private readonly int _thinkPhase = _thinkPhases++ % 12;
    private static int _thinkPhases;

    /// <summary>For comparing in benchmarks (--ai-every-step): crews near the camera think every step, as before.</summary>
    public static bool AiEveryStep;
    private float _thinkDt;

    /// <summary>
    /// What a vehicle needs from its design before it can be put together, worked out without touching the engine, so
    /// it can be done on a background thread while the game runs (see <see cref="Prepare"/>).
    /// </summary>
    public sealed class Prepared
    {
        public VehicleAnalysis Analysis;
        public GridModel Model;

        /// <summary>What floats (every vehicle has one: a tank that drives into the sea sinks by it).</summary>
        public FloatModel Float;

        /// <summary>The design's cells (without any that came off): what the ship's holes are measured against.</summary>
        public Dictionary<Int3, BlockDef> DesignCells;

        public List<Int3> Holes;
    }

    /// <summary>
    /// Works out a vehicle's own analysis (from its design's, shared by every copy: <paramref name="design"/>, or
    /// analyzed now), its block model and what floats. Only the game's rules (Core), never the engine: safe to run on a
    /// background thread. For a battleship (150,000 blocks) this was about a third of a second of its arrival in the
    /// big drill (the block model and what floats, in a cloud run), all of it on the game's own thread.
    /// </summary>
    public static Prepared Prepare(Blueprint bp, VehicleAnalysis design = null)
    {
        // Each vehicle has its own compartments (they keep its flood water).
        VehicleAnalysis a = design != null ? design.ForOneVehicle() : VehicleAnalysis.Analyze(bp);
        GridModel model = GridModel.FromAnalysis(a);
        foreach (Int3 c in a.Disconnected)
            if (model.Blocks.TryGetValue(c, out BlockInstance b)) model.Remove(b);
        model.RecomputeBounds();
        var p = new Prepared { Analysis = a, Model = model, Holes = new List<Int3>() };
        // (The design's own cells, shared, unless some came off: copying a battleship's 150,000 took 20 ms.)
        p.DesignCells = a.Disconnected.Count == 0 ? a.Defs : a.Defs.Where(kv => !a.Disconnected.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        p.Float = new FloatModel(Solids(model), a.Compartments);
        foreach ((Int3 cell, BlockDef d) in p.DesignCells)
            if (d.Watertight && !WatertightIn(model, cell)) p.Holes.Add(cell);
        return p;
    }

    public static VehicleBody Create(Blueprint bp, Transform3D where, bool player, VehicleAnalysis analysis = null)
    {
        long t0 = Perf.Now;
        Prepared p = Prepare(bp, analysis);
        double ms = Perf.Ms(Perf.Now - t0);
        VehicleBody v = Create(bp, where, player, p);
        LastCreate.Total += ms;
        LastCreate.Prepare = ms;
        v._made = LastCreate;
        return v;
    }

    /// <param name="lookLater">
    /// Build its look over the next frames (see <see cref="GridView.BuildLookLater"/>): the spawner keeps it out of the
    /// world until <see cref="LookPending"/> is false.
    /// </param>
    public static VehicleBody Create(Blueprint bp, Transform3D where, bool player, Prepared prepared, bool lookLater = false)
    {
        long s0 = Perf.Now;
        VehicleAnalysis a = prepared.Analysis;
        var v = new VehicleBody
        {
            Name = player ? "PlayerVehicle" : "Vehicle", Blueprint = bp, Analysis = a, Faction = player ? 0 : 1, Overlay = Overlays.FromId(bp.Overlay),
        };
        v.Model = prepared.Model;
        v._prepared = prepared;

        var calibers = new Dictionary<Int3, float>();
        foreach (GunInfo g in a.Guns)
        {
            foreach (Int3 c in g.Barrels) calibers[c] = g.Stats.CaliberMm;
            if (g.Brake.HasValue) calibers[g.Brake.Value] = g.Stats.CaliberMm;
        }

        Livery livery = Liveries.For(bp, a.IsNaval);
        // A big machine the game spawns (not yours) builds its detailed look over the next frames: see GridView.SpreadBigBuilds.
        GridView.SpreadBigBuilds = !player;
        GridView.BuildLookLater = lookLater && !player;
        long s2 = Perf.Now;
        v.View = new GridView(v, v.Model, c => calibers.TryGetValue(c, out float cal) ? cal : 76f, shareKey: bp, lod: true,
            livery: livery, waterline: a.Mode == MobilityMode.Ship ? a.Water.WaterlineY : null, // (submarines are one color all over)
            // Tanks get the most mud; aircraft barely any, ships none (the anti-fouling's below the waterline).
            wear: a.IsBuilding ? 0.55f : 0.7f, mud: a.IsNaval ? 0f : a.IsAir ? 0.12f : a.IsBuilding ? 0.3f : 0.8f,
            boxSlopes: !a.IsBuilding);
        GridView.SpreadBigBuilds = false;
        GridView.BuildLookLater = false;
        long s3 = Perf.Now;
        v.Radius = v.View.BoundingRadius();
        v.CollisionLayer = GridRegistry.Layers.Vehicles;
        v.CollisionMask = GridRegistry.Layers.All;
        v.Transform = where;
        v.CanSleep = false;
        // Drag that isn't modeled anywhere else. This replaces the project default (0.1) instead of adding to it,
        // because the default slowed ships and aircraft far below their design speeds. Damping like this pulls
        // in proportion to mass, which on a 50,000 t battleship is more than all its turbines can push. Ships
        // already model their own water drag, so they get almost none. Land vehicles keep what they've always had.
        bool ground = a.Mode == MobilityMode.Ground;
        v.LinearDampMode = DampMode.Replace;
        v.AngularDampMode = DampMode.Replace;
        v.LinearDamp = a.Mode switch { MobilityMode.Ground => 0.12f, MobilityMode.Ship or MobilityMode.Submarine => 0.002f, _ => 0.02f };
        v.AngularDamp = ground ? 0.9f : 0.8f;
        v.CenterOfMassMode = CenterOfMassModeEnum.Custom;

        float cs = Conv.CS;
        float len = (a.Max.Z - a.Min.Z + 1) * cs, wid = (a.Max.X - a.Min.X + 1) * cs;
        v._yawInertia = Mathf.Max(a.MassKg, 100f) * (len * len + wid * wid) / 12f;

        long s4 = Perf.Now;
        v.SetupWheels();
        if (a.IsBuilding)
        {
            // A building is anchored where it stands: nothing moves it.
            v.FreezeMode = FreezeModeEnum.Static;
            v.Freeze = true;
        }

        v.SetupGuns();
        v.SetupMovers();
        v.SetupSeats();
        long s5 = Perf.Now;
        v.SetupNaval();
        v._prepared = null;
        long s6 = Perf.Now;
        v.SetupAir();
        v.RefreshStats();
        v.FuelL = v.FuelCapacityL;
        long s7 = Perf.Now;
        LastCreate = (Perf.Ms(s7 - s0), 0, Perf.Ms(s3 - s2), Perf.Ms(s2 - s0 + s5 - s3 + s7 - s6), Perf.Ms(s6 - s5));
        v._made = LastCreate;
        return v;
    }

    /// <summary>
    /// Where the last <see cref="Create"/> spent its time on the game's thread (ms): <see cref="Prepare"/> (0 when it was
    /// done in the background), the look (meshes, colliders, far model: see GridView's [build] line), the rest of the
    /// setup, and the ship's buoyancy setup. Spawners write it to the log for a slow arrival (see <see cref="LogSlowSpawn"/>).
    /// </summary>
    public static (double Total, double Prepare, double Look, double Setup, double Naval) LastCreate;

    /// <summary>This one's <see cref="LastCreate"/>.</summary>
    private (double Total, double Prepare, double Look, double Setup, double Naval) _made;

    /// <summary>Made with lookLater (not too big for it): to be kept out of the world until <see cref="LookPending"/> is false.</summary>
    public bool Staged => View.Staged;

    /// <summary>Its look is still being built over the frames.</summary>
    public bool LookPending => View.LookPending;

    /// <summary>Handed to <see cref="Create"/>, used by the setup and let go of at its end.</summary>
    private Prepared _prepared;

    /// <summary>
    /// Writes a [spawn] line for an arrival that took over 50 ms: <paramref name="enterMs"/> is joining the world
    /// (AddChild: the physics body and its shapes made, _Ready).
    /// </summary>
    public void LogSlowSpawn(double enterMs)
    {
        var c = _made;
        if (c.Total + enterMs <= 50) return;
        GD.Print($"[spawn] {Blueprint?.Name} ({Model.Blocks.Count} blocks): {c.Total + enterMs:0} ms: analysis and block model {c.Prepare:0}" +
                 $"{(c.Prepare == 0 ? " (made in the background)" : "")}, look {c.Look:0}{(View.Staged ? " (the rest over the frames before)" : "")}, " +
                 $"setup {c.Setup:0}, ship's buoyancy {c.Naval:0}, joining the world {enterMs:0}");
    }

    /// <summary>How high above the ground the body origin should spawn so the wheels just touch down.</summary>
    public static float SpawnHeight(VehicleAnalysis a)
    {
        // A building's foundation sits in the ground with its top level with it, so you walk straight in.
        if (a.IsBuilding) return -(a.Min.Y + 0.5f) * Conv.CS;
        float lowest = (a.Min.Y - 0.5f) * Conv.CS;
        foreach (WheelInfo w in a.Wheels)
            lowest = Mathf.Min(lowest, w.Cell.Y * Conv.CS - w.RadiusM - Mobility.RestLength(w.Kind));
        return -lowest + 0.15f;
    }

    public override void _EnterTree() => GridRegistry.Add(this);

    public override void _Ready()
    {
        // A building holds the ground it stands on: craters stop at its walls.
        if (Analysis.IsBuilding) Terrain.LockUnder(this, Analysis.Min, Analysis.Max);
        _engineSound = Sfx.Loop(this, SoundId.Engine, -14f);
        BlockInstance engine = Model.Instances.FirstOrDefault(b => b.Def.Kind == BlockKind.Engine);
        if (engine != null) _engineSound.Position = Conv.CellPos(engine.Cell);
    }

    /// <summary>Engine note rises with speed and load, and cuts out when the engine can't run.</summary>
    private void UpdateEngineSound()
    {
        if (_engineSound == null) return;
        if (!CanDrive)
        {
            if (_engineSound.Playing) _engineSound.Stop();
            return;
        }

        if (!_engineSound.Playing) _engineSound.Play();
        float load = IsAir ? _soundLoad : Mathf.Max(Mathf.Abs(Throttle), Mathf.Abs(Steer) * 0.6f);
        float rev = IsAir ? _soundLoad : Mathf.Clamp(Mathf.Abs(SpeedKmh / 3.6f) / Mathf.Max(_governor, 1f), 0, 1);
        float pitch = 0.62f + 0.85f * rev + 0.28f * load;
        _engineSound.PitchScale = Mathf.Lerp(_engineSound.PitchScale, pitch, 0.08f);
        float quieter = PlayerSeat != null ? 0f : -5f;
        _engineSound.VolumeDb = Mathf.Lerp(_engineSound.VolumeDb, -15f + 9f * load + 3f * rev + quieter, 0.1f);
    }

    private void SetupWheels()
    {
        float comX = Analysis.CenterOfMass.X;
        foreach (WheelInfo w in Analysis.Wheels)
        {
            if (w.Blocked || !Model.Blocks.TryGetValue(w.Cell, out BlockInstance b)) continue;
            Wheels.Add(new WheelRt
            {
                Block = b, Visual = View.VisualOf(b), Mount = Conv.CellPos(w.Cell), Radius = w.RadiusM,
                Rest = Mobility.RestLength(w.Kind), Kind = w.Kind, LeftSide = w.Cell.X * Conv.CS < comX,
                Offset = Mobility.RestLength(w.Kind), Retracts = b.Def.Retracts, Strut = View.VisualOf(b)?.GetNodeOrNull<Node3D>("Strut"),
            });
        }
    }

    private void SetupGuns()
    {
        for (int i = 0; i < Analysis.Guns.Count; i++)
        {
            GunInfo g = Analysis.Guns[i];
            if (!g.Valid || !Model.Blocks.TryGetValue(g.Breech, out BlockInstance breech)) continue;
            Guns.Add(new GunRt
            {
                Info = g, Breech = breech, Index = i, BreechReach = Footprint.Reach(breech.Def, breech.Orientation, g.Forward),
            });
        }

        foreach (TurretInfo t in Analysis.Turrets)
        {
            Turrets.Add(new TurretRt
            {
                Section = t.Section, PivotLocal = Conv.CellPos(t.Ring), SpeedRad = Mathf.DegToRad(t.TraverseDegPerSec),
            });
        }
    }

    private bool Has(Int3 cell, BlockKind kind) =>
        Model.Blocks.TryGetValue(cell, out BlockInstance b) && b.Alive && b.Def.Kind == kind;

    /// <summary>Recomputes everything that depends on which blocks are left.</summary>
    public void RefreshStats()
    {
        RefreshCommandParts();
        float mass = Mathf.Max(Model.TotalMassKg(), 50f);
        Mass = mass;
        CenterOfMass = Model.CenterOfMass().G();

        // Running totals kept by the grid: a battleship isn't added up block by block after every hit.
        PowerKw = Model.PowerKw;
        FuelCapacityL = Model.FuelL;
        FuelL = Mathf.Min(FuelL, FuelCapacityL);
        bool driverWas = DriverAlive;
        DriverAlive = Model.CountOf(BlockKind.DriverSeat) + Model.CountOf(BlockKind.DroneCore) > 0;
        if (driverWas && !DriverAlive) Status?.Invoke("Driver knocked out!");
        if (_hadEngine && PowerKw <= 0) Status?.Invoke("Engine destroyed");
        _hadEngine = PowerKw > 0;

        CheckPlayerSeat();
        Wheels.RemoveAll(w => !w.Block.Alive || !Model.Blocks.ContainsKey(w.Block.Cell));
        _trackWheels = -1;
        int tracks = Wheels.Count(w => w.Kind == BlockKind.Track);
        float trackFraction = Wheels.Count > 0 ? tracks / (float)Wheels.Count : 0;
        _crr = Mobility.RollingResistance(trackFraction);
        _governor = Mobility.GovernorKmh(trackFraction) / 3.6f;
        if (Wheels.Count > 0)
        {
            float share = mass / Wheels.Count;
            float rest = Wheels.Average(w => w.Rest);
            _k = share * GunMath.Gravity / (0.35f * rest);
            _c = 2f * 0.6f * Mathf.Sqrt(_k * share);
        }

        foreach (GunRt g in Guns)
        {
            g.Alive = Model.Blocks.TryGetValue(g.Info.Breech, out BlockInstance b) && b == g.Breech && b.Alive;
            g.Barrels = 0;
            foreach (Int3 c in g.Info.Barrels)
            {
                if (!Has(c, BlockKind.Barrel)) break;
                g.Barrels++;
            }

            g.HasBrake = g.Barrels == g.Info.Barrels.Count && g.Info.Brake.HasValue && Has(g.Info.Brake.Value, BlockKind.MuzzleBrake);
            int loaders = 0, props = 0;
            foreach (Int3 d in Int3.Directions)
            {
                if (d == g.Info.Forward || !Model.Blocks.TryGetValue(g.Info.Breech + d, out BlockInstance n) || !n.Alive ||
                    n.Section != g.Info.Section) continue;
                if (n.Def.Kind == BlockKind.Loader) loaders++;
                else if (n.Def.Kind == BlockKind.Propellant) props++;
            }

            g.Stats = GunMath.Compute(g.Info.BreechDef.Breech, g.Barrels, g.HasBrake, loaders, props);
            float barrelMass = g.Info.Barrels.Take(g.Barrels).Sum(c => Model.Blocks[c].Def.MassKg) + (g.HasBrake ? 70f : 0f);
            g.ElevSpeedRad = Mathf.DegToRad(Mobility.ElevationDegPerSec(barrelMass));
            if (g.Barrels == 0) g.Alive = false;
        }

        foreach (TurretRt t in Turrets)
        {
            t.Lead = Guns.FirstOrDefault(g => g.Alive && g.Info.Section == t.Section);
            // (From the grid's running totals per section: adding up every block of the ship for each turret, after
            // every hit, was a third of the battleship's 50 ms refresh.)
            float turretMass = Model.SectionMassKg(t.Section);
            foreach (Section sec in Model.Sections)
                if (sec.Parent == t.Section)
                    turretMass += Model.SectionMassKg(sec.Id);
            t.SpeedRad = Mathf.DegToRad(Mobility.TraverseDegPerSec(turretMass));
        }

        RefreshNaval();
        RefreshAir();
        RefreshPower();
        RefreshFittings();
        RefreshStabilizers();
    }

    private static List<Int3> RacksFor(GunRt g, AmmoType type) => type switch
    {
        AmmoType.AP => g.Info.ApRacks,
        AmmoType.HE => g.Info.HeRacks,
        _ => g.Info.FlakRacks,
    };

    public int Rounds(GunRt g, AmmoType type)
    {
        float units = 0;
        foreach (Int3 c in RacksFor(g, type))
            if (Model.Blocks.TryGetValue(c, out BlockInstance b) && b.Alive) units += b.AmmoUnits;
        return (int)(units / g.Stats.ShellUnits);
    }

    private bool TakeRound(GunRt g, AmmoType type)
    {
        int units = g.Stats.ShellUnits;
        foreach (Int3 c in RacksFor(g, type))
        {
            if (!Model.Blocks.TryGetValue(c, out BlockInstance b) || !b.Alive || b.AmmoUnits < units) continue;
            b.AmmoUnits -= units;
            return true;
        }

        return false;
    }

    private static readonly AmmoType[] ShellTypes = { AmmoType.AP, AmmoType.HE, AmmoType.Flak };

    /// <summary>Cycles AP → HE → Flak, skipping any this vehicle carries none of.</summary>
    public void ToggleAmmo()
    {
        int at = System.Array.IndexOf(ShellTypes, SelectedAmmo);
        for (int i = 1; i <= ShellTypes.Length; i++)
        {
            AmmoType next = ShellTypes[(at + i) % ShellTypes.Length];
            if (next == AmmoType.Flak && !Guns.Any(g => g.Info.FlakRacks.Count > 0)) continue;
            SelectedAmmo = next;
            return;
        }
    }

    public bool HasFlak => Guns.Any(g => g.Info.FlakRacks.Count > 0);

    /// <summary>Carries heavy anti-aircraft guns, which fire only flak and only at aircraft.</summary>
    public bool HasHeavyFlak => Guns.Any(g => g.Alive && g.Info.BreechDef.Breech.AntiAir);

    public static float ShellSpeed(GunRt g, AmmoType type) =>
        type == AmmoType.AP ? g.Stats.MuzzleVelocity : g.Lob > 0 ? g.Lob : g.Stats.HeVelocity;

    /// <summary>
    /// Near enough to the camera for its small moving bits (wheels, propellers, flaps, radar antennas) to be drawn, so
    /// worth turning them (set each step). Turning them on every machine in a battle, seen or not, was a call into the
    /// engine per bit per step.
    /// </summary>
    public bool UpClose { get; private set; } = true;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _crewStamp++;
        _tick++;
        float seen = View.LodDistance * GridView.LodScale + Radius;
        UpClose = PlayerSeat != null || GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer) < seen * seen;
        long t0 = Perf.Now;
        OrdersTick();
        SeatRt driver = DriverSeat();
        bool playerDrives = driver != null && driver.Occupant == Occupant.Player;
        if (playerDrives)
        {
            Throttle = PlayerInput.Throttle;
            Steer = PlayerInput.Steer;
            Braking = PlayerInput.Brake;
        }
        else if (driver != null && driver.Occupant == Occupant.Ai && AiDriving)
        {
            AiDrive(dt);
        }
        else
        {
            Throttle = 0;
            Steer = 0;
            Braking = true;
        }

        // Ships hold the telegraph's speed whoever is at the wheel, as long as someone is.
        if (IsNaval) Throttle = driver != null && driver.Occupant != Occupant.Empty ? TelegraphThrottle[Telegraph] : 0f;

        // Far from the camera, with --reduced-tier, it glides along the ground instead (see VehicleReduced).
        if (!ReducedTick(dt, playerDrives))
        {
            UpdatePark(dt, playerDrives);
            Drive(dt);
            DozeTick(dt);
            RutTick(dt);
        }
        long t1 = Perf.Now;
        Perf.Add(Perf.Vehicles, t0);
        if (IsNaval || PropsAlive > 0) NavalDrive(dt);
        WaterTick(dt);
        long t2 = Perf.Now;
        Perf.Add(Perf.Water, t1);
        AirTick(dt, playerDrives);
        GivePushes();
        long t3 = Perf.Now;
        Perf.Add(Perf.Air, t2);

        // Far from the camera the crew thinks and turns its guns less often (in bigger steps), which nobody
        // can see from there; up close it's every step.
        _thinkDt += dt;
        if ((_tick + _thinkPhase) % _thinkEvery == 0 || PlayerSeat != null)
        {
            float tdt = _thinkDt;
            _thinkDt = 0;
            _pickTicks = 0;
            long c0 = Perf.Now;
            CrewTick(tdt);
            long c1 = Perf.Now;
            TorpedoTick(tdt);
            long c2 = Perf.Now;
            AiMissiles(tdt);
            long c3 = Perf.Now;
            Aim(tdt);
            if (Bench.Active) NoteThink(c0, c1, c2, c3, Perf.Now);
            float d = GlobalPosition.DistanceTo(WorldQuery.Viewer);
            // Picking targets and aiming 60 times a second (and up to 180 when the game falls behind and runs three
            // steps a frame) is far more than anyone can see: close up a crew thinks 30 times a second, then 20, then
            // 15 and 10 further out, in bigger steps so turrets turn just as fast. The machine you're in thinks every step.
            _thinkEvery = AiEveryStep ? (d < 500f ? 1 : d < 1500f ? 2 : 4) : d < 150f ? 2 : d < 500f ? 3 : d < 1500f ? 4 : 6;
        }

        if (PlayerInput.Fire) FirePlayerGuns();
        Perf.Add(Perf.Ai, t3);
        if (Bench.Active) AiByDesign[ShortName] = AiByDesign.GetValueOrDefault(ShortName) + (Perf.Now - t3);
        long t4 = Perf.Now;
        PowerTick(dt);
        FireTick(dt);
        InteriorTick(dt);
        FloodViewTick(dt);
        FittingsTick(dt);
        AnimateStabilizers(dt);
        AnimateRadars(dt);
        foreach (GunRt g in Guns)
        {
            if (g.SalvoLeft > 0) SalvoTick(g, dt);
            if (g.ReloadLeft <= 0) continue;
            g.ReloadLeft = Mathf.Max(0, g.ReloadLeft - dt);
            if (g.ReloadLeft <= 0 && g.Alive && PlayerSeat != null && g.Info.GunSection >= 0)
                Sfx.At(GetParent<Node3D>(), View.SectionGlobal(g.Info.Section) * Conv.CellPos(g.Info.Breech), SoundId.Reload,
                    -3f, _rng.RandfRange(0.95f, 1.05f), 6f, delayByDistance: false);
        }

        UpdateEngineSound();
        MoverTick(dt);
        View.SyncColliders();
        MarkerTick();
        Perf.Add(Perf.Upkeep, t4);
    }

    /// <summary>
    /// The AI gunners' time by design, in benchmarks (Perf ticks): the owner's scale runs had the gunners' time jump
    /// fivefold from 100 machines to 150, where the battleships join, so the summary says which designs it goes on.
    /// </summary>
    public static readonly Dictionary<string, long> AiByDesign = new();

    /// <summary>
    /// In benchmarks, each design's slowest single think and where it went (ms): the cloud's battle drill had frames with
    /// the gunners at 45 to 50 ms after their average had come down to 5.
    /// </summary>
    public static readonly Dictionary<string, (double Total, double Pick, double Crew, double Torpedoes, double Missiles, double Aim)> SlowestThink = new();

    /// <summary>Time spent picking a target in this think (Perf ticks).</summary>
    private long _pickTicks;

    private void NoteThink(long c0, long c1, long c2, long c3, long c4)
    {
        double total = Perf.Ms(c4 - c0);
        if (SlowestThink.TryGetValue(ShortName, out var was) && was.Total >= total) return;
        double pick = Perf.Ms(_pickTicks);
        SlowestThink[ShortName] = (total, pick, Perf.Ms(c1 - c0 - _pickTicks), Perf.Ms(c2 - c1), Perf.Ms(c3 - c2), Perf.Ms(c4 - c3));
    }

    /// <summary>For comparing in benchmarks (--old-parking): parking only beyond 120 m of the camera, as before.</summary>
    public static bool OldParking;

    /// <summary>
    /// Freezes an AI ground vehicle that has sat still with its brakes on for a while, and thaws it when it should move.
    /// A frozen vehicle costs the physics engine nothing (and its wheels aren't tested) but still aims and fires. In the
    /// battle drill almost none froze: your side's tanks were all within 120 m of the camera, and any blast nearby woke
    /// them. Now it's 45 m (thawed within 35, so you can still shove one with your own vehicle), and only a blast that
    /// would really move it wakes it (see Combat).
    /// </summary>
    private void UpdatePark(float dt, bool playerDrives)
    {
        if (Analysis.IsBuilding) return;
        bool wantsToMove = playerDrives || Mathf.Abs(Throttle) > 0.01f || Mathf.Abs(Steer) > 0.01f || !Braking;
        bool canPark = !IsNaval && !IsAir && Wheels.Count > 0 && Analysis.Mode == MobilityMode.Ground;
        float thawM = OldParking ? 100f : 35f, parkM = OldParking ? 120f : 45f;
        if (Parked)
        {
            // Thawed when the camera comes near too, so you can shove it with your own vehicle.
            if (wantsToMove || !canPark || GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer) < thawM * thawM) Unpark();
            return;
        }

        if (!canPark || wantsToMove || LinearVelocity.LengthSquared() > 0.01f || AngularVelocity.LengthSquared() > 0.003f ||
            Wheels.Any(w => !w.Contact) || GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer) < parkM * parkM)
        {
            _stillTime = 0;
            return;
        }

        _stillTime += dt;
        if (_stillTime < 1.5f) return;
        Parked = true;
        FreezeMode = FreezeModeEnum.Static;
        Freeze = true;
    }

    /// <summary>
    /// Wakes a parked vehicle for a blast's shove, if the shove would really move it (faster than half a metre a
    /// second): a far-off shell bursting doesn't stir a thirty-tonne tank.
    /// </summary>
    public void Shoved(float impulse)
    {
        LastShoveDv = impulse / Mathf.Max(Mass, 1f);
        ShovedWhileReduced(impulse);
        if (!Parked) return;
        if (OldParking || impulse / Mathf.Max(Mass, 1f) > 0.5f) Unpark();
    }

    /// <summary>Lets a parked vehicle move again (hit by a blast, damaged, given orders).</summary>
    public void Unpark()
    {
        if (Analysis.IsBuilding) return;
        _stillTime = 0;
        if (!Parked) return;
        Parked = false;
        Freeze = false;
    }

    private void Drive(float dt)
    {
        Transform3D xf = GlobalTransform;
        Vector3 up = xf.Basis.Y.Normalized();
        Vector3 fwd = -xf.Basis.Z.Normalized();
        Vector3 comW = xf * CenterOfMass;
        Vector3 vel = LinearVelocity;
        Vector3 ang = AngularVelocity;
        float speed = vel.Dot(fwd);
        SpeedKmh = speed * 3.6f;
        if (Wheels.Count == 0 || Parked) return;

        float mass = Mass;
        float share = mass / Wheels.Count;
        bool canDrive = CanDrive;
        // Aircraft wheels roll free: the propellers do the pulling.
        float throttle = canDrive && !IsAir ? Throttle : 0f;
        float steer = canDrive || IsAir ? Steer : 0f;

        // Engine force: constant power, capped by grip at low speed and by the governor at the top.
        float force = 0;
        if (canDrive && (Mathf.Abs(throttle) > 0.01f || Mathf.Abs(steer) > 0.01f))
        {
            float p = UsablePowerKw * 1000f * Mobility.DrivetrainEfficiency;
            force = Mathf.Min(p / Mathf.Max(Mathf.Abs(speed), 2.5f), mass * GunMath.Gravity * 0.5f);
            float limit = throttle >= 0 ? _governor : _governor * 0.4f;
            if (Mathf.Abs(throttle) > 0.01f && speed * Mathf.Sign(throttle) > limit) force = 0;
            float burn = PowerKw * Mathf.Max(Mathf.Abs(throttle), Mathf.Abs(steer) * 0.5f) * Mobility.FuelPerKwSecond * dt;
            FuelL = Mathf.Max(0, FuelL - burn);
        }

        // A wheel tests the island's height grid directly unless something else (another machine, a ramp, a
        // house) is close enough that its ray could meet it: then it asks the physics engine, which costs far
        // more. Decided wheel by wheel, so tanks parked side by side in a column still use the cheap test.
        bool grid = WorldQuery.Ground != null;
        if (grid) GatherNear();
        PhysicsDirectSpaceState3D space = null;
        if (_wheelQuery == null)
            _wheelQuery = new PhysicsRayQueryParameters3D
            {
                CollisionMask = GridRegistry.Layers.All, Exclude = OwnRids(),
            };
        int contacts = 0, leftTracks = 0, rightTracks = 0, trackContacts = 0;
        foreach (WheelRt w in Wheels)
        {
            Vector3 mount = xf * w.Mount;
            Vector3 end = mount - up * (w.Rest + w.Radius);
            _rayWhy = null;
            if (grid && !RayMayHitSomething(mount, end))
            {
                w.Contact = WorldQuery.Ground.Raycast(mount.N(), end.N(), out float gd, out System.Numerics.Vector3 gn);
                if (w.Contact)
                {
                    w.HitPos = mount + (end - mount).Normalized() * gd;
                    w.HitNormal = gn.G();
                }
            }
            else
            {
                space ??= GetWorld3D().DirectSpaceState;
                _wheelQuery.From = mount;
                _wheelQuery.To = end;
                w.Contact = Rays.Cast(space, _wheelQuery, _rayWhy ?? "wheels off the island's grid", out Rays.Hit hit);
                if (w.Contact)
                {
                    w.HitPos = hit.Position;
                    w.HitNormal = hit.Normal;
                }
            }

            if (w.Contact)
            {
                float dist = mount.DistanceTo(w.HitPos);
                w.Offset = Mathf.Clamp(dist - w.Radius, 0, w.Rest);
                w.Compression = w.Rest - w.Offset;
                contacts++;
                if (w.Kind == BlockKind.Track)
                {
                    trackContacts++;
                    if (w.LeftSide) leftTracks++;
                    else rightTracks++;
                }
            }
            else
            {
                w.Offset = w.Rest;
                w.Compression = 0;
            }
        }

        bool coasting = !IsAir && Mathf.Abs(throttle) < 0.01f && (trackContacts == 0 || Mathf.Abs(steer) < 0.01f);
        // Every wheel's push added up here and handed to the physics engine once, as one force and one twist about the
        // centre of mass (the same thing as each wheel's push on its own, but two calls instead of two per wheel: a
        // tank has a dozen wheels or more, and calls into the engine are what the game's physics code spends most on).
        Vector3 sumF = Vector3.Zero, sumT = Vector3.Zero;
        foreach (WheelRt w in Wheels)
        {
            if (w.Kind == BlockKind.SteerWheel)
            {
                float max = Mathf.DegToRad(Mobility.SteerAngleDeg) * (1f - 0.55f * Mathf.Clamp(Mathf.Abs(speed) / 25f, 0, 1));
                w.SteerAngle = -steer * max;
            }

            if (!w.Contact) continue;
            Vector3 p = w.HitPos;
            Vector3 n = w.HitNormal;
            Vector3 vp = vel + ang.Cross(p - comW);

            float fs = _k * w.Compression - _c * vp.Dot(up);
            fs = Mathf.Clamp(fs, 0, share * GunMath.Gravity * 6f);
            Vector3 lift = up * fs;
            sumF += lift;
            sumT += (p - comW).Cross(lift);

            Vector3 wf = w.Kind == BlockKind.SteerWheel ? fwd.Rotated(up, w.SteerAngle) : fwd;
            wf = (wf - n * wf.Dot(n)).Normalized();
            Vector3 wr = wf.Cross(n).Normalized();
            float vLong = vp.Dot(wf);
            float vLat = vp.Dot(wr);
            float grip = Mobility.Grip(w.Kind) * fs;

            float latLimit = grip * (w.Kind == BlockKind.Track && Mathf.Abs(steer) > 0.1f ? 0.45f : 1f);
            float fLat = Mathf.Clamp(-vLat * share / dt * 0.35f, -latLimit, latLimit);

            float fLong;
            if (w.Kind == BlockKind.Track)
            {
                float cmd = Mathf.Clamp(throttle + (w.LeftSide ? steer : -steer), -1f, 1f);
                int side = w.LeftSide ? leftTracks : rightTracks;
                fLong = force * 0.5f * cmd / Mathf.Max(side, 1);
            }
            else
            {
                fLong = force * throttle / Mathf.Max(contacts - trackContacts, 1);
            }

            if (Braking || coasting)
            {
                float bf = Braking ? 0.9f : 0.25f;
                fLong += Mathf.Clamp(-vLong * share / dt * 0.5f, -grip * bf, grip * bf);
            }

            if (Mathf.Abs(vLong) > 0.05f)
                fLong -= Mathf.Sign(vLong) * Mathf.Min(_crr * fs, Mathf.Abs(vLong) * share / dt * 0.5f);

            float total = Mathf.Sqrt(fLong * fLong + fLat * fLat);
            if (total > grip && total > 0)
            {
                fLong *= grip / total;
                fLat *= grip / total;
            }

            Vector3 tread = wf * fLong + wr * fLat;
            sumF += tread;
            sumT += (p - comW).Cross(tread);
            if (w.Kind != BlockKind.Track) w.Spin += vLong / w.Radius * dt;
        }

        // Tracks skid-steer; a little assist keeps turning predictable.
        if (trackContacts > 0 && canDrive && Mathf.Abs(steer) > 0.01f)
        {
            float yawRate = ang.Dot(up);
            float target = -steer * 0.9f * (1f - 0.5f * Mathf.Clamp(Mathf.Abs(speed) / 15f, 0, 1));
            float torque = Mathf.Clamp((target - yawRate) * _yawInertia * 3f, -_yawInertia * 2f, _yawInertia * 2f);
            if (_trackWheels < 0) _trackWheels = Wheels.Count(w => w.Kind == BlockKind.Track);
            sumT += up * torque * (trackContacts / (float)Mathf.Max(_trackWheels, 1));
        }

        if (!IsAir) sumF += -vel * vel.Length() * 0.5f * Mobility.AirDensity * Analysis.DragArea;
        // Everything above in one push and one twist (the steering assist and air drag were two more calls into the
        // engine per machine per step; the cloud profile of the big drill had those calls at 2.5% of all its time).
        Push(sumF);
        Twist(sumT);

        // Landing gear folds up once the aircraft is well off the ground, and comes down again for landing.
        bool gearDown = !IsAir || OnGround || HeightAboveGroundM < GearDownM;
        _gear = Mathf.MoveToward(_gear, gearDown ? 1f : 0f, dt / GearSwingS);
        // Too far off for its wheels to be drawn, they aren't turned and sprung (they catch up when it comes near).
        // Near, they're turned and sprung once a frame, not every physics step (see PoseAllWheels).
        if (!UpClose || _wheelsQueued) return;
        _wheelsQueued = true;
        WheelsToPose.Add(this);
    }

    /// <summary>
    /// Machines whose wheels have moved since they were last drawn. Turning a wheel's look every physics step was up to
    /// three times a frame for every machine near the camera: the cloud profile of the battle drill had it at 1.6% of
    /// all the time sampled.
    /// </summary>
    private static readonly List<VehicleBody> WheelsToPose = new();

    private bool _wheelsQueued;

    /// <summary>Turns and springs the wheels' looks of every machine whose wheels moved (once a frame, before drawing).</summary>
    public static void PoseAllWheels()
    {
        foreach (VehicleBody v in WheelsToPose)
        {
            v._wheelsQueued = false;
            if (IsInstanceValid(v)) v.PoseWheels();
        }

        WheelsToPose.Clear();
    }

    private void PoseWheels()
    {
        foreach (WheelRt w in Wheels)
        {
            if (w.Visual == null || !IsInstanceValid(w.Visual)) continue;
            Basis b = new Basis(Vector3.Up, w.SteerAngle) * new Basis(Vector3.Right, -w.Spin);
            if (!w.Retracts)
            {
                w.Visual.Transform = new Transform3D(b, w.Mount - Vector3.Up * w.Offset);
                continue;
            }

            // Swings back and up into its bay in the cell above, shrinking out of sight.
            w.Visual.Visible = _gear > 0.02f;
            if (!w.Visual.Visible) continue;
            float g = _gear * _gear * (3f - 2f * _gear);
            Basis fold = new Basis(Vector3.Right, (1f - g) * 1.3f) * Basis.FromScale(Vector3.One * Mathf.Lerp(0.25f, 1f, g));
            w.Visual.Transform = new Transform3D(fold * b, w.Mount - Vector3.Up * (w.Offset * g) + Vector3.Up * ((1f - g) * Conv.CS * 0.5f));
            if (w.Strut != null && IsInstanceValid(w.Strut))
            {
                // The leg reaches from the axle to the top of the cell, however far the suspension has stretched.
                float stretch = (w.Offset * g + Conv.CS * 0.5f) / (Conv.CS * 0.5f);
                w.Strut.Transform = new Transform3D(new Basis(Vector3.Right, w.Spin) * Basis.FromScale(new Vector3(1, stretch, 1)), Vector3.Zero);
            }
        }
    }

    /// <summary>
    /// The pushes and twists the tracks, water, propellers and wings make in a physics step, added up and given to the
    /// physics engine in one call each at its end (as the engine adds them up itself, it moves the same). Each call into
    /// the engine wakes the body and costs more than all the sums: the cloud profile of the battle drill with battleships
    /// had a ship's water and hull drag calls alone at 1.7% of all the time sampled.
    /// </summary>
    private Vector3 _pushSum, _twistSum;

    private void Push(Vector3 force) => _pushSum += force;
    private void Twist(Vector3 torque) => _twistSum += torque;

    private void GivePushes()
    {
        if (_pushSum != Vector3.Zero) ApplyCentralForce(_pushSum);
        if (_twistSum != Vector3.Zero) ApplyTorque(_twistSum);
        _pushSum = _twistSum = Vector3.Zero;
    }

    /// <summary>True when nothing but the bare ground is near enough for the wheels to touch.</summary>
    private readonly List<(Transform3D toLocal, Aabb box)> _nearHosts = new();
    private readonly List<Aabb> _nearProps = new();

    /// <summary>The other machines and scenery near enough that a wheel's ray might meet them (usually none).</summary>
    private void GatherNear()
    {
        _nearHosts.Clear();
        _nearProps.Clear();
        Vector3 c = GlobalPosition;
        float r = Radius + 3f;
        _nearby.Clear();
        WorldQuery.HostsNear(c, r, _nearby);
        foreach (IGridHost h in _nearby)
        {
            if (h == this || h.Body == null || !IsInstanceValid(h.Body) || h.Model.Sections.Count == 0) continue;
            // Its hull's box in its own frame, half a metre larger all round (turrets and guns sit above the hull,
            // well clear of the ground where wheel rays are). (A metre, before: in the big drill's ranks, with tanks
            // 7 m apart, that sent most wheels to the physics engine, 12,000 rays a second in a cloud run.)
            Section hull = h.Model.Sections[0];
            Vector3 lo = hull.Min.G() * Conv.CS - Vector3.One * (Conv.CS * 0.5f + 0.5f);
            Vector3 hi = hull.Max.G() * Conv.CS + Vector3.One * (Conv.CS * 0.5f + 0.5f);
            _nearHosts.Add((h.Body.GlobalTransform.AffineInverse(), new Aabb(lo, hi - lo)));
        }

        WorldQuery.PropsNear(new Aabb(c - Vector3.One * r, Vector3.One * r * 2f), _nearProps);
    }

    private bool RayMayHitSomething(Vector3 from, Vector3 to) => _rayWhy != null || (_rayWhy = WhyRayMayHit(from, to)) != null;

    /// <summary>What a wheel's ray might meet besides the ground (null: nothing), for counting which it is.</summary>
    private string WhyRayMayHit(Vector3 from, Vector3 to)
    {
        foreach ((Transform3D toLocal, Aabb box) in _nearHosts)
        {
            Vector3 a = toLocal * from, b = toLocal * to;
            if (new Aabb(a, Vector3.Zero).Expand(b).Intersects(box)) return "wheels near a machine";
        }

        if (_nearProps.Count == 0) return null;
        var seg = new Aabb(from, Vector3.Zero).Expand(to).Grow(0.3f);
        foreach (Aabb p in _nearProps)
            if (p.Intersects(seg)) return "wheels near scenery";
        return null;
    }

    private string _rayWhy;

    private static float Wrap(float a)
    {
        while (a > Mathf.Pi) a -= Mathf.Tau;
        while (a < -Mathf.Pi) a += Mathf.Tau;
        return a;
    }

    /// <summary>
    /// Turns turrets and elevates guns toward whatever the person controlling each one is aiming at
    /// (the player's crosshair or the AI gunner's target), with automatic drop compensation.
    /// </summary>
    private void Aim(float dt)
    {
        Transform3D hull = View.SectionGlobal(0);
        Transform3D toHull = hull.AffineInverse();
        foreach (TurretRt t in Turrets)
        {
            if (t.Lead == null || Model.Sections[t.Section].Cells.Count == 0) continue;
            if (!AimFor(t.Lead, out Vector3 aimWorld)) continue;
            Vector3 rel = toHull * aimWorld - t.PivotLocal;
            rel.Y = 0;
            if (rel.LengthSquared() < 0.01f) continue;
            Vector3 f0 = t.Lead.Info.Forward.G();
            float desired = Mathf.Atan2(Vector3.Up.Dot(f0.Cross(rel)), f0.Dot(rel));
            float delta = Wrap(desired - t.Angle);
            float step = t.SpeedRad * dt;
            t.Angle = Wrap(t.Angle + Mathf.Clamp(delta, -step, step));
            View.SetAngle(t.Section, t.Angle);
        }

        foreach (GunRt g in Guns)
        {
            if (!g.Alive || g.Info.GunSection < 0 || !AimFor(g, out Vector3 aim)) continue;
            Transform3D parent = View.SectionGlobal(g.Info.Section);
            Vector3 pivot = parent * Conv.CellPos(g.Info.Breech);
            Vector3 to = aim - pivot;
            var flat = new Vector3(to.X, 0, to.Z);
            float dist = flat.Length();
            bool high = g.Info.BreechDef.Breech.HighArc;
            // Mortar crews load fewer propellant bags for near targets, so the bomb still plunges onto them.
            g.Lob = 0;
            float v = ShellSpeed(g, AmmoFor(g));
            if (high) v = g.Lob = GunMath.LobSpeed(v, dist, to.Y);
            float elev;
            if (!(high ? GunMath.SolveElevationHigh(v, dist, to.Y, out elev) : GunMath.SolveElevation(v, dist, to.Y, out elev))) elev = Mathf.Pi / 4f;
            Vector3 dirW = dist > 0.01f ? flat / dist * Mathf.Cos(elev) + Vector3.Up * Mathf.Sin(elev) : Vector3.Up;
            Vector3 dirL = parent.Basis.Inverse() * dirW;
            Vector3 f0 = g.Info.Forward.G();
            Vector3 axis = g.Info.Right.G();
            float desired = Mathf.Atan2(axis.Dot(f0.Cross(dirL)), f0.Dot(dirL));
            desired = Mathf.Clamp(desired, Mathf.DegToRad(g.Info.BreechDef.Breech.MinElevationDeg), Mathf.DegToRad(g.Info.BreechDef.Breech.MaxElevationDeg));
            float step = g.ElevSpeedRad * dt;
            g.Pitch += Mathf.Clamp(desired - g.Pitch, -step, step);
            View.SetAngle(g.Info.GunSection, g.Pitch);

            Vector3 actual = (View.SectionGlobal(g.Info.GunSection).Basis * f0).Normalized();
            g.AimError = Mathf.RadToDeg(actual.AngleTo(dirW));
        }
    }

    /// <summary>World position and direction of a gun's muzzle right now.</summary>
    public (Vector3 pos, Vector3 dir) Muzzle(GunRt g)
    {
        Transform3D gs = View.SectionGlobal(g.Info.GunSection);
        Vector3 f = g.Info.Forward.G();
        Vector3 pos = gs * (Conv.CellPos(g.Info.Breech) + f * Conv.CS * g.MuzzleDistanceCells);
        return (pos, (gs.Basis * f).Normalized());
    }

    /// <summary>Fires every gun the player is directing that's loaded and has ammo.</summary>
    public int FirePlayerGuns()
    {
        int fired = 0;
        foreach (GunRt g in Guns)
        {
            if (!PlayerDirects(g)) continue;
            // Crew following the player's aim hold fire until their own gun has come round onto it.
            if (ControllerOf(g)?.Occupant == Occupant.Ai && g.AimError > 2.5f) continue;
            if (FireGun(g, true)) fired++;
        }

        return fired;
    }

    /// <summary>
    /// Whether a shot along <paramref name="dir"/> would clear the vehicle's own hull, turrets and
    /// superstructure. Guns that can't bear hold fire instead of shooting their own ship.
    /// </summary>
    private bool LineOfFireClear(Vector3 muzzle, Vector3 dir) =>
        float.IsPositiveInfinity(WorldQuery.FirstBlockOf(this, muzzle + dir * 0.3f, dir, Radius * 2f + 20f));

    /// <summary>
    /// Fires one gun if it's loaded and has ammo (and, for railguns and lasers, the charge). A rocket launcher
    /// starts its salvo; a gatling fires its burst.
    /// </summary>
    public bool FireGun(GunRt g, bool byPlayer, AmmoType? ammo = null)
    {
        if (Combat.Instance == null || !g.Alive || g.ReloadLeft > 0 || g.Info.GunSection < 0 || g.SalvoLeft > 0) return false;
        if (!MountAllows(g)) return false;
        BreechSpec spec = g.Info.BreechDef.Breech;
        if (spec.Beam) return FireBeam(g, byPlayer);

        // Railguns only fire slugs (AP), rocket launchers only high explosive, heavy flak only flak.
        AmmoType type = spec.Rail ? AmmoType.AP : spec.Rocket ? AmmoType.HE : spec.AntiAir ? AmmoType.Flak : ammo ?? SelectedAmmo;
        if (!spec.Rail && !spec.Rocket && !spec.AntiAir && Rounds(g, type) == 0) type = ShellTypes.FirstOrDefault(t => Rounds(g, t) > 0, type);
        if (Rounds(g, type) == 0) return false;

        (Vector3 muzzle, Vector3 dir) = Muzzle(g);
        g.Masked = !LineOfFireClear(muzzle, dir);
        if (g.Masked) return false;
        g.Charging = !Electric.TryDraw(g.Stats.ChargeMJ);
        if (g.Charging || !TakeRound(g, type)) return false;

        LaunchRound(g, byPlayer, type, muzzle, dir);
        if (spec.Rocket && g.Stats.Burst > 1)
        {
            g.SalvoLeft = g.Stats.Burst - 1;
            g.SalvoTimer = GunMath.RippleS;
            g.SalvoByPlayer = byPlayer;
        }

        g.ReloadLeft = ReloadFor(g);
        Fired?.Invoke(g);
        _lastFiredAt = Time.GetTicksMsec() / 1000.0;
        return true;
    }

    /// <summary>Sends one round (or a gatling's burst) out of the muzzle, with its recoil and flash.</summary>
    private void LaunchRound(GunRt g, bool byPlayer, AmmoType type, Vector3 muzzle, Vector3 dir)
    {
        BreechSpec spec = g.Info.BreechDef.Breech;
        float speed = ShellSpeed(g, type);
        // Flak is fused to burst at the range of whatever the gun is aimed at; rockets are fused for the ground.
        float fuse = type == AmmoType.Flak && AimFor(g, out Vector3 aimAt) ? Mathf.Clamp(muzzle.DistanceTo(aimAt), 40f, 8000f) : 0f;
        Vector3 side = dir.Cross(Mathf.Abs(dir.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized();
        int rounds = spec.Rocket ? 1 : g.Stats.Burst;
        for (int i = 0; i < rounds; i++)
        {
            // A gatling's burst spreads out a little more than a single shot, into a cloud a missile flies into.
            float spreadDeg = (g.Stats.SpreadDeg + (rounds > 1 ? 0.35f : 0f)) * SpreadFor(g);
            float spread = Mathf.DegToRad(spreadDeg) * Mathf.Sqrt(_rng.Randf());
            Vector3 d = dir.Rotated(side, spread).Rotated(dir, _rng.RandfRange(0, Mathf.Tau)).Normalized();
            Combat.Instance.Fire(this, muzzle + d * (i * 0.6f), d * speed + Velocity, type, g.Stats, spec, byPlayer, fuseM: fuse,
                tracer: rounds == 1 || i % 2 == 0);
        }

        Vector3 breech = View.SectionGlobal(g.Info.GunSection) * Conv.CellPos(g.Info.Breech);
        if (g.Stats.RecoilImpulse > 0) ApplyImpulse(-dir * g.Stats.RecoilImpulse, breech - GlobalPosition);
        Node3D world = GetParent<Node3D>();
        if (spec.Rail) Effects.RailFlash(world, muzzle, dir);
        else if (spec.Rocket) Effects.Backblast(world, breech, dir);
        else Effects.MuzzleFlash(world, muzzle, dir, rounds > 1 ? g.Stats.CaliberMm * 1.4f : g.Stats.CaliberMm, g.HasBrake);
    }

    /// <summary>The rest of a rocket salvo, one rocket every <see cref="GunMath.RippleS"/>.</summary>
    private void SalvoTick(GunRt g, float dt)
    {
        g.SalvoTimer -= dt;
        if (g.SalvoTimer > 0) return;
        g.SalvoTimer += GunMath.RippleS;
        if (!g.Alive || g.Info.GunSection < 0 || !TakeRound(g, AmmoType.HE))
        {
            g.SalvoLeft = 0;
            return;
        }

        (Vector3 muzzle, Vector3 dir) = Muzzle(g);
        LaunchRound(g, g.SalvoByPlayer, AmmoType.HE, muzzle, dir);
        g.SalvoLeft--;
    }

    public bool IsUpsideDownOrStuck => GlobalTransform.Basis.Y.Normalized().Dot(Vector3.Up) < 0.5f;

    /// <summary>Puts the vehicle back on its wheels where it is ("forgiving" recovery).</summary>
    public void Recover()
    {
        if (Analysis.IsBuilding) return;
        if (IsAir && !OnGround && HeightAboveGroundM > 3f)
        {
            RecoverInAir();
            return;
        }

        if (IsNaval && Submerged > 0.05f)
        {
            RecoverAfloat();
            return;
        }

        Vector3 f = -GlobalTransform.Basis.Z;
        f.Y = 0;
        float yaw = f.LengthSquared() > 0.001f ? Mathf.Atan2(-f.X, -f.Z) : 0;
        Unpark();
        Teleport(new Transform3D(new Basis(Vector3.Up, yaw), GlobalPosition + Vector3.Up * 2.5f));
        LinearVelocity = Vector3.Zero;
        AngularVelocity = Vector3.Zero;
    }

    public Vector3 VelocityAt(Vector3 worldPoint) =>
        Reduced ? _kinVel : LinearVelocity + AngularVelocity.Cross(worldPoint - GlobalTransform * CenterOfMass);

    public void OnBlocksRemoved()
    {
        _lastHitAt = Time.GetTicksMsec() / 1000.0;
        Unpark();
        if (Model.Blocks.Count == 0)
        {
            ReportDamage();
            Vanish();
            return;
        }

        RefreshStats();
        ReportDamage();
    }

    public void Vanish()
    {
        GridRegistry.Remove(this);
        if (IsInstanceValid(this)) QueueFree();
    }
}
