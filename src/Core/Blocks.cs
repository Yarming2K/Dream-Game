using System;
using System.Collections.Generic;
using System.Linq;

namespace DreamGame.Core;

public enum BlockKind
{
    Armor,
    Frame,
    Engine,
    FuelTank,
    Wheel,
    SteerWheel,
    Track,
    DriverSeat,
    GunnerSeat,
    CommanderSeat,
    Breech,
    Barrel,
    MuzzleBrake,
    Loader,
    Propellant,
    AmmoRack,
    AmmoFeed,
    TurretRing,
    ShipPropeller,
    Rudder,
    BallastValve,
    BilgePump,
    LeadBallast,
    TorpedoTube,
    Wing,
    ControlSurface,
    AirPropeller,
    JetEngine,

    // Jets built from parts (see JetDesign), in a line through a Jet Core.
    JetIntake,
    JetFan,
    JetCompressor,
    JetCore,
    JetTurbine,
    JetAfterburner,
    JetNozzle,
    Rotor,
    LiftFan,
    GasCell,
    BombRack,
    MissileRail,
    MissileSeeker,
    MissileWarhead,
    MissileMotor,
    MissileFins,
    DroneCore,

    /// <summary>Cosmetic parts (hatches, lights, stowage, railings): a little mass, no other effect.</summary>
    Detail,

    /// <summary>Screens and radios: from a vehicle or post with one, the tactical map commands your other units.</summary>
    CommandConsole,

    /// <summary>A search radar: everything aboard sees further.</summary>
    Radar,

    /// <summary>Makes electricity for energy weapons, burning fuel while it charges.</summary>
    Generator,

    /// <summary>Makes a great deal of electricity with no fuel. Goes up like a bomb if it's destroyed.</summary>
    Reactor,

    /// <summary>Stores charge for energy weapons.</summary>
    Capacitor,

    /// <summary>A vertical launch cell: one missile inside, fired straight up out of the deck.</summary>
    VlsCell,

    /// <summary>A sliding door, two cells wide and four high: it opens for people and shuts behind them.</summary>
    Door,

    /// <summary>A flight of steps up one cell: walkable.</summary>
    Stairs,

    /// <summary>A light fitting: lights up the space around it.</summary>
    Lamp,

    /// <summary>Anchors a design to the ground: a design with one on its bottom row is a building.</summary>
    Foundation,

    /// <summary>Somewhere to rest: heals you, and you come back here if you fall.</summary>
    Bunk,

    /// <summary>Heals people standing near it.</summary>
    FirstAid,

    /// <summary>Restocks people's rifles and rockets.</summary>
    Locker,

    /// <summary>A repair bay: your vehicles parked near it are mended.</summary>
    Workbench,

    /// <summary>A supply point: your vehicles parked near it are rearmed and refuelled.</summary>
    SupplyCrate,

    /// <summary>An outrigger that braces a stopped land vehicle against the ground, so it can fire heavy weapons.</summary>
    Stabilizer,

    /// <summary>A bulldozer blade: driving forward, it cuts the ground and pushes the earth ahead.</summary>
    DozerBlade,

    /// <summary>A smooth fairing shaped for the air: nose cones and bubble canopies. Light, and it cuts drag at the end of a fuselage.</summary>
    Fairing,

    /// <summary>Field fortification and fittings: sandbags, barrier baskets, wire, nets, posts, fences and armored cupolas.</summary>
    Fieldwork,

    /// <summary>A ship's fittings: funnels, masts, boats, life rafts, anchors, bollards and windlasses.</summary>
    ShipFitting,

    /// <summary>A catapult's track, flush in a flight deck: a row of them in a runway zone's floor throws aircraft off it.</summary>
    Catapult,

    /// <summary>An arresting cable across a flight deck: a row of them across a runway zone's floor catches aircraft landing.</summary>
    ArrestingWire,

    // Moving parts (see MotionSpec): everything built on the moving face moves with it as one stiff section.

    /// <summary>Swings what's built on its top face round the pin through its middle.</summary>
    Hinge,

    /// <summary>Pushes what's built on its top face straight out, in telescoping stages.</summary>
    Piston,

    /// <summary>A guide column with a carriage that climbs it: what's built on the carriage's face rides up and down. Rows stack.</summary>
    LiftRail,

    /// <summary>Turns what's built on its top round.</summary>
    Turntable,

    /// <summary>A cable drum: pays cable out to a cargo hook, over a pulley head if there's one on the same section.</summary>
    Winch,

    /// <summary>A sheave the winch's cable runs over and drops from: the tip of a crane's boom.</summary>
    Pulley,

    /// <summary>The cable's end: lowered onto something loose, it picks it up.</summary>
    CargoHook,
}

/// <summary>What a vertical launch cell holds.</summary>
public enum VlsLoad
{
    None,

    /// <summary>A cruise missile that flies itself to a spot on the ground and hits it with a huge warhead.</summary>
    Strike,

    /// <summary>An anti-aircraft missile that locks on to an enemy aircraft and chases it.</summary>
    Sam,
}

public enum BlockShape
{
    Cube,

    /// <summary>
    /// Half a cube cut diagonally. Unrotated, the solid part is where local y &lt;= z, so the sloped
    /// face points forward and up: the shape of a tank's front plate.
    /// </summary>
    Wedge,

    /// <summary>The lower half of a slope half as steep as <see cref="Wedge"/> (it takes two blocks, this and <see cref="ShallowHigh"/>).</summary>
    ShallowLow,

    /// <summary>The upper half of a shallow slope.</summary>
    ShallowHigh,

    /// <summary>Where a front slope and a side slope meet round the outside of a corner.</summary>
    Corner,

    /// <summary>Where two slopes meet round the inside of a corner.</summary>
    InnerCorner,

    /// <summary>A quarter round: the front top edge rounded off.</summary>
    Round,

    /// <summary>The bottom half of a cube.</summary>
    Half,

    /// <summary>A quarter-cell plate against the back face.</summary>
    Plate,

    /// <summary>An eight-sided section running front to back.</summary>
    Octagon,

    /// <summary>An open steel lattice girder running front to back: four chords, a frame at the back, a diagonal on each side.</summary>
    Lattice,

    /// <summary>An I-beam running front to back, the full height of the cell.</summary>
    Beam,

    /// <summary>A round steel tube running front to back through the middle of the cell.</summary>
    Tube,

    /// <summary>A diagonal strut from the bottom front edge to the top back edge.</summary>
    Brace,

    /// <summary>Two diagonal struts crossing in the middle of the cell (the middle of an X-braced bay).</summary>
    Cross,

    // Carved shapes (see CarvedShapes) are numbered from CarvedShapes.Base up, made as they're needed.
}

public enum AmmoType
{
    AP,
    HE,
    Torpedo,

    /// <summary>Air-burst shells for shooting down aircraft: they go off near one, or at the range you aimed at.</summary>
    Flak,
}

/// <summary>Fixed properties of a breech, which sets a gun's caliber.</summary>
public sealed class BreechSpec
{
    public float CaliberMm;
    public float ShellMassKg;

    /// <summary>Muzzle velocity with no barrels or propellant, in m/s.</summary>
    public float BaseVelocity;

    /// <summary>AP penetration at <see cref="BaseVelocity"/>, in mm.</summary>
    public float BasePenMm;

    public float ApDamage;
    public float HeDamage;
    public float HeRadiusM;
    public float ReloadS;

    /// <summary>How much rack space one shell takes.</summary>
    public int ShellUnits;

    /// <summary>Velocity loss per meter: v(x) = v0 * e^(-k x).</summary>
    public float DragK;

    /// <summary>How far up the gun can point. Anti-aircraft guns point nearly straight up.</summary>
    public float MaxElevationDeg = 20f;

    /// <summary>What goes in front of it: null for ordinary barrels, or "rail", "lens" or "tube" (see <see cref="BlockDef.BarrelTag"/>).</summary>
    public string BarrelTag;

    /// <summary>Electric charge each shot takes from the vehicle's power, in megajoules (energy weapons).</summary>
    public float ChargeMJ;

    /// <summary>Railgun: fires solid slugs (from AP racks) with magnets.</summary>
    public bool Rail;

    /// <summary>Laser: a beam that burns the first thing it touches. No ammo at all.</summary>
    public bool Beam;

    /// <summary>Rockets: each launch tube in front adds two rockets to the salvo, fired one after another.</summary>
    public bool Rocket;

    /// <summary>Point defense: its gunners shoot down missiles and bombs coming at their vehicle before anything else.</summary>
    public bool PointDefense;

    /// <summary>Rounds fired for each one taken from the rack (a gatling fires a burst).</summary>
    public int Burst = 1;

    /// <summary>Lasers: how far the beam does full damage before it spreads out (lenses add to it).</summary>
    public float BeamRangeM;

    /// <summary>What the weapon is called instead of its caliber ("Railgun").</summary>
    public string Label;

    /// <summary>
    /// A heavy weapon: full rate from a building; a land vehicle can only fire it stopped and braced on its
    /// stabilizers, and every vehicle reloads it slower (see <see cref="Emplacement"/>).
    /// </summary>
    public bool Heavy;

    /// <summary>Fires on a high, plunging arc (mortars), not the flat one.</summary>
    public bool HighArc;

    /// <summary>Anti-aircraft only: it fires flak and nothing else, and its gunners only ever shoot at aircraft.</summary>
    public bool AntiAir;

    /// <summary>Lowest it can point (degrees). Mortars can't fire flat.</summary>
    public float MinElevationDeg = Mobility.MinElevationDeg;
}

public sealed class BlockDef
{
    public string Id;
    public string Name;
    public string Category;
    public string Description;
    public BlockKind Kind;
    public BlockShape Shape = BlockShape.Cube;

    /// <summary>How many cells it fills in each direction of its own frame. Big blocks share one health pool.</summary>
    public Int3 Size = new(1, 1, 1);
    public int Volume => Size.X * Size.Y * Size.Z;
    public bool IsMultiCell => Volume > 1;

    public float MassKg;
    public float Hp;
    public float ArmorMm;

    /// <summary>Multiplier on explosive damage (composite armor is weak to HE).</summary>
    public float HeVulnerability = 1f;

    public float PowerKw;
    public float FuelL;
    public float WheelRadiusM;
    public BreechSpec Breech;

    /// <summary>Moving parts: how it moves what's built on it.</summary>
    public MotionSpec Motion;
    public AmmoType Ammo;
    public int AmmoUnits;

    /// <summary>Whether the block has a physics collider. Wheels, barrels and feeds don't.</summary>
    public bool HasCollider = true;

    /// <summary>Whether water can get past this block. Hulls are made of watertight blocks; frames and feeds let water through.</summary>
    public bool Watertight = true;

    /// <summary>
    /// How much of its cell this block fills with something that pushes water aside (0 to 1). Unless a block
    /// says otherwise (sealed tanks, tyres) that's just its own steel, so armor sinks on its own: ships float
    /// on the sealed air inside their hulls.
    /// </summary>
    public float Displacement
    {
        get => _displacement >= 0 ? _displacement : Math.Clamp(MassKg / Volume / (SteelDensity * CellVolume), 0f, 1f);
        set => _displacement = value;
    }

    private float _displacement = -1f;
    public const float SteelDensity = 7850f;
    private const float CellVolume = Blueprint.CellSize * Blueprint.CellSize * Blueprint.CellSize;

    /// <summary>Damage and radius of the explosion when this block is destroyed (fuel). Ammo racks scale with what's inside.</summary>
    public float DeathExplosionDamage;
    public float DeathExplosionRadiusM;

    /// <summary>Gas cells: weight they hold up (kg). Jets: push (N). Missile seekers: what they home on.</summary>
    public float LiftKg;
    public float ThrustN;
    public SeekerKind Seeker;

    /// <summary>Jet parts: the ramp intake and the variable nozzle, built for speeds past the speed of sound.</summary>
    public bool HighSpeed;

    /// <summary>Wing panels: how much lifting area the panel has, as a share of a full square panel (a swept edge has half).</summary>
    public float LiftArea = 1f;

    /// <summary>
    /// Drag of the block's face when it's the front or back of a column of the body, as a share of a flat face
    /// (below 0: worked out from its shape). Nose cones and canopies are shaped for the air.
    /// </summary>
    public float DragFace = -1f;

    /// <summary>Landing gear: folds away into the aircraft in flight, where it adds no drag.</summary>
    public bool Retracts;

    /// <summary>Box launchers: how far from straight up their missiles leave, tipped toward the front (degrees).</summary>
    public float LaunchTiltDeg;

    /// <summary>
    /// Never takes a paint job: natural materials (brick, timber, tiles, earth) and field stores (sandbags,
    /// barrier baskets, wire) keep their own colors whatever the design is painted.
    /// </summary>
    public bool Unpainted;

    /// <summary>
    /// Which of its own axes the block looks the same flipped along (0 X, 1 Y, 2 Z), so mirrored building knows
    /// how to turn its mirror image. Most blocks are the same side to side; a swept wing edge is a corner cut
    /// off a panel, so its mirror image is the same panel turned upside down.
    /// </summary>
    public int MirrorAxis;

    /// <summary>Air propellers: how far the blades reach from the hub (meters; 0 for the usual <see cref="Aero.PropRadiusM"/>).</summary>
    public float BladeRadiusM;

    /// <summary>
    /// Jet nozzles: how far the nozzle can swivel to steer the plane with its exhaust (thrust vectoring, degrees;
    /// 0 for a fixed nozzle), and whether it swivels side to side as well as up and down.
    /// </summary>
    public float VectorDeg;
    public bool VectorYaw;

    /// <summary>Radar-absorbent skin: an aircraft covered in it is spotted from much closer (see <see cref="Stealth"/>).</summary>
    public bool Stealthy;

    public float ColorR, ColorG, ColorB;
    public float Metallic = 0.6f;
    public float Roughness = 0.6f;

    public bool IsArmorLike => Kind == BlockKind.Armor || Kind == BlockKind.Frame;

    /// <summary>
    /// For a block that comes in several shapes (armor, glazing): the id of its plain cube version. The
    /// builder shows only that one in its list, and cycles through the shapes with a key.
    /// </summary>
    public string BaseId;

    /// <summary>Glass: drawn as framed panes (cockpits, bridges, windows).</summary>
    public bool Glass;

    /// <summary>Barrel-like blocks: the kind of breech they go on, matching <see cref="BreechSpec.BarrelTag"/> (null for gun barrels).</summary>
    public string BarrelTag;

    /// <summary>Generators and reactors: the electricity they make, in kW.</summary>
    public float ElectricKw;

    /// <summary>Capacitor Banks: the charge they hold, in MJ.</summary>
    public float StoreMJ;

    /// <summary>VLS cells: the missile inside.</summary>
    public VlsLoad Vls;
    public bool ConductsAmmo => Kind == BlockKind.AmmoRack || Kind == BlockKind.AmmoFeed || Kind == BlockKind.TurretRing;
    public bool IsWheelLike => Kind == BlockKind.Wheel || Kind == BlockKind.SteerWheel || Kind == BlockKind.Track;
    public bool IsSeat => Kind == BlockKind.DriverSeat || Kind == BlockKind.GunnerSeat || Kind == BlockKind.CommanderSeat ||
                          Kind == BlockKind.DroneCore;
    public bool IsMissilePart => Kind is BlockKind.MissileSeeker or BlockKind.MissileWarhead or BlockKind.MissileMotor or BlockKind.MissileFins;

    public bool IsJetPart => Kind is BlockKind.JetIntake or BlockKind.JetFan or BlockKind.JetCompressor or BlockKind.JetCore
        or BlockKind.JetTurbine or BlockKind.JetAfterburner or BlockKind.JetNozzle;
    public bool IsLiftingSurface => Kind is BlockKind.Wing or BlockKind.ControlSurface;
}

public static class BlockCatalog
{
    public static readonly string[] Categories = { "Structure", "Mobility", "Sea", "Air", "Control", "Moving", "Weapons", "Ammo", "Power", "Interior", "Details" };

    public static readonly BreechSpec Light37 = new()
    {
        CaliberMm = 37, ShellMassKg = 0.9f, BaseVelocity = 600, BasePenMm = 45,
        ApDamage = 70, HeDamage = 110, HeRadiusM = 1.2f, ReloadS = 1.8f, ShellUnits = 1, DragK = 0.00012f,
    };

    public static readonly BreechSpec Medium76 = new()
    {
        CaliberMm = 76, ShellMassKg = 6.5f, BaseVelocity = 620, BasePenMm = 95,
        ApDamage = 170, HeDamage = 280, HeRadiusM = 2.2f, ReloadS = 4.5f, ShellUnits = 4, DragK = 0.00008f,
    };

    public static readonly BreechSpec Heavy120 = new()
    {
        CaliberMm = 120, ShellMassKg = 18f, BaseVelocity = 650, BasePenMm = 165,
        ApDamage = 340, HeDamage = 540, HeRadiusM = 3.2f, ReloadS = 8f, ShellUnits = 8, DragK = 0.00005f,
    };

    /// <summary>A cruiser's gun. Needs a long barrel (12 or so heavy segments) to reach full power.</summary>
    public static readonly BreechSpec Heavy203 = new()
    {
        CaliberMm = 203, ShellMassKg = 120f, BaseVelocity = 420, BasePenMm = 150,
        ApDamage = 900, HeDamage = 1400, HeRadiusM = 5f, ReloadS = 15f, ShellUnits = 24, DragK = 0.00003f,
        MaxElevationDeg = 40f,
    };

    /// <summary>A battleship's main gun: a tonne of shell, from a breech three cells across.</summary>
    public static readonly BreechSpec Naval406 = new()
    {
        CaliberMm = 406, ShellMassKg = 1200f, BaseVelocity = 450, BasePenMm = 270,
        ApDamage = 3200, HeDamage = 4800, HeRadiusM = 9f, ReloadS = 30f, ShellUnits = 96, DragK = 0.000015f,
        MaxElevationDeg = 40f,
    };

    /// <summary>A quick-firing 40 mm: light hits, but a lot of them, and it points almost straight up.</summary>
    public static readonly BreechSpec AutoCannon40 = new()
    {
        CaliberMm = 40, ShellMassKg = 0.9f, BaseVelocity = 700, BasePenMm = 42,
        ApDamage = 55, HeDamage = 80, HeRadiusM = 1.4f, ReloadS = 0.3f, ShellUnits = 1, DragK = 0.00014f,
        MaxElevationDeg = 85f,
    };

    /// <summary>
    /// Railgun: a 40 mm slug thrown by magnets at 4 to 8 km/s (faster with more rail segments), so fast it flies dead
    /// straight and arrives almost as you fire. It hits as hard as a big gun, but every shot drains 20 MJ from the
    /// vehicle's power. The slug is light, so the kick is no worse than a big gun's.
    /// </summary>
    public static readonly BreechSpec Rail40 = new()
    {
        CaliberMm = 40, ShellMassKg = 1.6f, BaseVelocity = 4400, BasePenMm = 180,
        ApDamage = 380, HeDamage = 0, HeRadiusM = 0, ReloadS = 4f, ShellUnits = 2, DragK = 0.00002f,
        MaxElevationDeg = 35f, BarrelTag = "rail", ChargeMJ = 20f, Rail = true, Label = "Railgun",
    };

    /// <summary>
    /// Laser: a continuous beam while it fires (thirty burns a second), burning the first block it touches. Takes 5 MW
    /// while it fires.
    /// </summary>
    public static readonly BreechSpec Laser = new()
    {
        CaliberMm = 12, ShellMassKg = 0, BaseVelocity = 100000, BasePenMm = 1,
        ApDamage = 22f / 3f, ReloadS = 1f / 30f, ShellUnits = 1, MaxElevationDeg = 88f,
        BarrelTag = "lens", ChargeMJ = 0.5f / 3f, Beam = true, PointDefense = true, BeamRangeM = 1000f, Label = "Laser",
    };

    /// <summary>Close-in weapon system: a 20 mm gatling firing bursts of five, for shooting down missiles and bombs.</summary>
    public static readonly BreechSpec Gatling20 = new()
    {
        CaliberMm = 20, ShellMassKg = 0.1f, BaseVelocity = 700, BasePenMm = 28,
        ApDamage = 22, HeDamage = 30, HeRadiusM = 0.8f, ReloadS = 0.1f, ShellUnits = 1, DragK = 0.0002f,
        MaxElevationDeg = 88f, Burst = 5, PointDefense = true, Label = "20 mm CIWS",
    };

    /// <summary>Rocket artillery: unguided 122 mm rockets, rippled off in salvos at targets kilometers away.</summary>
    public static readonly BreechSpec Rocket122 = new()
    {
        CaliberMm = 122, ShellMassKg = 60f, BaseVelocity = 330, BasePenMm = 30,
        ApDamage = 0, HeDamage = 560, HeRadiusM = 5f, ReloadS = 12f, ShellUnits = 2, DragK = 0.00003f,
        MaxElevationDeg = 55f, BarrelTag = "tube", Rocket = true, Label = "Rockets",
    };

    /// <summary>Siege mortar: a 420 mm bomb lobbed high to plunge onto targets kilometers away. A heavy weapon.</summary>
    public static readonly BreechSpec SiegeMortar420 = new()
    {
        CaliberMm = 420, ShellMassKg = 800f, BaseVelocity = 260, BasePenMm = 80,
        ApDamage = 1500, HeDamage = 6500, HeRadiusM = 13f, ReloadS = 22f, ShellUnits = 32, DragK = 0.00002f,
        MaxElevationDeg = 80f, MinElevationDeg = 40f, HighArc = true, Heavy = true, Label = "420 mm Siege Mortar",
    };

    /// <summary>Heavy flak: a 128 mm anti-aircraft gun that fills kilometers of sky with huge bursts. Anti-aircraft only, and a heavy weapon.</summary>
    public static readonly BreechSpec HeavyFlak128 = new()
    {
        CaliberMm = 128, ShellMassKg = 26f, BaseVelocity = 560, BasePenMm = 60,
        ApDamage = 300, HeDamage = 1100, HeRadiusM = 5.5f, ReloadS = 3.5f, ShellUnits = 4, DragK = 0.00004f,
        MaxElevationDeg = 88f, AntiAir = true, Heavy = true, Label = "128 mm Heavy Flak",
    };

    /// <summary>Heavy mortar: a 160 mm bomb lobbed high and fast, several kilometers. A heavy weapon.</summary>
    public static readonly BreechSpec Mortar160 = new()
    {
        CaliberMm = 160, ShellMassKg = 40f, BaseVelocity = 220, BasePenMm = 30,
        ApDamage = 200, HeDamage = 950, HeRadiusM = 6f, ReloadS = 6f, ShellUnits = 4, DragK = 0.00003f,
        MaxElevationDeg = 85f, MinElevationDeg = 45f, HighArc = true, Heavy = true, Label = "160 mm Heavy Mortar",
    };

    /// <summary>Heavy railgun: a 120 mm slug at 6 to 11 km/s that goes through anything. 150 MJ a shot. A heavy weapon.</summary>
    public static readonly BreechSpec HeavyRail = new()
    {
        CaliberMm = 120, ShellMassKg = 10f, BaseVelocity = 6000, BasePenMm = 380,
        ApDamage = 1700, HeDamage = 0, HeRadiusM = 0, ReloadS = 8f, ShellUnits = 16, DragK = 0.00001f,
        MaxElevationDeg = 30f, BarrelTag = "rail", ChargeMJ = 150f, Rail = true, Heavy = true, Label = "Heavy Railgun",
    };

    /// <summary>Laser battery: a big beam reaching kilometers, that burns missiles, bombs and aircraft out of the sky. A heavy weapon.</summary>
    public static readonly BreechSpec LaserBattery = new()
    {
        CaliberMm = 30, ShellMassKg = 0, BaseVelocity = 100000, BasePenMm = 1,
        ApDamage = 25f, ReloadS = 1f / 30f, ShellUnits = 1, MaxElevationDeg = 88f,
        BarrelTag = "lens", ChargeMJ = 2.5f / 3f, Beam = true, PointDefense = true, BeamRangeM = 2200f, Heavy = true, Label = "Laser Battery",
    };

    private static readonly List<BlockDef> Defs = new()
    {
        // Structure
        new BlockDef
        {
            Id = "armor_light", Name = "Light Armor", Category = "Structure", Kind = BlockKind.Armor,
            Description = "Thin steel plate. Cheap and light; stops small arms and glancing hits.",
            MassKg = 60, Hp = 120, ArmorMm = 25, ColorR = 0.42f, ColorG = 0.45f, ColorB = 0.38f,
        },
        new BlockDef
        {
            Id = "armor_light_slope", Name = "Light Armor Slope", Category = "Structure", Kind = BlockKind.Armor,
            Shape = BlockShape.Wedge,
            Description = "Sloped light plate. Angled armor counts as thicker, and steep hits can bounce off.",
            MassKg = 35, Hp = 80, ArmorMm = 25, ColorR = 0.42f, ColorG = 0.45f, ColorB = 0.38f,
        },
        new BlockDef
        {
            Id = "armor_heavy", Name = "Heavy Armor", Category = "Structure", Kind = BlockKind.Armor,
            Description = "Thick rolled steel. Stops most medium guns face-on, but it's heavy.",
            MassKg = 220, Hp = 320, ArmorMm = 80, ColorR = 0.33f, ColorG = 0.36f, ColorB = 0.31f,
            Metallic = 0.7f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "armor_heavy_slope", Name = "Heavy Armor Slope", Category = "Structure", Kind = BlockKind.Armor,
            Shape = BlockShape.Wedge,
            Description = "Sloped heavy plate. The best front armor for its weight.",
            MassKg = 130, Hp = 220, ArmorMm = 80, ColorR = 0.33f, ColorG = 0.36f, ColorB = 0.31f,
            Metallic = 0.7f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "armor_composite", Name = "Composite Armor", Category = "Structure", Kind = BlockKind.Armor,
            Description = "Layered ceramic and steel. Excellent against AP for its weight, but HE wrecks it.",
            MassKg = 150, Hp = 200, ArmorMm = 110, HeVulnerability = 1.6f,
            ColorR = 0.55f, ColorG = 0.5f, ColorB = 0.38f, Metallic = 0.3f, Roughness = 0.75f,
        },
        new BlockDef
        {
            Id = "glazing", Name = "Glazing", Category = "Structure", Kind = BlockKind.Armor, Glass = true,
            Description = "Armored glass in a frame: cockpits, bridges and windows. Comes in every armor shape (press V), so a canopy can be built pane by pane. Stops splinters, not shells.",
            MassKg = 16, Hp = 40, ArmorMm = 8, ColorR = 0.08f, ColorG = 0.11f, ColorB = 0.13f, Metallic = 0.55f, Roughness = 0.12f,
        },
        new BlockDef
        {
            Id = "frame", Name = "Frame", Category = "Structure", Kind = BlockKind.Frame,
            Description = "Light internal structure for filling space and holding parts together. Offers almost no protection.",
            MassKg = 20, Hp = 60, ArmorMm = 5, ColorR = 0.25f, ColorG = 0.25f, ColorB = 0.27f,
            Metallic = 0.8f, Roughness = 0.45f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "structural_steel", Name = "Structural Steel", Category = "Structure", Kind = BlockKind.Frame,
            Description = "Rolled steel for open structures: lattice girders, I-beams, tube struts and diagonal braces (press V), or a solid block. Masts, cranes, gantries, bridges, towers and airship frames. Shells only hit the steel, not the gaps.",
            MassKg = 160, Hp = 220, ArmorMm = 20, ColorR = 0.33f, ColorG = 0.34f, ColorB = 0.33f,
            Metallic = 0.75f, Roughness = 0.5f,
            Watertight = false,
        },

        // Mobility
        new BlockDef
        {
            Id = "engine_small", Name = "Small Engine", Category = "Mobility", Kind = BlockKind.Engine,
            Description = "150 kW diesel. Needs a fuel tank somewhere in the vehicle.",
            MassKg = 250, Hp = 100, ArmorMm = 10, PowerKw = 150,
            ColorR = 0.5f, ColorG = 0.3f, ColorB = 0.18f, Metallic = 0.7f, Roughness = 0.5f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "engine_large", Name = "Large Engine", Category = "Mobility", Kind = BlockKind.Engine,
            Description = "450 kW diesel. The heart of a heavy vehicle.",
            MassKg = 700, Hp = 200, ArmorMm = 15, PowerKw = 450,
            ColorR = 0.55f, ColorG = 0.28f, ColorB = 0.12f, Metallic = 0.7f, Roughness = 0.5f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "fuel_tank", Name = "Fuel Tank", Category = "Mobility", Kind = BlockKind.FuelTank,
            Description = "Holds 100 L of diesel. Burns and explodes when destroyed, so keep it behind armor.",
            MassKg = 120, Hp = 60, ArmorMm = 5, FuelL = 100,
            DeathExplosionDamage = 160, DeathExplosionRadiusM = 1.6f,
            ColorR = 0.6f, ColorG = 0.12f, ColorB = 0.1f, Metallic = 0.5f, Roughness = 0.55f,
            Watertight = false, Displacement = 1f, // a sealed tank of fuel, lighter than water
        },
        new BlockDef
        {
            Id = "wheel", Name = "Wheel", Category = "Mobility", Kind = BlockKind.Wheel,
            Description = "Driven wheel with suspension. Fast on flat ground. Put wheels on the bottom row with nothing underneath.",
            MassKg = 80, Hp = 90, ArmorMm = 10, WheelRadiusM = 0.42f, HasCollider = false,
            ColorR = 0.1f, ColorG = 0.1f, ColorB = 0.1f, Metallic = 0.1f, Roughness = 0.9f,
            Watertight = false, Displacement = 0.5f,
        },
        new BlockDef
        {
            Id = "wheel_steer", Name = "Steering Wheel", Category = "Mobility", Kind = BlockKind.SteerWheel,
            Description = "A wheel that turns for steering. Put these at the front.",
            MassKg = 90, Hp = 90, ArmorMm = 10, WheelRadiusM = 0.42f, HasCollider = false,
            ColorR = 0.12f, ColorG = 0.12f, ColorB = 0.14f, Metallic = 0.1f, Roughness = 0.9f,
            Watertight = false, Displacement = 0.5f,
        },
        new BlockDef
        {
            Id = "track", Name = "Track Segment", Category = "Mobility", Kind = BlockKind.Track,
            Description = "Tank track with a road wheel. Strong grip and skid steering; slower than wheels. Run them along both sides.",
            MassKg = 120, Hp = 140, ArmorMm = 20, WheelRadiusM = 0.3f, HasCollider = false,
            ColorR = 0.16f, ColorG = 0.15f, ColorB = 0.13f, Metallic = 0.6f, Roughness = 0.8f,
            Watertight = false, Displacement = 0.5f,
        },

        // Control
        new BlockDef
        {
            Id = "driver_seat", Name = "Driver Seat", Category = "Control", Kind = BlockKind.DriverSeat,
            Description = "Where you drive from. Every vehicle needs one. If it's destroyed, the vehicle is knocked out.",
            MassKg = 90, Hp = 80, ArmorMm = 5, ColorR = 0.2f, ColorG = 0.32f, ColorB = 0.5f,
            Metallic = 0.3f, Roughness = 0.6f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "pilot_seat", Name = "Pilot Seat", Category = "Control", Kind = BlockKind.DriverSeat,
            Description = "An open seat with a control stick and instruments, made to sit under a canopy: build the canopy round it from glazing (press V for slopes and corners). Works like a driver seat.",
            MassKg = 70, Hp = 70, ArmorMm = 3, ColorR = 0.22f, ColorG = 0.24f, ColorB = 0.25f, Metallic = 0.4f, Roughness = 0.6f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "command_console", Name = "Command Console", Category = "Control", Kind = BlockKind.CommandConsole,
            Description = "Map tables, screens and radios. Aboard a vehicle with one (or standing at a command post), press M for the tactical map: pick units and give them orders. Orders reach 4 km. If it's destroyed, your units carry on with their last orders.",
            MassKg = 120, Hp = 90, ArmorMm = 5, ColorR = 0.22f, ColorG = 0.24f, ColorB = 0.26f, Metallic = 0.4f, Roughness = 0.55f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "radar", Name = "Search Radar", Category = "Control", Kind = BlockKind.Radar,
            Description = "A radar mast. Everything aboard spots enemies nearly twice as far, which shows more of them on the tactical map.",
            MassKg = 80, Hp = 50, ArmorMm = 3, HasCollider = false, ColorR = 0.5f, ColorG = 0.52f, ColorB = 0.53f, Metallic = 0.5f, Roughness = 0.5f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "radar_array", Name = "Phased-Array Radar (5×5×3)", Category = "Control", Kind = BlockKind.Radar, Size = new Int3(5, 5, 3),
            Description = "A modern radar: a flat face 2.3 m across of hundreds of small transmitters, tilted back to watch the sky, that steers its beam without moving. Works like a Search Radar. The look of a modern air-defence battery's radar; it fills the back of a truck.",
            MassKg = 1800, Hp = 300, ArmorMm = 6, ColorR = 0.45f, ColorG = 0.47f, ColorB = 0.42f, Metallic = 0.5f, Roughness = 0.55f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "radar_rotating", Name = "Rotating Array Radar (3×3×3)", Category = "Control", Kind = BlockKind.Radar, Size = new Int3(3, 3, 3),
            Description = "A flat modern radar antenna turning on a pedestal, sweeping the whole sky every couple of seconds. Works like a Search Radar. For the search radar of an air-defence vehicle, a ship or a base.",
            MassKg = 500, Hp = 120, ArmorMm = 4, HasCollider = false, ColorR = 0.45f, ColorG = 0.47f, ColorB = 0.42f, Metallic = 0.5f, Roughness = 0.55f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "radar_face", Name = "Array Radar Face (5×5×1)", Category = "Control", Kind = BlockKind.Radar, Size = new Int3(5, 5, 1),
            Description = "An eight-sided phased-array face 2.3 m across, set flush into the side of a ship's superstructure and tilted back a little; modern warships carry four, one on each face of the bridge block. Works like a Search Radar. Its face is the front.",
            MassKg = 1500, Hp = 220, ArmorMm = 8, HasCollider = false, Watertight = false,
            ColorR = 0.5f, ColorG = 0.53f, ColorB = 0.55f, Metallic = 0.5f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "gunner_seat", Name = "Gunner Seat", Category = "Control", Kind = BlockKind.GunnerSeat,
            Description = "Whoever sits here aims and fires the guns in the same turret (or the hull guns, if it's in the hull). Empty seats get an AI crew member, so you can drive while your gunner shoots.",
            MassKg = 90, Hp = 80, ArmorMm = 5, ColorR = 0.42f, ColorG = 0.26f, ColorB = 0.2f,
            Metallic = 0.3f, Roughness = 0.6f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "commander_seat", Name = "Commander Seat", Category = "Control", Kind = BlockKind.CommanderSeat,
            Description = "A periscope with strong zoom. A commander spots targets, so AI gunners find and track them much faster.",
            MassKg = 90, Hp = 80, ArmorMm = 5, ColorR = 0.24f, ColorG = 0.38f, ColorB = 0.3f,
            Metallic = 0.3f, Roughness = 0.6f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "turret_ring", Name = "Turret Ring", Category = "Control", Kind = BlockKind.TurretRing,
            Description = "Everything you build above it (connected to the block on top) turns as a turret. Must face up. Ammo passes through it.",
            MassKg = 300, Hp = 250, ArmorMm = 40, ColorR = 0.6f, ColorG = 0.6f, ColorB = 0.62f,
            Metallic = 0.9f, Roughness = 0.3f,
        },

        // Weapons
        new BlockDef
        {
            Id = "breech_37", Name = "37 mm Breech", Category = "Weapons", Kind = BlockKind.Breech, Breech = Light37,
            Description = "Light gun. Fast reload, low damage. Barrels go in front of it (the arrow side).",
            MassKg = 150, Hp = 120, ArmorMm = 30, ColorR = 0.22f, ColorG = 0.22f, ColorB = 0.2f,
            Metallic = 0.85f, Roughness = 0.35f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "breech_76", Name = "76 mm Breech", Category = "Weapons", Kind = BlockKind.Breech, Breech = Medium76,
            Description = "Medium gun. A good all-rounder. Barrels go in front of it (the arrow side).",
            MassKg = 500, Hp = 200, ArmorMm = 40, ColorR = 0.22f, ColorG = 0.22f, ColorB = 0.2f,
            Metallic = 0.85f, Roughness = 0.35f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "breech_120", Name = "120 mm Breech", Category = "Weapons", Kind = BlockKind.Breech, Breech = Heavy120,
            Description = "Heavy gun. Huge damage and recoil, slow reload. Barrels go in front of it (the arrow side).",
            MassKg = 1200, Hp = 320, ArmorMm = 50, ColorR = 0.22f, ColorG = 0.22f, ColorB = 0.2f,
            Metallic = 0.85f, Roughness = 0.35f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "barrel", Name = "Barrel Segment", Category = "Weapons", Kind = BlockKind.Barrel,
            Description = "Each segment in a straight line in front of a breech adds velocity and penetration (with diminishing returns), but adds weight and slows the turret.",
            MassKg = 90, Hp = 90, ArmorMm = 20, HasCollider = false, ColorR = 0.2f, ColorG = 0.21f, ColorB = 0.19f,
            Metallic = 0.85f, Roughness = 0.35f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "muzzle_brake", Name = "Muzzle Brake", Category = "Weapons", Kind = BlockKind.MuzzleBrake,
            Description = "Goes on the end of the barrel. Cuts recoil by 40%.",
            MassKg = 70, Hp = 80, ArmorMm = 20, HasCollider = false, ColorR = 0.18f, ColorG = 0.18f, ColorB = 0.17f,
            Metallic = 0.85f, Roughness = 0.35f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "loader", Name = "Loader", Category = "Weapons", Kind = BlockKind.Loader,
            Description = "Touching a breech: about 22% faster reload each, up to 3.",
            MassKg = 150, Hp = 90, ArmorMm = 10, ColorR = 0.3f, ColorG = 0.4f, ColorB = 0.3f,
            Metallic = 0.6f, Roughness = 0.5f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "propellant", Name = "Propellant Charge", Category = "Weapons", Kind = BlockKind.Propellant,
            Description = "Touching a breech: +10% muzzle velocity and more recoil each, up to 2.",
            MassKg = 80, Hp = 60, ArmorMm = 5, DeathExplosionDamage = 120, DeathExplosionRadiusM = 1.2f,
            ColorR = 0.72f, ColorG = 0.55f, ColorB = 0.22f, Metallic = 0.8f, Roughness = 0.35f,
            Watertight = false,
        },

        // Ammo
        new BlockDef
        {
            Id = "ammo_ap", Name = "AP Ammo Rack", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.AP,
            AmmoUnits = 24,
            Description = "Armor-piercing shells: punch through armor and wreck what's behind it. Must touch the breech or connect through feeds or other racks. Explodes if destroyed while loaded.",
            MassKg = 120, Hp = 70, ArmorMm = 5, ColorR = 0.7f, ColorG = 0.62f, ColorB = 0.3f,
            Metallic = 0.5f, Roughness = 0.5f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "ammo_he", Name = "HE Ammo Rack", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.HE,
            AmmoUnits = 24,
            Description = "High-explosive shells: blast damage around the impact. Great against light armor and composite. Explodes if destroyed while loaded.",
            MassKg = 120, Hp = 70, ArmorMm = 5, ColorR = 0.65f, ColorG = 0.25f, ColorB = 0.18f,
            Metallic = 0.5f, Roughness = 0.5f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "ammo_torpedo", Name = "Torpedo Rack", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.Torpedo,
            AmmoUnits = 16,
            Description = "Holds two torpedoes. Must touch a Torpedo Tube or connect to it through ammo feeds or other racks. Explodes if destroyed while loaded.",
            MassKg = 400, Hp = 90, ArmorMm = 5, ColorR = 0.32f, ColorG = 0.4f, ColorB = 0.46f, Metallic = 0.6f, Roughness = 0.45f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "ammo_feed", Name = "Ammo Feed", Category = "Ammo", Kind = BlockKind.AmmoFeed,
            Description = "Carries shells between racks and breeches. Use it to keep ammo deep inside the hull.",
            MassKg = 30, Hp = 50, ArmorMm = 5, HasCollider = false, ColorR = 0.45f, ColorG = 0.42f, ColorB = 0.3f,
            Metallic = 0.6f, Roughness = 0.5f,
            Watertight = false,
        },

        // Sea
        new BlockDef
        {
            Id = "ship_propeller", Name = "Ship Propeller", Category = "Sea", Kind = BlockKind.ShipPropeller,
            Description = "Pushes the ship the way its arrow points, using engine power. It only works under water, so put it below the waterline, usually at the stern.",
            MassKg = 200, Hp = 120, ArmorMm = 15, HasCollider = false, Watertight = false,
            ColorR = 0.72f, ColorG = 0.55f, ColorB = 0.25f, Metallic = 0.9f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "rudder", Name = "Rudder", Category = "Sea", Kind = BlockKind.Rudder,
            Description = "Steers the ship. Put it behind a propeller, below the waterline. Turned on its side (G) it becomes a dive plane, which helps a moving submarine change depth.",
            MassKg = 120, Hp = 120, ArmorMm = 15, HasCollider = false, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.3f, Metallic = 0.7f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "ballast_valve", Name = "Ballast Valve", Category = "Sea", Kind = BlockKind.BallastValve,
            Description = "Makes the sealed space it touches a ballast tank: flood it to dive, blow it out to surface. Wall off empty compartments low in the hull and give each one a valve.",
            MassKg = 80, Hp = 80, ArmorMm = 20, ColorR = 0.25f, ColorG = 0.45f, ColorB = 0.55f, Metallic = 0.7f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "bilge_pump", Name = "Bilge Pump", Category = "Sea", Kind = BlockKind.BilgePump,
            Description = "Pumps flood water out of the hull. Pumps can't beat a big hole: weld the hole shut first, then they clear the water.",
            MassKg = 90, Hp = 60, ArmorMm = 5, ColorR = 0.2f, ColorG = 0.36f, ColorB = 0.6f, Metallic = 0.6f, Roughness = 0.45f,
            Watertight = false,
        },
        new BlockDef
        {
            Id = "lead_ballast", Name = "Lead Ballast", Category = "Sea", Kind = BlockKind.LeadBallast,
            Description = "Very heavy and compact. Low in the hull it keeps ships from rolling over, and it lets submarines sit at the right weight to dive.",
            MassKg = 1400, Hp = 400, ArmorMm = 30, ColorR = 0.36f, ColorG = 0.37f, ColorB = 0.4f, Metallic = 0.5f, Roughness = 0.7f,
        },
        new BlockDef
        {
            Id = "torpedo_tube", Name = "Torpedo Tube", Category = "Sea", Kind = BlockKind.TorpedoTube,
            Description = "Launches a torpedo the way its arrow points. Torpedoes run just under the surface and blow holes below the waterline. Feed it from Torpedo Racks.",
            MassKg = 600, Hp = 200, ArmorMm = 30, ColorR = 0.3f, ColorG = 0.33f, ColorB = 0.36f, Metallic = 0.8f, Roughness = 0.35f,
        },


        // Big blocks, for machines of scale. Each fills a box of cells and shares one health pool.
        new BlockDef
        {
            Id = "hull_plate", Name = "Hull Plate (4×1×4)", Category = "Structure", Kind = BlockKind.Armor, Size = new Int3(4, 1, 4),
            Description = "Sixteen cells of light plate in one piece, for laying big hulls, decks and floors quickly. Same protection as Light Armor.",
            MassKg = 960, Hp = 1500, ArmorMm = 25, ColorR = 0.42f, ColorG = 0.45f, ColorB = 0.38f,
        },
        new BlockDef
        {
            Id = "armor_block", Name = "Heavy Armor Block (2×2×2)", Category = "Structure", Kind = BlockKind.Armor, Size = new Int3(2, 2, 2),
            Description = "A meter-thick cube of rolled steel: 160 mm, twice heavy armor, with eight times the health.",
            MassKg = 1760, Hp = 2600, ArmorMm = 160, ColorR = 0.33f, ColorG = 0.36f, ColorB = 0.31f,
        },
        new BlockDef
        {
            Id = "belt_armor", Name = "Belt Armor (4×4×2)", Category = "Structure", Kind = BlockKind.Armor, Size = new Int3(4, 4, 2),
            Description = "Battleship armor: a 2×2 m slab a meter deep, 340 mm thick. Stops anything short of a battleship's own guns.",
            MassKg = 9800, Hp = 11000, ArmorMm = 340, ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.3f,
        },
        new BlockDef
        {
            Id = "turbine", Name = "Marine Turbine (2×2×3)", Category = "Mobility", Kind = BlockKind.Engine, Size = new Int3(2, 2, 3),
            Description = "6,000 kW of steam turbine for big ships and land battleships. Twelve of these push a 300 m battleship along.",
            MassKg = 12000, Hp = 1400, ArmorMm = 20, PowerKw = 6000, Watertight = false,
            ColorR = 0.4f, ColorG = 0.38f, ColorB = 0.33f, Metallic = 0.8f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "fuel_bunker", Name = "Fuel Bunker (2×2×2)", Category = "Mobility", Kind = BlockKind.FuelTank, Size = new Int3(2, 2, 2),
            Description = "2,000 L of fuel oil. Burns and explodes when destroyed.",
            MassKg = 1800, Hp = 600, ArmorMm = 8, FuelL = 2000, DeathExplosionDamage = 700, DeathExplosionRadiusM = 4f,
            Watertight = false, Displacement = 1f, ColorR = 0.55f, ColorG = 0.12f, ColorB = 0.1f, Metallic = 0.5f, Roughness = 0.55f,
        },
        new BlockDef
        {
            Id = "heavy_track", Name = "Heavy Track (1×3×3)", Category = "Mobility", Kind = BlockKind.Track, Size = new Int3(1, 3, 3),
            Description = "A 1.5 m road wheel and track for land battleships. Run long lines of them down both sides.",
            MassKg = 2400, Hp = 1600, ArmorMm = 40, WheelRadiusM = 0.7f, HasCollider = false, Watertight = false, Displacement = 0.5f,
            ColorR = 0.16f, ColorG = 0.15f, ColorB = 0.13f, Metallic = 0.6f, Roughness = 0.8f,
        },
        new BlockDef
        {
            Id = "wheel_heavy", Name = "Heavy Wheel (1×3×3)", Category = "Mobility", Kind = BlockKind.Wheel, Size = new Int3(1, 3, 3),
            Description = "A 1.4 m off-road truck tyre on a driven hub, for big wheeled carriers like missile and radar trucks. Put them on the bottom row with nothing underneath.",
            MassKg = 450, Hp = 300, ArmorMm = 12, WheelRadiusM = 0.7f, HasCollider = false, Watertight = false, Displacement = 0.5f,
            ColorR = 0.1f, ColorG = 0.1f, ColorB = 0.1f, Metallic = 0.1f, Roughness = 0.9f,
        },
        new BlockDef
        {
            Id = "wheel_heavy_steer", Name = "Heavy Wheel: steering (1×3×3)", Category = "Mobility", Kind = BlockKind.SteerWheel, Size = new Int3(1, 3, 3),
            Description = "A Heavy Wheel that turns for steering. Big trucks steer with their front two axles.",
            MassKg = 460, Hp = 300, ArmorMm = 12, WheelRadiusM = 0.7f, HasCollider = false, Watertight = false, Displacement = 0.5f,
            ColorR = 0.12f, ColorG = 0.12f, ColorB = 0.14f, Metallic = 0.1f, Roughness = 0.9f,
        },
        new BlockDef
        {
            Id = "funnel", Name = "Funnel (3×6×5)", Category = "Sea", Kind = BlockKind.ShipFitting, Size = new Int3(3, 6, 5),
            Description = "A ship's raked funnel, 3 m tall, carrying the engines' exhausts up clear of the decks: a rounded casing, louvres, and a dark cap with the uptakes showing. Stand it on the deck over the engine rooms.",
            MassKg = 1400, Hp = 300, ArmorMm = 8, Watertight = false,
            ColorR = 0.5f, ColorG = 0.53f, ColorB = 0.55f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "mast_lattice", Name = "Lattice Mast (3×12×3)", Category = "Sea", Kind = BlockKind.ShipFitting, Size = new Int3(3, 12, 3),
            Description = "A tapering steel lattice mast 6 m tall with two platforms, a yardarm, whip antennas and navigation lights: the tall mast over a warship's bridge. Put the radars round it.",
            MassKg = 1800, Hp = 260, ArmorMm = 6, HasCollider = false, Watertight = false,
            ColorR = 0.5f, ColorG = 0.53f, ColorB = 0.55f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "mast_pole", Name = "Pole Mast (1×10×1)", Category = "Sea", Kind = BlockKind.ShipFitting, Size = new Int3(1, 10, 1),
            Description = "A single steel pole mast 5 m tall with a yardarm and a masthead light: small ships, and the after mast of big ones.",
            MassKg = 160, Hp = 80, ArmorMm = 4, HasCollider = false, Watertight = false,
            ColorR = 0.5f, ColorG = 0.53f, ColorB = 0.55f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "ships_boat", Name = "Ship's Boat (3×3×9)", Category = "Sea", Kind = BlockKind.ShipFitting, Size = new Int3(3, 3, 9),
            Description = "A 4.5 m rigid inflatable boat in its cradle under a davit: the boarding boat every warship carries amidships.",
            MassKg = 1600, Hp = 120, ArmorMm = 3, HasCollider = false, Watertight = false,
            ColorR = 0.5f, ColorG = 0.53f, ColorB = 0.55f, Metallic = 0.5f, Roughness = 0.55f,
        },
        new BlockDef
        {
            Id = "liferaft", Name = "Life Raft Canisters", Category = "Sea", Kind = BlockKind.ShipFitting, Unpainted = true,
            Description = "Two white canisters, each holding a life raft that inflates when thrown over the side, in a cradle at the deck edge.",
            MassKg = 80, Hp = 30, ArmorMm = 1, HasCollider = false, Watertight = false,
            ColorR = 0.86f, ColorG = 0.86f, ColorB = 0.83f, Metallic = 0f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "anchor", Name = "Anchor", Category = "Sea", Kind = BlockKind.ShipFitting, Unpainted = true,
            Description = "A stockless anchor stowed in its hawse pipe on the side of the bow, its chain running up to the windlass.",
            MassKg = 400, Hp = 120, ArmorMm = 20, HasCollider = false, Watertight = false,
            ColorR = 0.12f, ColorG = 0.12f, ColorB = 0.12f, Metallic = 0.7f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "bollard", Name = "Bollards", Category = "Sea", Kind = BlockKind.ShipFitting, Unpainted = true,
            Description = "A pair of mooring bollards on a deck plate, for the lines when she ties up. Deck-edge detail.",
            MassKg = 60, Hp = 60, ArmorMm = 10, HasCollider = false, Watertight = false,
            ColorR = 0.12f, ColorG = 0.12f, ColorB = 0.12f, Metallic = 0.7f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "catapult", Name = "Catapult Track (1×1×8)", Category = "Sea", Kind = BlockKind.Catapult, Size = new Int3(1, 1, 8),
            Description = "A 4 m length of catapult track, laid flush in a flight deck: a slot with the shuttle that hooks an aircraft's nose " +
                          "wheel. Lay lengths end to end in a runway zone's floor, pointing the way aircraft take off: the longer the row, " +
                          "the faster it throws them (about 1 MJ for every meter of stroke, never more than 4 g). 90 m throws a loaded jet " +
                          "fighter to well over flying speed.",
            MassKg = 2400, Hp = 600, ArmorMm = 80, ColorR = 0.24f, ColorG = 0.25f, ColorB = 0.26f, Metallic = 0.6f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "arrester_wire", Name = "Arrester Wire", Category = "Sea", Kind = BlockKind.ArrestingWire,
            Description = "A deck cell with an arresting cable stretched across it on bow springs. Lay a row of them across a runway zone, " +
                          "near the end aircraft land from: a landing plane catches the first wire and stops within 100 m. Three or four " +
                          "rows a few meters apart give it more chances.",
            MassKg = 300, Hp = 200, ArmorMm = 80, ColorR = 0.24f, ColorG = 0.25f, ColorB = 0.26f, Metallic = 0.6f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "windlass", Name = "Anchor Windlass (3×1×3)", Category = "Sea", Kind = BlockKind.ShipFitting, Size = new Int3(3, 1, 3), Unpainted = true,
            Description = "The anchor winch on the foredeck: two chain drums on a bedplate, the cables running forward to the hawse pipes.",
            MassKg = 900, Hp = 200, ArmorMm = 15, HasCollider = false, Watertight = false,
            ColorR = 0.14f, ColorG = 0.14f, ColorB = 0.14f, Metallic = 0.7f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "great_screw", Name = "Great Screw (3×3×1)", Category = "Sea", Kind = BlockKind.ShipPropeller, Size = new Int3(3, 3, 1),
            Description = "A battleship's propeller, 1.5 m across. Like a Ship Propeller, it pushes the way its arrow points, only under water.",
            MassKg = 3000, Hp = 900, ArmorMm = 25, HasCollider = false, Watertight = false,
            ColorR = 0.72f, ColorG = 0.55f, ColorB = 0.25f, Metallic = 0.9f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "great_rudder", Name = "Great Rudder (1×3×3)", Category = "Sea", Kind = BlockKind.Rudder, Size = new Int3(1, 3, 3),
            Description = "A big ship's rudder. Put it behind the screws, below the waterline.",
            MassKg = 2600, Hp = 1000, ArmorMm = 30, HasCollider = false, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.3f, Metallic = 0.7f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "breech_203", Name = "203 mm Breech", Category = "Weapons", Kind = BlockKind.Breech, Breech = Heavy203,
            Description = "A cruiser's gun. Give it a long run of Heavy Barrels (a dozen or so) and feed it from Shell Magazines.",
            MassKg = 6000, Hp = 900, ArmorMm = 60, Watertight = false, ColorR = 0.22f, ColorG = 0.22f, ColorB = 0.2f,
            Metallic = 0.8f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "breech_406", Name = "406 mm Breech (3×3×3)", Category = "Weapons", Kind = BlockKind.Breech, Breech = Naval406, Size = new Int3(3, 3, 3),
            Description = "A battleship's main gun. Heavy Barrels line up from the middle of its front face; it wants twenty or so. Reloads in 30 s; each shell weighs a tonne.",
            MassKg = 60000, Hp = 6000, ArmorMm = 80, Watertight = false, ColorR = 0.22f, ColorG = 0.22f, ColorB = 0.2f,
            Metallic = 0.8f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "heavy_barrel", Name = "Heavy Barrel", Category = "Weapons", Kind = BlockKind.Barrel,
            Description = "A barrel segment for the big guns: much heavier than an ordinary one, and drawn as thick as the gun it belongs to.",
            MassKg = 2500, Hp = 700, ArmorMm = 60, HasCollider = false, Watertight = false,
            ColorR = 0.2f, ColorG = 0.21f, ColorB = 0.19f, Metallic = 0.85f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "magazine_ap", Name = "AP Shell Magazine (2×2×2)", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.AP, Size = new Int3(2, 2, 2),
            AmmoUnits = 768,
            Description = "A big gun's armor-piercing shells: 32 for a 203 mm, 8 for a 406 mm. Keep it deep under the armor: if it goes up, so does the ship.",
            MassKg = 6000, Hp = 600, ArmorMm = 10, Watertight = false, ColorR = 0.7f, ColorG = 0.62f, ColorB = 0.3f,
            Metallic = 0.5f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "magazine_he", Name = "HE Shell Magazine (2×2×2)", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.HE, Size = new Int3(2, 2, 2),
            AmmoUnits = 768,
            Description = "A big gun's high-explosive shells: 32 for a 203 mm, 8 for a 406 mm.",
            MassKg = 6000, Hp = 600, ArmorMm = 10, Watertight = false, ColorR = 0.65f, ColorG = 0.25f, ColorB = 0.18f,
            Metallic = 0.5f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "ballast_block", Name = "Ballast Block (2×2×2)", Category = "Sea", Kind = BlockKind.LeadBallast, Size = new Int3(2, 2, 2),
            Description = "Eight cells of lead: 11 t. Big ships carry a bed of these along the keel to sit low and steady in the water.",
            MassKg = 11200, Hp = 3200, ArmorMm = 30, ColorR = 0.36f, ColorG = 0.37f, ColorB = 0.4f, Metallic = 0.5f, Roughness = 0.7f,
        },
        new BlockDef
        {
            Id = "gas_envelope", Name = "Gas Envelope (4×4×4)", Category = "Air", Kind = BlockKind.GasCell, Size = new Int3(4, 4, 4),
            Description = "64 gas cells' worth in one bag: holds up 1.3 t. Stack them for giant airships.",
            MassKg = 256, Hp = 900, ArmorMm = 1, LiftKg = 1280, Watertight = false, Displacement = 1f,
            ColorR = 0.78f, ColorG = 0.76f, ColorB = 0.68f, Metallic = 0.05f, Roughness = 0.8f,
        },

        // Air
        new BlockDef
        {
            Id = "airframe", Name = "Airframe", Category = "Air", Kind = BlockKind.Armor,
            Description = "Light aluminium skin for fuselages and gondolas. Very light, but bullets go straight through. Sealed, so a flying boat's hull floats.",
            MassKg = 10, Hp = 45, ArmorMm = 4, ColorR = 0.62f, ColorG = 0.64f, ColorB = 0.62f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "airframe_stealth", Name = "Stealth Skin", Category = "Air", Kind = BlockKind.Armor, Stealthy = true,
            Description = "Airframe skin of radar-absorbent composite, flat and dark. An aircraft skinned all over in it, with its missiles and bombs carried inside, is spotted by radar and watching eyes from much closer, down to about a third of the usual range; every missile, bomb or bare panel left hanging in the air gives some of that back. A little heavier than plain airframe, and no tougher. Comes in all the shapes: flat facets and sharp chines are the stealth look.",
            MassKg = 13, Hp = 45, ArmorMm = 4, ColorR = 0.31f, ColorG = 0.32f, ColorB = 0.34f, Metallic = 0.2f, Roughness = 0.75f,
        },
        new BlockDef
        {
            Id = "wing", Name = "Wing Panel", Category = "Air", Kind = BlockKind.Wing,
            Description = "Makes lift when air flows over it edge-on. Lay panels flat in rows for wings, stand them up (G) for a tail fin. More panels lift more, but the plane still needs speed: it stalls if it's too slow or pitched up too far.",
            MassKg = 5, Hp = 40, ArmorMm = 3, Watertight = false, ColorR = 0.55f, ColorG = 0.58f, ColorB = 0.52f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "control_surface", Name = "Control Surface", Category = "Air", Kind = BlockKind.ControlSurface,
            Description = "A hinged panel that steers in the air. What it does depends on where it is: at the wingtips it rolls (aileron), on the tailplane it pitches (elevator), standing up on the tail it turns (rudder).",
            MassKg = 6, Hp = 40, ArmorMm = 3, Watertight = false, ColorR = 0.7f, ColorG = 0.52f, ColorB = 0.26f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "wing_swept", Name = "Wing Panel: swept edge", Category = "Air", Kind = BlockKind.Wing, LiftArea = 0.5f, MirrorAxis = 1,
            Description = "A wing panel cut corner to corner. Put them along a wing's front edge for a straight swept edge instead of a staircase, at the tip for a raked wingtip, or stood up (G) on a fin. Half the area of a full panel, so half the lift. Turn it (R) until the cut faces forward.",
            MassKg = 3, Hp = 25, ArmorMm = 3, Watertight = false, ColorR = 0.55f, ColorG = 0.58f, ColorB = 0.52f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "wing_round", Name = "Wing Panel: round tip", Category = "Air", Kind = BlockKind.Wing, LiftArea = 0.785f, MirrorAxis = 1,
            Description = "A wing panel with one corner rounded off in a quarter circle, for the round wingtips, tailplanes and fin tops of propeller-era aircraft. Turn it (R) until the round edge faces out and forward (or out and back for the trailing corner).",
            MassKg = 4, Hp = 32, ArmorMm = 3, Watertight = false, ColorR = 0.55f, ColorG = 0.58f, ColorB = 0.52f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "wing_taper", Name = "Wing Panel: long edge", Category = "Air", Kind = BlockKind.Wing, LiftArea = 0.75f, MirrorAxis = 1,
            Description = "The wide half of a long swept edge, one cell across for every two along, with a Wing Panel: long edge tip in front of it. Run the pair along the wing for a gentle 27° sweep or taper (straight-winged and early swept-wing aircraft, and forward-swept wings), or along the body for the steep 63° edge of a delta wing. Three quarters of a panel's lift.",
            MassKg = 4, Hp = 32, ArmorMm = 3, Watertight = false, ColorR = 0.55f, ColorG = 0.58f, ColorB = 0.52f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "wing_taper_tip", Name = "Wing Panel: long edge tip", Category = "Air", Kind = BlockKind.Wing, LiftArea = 0.25f, MirrorAxis = 1,
            Description = "The narrow half of a long swept edge: a thin sliver of panel that goes just ahead of a Wing Panel: long edge, where the edge starts.",
            MassKg = 2, Hp = 15, ArmorMm = 3, Watertight = false, ColorR = 0.55f, ColorG = 0.58f, ColorB = 0.52f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "nose_cone", Name = "Nose Cone", Category = "Air", Kind = BlockKind.Fairing, DragFace = 0.15f,
            Description = "A pointed cone to finish a one-cell-thick nose, pod, drop tank or tail boom. Air slides off it: far less drag than a flat front. Point it forward.",
            MassKg = 6, Hp = 30, ArmorMm = 4, ColorR = 0.62f, ColorG = 0.64f, ColorB = 0.62f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "radome", Name = "Nose Radome (3×3×4)", Category = "Air", Kind = BlockKind.Radar, Size = new Int3(3, 3, 4), DragFace = 0.1f,
            Description = "A fighter's radar in a long pointed fibreglass nose, 1.5 m across and 2 m long, with a probe at the tip. Fits a fuselage three cells across. Works like a Search Radar (everything aboard spots enemies nearly twice as far), and the point cuts drag like a nose cone.",
            MassKg = 140, Hp = 120, ArmorMm = 4, ColorR = 0.5f, ColorG = 0.52f, ColorB = 0.53f, Metallic = 0.2f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "canopy_bubble", Name = "Bubble Canopy (3×2×6)", Category = "Air", Kind = BlockKind.Fairing, Size = new Int3(3, 2, 6), DragFace = 0.3f,
            Description = "A one-piece blown canopy, a metre wide and three long, for an all-round view from the cockpit. Sits on top of the fuselage with the Pilot Seat in the row under its front half. Streamlined: less drag than a stepped canopy of glazing.",
            MassKg = 90, Hp = 70, ArmorMm = 3, ColorR = 0.62f, ColorG = 0.64f, ColorB = 0.62f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "canopy_stealth", Name = "Stealth Canopy (3×2×6)", Category = "Air", Kind = BlockKind.Fairing, Size = new Int3(3, 2, 6), DragFace = 0.25f, Stealthy = true,
            Description = "A long, low dart of gold-smoked glass for the newest fighters: no frame over the pilot, and a coating that turns radar away, so it counts as stealth skin. Sits on top of the fuselage with the Pilot Seat in the row under its middle.",
            MassKg = 95, Hp = 70, ArmorMm = 4, ColorR = 0.33f, ColorG = 0.34f, ColorB = 0.36f, Metallic = 0.5f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "canopy_tandem", Name = "Tandem Canopy (3×2×8)", Category = "Air", Kind = BlockKind.Fairing, Size = new Int3(3, 2, 8), DragFace = 0.3f,
            Description = "A long one-piece bubble over two seats one behind the other, for a two-seater: the pilot in front, a weapons officer behind (a Gunner Seat). A hoop between them carries the canopy. Seats go in the row under it, a cell or two from each end.",
            MassKg = 130, Hp = 90, ArmorMm = 3, ColorR = 0.62f, ColorG = 0.64f, ColorB = 0.62f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "canopy_highback", Name = "Framed Canopy: high back (3×2×4)", Category = "Air", Kind = BlockKind.Fairing, Size = new Int3(3, 2, 4), DragFace = 0.4f,
            Description = "A hood of flat, framed panes with a solid metal back, the fuselage's spine running on behind it: the canopy of the early-war fighters, and of many Cold War jets. Sits on the fuselage with the Pilot Seat under its front half; build the spine on from its back.",
            MassKg = 65, Hp = 60, ArmorMm = 8, ColorR = 0.62f, ColorG = 0.64f, ColorB = 0.62f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "canopy_framed", Name = "Framed Canopy (3×2×5)", Category = "Air", Kind = BlockKind.Fairing, Size = new Int3(3, 2, 5), DragFace = 0.35f,
            Description = "A propeller-era or early-jet canopy, 80 cm wide and two and a half metres long: a framed windscreen with a thick armored-glass panel in the middle, and a sliding bubble behind it. Sits on top of the fuselage with the Pilot Seat in the row under its front half.",
            MassKg = 70, Hp = 60, ArmorMm = 6, ColorR = 0.62f, ColorG = 0.64f, ColorB = 0.62f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "bay_door", Name = "Weapons Bay Door", Category = "Air", Kind = BlockKind.Fairing, Stealthy = true,
            Description = "A flush door of stealth skin for the belly of an aircraft, under missiles carried inside (a weapons bay). It snaps open while a missile beside it launches and closes again, so the missiles stay out of the air and off enemy radar until they're needed.",
            MassKg = 9, Hp = 35, ArmorMm = 4, Watertight = false, ColorR = 0.31f, ColorG = 0.32f, ColorB = 0.34f, Metallic = 0.2f, Roughness = 0.75f,
        },
        new BlockDef
        {
            Id = "landing_gear", Name = "Landing Gear", Category = "Air", Kind = BlockKind.Wheel, WheelRadiusM = 0.3f, Retracts = true,
            Description = "A wheel on a sprung strut that folds up into the aircraft once it's well off the ground, and comes back down below about 8 m for landing. Folded away, it adds no drag. Put it on the bottom row with nothing underneath, like any wheel.",
            MassKg = 70, Hp = 60, ArmorMm = 5, HasCollider = false, Watertight = false, Displacement = 0.4f,
            ColorR = 0.72f, ColorG = 0.73f, ColorB = 0.72f, Metallic = 0.4f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "landing_gear_steer", Name = "Landing Gear: steering", Category = "Air", Kind = BlockKind.SteerWheel, WheelRadiusM = 0.3f, Retracts = true,
            Description = "A nose wheel on a strut that steers on the ground and folds away in flight like Landing Gear.",
            MassKg = 70, Hp = 60, ArmorMm = 5, HasCollider = false, Watertight = false, Displacement = 0.4f,
            ColorR = 0.72f, ColorG = 0.73f, ColorB = 0.72f, Metallic = 0.4f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "landing_gear_tail", Name = "Landing Gear: tail wheel", Category = "Air", Kind = BlockKind.SteerWheel, WheelRadiusM = 0.15f, Retracts = true,
            Description = "A small steering wheel under the tail, for an aircraft that sits on two main wheels ahead of its center of mass and a tail wheel behind it, as propeller-era fighters did. Folds away in flight like Landing Gear.",
            MassKg = 25, Hp = 40, ArmorMm = 4, HasCollider = false, Watertight = false, Displacement = 0.2f,
            ColorR = 0.72f, ColorG = 0.73f, ColorB = 0.72f, Metallic = 0.4f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "air_propeller", Name = "Air Propeller", Category = "Air", Kind = BlockKind.AirPropeller,
            Description = "Pulls the aircraft the way its arrow points, using engine power. Strong at low speed, weaker the faster you go. Its blades sweep 1.3 m around it, so leave room.",
            MassKg = 60, Hp = 60, ArmorMm = 5, HasCollider = false, Watertight = false,
            ColorR = 0.2f, ColorG = 0.2f, ColorB = 0.2f, Metallic = 0.5f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "air_propeller_large", Name = "Air Propeller: four-blade (3.4 m)", Category = "Air", Kind = BlockKind.AirPropeller, BladeRadiusM = 1.7f,
            Description = "A fighter's propeller: four broad blades 3.4 m across on a pointed spinner, the size the last and fastest propeller aircraft swung. The bigger disc pushes harder from the same engine power, above all at take-off and in a climb. Its blades sweep 1.7 m around it, so leave room (and long landing gear).",
            MassKg = 130, Hp = 80, ArmorMm = 5, HasCollider = false, Watertight = false,
            ColorR = 0.12f, ColorG = 0.12f, ColorB = 0.12f, Metallic = 0.4f, Roughness = 0.55f,
        },
        new BlockDef
        {
            Id = "aero_engine", Name = "Aero Engine", Category = "Air", Kind = BlockKind.Engine,
            Description = "A light, powerful engine built for aircraft: 800 kW for half a tonne. Thirsty, and lightly protected.",
            MassKg = 520, Hp = 90, ArmorMm = 8, PowerKw = 800, Watertight = false,
            ColorR = 0.34f, ColorG = 0.33f, ColorB = 0.3f, Metallic = 0.75f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "aero_engine_radial", Name = "Radial Engine (3×3×2)", Category = "Air", Kind = BlockKind.Engine, Size = new Int3(3, 3, 2), DragFace = 0.45f,
            Description = "A big air-cooled radial: eighteen cylinders in two rows inside a round cowling 1.4 m across, with cooling gills round the back. 1,500 kW for just under a tonne, and tough for an aero engine. Put a propeller in front of the middle of it. The cowling is the nose of the aircraft: build the fuselage on behind.",
            MassKg = 950, Hp = 220, ArmorMm = 10, PowerKw = 1500, Watertight = false,
            ColorR = 0.34f, ColorG = 0.33f, ColorB = 0.3f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "jet_engine", Name = "Jet Engine", Category = "Air", Kind = BlockKind.JetEngine,
            Description = "Pushes the way its arrow points with 16 kN, all on its own: it needs fuel but no other engine. Keeps pushing at any speed, so jets are fast. Point it up and it lifts.",
            MassKg = 600, Hp = 120, ArmorMm = 10, ThrustN = 16000, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_core", Name = "Jet Core", Category = "Air", Kind = BlockKind.JetCore,
            Description = "The heart of a jet built from parts: fuel burns here. It pushes the way its arrow points. In front of it (the arrow side) go compressor stages, a fan if you want one, then an intake; behind it, turbine stages, afterburner sections if you want them, then a nozzle. A well-built jet beats a pile of ready-made ones for push per tonne and per litre.",
            MassKg = 220, Hp = 140, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_intake", Name = "Jet Intake", Category = "Air", Kind = BlockKind.JetIntake,
            Description = "The front of a built jet: lets the air in. Fine below the speed of sound; past it, it chokes and the push falls away.",
            MassKg = 40, Hp = 60, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_intake_ramp", Name = "Ramp Intake", Category = "Air", Kind = BlockKind.JetIntake,
            Description = "A built jet's intake with an adjustable ramp: heavier, but it keeps feeding the engine well past the speed of sound.",
            MassKg = 100, Hp = 80, ArmorMm = 10, Watertight = false,
            HighSpeed = true,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_nozzle_large", Name = "Variable Nozzle: full size", Category = "Air", Kind = BlockKind.JetNozzle,
            Description = "A Variable Nozzle a metre across, the size of a real fighter engine's: it works exactly the same, but its petals reach out past its own cell. For full-size jets, with the tail built round it and the cells beside it left clear.",
            MassKg = 130, Hp = 100, ArmorMm = 10, Watertight = false,
            HighSpeed = true,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_nozzle_vectoring", Name = "Vectoring Nozzle: full size", Category = "Air", Kind = BlockKind.JetNozzle, VectorDeg = 20f, VectorYaw = true,
            Description = "A full-size Variable Nozzle on a swivel: it turns its exhaust up to 20° up, down and to the sides, so the engine itself helps the plane point its nose (thrust vectoring). That works even when it's too slow for its control surfaces to bite: tight turns and steep climbs at low speed. Heavier than a plain variable nozzle.",
            MassKg = 190, Hp = 100, ArmorMm = 10, Watertight = false,
            HighSpeed = true,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_nozzle_2d", Name = "Flat Vectoring Nozzle: full size", Category = "Air", Kind = BlockKind.JetNozzle, VectorDeg = 20f, Stealthy = true,
            Description = "A full-size nozzle with a flat, wide mouth and flaps above and below that swing the exhaust up to 20° up or down (thrust vectoring for pitch). The flat shape hides the hot engine from behind, so it counts as stealth skin. Works like a Variable Nozzle for the afterburner.",
            MassKg = 210, Hp = 100, ArmorMm = 10, Watertight = false,
            HighSpeed = true,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_fan", Name = "Jet Fan", Category = "Air", Kind = BlockKind.JetFan,
            Description = "Goes just behind a built jet's intake: a big fan blowing extra air round the engine (a turbofan). Much more push at low speed for 30% less fuel, but it fades as speed rises. Needs one more turbine stage.",
            MassKg = 160, Hp = 100, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_compressor", Name = "Compressor Stage", Category = "Air", Kind = BlockKind.JetCompressor,
            Description = "Squeezes the air in front of a Jet Core: more push and better fuel use, each stage a little less than the one before. Every two stages need a turbine stage behind the core to drive them.",
            MassKg = 60, Hp = 80, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_turbine", Name = "Turbine Stage", Category = "Air", Kind = BlockKind.JetTurbine,
            Description = "Goes behind a Jet Core and drives its compressors: one turbine stage for every two compressor stages, and one more for a fan. Too few and the engine runs weak.",
            MassKg = 70, Hp = 90, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_afterburner", Name = "Afterburner Section", Category = "Air", Kind = BlockKind.JetAfterburner,
            Description = "Goes behind a built jet's turbines: burns extra fuel in the exhaust when the throttle is all the way open. The first section adds 55% push, a second adds less; each drinks a lot of fuel. Needs a Variable Nozzle to give its all.",
            MassKg = 120, Hp = 100, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_nozzle", Name = "Jet Nozzle", Category = "Air", Kind = BlockKind.JetNozzle,
            Description = "The back of a built jet. Simple and light, but it can't open up for an afterburner (half the extra push) and loses some push past the speed of sound.",
            MassKg = 40, Hp = 70, ArmorMm = 10, Watertight = false,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "jet_nozzle_variable", Name = "Variable Nozzle", Category = "Air", Kind = BlockKind.JetNozzle,
            Description = "The back of a built jet: petals that open and close to suit the speed and the afterburner. Heavier, but it gets the afterburner's full push and works at any speed.",
            MassKg = 100, Hp = 80, ArmorMm = 10, Watertight = false,
            HighSpeed = true,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.32f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "rotor", Name = "Rotor", Category = "Air", Kind = BlockKind.Rotor,
            Description = "A helicopter rotor: lifts straight up along its arrow using engine power. The blades sweep 4.5 m around it, so keep the space clear. One big engine lifts about three tonnes.",
            MassKg = 250, Hp = 120, ArmorMm = 10, HasCollider = false, Watertight = false,
            ColorR = 0.22f, ColorG = 0.23f, ColorB = 0.22f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "lift_fan", Name = "Lift Fan", Category = "Air", Kind = BlockKind.LiftFan,
            Description = "A ducted fan that pushes along its arrow using engine power. Point four of them up at the corners for a drone or VTOL; they steer it by pushing harder on one side.",
            MassKg = 50, Hp = 60, ArmorMm = 6, Watertight = false, ColorR = 0.28f, ColorG = 0.3f, ColorB = 0.3f, Metallic = 0.7f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "gas_cell", Name = "Gas Cell", Category = "Air", Kind = BlockKind.GasCell,
            Description = "A bag of lifting gas: each one holds up 20 kg. Fill a big envelope with them for an airship. Shot full of holes, they leak their lift away.",
            MassKg = 4, Hp = 25, ArmorMm = 1, LiftKg = 20, Watertight = false, Displacement = 1f,
            ColorR = 0.78f, ColorG = 0.76f, ColorB = 0.68f, Metallic = 0.05f, Roughness = 0.8f,
        },
        new BlockDef
        {
            Id = "drone_core", Name = "Drone Core", Category = "Control", Kind = BlockKind.DroneCore,
            Description = "Lets it be flown or driven by remote instead of from a seat. You fly it from wherever you're standing (look at it and press E), so losing it costs no one.",
            MassKg = 30, Hp = 40, ArmorMm = 5, Watertight = false, ColorR = 0.2f, ColorG = 0.45f, ColorB = 0.32f, Metallic = 0.6f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "breech_40ac", Name = "40 mm Autocannon", Category = "Weapons", Kind = BlockKind.Breech, Breech = AutoCannon40,
            Description = "A quick-firing 40 mm: about three rounds a second, and it can point almost straight up. Load it with Flak to shoot down aircraft.",
            MassKg = 120, Hp = 90, ArmorMm = 15, Watertight = false, ColorR = 0.24f, ColorG = 0.25f, ColorB = 0.22f, Metallic = 0.8f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "bomb_rack", Name = "Bomb Rack", Category = "Weapons", Kind = BlockKind.BombRack, AmmoUnits = 1,
            Description = "Carries one 250 kg bomb, hung underneath. Drop it with B: the diamond on screen shows where it will land. Blows up if shot while loaded.",
            MassKg = 290, Hp = 60, ArmorMm = 5, HasCollider = false, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.28f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "missile_rail", Name = "Missile Rail", Category = "Weapons", Kind = BlockKind.MissileRail,
            Description = "Launches the missile built in front of it (the arrow side): line up missile parts on it, a motor and a warhead at least, and a seeker on the nose to guide it. Fire with F. Missiles are rebuilt at supply points.",
            MassKg = 40, Hp = 60, ArmorMm = 8, Watertight = false, ColorR = 0.32f, ColorG = 0.33f, ColorB = 0.3f, Metallic = 0.7f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "seeker_optical", Name = "Optical Seeker", Category = "Weapons", Kind = BlockKind.MissileSeeker, Seeker = SeekerKind.Optical,
            Description = "Missile nose. The missile flies to wherever you keep the crosshair, so steer it all the way in. Works against anything.",
            MassKg = 15, Hp = 20, ArmorMm = 2, HasCollider = false, Watertight = false, ColorR = 0.25f, ColorG = 0.28f, ColorB = 0.32f, Metallic = 0.6f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "seeker_top", Name = "Top-Attack Seeker", Category = "Weapons", Kind = BlockKind.MissileSeeker, Seeker = SeekerKind.TopAttack,
            Description = "Missile nose. Flies to your crosshair like the optical seeker, but climbs on the way and dives onto the target from above, where a tank's armor is thinnest. Needs a few hundred meters to climb; closer in it hits head-on. Smoke between it and the target blinds it.",
            MassKg = 17, Hp = 20, ArmorMm = 2, HasCollider = false, Watertight = false, ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.24f, Metallic = 0.5f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "seeker_radar", Name = "Radar Seeker", Category = "Weapons", Kind = BlockKind.MissileSeeker, Seeker = SeekerKind.Radar,
            Description = "Missile nose. Locks on to the enemy aircraft nearest your crosshair and chases it on its own (fire and forget). Can't see ground targets.",
            MassKg = 18, Hp = 20, ArmorMm = 2, HasCollider = false, Watertight = false, ColorR = 0.85f, ColorG = 0.85f, ColorB = 0.8f, Metallic = 0.2f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "missile_warhead", Name = "Warhead", Category = "Weapons", Kind = BlockKind.MissileWarhead,
            Description = "Missile part: the bang. Each one adds damage and blast size, and weight.",
            MassKg = 35, Hp = 30, ArmorMm = 3, HasCollider = false, Watertight = false,
            DeathExplosionDamage = 260, DeathExplosionRadiusM = 2f,
            ColorR = 0.45f, ColorG = 0.42f, ColorB = 0.2f, Metallic = 0.5f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "missile_motor", Name = "Rocket Motor", Category = "Weapons", Kind = BlockKind.MissileMotor,
            Description = "Missile part: thrust. Each motor adds push and burns a little longer, for more speed and range.",
            MassKg = 30, Hp = 30, ArmorMm = 3, HasCollider = false, Watertight = false,
            DeathExplosionDamage = 90, DeathExplosionRadiusM = 1.2f,
            ColorR = 0.6f, ColorG = 0.6f, ColorB = 0.58f, Metallic = 0.5f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "missile_fins", Name = "Missile Fins", Category = "Weapons", Kind = BlockKind.MissileFins,
            Description = "Missile part: steering. More fins turn harder. A guided missile without fins can't turn at all.",
            MassKg = 6, Hp = 20, ArmorMm = 2, HasCollider = false, Watertight = false,
            ColorR = 0.4f, ColorG = 0.42f, ColorB = 0.4f, Metallic = 0.6f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "ammo_flak", Name = "Flak Rack", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.Flak,
            AmmoUnits = 24,
            Description = "Air-burst shells for any gun: they go off when they pass close to an aircraft, or at the range you're aiming at, filling the sky with shrapnel. Explodes if destroyed while loaded.",
            MassKg = 120, Hp = 70, ArmorMm = 5, Watertight = false, ColorR = 0.35f, ColorG = 0.38f, ColorB = 0.42f, Metallic = 0.5f, Roughness = 0.5f,
        },

        // Power
        new BlockDef
        {
            Id = "generator", Name = "Generator", Category = "Power", Kind = BlockKind.Generator,
            Description = "Makes 1.5 MW of electricity for railguns and lasers, burning fuel while it charges. The charge is kept in Capacitor Banks.",
            MassKg = 400, Hp = 110, ArmorMm = 10, ElectricKw = 1500,
            ColorR = 0.36f, ColorG = 0.38f, ColorB = 0.42f, Metallic = 0.7f, Roughness = 0.45f, Watertight = false,
        },
        new BlockDef
        {
            Id = "capacitor", Name = "Capacitor Bank", Category = "Power", Kind = BlockKind.Capacitor,
            Description = "Holds 12 MJ of charge. A railgun takes a big gulp every shot, so a few of these let it fire as fast as it reloads. Discharges with a bang if it's destroyed.",
            MassKg = 220, Hp = 70, ArmorMm = 8, StoreMJ = 12, DeathExplosionDamage = 150, DeathExplosionRadiusM = 1.5f,
            ColorR = 0.2f, ColorG = 0.3f, ColorB = 0.42f, Metallic = 0.6f, Roughness = 0.4f, Watertight = false,
        },
        new BlockDef
        {
            Id = "reactor", Name = "Fusion Reactor (3×3×3)", Category = "Power", Kind = BlockKind.Reactor, Size = new Int3(3, 3, 3),
            Description = "Makes 40 MW of electricity with no fuel at all: enough to keep lasers burning and railguns firing. Bury it deep and armor it well: if it's destroyed it goes up in an enormous blast.",
            MassKg = 22000, Hp = 1400, ArmorMm = 60, ElectricKw = 40000, DeathExplosionDamage = 9000, DeathExplosionRadiusM = 26f,
            ColorR = 0.3f, ColorG = 0.33f, ColorB = 0.38f, Metallic = 0.8f, Roughness = 0.35f,
        },

        // Modern and future weapons
        new BlockDef
        {
            Id = "rail_breech", Name = "Railgun Breech", Category = "Weapons", Kind = BlockKind.Breech, Breech = Rail40,
            Description = "Throws 40 mm slugs at 4 to 8 km/s with magnets: dead straight, there almost as you fire, and very hard-hitting. Put Rail Segments in front (the arrow side) and feed it slugs from AP racks. Every shot takes 20 MJ, so it needs a Generator or Reactor and Capacitor Banks.",
            MassKg = 900, Hp = 220, ArmorMm = 40, Watertight = false,
            ColorR = 0.2f, ColorG = 0.22f, ColorB = 0.26f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "rail", Name = "Rail Segment", Category = "Weapons", Kind = BlockKind.Barrel, BarrelTag = "rail",
            Description = "Goes in a straight line in front of a Railgun Breech. Each one adds speed and punch, like barrels on a gun.",
            MassKg = 110, Hp = 100, ArmorMm = 20, HasCollider = false, Watertight = false,
            ColorR = 0.22f, ColorG = 0.23f, ColorB = 0.27f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "laser_emitter", Name = "Laser Emitter", Category = "Weapons", Kind = BlockKind.Breech, Breech = Laser,
            Description = "A beam that burns through whatever it touches at the speed of light: no drop, no lead, no ammo. Needs a Focusing Lens in front and a lot of power (5 MW while it fires). Its gunners burn incoming missiles and bombs out of the sky first.",
            MassKg = 450, Hp = 120, ArmorMm = 20, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.36f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "laser_lens", Name = "Focusing Lens", Category = "Weapons", Kind = BlockKind.Barrel, BarrelTag = "lens",
            Description = "Goes in front of a Laser Emitter. Each one focuses the beam further, so it keeps its full strength out to a longer range.",
            MassKg = 40, Hp = 50, ArmorMm = 10, HasCollider = false, Watertight = false,
            ColorR = 0.32f, ColorG = 0.34f, ColorB = 0.38f, Metallic = 0.7f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "breech_20gat", Name = "20 mm Gatling (CIWS)", Category = "Weapons", Kind = BlockKind.Breech, Breech = Gatling20,
            Description = "A spinning gun firing fifty rounds a second, made for shooting down missiles and bombs: its gunners go after anything incoming first. Put a barrel or three in front.",
            MassKg = 280, Hp = 100, ArmorMm = 15, Watertight = false,
            ColorR = 0.8f, ColorG = 0.8f, ColorB = 0.78f, Metallic = 0.4f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "rocket_pod", Name = "Rocket Launcher", Category = "Weapons", Kind = BlockKind.Breech, Breech = Rocket122,
            Description = "Rocket artillery. Put Launch Tubes in front of it (the arrow side): each adds two rockets to a salvo. Feed it from HE racks, aim at the ground kilometers away, and it ripples off the whole salvo.",
            MassKg = 350, Hp = 120, ArmorMm = 15, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.27f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "rocket_tube", Name = "Launch Tubes", Category = "Weapons", Kind = BlockKind.Barrel, BarrelTag = "tube",
            Description = "A pack of two rocket tubes, in a line in front of a Rocket Launcher.",
            MassKg = 70, Hp = 60, ArmorMm = 6, HasCollider = false, Watertight = false,
            ColorR = 0.33f, ColorG = 0.35f, ColorB = 0.3f, Metallic = 0.5f, Roughness = 0.55f,
        },
        new BlockDef
        {
            Id = "vls_strike", Name = "VLS Cell: Strike Missile", Category = "Weapons", Kind = BlockKind.VlsCell, Vls = VlsLoad.Strike, AmmoUnits = 1,
            Description = "A cruise missile in a deck cell, launched straight up. It flies itself to the spot under your crosshair when you fire (up to about 12 km), skims in low and lands a huge warhead. Nothing may sit on its hatch. Fire with F.",
            MassKg = 900, Hp = 90, ArmorMm = 12, Watertight = false,
            ColorR = 0.36f, ColorG = 0.38f, ColorB = 0.38f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "vls_sam", Name = "VLS Cell: Air-Defense Missile", Category = "Weapons", Kind = BlockKind.VlsCell, Vls = VlsLoad.Sam, AmmoUnits = 1,
            Description = "An anti-aircraft missile in a deck cell, launched straight up. It locks on to the enemy aircraft nearest your crosshair and runs it down on its own. Nothing may sit on its hatch. Fire with F.",
            MassKg = 260, Hp = 70, ArmorMm = 12, Watertight = false,
            ColorR = 0.36f, ColorG = 0.38f, ColorB = 0.38f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "sam_launcher", Name = "SAM Box Launcher (3×5×7)", Category = "Weapons", Kind = BlockKind.VlsCell, Vls = VlsLoad.Sam, Size = new Int3(3, 5, 7),
            AmmoUnits = BoxLauncher.Canisters, LaunchTiltDeg = 60f,
            Description = "Six air-defence missiles in sealed canisters, in a box raised 30 degrees toward the front, like a modern truck-mounted launcher. Each one locks on to the enemy aircraft nearest your crosshair and runs it down like a VLS air-defence missile. Stand it upright with nothing in front of the canister mouths. Reloads at supply points. Fire with F.",
            MassKg = 2400, Hp = 300, ArmorMm = 8, Watertight = false,
            ColorR = 0.36f, ColorG = 0.38f, ColorB = 0.33f, Metallic = 0.5f, Roughness = 0.55f,
        },

        // Buildings
        new BlockDef
        {
            Id = "foundation", Name = "Foundation", Category = "Structure", Kind = BlockKind.Foundation,
            Description = "A concrete footing set into the ground. A design with one anywhere on its bottom row is a building: it stays where it's put and needs no driver, engine or wheels, and its gunners still fight. Lay a floor of them.",
            MassKg = 300, Hp = 500, ArmorMm = 60, HeVulnerability = 0.7f,
            ColorR = 0.5f, ColorG = 0.49f, ColorB = 0.46f, Metallic = 0f, Roughness = 0.95f,
        },
        new BlockDef
        {
            Id = "concrete", Name = "Concrete", Category = "Structure", Kind = BlockKind.Armor, Unpainted = true,
            Description = "Reinforced concrete, with the marks of the timber boards it was poured against: heavy and cheap, and it shrugs off blast better than steel. For bunkers, walls and buildings (press V for its shapes).",
            MassKg = 260, Hp = 380, ArmorMm = 70, HeVulnerability = 0.7f,
            ColorR = 0.62f, ColorG = 0.61f, ColorB = 0.57f, Metallic = 0f, Roughness = 0.95f,
        },
        new BlockDef
        {
            Id = "brick", Name = "Brick", Category = "Structure", Kind = BlockKind.Armor, Unpainted = true,
            Description = "Brick laid in courses: houses, barns, garden walls. Stops bullets, not shells: a tank gun goes through and blast knocks it down (press V for its shapes).",
            MassKg = 220, Hp = 240, ArmorMm = 35, HeVulnerability = 1.1f,
            ColorR = 0.55f, ColorG = 0.31f, ColorB = 0.23f, Metallic = 0f, Roughness = 0.95f,
        },
        new BlockDef
        {
            Id = "timber", Name = "Timber", Category = "Structure", Kind = BlockKind.Armor, Unpainted = true,
            Description = "Boarded timber: barns, sheds, floors and gables. Light and weak; little stops anything (press V for its shapes).",
            MassKg = 60, Hp = 110, ArmorMm = 6, HeVulnerability = 1.4f,
            ColorR = 0.42f, ColorG = 0.31f, ColorB = 0.21f, Metallic = 0f, Roughness = 0.9f,
        },
        new BlockDef
        {
            Id = "roof_tile", Name = "Roof Tiles", Category = "Structure", Kind = BlockKind.Armor, Unpainted = true,
            Description = "Clay tiles on battens: the sloped roofs of houses (use its slope shapes, V). Light; shells go straight through.",
            MassKg = 90, Hp = 90, ArmorMm = 4, HeVulnerability = 1.4f,
            ColorR = 0.5f, ColorG = 0.24f, ColorB = 0.17f, Metallic = 0f, Roughness = 0.85f,
        },
        new BlockDef
        {
            Id = "earth", Name = "Earth", Category = "Structure", Kind = BlockKind.Armor, Unpainted = true,
            Description = "Packed earth, grassed over on top: berms banked up against bunker walls, ramps, revetments round gun pits. It soaks up blast far better than its thickness suggests, and it's what makes a bunker hard to spot (press V for slopes).",
            MassKg = 200, Hp = 320, ArmorMm = 45, HeVulnerability = 0.5f,
            ColorR = 0.4f, ColorG = 0.33f, ColorB = 0.24f, Metallic = 0f, Roughness = 1f,
        },
        new BlockDef
        {
            Id = "corrugated", Name = "Corrugated Steel", Category = "Structure", Kind = BlockKind.Armor,
            Description = "Corrugated sheet steel on a light frame: huts, sheds, hangars, container walls and the cabins of guard towers. Light and cheap; it keeps the rain out, not bullets (press V for roof slopes).",
            MassKg = 25, Hp = 60, ArmorMm = 2, HeVulnerability = 1.3f, Watertight = true,
            ColorR = 0.5f, ColorG = 0.52f, ColorB = 0.5f, Metallic = 0.5f, Roughness = 0.6f,
        },

        // Field fortification
        new BlockDef
        {
            Id = "sandbags", Name = "Sandbags", Category = "Structure", Kind = BlockKind.Fieldwork, Unpainted = true,
            Description = "Sandbags stacked three courses high, the way soldiers wall in a gun pit, a doorway or a window. Stops bullets and splinters and soaks up blast; a direct hit from a tank gun still goes through.",
            MassKg = 200, Hp = 160, ArmorMm = 40, HeVulnerability = 0.6f,
            ColorR = 0.6f, ColorG = 0.55f, ColorB = 0.42f, Metallic = 0f, Roughness = 1f,
        },
        new BlockDef
        {
            Id = "hesco", Name = "Barrier Basket (2×3×2)", Category = "Structure", Kind = BlockKind.Fieldwork, Size = new Int3(2, 3, 2), Unpainted = true,
            Description = "A wire-mesh basket a metre square and 1.5 m tall, lined with fabric and filled with earth: the walls of a modern forward base, built in an afternoon. Very hard to knock down; set them in lines.",
            MassKg = 2400, Hp = 1400, ArmorMm = 120, HeVulnerability = 0.4f,
            ColorR = 0.62f, ColorG = 0.57f, ColorB = 0.44f, Metallic = 0f, Roughness = 1f,
        },
        new BlockDef
        {
            Id = "wire", Name = "Barbed Wire Coil", Category = "Structure", Kind = BlockKind.Fieldwork, Unpainted = true,
            Description = "Coils of razor wire on a stake, laid in lines round a position. People can't get through it; anything heavy rolls over it.",
            MassKg = 8, Hp = 20, ArmorMm = 0, Watertight = false,
            ColorR = 0.45f, ColorG = 0.45f, ColorB = 0.44f, Metallic = 0.8f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "camo_net", Name = "Camouflage Net (5×1×5)", Category = "Structure", Kind = BlockKind.Fieldwork, Size = new Int3(5, 1, 5),
            Description = "A net hung with strips of cloth, stretched over a gun pit or a parked vehicle. It takes the design's paint job. Nothing solid: it hides, it doesn't protect.",
            MassKg = 60, Hp = 40, ArmorMm = 0, HasCollider = false, Watertight = false,
            ColorR = 0.33f, ColorG = 0.36f, ColorB = 0.24f, Metallic = 0f, Roughness = 1f,
        },
        new BlockDef
        {
            Id = "cupola", Name = "Armored Cupola (3×2×3)", Category = "Structure", Kind = BlockKind.Fieldwork, Size = new Int3(3, 2, 3),
            Description = "A cast-steel observation dome 1.5 m across with vision slits all round, set into a bunker roof. Counts as two periscopes (everything aboard spots further) and it's very hard to crack.",
            MassKg = 3500, Hp = 900, ArmorMm = 180, HeVulnerability = 0.6f,
            ColorR = 0.4f, ColorG = 0.41f, ColorB = 0.38f, Metallic = 0.6f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "post", Name = "Steel Post", Category = "Structure", Kind = BlockKind.Fieldwork, Unpainted = true,
            Description = "A steel pole a cell tall: legs for guard towers, masts, net and light poles. Stack them for taller ones.",
            MassKg = 15, Hp = 40, ArmorMm = 6, Watertight = false,
            ColorR = 0.38f, ColorG = 0.39f, ColorB = 0.37f, Metallic = 0.7f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "fence", Name = "Chain-Link Fence", Category = "Structure", Kind = BlockKind.Fieldwork, Unpainted = true,
            Description = "A chain-link panel on a post, a cell wide: fence lines round compounds and depots. Stack two for a full-height fence with barbed wire on top.",
            MassKg = 10, Hp = 30, ArmorMm = 1, Watertight = false,
            ColorR = 0.55f, ColorG = 0.56f, ColorB = 0.55f, Metallic = 0.8f, Roughness = 0.45f,
        },

        // Heavy weapons
        new BlockDef
        {
            Id = "siege_mortar", Name = "420 mm Siege Mortar (3×3×3)", Category = "Weapons", Kind = BlockKind.Breech, Breech = SiegeMortar420, Size = new Int3(3, 3, 3),
            Description = "A heavy weapon: a one-tonne bomb lobbed high to plunge onto targets kilometers away, with a blast like a reactor going up. Two or three Heavy Barrels in front, fed from HE Shell Magazines. Full rate from a building; on a land vehicle it fires only stopped and braced on Stabilizers, and slower.",
            MassKg = 32000, Hp = 1600, ArmorMm = 60, Watertight = false,
            ColorR = 0.24f, ColorG = 0.25f, ColorB = 0.23f, Metallic = 0.8f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "heavy_rail_breech", Name = "Heavy Railgun Breech (3×3×3)", Category = "Weapons", Kind = BlockKind.Breech, Breech = HeavyRail, Size = new Int3(3, 3, 3),
            Description = "A heavy weapon: a 120 mm slug at 6 to 11 km/s that goes through anything. Rail Segments in front, slugs from AP Shell Magazines, and 150 MJ a shot (a reactor's work). Full rate from a building; on a land vehicle only stopped and braced.",
            MassKg = 26000, Hp = 1400, ArmorMm = 60, Watertight = false,
            ColorR = 0.2f, ColorG = 0.22f, ColorB = 0.26f, Metallic = 0.85f, Roughness = 0.3f,
        },
        new BlockDef
        {
            Id = "laser_battery", Name = "Laser Battery (3×3×2)", Category = "Weapons", Kind = BlockKind.Breech, Breech = LaserBattery, Size = new Int3(3, 3, 2),
            Description = "A heavy weapon: a big beam that burns missiles, bombs and aircraft out of the sky out to three or four kilometers, and anything else it's pointed at. Focusing Lenses in front, and 25 MW while it fires. Full rate from a building; on a land vehicle only stopped and braced.",
            MassKg = 9000, Hp = 700, ArmorMm = 30, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.36f, Metallic = 0.75f, Roughness = 0.35f,
        },
        new BlockDef
        {
            Id = "breech_128flak", Name = "128 mm Heavy Flak", Category = "Weapons", Kind = BlockKind.Breech, Breech = HeavyFlak128,
            Description = "A heavy anti-aircraft gun: flak only, and its gunners only ever shoot at aircraft, out to several kilometers with bursts the size of a house. A long run of Heavy Barrels in front (eight or so), fed from a Flak Magazine. Full rate from a building; on a land vehicle only stopped and braced.",
            MassKg = 2600, Hp = 500, ArmorMm = 40, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.28f, Metallic = 0.8f, Roughness = 0.4f,
        },
        new BlockDef
        {
            Id = "mortar_160", Name = "160 mm Heavy Mortar", Category = "Weapons", Kind = BlockKind.Breech, Breech = Mortar160,
            Description = "A heavy mortar: lobs a 40 kg bomb high onto targets several kilometers away, every six seconds. Two Heavy Barrels in front, fed from HE racks or magazines. Full rate from a building; on a land vehicle only stopped and braced.",
            MassKg = 1800, Hp = 300, ArmorMm = 25, Watertight = false,
            ColorR = 0.26f, ColorG = 0.28f, ColorB = 0.24f, Metallic = 0.8f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "magazine_flak", Name = "Flak Magazine (2×2×2)", Category = "Ammo", Kind = BlockKind.AmmoRack, Ammo = AmmoType.Flak, Size = new Int3(2, 2, 2),
            AmmoUnits = 768,
            Description = "Air-burst shells in bulk: 192 for a 128 mm heavy flak gun. If it goes up, so does whatever it's in.",
            MassKg = 6000, Hp = 600, ArmorMm = 10, Watertight = false, ColorR = 0.35f, ColorG = 0.38f, ColorB = 0.42f,
            Metallic = 0.5f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "dozer_blade", Name = "Dozer Blade (3×2×1)", Category = "Mobility", Kind = BlockKind.DozerBlade, Size = new Int3(3, 2, 1),
            Description = "A bulldozer blade, on push arms. Mount it across the front, with its bottom row level with the tracks or wheels (put two or three side by side to be wider than the tracks). The driver lowers it with K: driving forward, it then cuts 25 cm below the tracks and shoves the earth ahead in a heap that grows as you go, which slows you. Each pass goes deeper, so you dig ramps, trenches and firing pits. Raised, it rides above the ground and pushes loose earth and heaps without digging. Heavy steel: it's armor too.",
            MassKg = 900, Hp = 450, ArmorMm = 35, HasCollider = false, Watertight = false,
            ColorR = 0.62f, ColorG = 0.5f, ColorB = 0.17f, Metallic = 0.65f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "stabilizer", Name = "Stabilizer", Category = "Mobility", Kind = BlockKind.Stabilizer,
            Description = "An outrigger with a spade. When the vehicle stops, these swing down and brace it against the ground, so it can fire heavy weapons. A land vehicle needs two or more.",
            MassKg = 180, Hp = 120, ArmorMm = 15, HasCollider = false, Watertight = false,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.28f, Metallic = 0.7f, Roughness = 0.5f,
        },

        // Interior
        new BlockDef
        {
            Id = "bunk", Name = "Bunk (2×1×4)", Category = "Interior", Kind = BlockKind.Bunk, Size = new Int3(2, 1, 4),
            Description = "A bed. Walk up and press E to rest: you're healed, and if you fall you come back here instead of at the depot (while it stands).",
            MassKg = 60, Hp = 60, ArmorMm = 3, HasCollider = false, Watertight = false,
            ColorR = 0.32f, ColorG = 0.36f, ColorB = 0.28f, Metallic = 0.3f, Roughness = 0.8f,
        },
        new BlockDef
        {
            Id = "first_aid", Name = "First Aid Station", Category = "Interior", Kind = BlockKind.FirstAid,
            Description = "A medical cabinet on the wall (against the back face). Anyone standing near it is patched up.",
            MassKg = 15, Hp = 30, ArmorMm = 2, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.88f, ColorG = 0.88f, ColorB = 0.85f, Metallic = 0.2f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "weapon_locker", Name = "Weapon Locker (2×4×1)", Category = "Interior", Kind = BlockKind.Locker, Size = new Int3(2, 4, 1),
            Description = "A rack of rifles and rockets behind a mesh door. Stand next to it to restock.",
            MassKg = 120, Hp = 90, ArmorMm = 4, Watertight = false,
            ColorR = 0.3f, ColorG = 0.34f, ColorB = 0.3f, Metallic = 0.6f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "workbench", Name = "Workbench (4×2×2)", Category = "Interior", Kind = BlockKind.Workbench, Size = new Int3(4, 2, 2),
            Description = "Tools, a vise and spares: a repair bay. Your vehicles parked within 14 m are patched up and have shot-away blocks rebuilt, one at a time. On a vehicle it makes a repair truck.",
            MassKg = 220, Hp = 120, ArmorMm = 5, Watertight = false,
            ColorR = 0.45f, ColorG = 0.33f, ColorB = 0.2f, Metallic = 0.3f, Roughness = 0.7f,
        },
        new BlockDef
        {
            Id = "supply_crate", Name = "Supply Crates (2×2×2)", Category = "Interior", Kind = BlockKind.SupplyCrate, Size = new Int3(2, 2, 2),
            Description = "Shells, fuel and spares: a supply point. Your vehicles parked within 14 m are rearmed and refuelled, and people restock. On a truck it makes a supply truck. Burns if hit.",
            MassKg = 400, Hp = 120, ArmorMm = 5, Watertight = false, DeathExplosionDamage = 300, DeathExplosionRadiusM = 3f,
            ColorR = 0.42f, ColorG = 0.4f, ColorB = 0.27f, Metallic = 0.1f, Roughness = 0.85f,
        },

        // Interior
        new BlockDef
        {
            Id = "door", Name = "Door (2×4)", Category = "Interior", Kind = BlockKind.Door, Size = new Int3(2, 4, 1),
            Description = "A sliding door 1 m wide and 2 m tall, for getting about inside ships, bunkers and big machines. It opens by itself when someone walks up to it and shuts behind them. Watertight when shut, so it can sit in a bulkhead.",
            MassKg = 180, Hp = 180, ArmorMm = 12, HasCollider = false, ColorR = 0.4f, ColorG = 0.42f, ColorB = 0.44f, Metallic = 0.7f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "stairs", Name = "Stairs", Category = "Interior", Kind = BlockKind.Stairs, Shape = BlockShape.Wedge,
            Description = "A flight of four steps rising one cell, toward the back. Put them in a line, each one up and back from the last, for a staircase between decks.",
            MassKg = 30, Hp = 60, ArmorMm = 5, Watertight = false, ColorR = 0.36f, ColorG = 0.37f, ColorB = 0.38f, Metallic = 0.7f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "lamp", Name = "Lamp", Category = "Interior", Kind = BlockKind.Lamp,
            Description = "A caged light fitting. Unturned it hangs from the ceiling; turn it to fix it to a wall. It lights the space around it when you're near.",
            MassKg = 4, Hp = 15, ArmorMm = 2, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.3f, ColorG = 0.31f, ColorB = 0.3f, Metallic = 0.6f, Roughness = 0.5f,
        },

        // Details
        new BlockDef
        {
            Id = "hatch", Name = "Hatch", Category = "Details", Kind = BlockKind.Detail,
            Description = "A crew hatch. Look at it from outside and press E to climb in to the nearest seat; getting out, you come out through it.",
            MassKg = 25, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.27f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "periscope", Name = "Periscope", Category = "Details", Kind = BlockKind.Detail,
            Description = "A vision block. Each periscope (up to two) lets the crew spot enemies 15% further away.",
            MassKg = 12, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.25f, ColorG = 0.27f, ColorB = 0.24f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "headlight", Name = "Headlight", Category = "Details", Kind = BlockKind.Detail,
            Description = "A lamp in a wire guard, facing forward. H turns the lights on and off.",
            MassKg = 6, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.3f, ColorG = 0.3f, ColorB = 0.3f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "toolbox", Name = "Stowage Box", Category = "Details", Kind = BlockKind.Detail,
            Description = "A box of tools. With crew aboard and no one shooting at it for a few seconds, each box (up to three) lets them patch damaged blocks back up. They can't rebuild what's been shot away.",
            MassKg = 30, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.33f, ColorG = 0.36f, ColorB = 0.27f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "spare_tracks", Name = "Spare Track Links", Category = "Details", Kind = BlockKind.Detail,
            Description = "Spare links hung on the armor. With crew aboard and out of the fight, they refit a lost track or wheel every 20 seconds (faster with two sets).",
            MassKg = 40, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.2f, ColorG = 0.2f, ColorB = 0.2f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "antenna", Name = "Antenna", Category = "Details", Kind = BlockKind.Detail,
            Description = "A radio antenna. Each one (up to three) on a vehicle with a command console reaches 1 km further with orders.",
            MassKg = 4, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.2f, ColorG = 0.2f, ColorB = 0.2f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "exhaust_stacks", Name = "Exhaust Stacks", Category = "Details", Kind = BlockKind.Detail,
            Description = "A row of six short exhaust pipes swept back, for the side of a piston engine's cowling, where a propeller fighter's engine breathes out.",
            MassKg = 5, Hp = 20, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.2f, ColorG = 0.17f, ColorB = 0.15f, Metallic = 0.7f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "formation_light", Name = "Formation Light Strip", Category = "Details", Kind = BlockKind.Detail,
            Description = "A thin strip of soft green light set into the skin, so a wingman can keep station at night. Lay them along the fuselage, the wingtips and the fins.",
            MassKg = 1, Hp = 10, ArmorMm = 2, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.3f, Metallic = 0.4f, Roughness = 0.5f,
        },
        new BlockDef
        {
            Id = "railing", Name = "Railing", Category = "Details", Kind = BlockKind.Detail,
            Description = "A guard rail along the back edge of the cell: decks, walkways, roofs. It keeps people from walking off the edge.",
            MassKg = 8, Hp = 25, ArmorMm = 3, HasCollider = true, Watertight = false, Displacement = 0f,
            ColorR = 0.55f, ColorG = 0.57f, ColorB = 0.58f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "ladder", Name = "Ladder", Category = "Interior", Kind = BlockKind.Detail,
            Description = "Rungs against the back face: walk up to it and push forward to climb, back to climb down, Space to let go. Stack them for a tall climb, inside or out.",
            MassKg = 10, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.5f, ColorG = 0.52f, ColorB = 0.53f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "countermeasures", Name = "Flare & Chaff Launcher", Category = "Details", Kind = BlockKind.Detail,
            Description = "Fires flares and chaff by itself when a radar-guided missile closes in: each salvo has about a two in three chance of throwing it off. One salvo per launcher, reloaded at supply points (airstrips, helipads and depots), so carry two or three. Optical and top-attack missiles aren't fooled: smoke is the answer to those.",
            AmmoUnits = 1, MassKg = 20, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.27f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "smoke_launcher", Name = "Smoke Launchers", Category = "Details", Kind = BlockKind.Detail,
            Description = "A rack of three smoke dischargers. Z fires every rack, throwing a wall of smoke ahead that gunners can't see through. AI crews fire them when they're hit hard. Reloaded at supply points.",
            AmmoUnits = 1, MassKg = 18, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.3f, ColorG = 0.32f, ColorB = 0.27f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "exhaust", Name = "Exhaust", Category = "Details", Kind = BlockKind.Detail,
            Description = "A muffler and pipe: it puffs smoke when the engine works hard.",
            MassKg = 15, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.25f, ColorG = 0.24f, ColorB = 0.22f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "searchlight", Name = "Searchlight", Category = "Details", Kind = BlockKind.Detail,
            Description = "A big lamp on a turning yoke. With the lights on (H) it follows wherever the crew are aiming.",
            MassKg = 30, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.45f, ColorG = 0.47f, ColorB = 0.48f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "vent", Name = "Vent Grille", Category = "Details", Kind = BlockKind.Detail,
            Description = "Louvers that let smoke out: each vent (up to three) makes fires aboard burn out sooner.",
            MassKg = 8, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.22f, ColorG = 0.22f, ColorB = 0.22f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "grab_handles", Name = "Grab Handles", Category = "Details", Kind = BlockKind.Detail,
            Description = "Handles to climb by: walk up and push toward them to climb onto the vehicle, like a ladder.",
            MassKg = 3, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.5f, ColorG = 0.5f, ColorB = 0.5f, Metallic = 0.5f, Roughness = 0.6f,
        },
        new BlockDef
        {
            Id = "stowage_rack", Name = "Stowage Rack", Category = "Details", Kind = BlockKind.Detail,
            Description = "A rack of kit. Counts as a toolbox for field repairs.",
            MassKg = 25, Hp = 25, ArmorMm = 3, HasCollider = false, Watertight = false, Displacement = 0f,
            ColorR = 0.28f, ColorG = 0.3f, ColorB = 0.22f, Metallic = 0.5f, Roughness = 0.6f,
        },

        // Moving parts: hinges, pistons and rams, lift rails, turntables, and a crane's winch, pulley head and hook.
        new BlockDef
        {
            Id = "hinge", Name = "Hinge", Category = "Moving", Kind = BlockKind.Hinge,
            Motion = new MotionSpec { Kind = MotionKind.Swing, Min = -90, Max = 90, Speed = 60, LoadKg = 2000 },
            Description = "A powered knuckle hinge. Everything built on its top face swings round the pin through its middle, up to 90° " +
                          "either way: hatches, doors, canopy lids, small ramps. Point the top at what should swing; the pin runs across it.",
            MassKg = 60, Hp = 120, ArmorMm = 20, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "hinge_heavy", Name = "Heavy Hinge (2×1×1)", Category = "Moving", Kind = BlockKind.Hinge, Size = new Int3(2, 1, 1),
            Motion = new MotionSpec { Kind = MotionKind.Swing, Min = -90, Max = 90, Speed = 20, LoadKg = 40000 },
            Description = "A metre-wide hinge with a hydraulic drive at each end, for heavy sections: landing ramps, drawbridges, " +
                          "folding wings, a crane's boom. Swings up to 90° either way.",
            MassKg = 600, Hp = 400, ArmorMm = 30, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "piston", Name = "Piston", Category = "Moving", Kind = BlockKind.Piston,
            Motion = new MotionSpec { Kind = MotionKind.Slide, Min = 0, Max = 1f, Speed = 0.5f, LoadKg = 3000, Stages = 2 },
            Description = "A three-stage hydraulic cylinder: pushes what's built on its top face straight out by up to 1 m. " +
                          "Raising masts and antennas, pushing hatches open, small lifts.",
            MassKg = 90, Hp = 120, ArmorMm = 20, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "ram_heavy", Name = "Heavy Ram (2×2×2)", Category = "Moving", Kind = BlockKind.Piston, Size = new Int3(2, 2, 2),
            Motion = new MotionSpec { Kind = MotionKind.Slide, Min = 0, Max = 3f, Speed = 0.4f, LoadKg = 60000, Stages = 3 },
            Description = "A big telescoping ram: pushes what's built on its top straight out by up to 3 m, in four stages. Several " +
                          "under one platform lift a tank, or a jet on a carrier's lift.",
            MassKg = 1500, Hp = 600, ArmorMm = 40, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "lift_rail", Name = "Lift Rail (1×4×1)", Category = "Moving", Kind = BlockKind.LiftRail, Size = new Int3(1, 4, 1),
            Motion = new MotionSpec { Kind = MotionKind.Slide, Min = 0, Max = 1.45f, Speed = 1f, LoadKg = 20000 },
            Description = "A 2 m guide column with a carriage that climbs it on a toothed rack. What's built on the carriage's face " +
                          "rides up and down; stack rails end to end for a longer climb. Elevators, and the lifts on a carrier's side.",
            MassKg = 400, Hp = 300, ArmorMm = 25, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "turntable", Name = "Turntable", Category = "Moving", Kind = BlockKind.Turntable,
            Motion = new MotionSpec { Kind = MotionKind.Spin, Speed = 60, LoadKg = 1500 },
            Description = "A geared slewing ring with its drive: turns what's built on top all the way round. Searchlights, radar " +
                          "platforms, small cranes. (A turret ring turns where the gunner aims; this turns on its own keys.)",
            MassKg = 80, Hp = 150, ArmorMm = 25, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "turntable_large", Name = "Large Turntable (3×1×3)", Category = "Moving", Kind = BlockKind.Turntable, Size = new Int3(3, 1, 3),
            Motion = new MotionSpec { Kind = MotionKind.Spin, Speed = 20, LoadKg = 50000 },
            Description = "A 1.5 m slewing ring with two drives: turns heavy things all the way round. Deck cranes, big radar " +
                          "platforms, a rotating gun deck.",
            MassKg = 1800, Hp = 600, ArmorMm = 40, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "winch", Name = "Winch", Category = "Moving", Kind = BlockKind.Winch,
            Motion = new MotionSpec { Kind = MotionKind.Reel, Min = 0, Max = 30f, Speed = 1f, LoadKg = 10000, DrumRadius = 0.12f },
            Description = "A motor and a cable drum with 30 m of wire rope. The cable drops from it, or from a pulley head on the same " +
                          "section, to a cargo hook. Pays out and reels in.",
            MassKg = 250, Hp = 150, ArmorMm = 15, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "pulley", Name = "Pulley Head", Category = "Moving", Kind = BlockKind.Pulley,
            Motion = new MotionSpec { Kind = MotionKind.Reel, DrumRadius = 0.16f },
            Description = "A grooved sheave in a frame, hung under a crane's boom tip: the winch's cable runs over it and drops from it.",
            MassKg = 60, Hp = 100, ArmorMm = 15, HasCollider = false, ColorR = 0.52f, ColorG = 0.55f, ColorB = 0.54f, Metallic = 0.55f, Roughness = 0.45f,
        },
        new BlockDef
        {
            Id = "cargo_hook", Name = "Cargo Hook", Category = "Moving", Kind = BlockKind.CargoHook, Unpainted = true,
            Description = "The end of a winch's cable: a weighted hook on a swivel. Lower it onto something loose (a crate, a boat, " +
                          "a small vehicle) and it picks it up. Build it anywhere; it hangs from the cable.",
            MassKg = 120, Hp = 100, ArmorMm = 15, HasCollider = false, ColorR = 0.86f, ColorG = 0.62f, ColorB = 0.08f, Metallic = 0.3f, Roughness = 0.5f,
        },
    };

    /// <summary>The shapes armor and glazing come in, in the order the builder cycles through them, and their id suffixes.</summary>
    public static readonly (BlockShape Shape, string Suffix)[] ShapeVariants =
    {
        (BlockShape.Wedge, "slope"), (BlockShape.ShallowLow, "shallow"), (BlockShape.ShallowHigh, "shallow_high"),
        (BlockShape.Corner, "corner"), (BlockShape.InnerCorner, "inner_corner"), (BlockShape.Round, "round"),
        (BlockShape.Half, "half"), (BlockShape.Plate, "plate"), (BlockShape.Octagon, "octagon"),
    };

    /// <summary>The shapes structural steel comes in: open members.</summary>
    public static readonly (BlockShape Shape, string Suffix)[] MemberVariants =
    {
        (BlockShape.Lattice, "lattice"), (BlockShape.Beam, "beam"), (BlockShape.Tube, "tube"), (BlockShape.Brace, "brace"), (BlockShape.Cross, "cross"),
    };

    private static readonly string[] MemberBases = { "structural_steel" };

    private static readonly string[] ShapedBases = { "armor_light", "armor_heavy", "armor_composite", "glazing", "airframe", "airframe_stealth", "concrete", "brick", "timber", "roof_tile", "earth", "corrugated" };

    // After the lists above: static fields are set up in the order they're written.
    private static readonly Dictionary<string, BlockDef> ById = BuildIndex();

    private static string ShapeHint(BlockShape s) => s switch
    {
        BlockShape.Wedge => "Angled armor counts as thicker, and steep hits can bounce off.",
        BlockShape.ShallowLow => "The low half of a long, shallow slope: put the high half behind it. Half as steep as a plain slope, so it counts as even thicker.",
        BlockShape.ShallowHigh => "The high half of a long, shallow slope: put the low half in front of it.",
        BlockShape.Corner => "Joins a front slope to a side slope round the outside of a corner.",
        BlockShape.InnerCorner => "Joins two slopes round the inside of a corner.",
        BlockShape.Round => "A rounded edge, for hulls and turrets that curve.",
        BlockShape.Half => "Half height: steps, decks and low walls.",
        BlockShape.Plate => "A quarter-cell plate: skirts, gun shields, fins and bulkheads. Same thickness of armor, a quarter of the weight.",
        BlockShape.Octagon => "An eight-sided section: pipes, funnels and round hulls.",
        BlockShape.Lattice => "An open lattice girder running front to back: a row makes a truss. Light, and shells pass through the gaps.",
        BlockShape.Beam => "An I-beam running front to back: floors, roofs, gantries and bridges.",
        BlockShape.Tube => "A round tube strut through the middle of the cell: legs, booms and frames.",
        BlockShape.Brace => "A diagonal strut from one edge of the cell to the opposite one: brace a frame with them.",
        BlockShape.Cross => "Two diagonal struts crossing: the middle of an X of braces.",
        _ => "",
    };

    private static void AddShapeVariants()
    {
        foreach ((string[] bases, (BlockShape, string)[] variants) in new[] { (ShapedBases, ShapeVariants), (MemberBases, MemberVariants) })
        foreach (string id in bases)
        {
            BlockDef b = Defs.Find(d => d.Id == id);
            if (b == null) continue;
            b.BaseId = id;
            foreach ((BlockShape shape, string suffix) in variants)
            {
                string vid = $"{id}_{suffix}";
                BlockDef existing = Defs.Find(d => d.Id == vid);
                if (existing != null)
                {
                    existing.BaseId = id;
                    continue;
                }

                Defs.Add(Shaped(b, vid, shape, $"{b.Name}: {Shapes.NameOf(shape).ToLowerInvariant()}",
                    $"{b.Description.Split('.')[0]}, shaped. {ShapeHint(shape)}"));
            }
        }
    }

    /// <summary>A plating block cut to a shape: as heavy and as tough as the material it still has, the same plate thickness.</summary>
    private static BlockDef Shaped(BlockDef b, string id, BlockShape shape, string name, string description)
    {
        float vol = Shapes.Volume(shape);
        return new BlockDef
        {
            Id = id, Name = name, Category = b.Category, Kind = b.Kind, Shape = shape,
            BaseId = b.BaseId ?? b.Id, Glass = b.Glass, Description = description,
            MassKg = MathF.Max(1f, MathF.Round(b.MassKg * vol * 1.05f)), Hp = MathF.Round(b.Hp * MathF.Max(vol, 0.35f)), ArmorMm = b.ArmorMm,
            HeVulnerability = b.HeVulnerability, Watertight = b.Watertight, Unpainted = b.Unpainted, Stealthy = b.Stealthy,
            ColorR = b.ColorR, ColorG = b.ColorG, ColorB = b.ColorB, Metallic = b.Metallic, Roughness = b.Roughness,
        };
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, BlockDef> CarvedDefs = new(StringComparer.Ordinal);

    /// <summary>
    /// A carved block (<c>base~code</c>, see <see cref="CarvedShapes"/>), made the first time it's asked for: the
    /// plating cut by the code's slopes and curves.
    /// </summary>
    private static bool TryCarved(string id, out BlockDef def)
    {
        def = null;
        int t = id.IndexOf('~');
        if (t <= 0) return false;
        if (CarvedDefs.TryGetValue(id, out def)) return true;
        if (!ById.TryGetValue(id[..t], out BlockDef b) || b.BaseId != b.Id || !ShapedBases.Contains(b.Id)) return false;
        if (!CarvedShapes.TryShapeOf(id[(t + 1)..], out BlockShape shape)) return false;
        def = CarvedDefs.GetOrAdd(id, _ => Shaped(b, id, shape, $"{b.Name}: carved",
            $"{b.Description.Split('.')[0]}, carved to shape with the carve tool. Same plate thickness; angled faces count as thicker."));
        return true;
    }

    /// <summary>
    /// A block's mirror image across the X = 0 plane: the block and orientation to place. Most blocks mirror by
    /// turning (<see cref="Orientations.MirrorOf"/>); a carved block gets its cuts mirrored.
    /// </summary>
    public static BlockDef MirrorOf(BlockDef def, int o, out int mirroredO)
    {
        mirroredO = Orientations.MirrorOf(def, o);
        if (!CarvedShapes.IsCarved(def.Shape)) return def;
        string code = CarvedShapes.MirrorCodeX(CarvedShapes.CodeOf(def.Shape));
        return TryGet($"{def.BaseId}~{code}", out BlockDef m) ? m : def;
    }

    private static Dictionary<string, BlockDef> BuildIndex()
    {
        AddShapeVariants();
        var map = new Dictionary<string, BlockDef>(StringComparer.Ordinal);
        foreach (BlockDef d in Defs) map.Add(d.Id, d);
        return map;
    }

    /// <summary>Every shape a block comes in, plain cube first (just the block itself if it has no shapes).</summary>
    public static List<BlockDef> VariantsOf(BlockDef def)
    {
        if (def.BaseId == null) return new List<BlockDef> { def };
        var list = new List<BlockDef> { Get(def.BaseId) };
        foreach ((_, string suffix) in ShapeVariants.Concat(MemberVariants))
            if (TryGet($"{def.BaseId}_{suffix}", out BlockDef v)) list.Add(v);
        return list;
    }

    public static IReadOnlyList<BlockDef> All => Defs;

    public static BlockDef Get(string id) =>
        TryGet(id, out BlockDef d) ? d : throw new KeyNotFoundException($"Unknown block '{id}'.");

    public static bool TryGet(string id, out BlockDef def) => ById.TryGetValue(id ?? "", out def) || (id != null && TryCarved(id, out def));

    /// <summary>The blocks the builder lists under a category (shape variants appear only as their plain version).</summary>
    public static List<BlockDef> InCategory(string category)
    {
        var list = new List<BlockDef>();
        foreach (BlockDef d in Defs)
            if (d.Category == category && (d.BaseId == null || d.BaseId == d.Id)) list.Add(d);
        return list;
    }
}
