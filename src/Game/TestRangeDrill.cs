using System.Linq;
using System.Collections.Generic;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The battle drill (F11): two whole armies, blue (your side) and red, spawned on the range to fight each
/// other, for seeing how a big battle runs on your PC. Press F11 again for the big drill (about twice as
/// many, with a battleship on each side), and once more to clear it away. Tanks advance until they have
/// a target in range, then stop and shoot; patrol boats close in at sea; planes circle overhead and
/// helicopters hang back. You can drive any blue vehicle (walk up and press E).
/// </summary>
public partial class TestRange
{
    private readonly List<VehicleBody> _drill = new();

    /// <summary>A drill unit on its way: queued, being prepared in the background, or made and waiting for its look.</summary>
    private sealed class DrillUnit
    {
        public string Design;
        public int Faction;
        public Vector3 Pos;
        public float Yaw;
        public System.Threading.Tasks.Task<VehicleBody.Prepared> Prep;
        public VehicleBody Made;
    }

    private readonly Queue<DrillUnit> _drillQueue = new();

    /// <summary>Units made whose looks are still being built: they join the battle when they're done.</summary>
    private readonly List<DrillUnit> _drillWaiting = new();
    private readonly Dictionary<string, Blueprint> _drillDesigns = new();

    /// <summary>Each design's analysis, worked out once in the background and shared by every copy (the battleship's takes seconds).</summary>
    private readonly Dictionary<string, System.Threading.Tasks.Task<VehicleAnalysis>> _drillAnalyses = new();

    private System.Threading.Tasks.Task<VehicleAnalysis> DrillAnalysis(string design, int faction)
    {
        if (_drillAnalyses.TryGetValue(design, out var t)) return t;
        Blueprint bp = DrillDesign(design, faction);
        return _drillAnalyses[design] = System.Threading.Tasks.Task.Run(() => VehicleAnalysis.Analyze(bp));
    }
    private int _drillLevel;
    private PerfOverlay _perf;
    private Label _drillChip;

    private static readonly Color BlueTeam = new(0.35f, 0.62f, 1f);
    private static readonly Color RedTeam = new(1f, 0.36f, 0.3f);

    private Blueprint DrillDesign(string name, int faction)
    {
        string key = $"{name}:{faction}";
        if (_drillDesigns.TryGetValue(key, out Blueprint bp)) return bp;
        // One blueprint per design and side, so every copy shares its meshes. Red wears its own paint, so
        // the two sides are easy to tell apart.
        bp = name switch
        {
            "Warden" => ExampleDesigns.Warden(),
            "Jackal" => ExampleDesigns.Jackal(),
            "Bulwark" => ExampleDesigns.Bulwark(),
            "Skyguard" => ExampleDesigns.Skyguard(),
            "Corsair" => ExampleDesigns.Corsair(),
            "Kestrel" => ExampleDesigns.Kestrel(),
            "Hornet" => ExampleDesigns.Hornet(),
            _ => ExampleDesigns.Colossus(),
        };
        if (faction == 1)
            bp.Paint = name switch
            {
                "Corsair" or "Colossus" => "dazzle",
                "Kestrel" or "Hornet" => "night",
                _ => "desert",
            };
        return _drillDesigns[key] = bp;
    }

    private void SetupDrill(Control root)
    {
        _perf = new PerfOverlay();
        root.AddChild(_perf);
        _perf.Position = new Vector2(14, 14);

        _drillChip = Ui.Label("", 15, Ui.Info, "Heading");
        root.AddChild(_drillChip);
        _drillChip.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _drillChip.GrowHorizontal = Control.GrowDirection.Both;
        _drillChip.HorizontalAlignment = HorizontalAlignment.Center;
        _drillChip.OffsetTop = 36;
        _drillChip.AddThemeConstantOverride("outline_size", 6);
    }

    private void ToggleDrill()
    {
        if (InWorld)
        {
            Big("Battle drills are on the test range");
            return;
        }

        _drillLevel = (_drillLevel + 1) % 3;
        ClearDrill();
        if (_drillLevel == 0)
        {
            Big("Battle drill over");
            return;
        }

        bool big = _drillLevel == 2;
        if (!_liveFire) ToggleLiveFire();
        // Land: rows of tanks across the firing lane, facing each other a few hundred meters apart.
        string[] land = { "Warden", "Warden", "Jackal", "Warden", "Bulwark", "Jackal", "Warden", "Skyguard" };
        int rows = big ? 5 : 3, perRow = big ? 14 : 12;
        int boats = big ? 10 : 5, planes = big ? 10 : 4, helis = big ? 4 : 2;
        bool battleships = big;
        if (Bench.Units > 0)
        {
            // A benchmark asking for a battle of a set size: the same mix at every size (see Bench.Units).
            int side = Bench.Units / 2;
            battleships = Bench.Units >= 150;
            planes = Mathf.Max(1, Mathf.RoundToInt(side * 0.1f));
            helis = Mathf.Max(1, Mathf.RoundToInt(side * 0.04f));
            boats = Mathf.Max(1, Mathf.RoundToInt(side * 0.1f) - (battleships ? 1 : 0));
            int tanks = Mathf.Max(1, side - planes - helis - boats - (battleships ? 1 : 0));
            rows = Mathf.Max(1, Mathf.CeilToInt(tanks / 14f));
            perRow = Mathf.CeilToInt(tanks / (float)rows);
        }

        float step = big ? 7f : 8f;
        // What's already standing on the range (its parked vehicles, its buildings): no tank is put down on top of
        // one. The drill used to put a Jackal 2 m from the parked Mole and tanks inside the Siege fortress's and a
        // flak nest's footprints, found in a cloud run: overlapping bodies the physics engine had to push apart every
        // step, and every wheel near them asking the engine instead of the island's height grid.
        var standing = new List<(Vector3 at, float r)>();
        foreach (IGridHost h in GridRegistry.Hosts)
            if (h.Body is Node3D b && IsInstanceValid(b) && b.IsInsideTree())
                standing.Add((b.GlobalPosition, h.Radius));
        bool Clear(Vector3 at) => standing.TrueForAll(o => new Vector2(o.at.X - at.X, o.at.Z - at.Z).Length() > o.r + 5f);
        for (int side = 0; side < 2; side++)
        {
            float zFront = side == 0 ? 150f : -110f, dirZ = side == 0 ? 1f : -1f;
            for (int r = 0; r < rows; r++)
            for (int i = 0; i < perRow; i++)
            {
                float x = (i - (perRow - 1) / 2f) * step + (r % 2) * step * 0.5f;
                float z = zFront + dirZ * r * 12f;
                if (side == 1 && Mathf.Abs(x) < 7f && Mathf.Abs(z + 180f) < 12f) continue;
                if (!Clear(new Vector3(x, 0, z))) continue;
                QueueDrillUnit(land[(r * 3 + i) % land.Length], side, new Vector3(x, 0, z), side == 0 ? 0f : 180f);
            }

            // At sea: patrol boats east of the island, and in the big drill a battleship further out.
            for (int i = 0; i < boats; i++)
            {
                Vector3 at = side == 0 ? new Vector3(250f + (i % 5) * 30f, 0, 140f + (i / 5) * 40f) : new Vector3(330f + (i % 5) * 30f, 0, -320f - (i / 5) * 40f);
                QueueDrillUnit("Corsair", side, at, side == 0 ? 0f : 180f);
            }

            if (battleships) QueueDrillUnit("Colossus", side, side == 0 ? new Vector3(620f, 0, 420f) : new Vector3(760f, 0, -620f), side == 0 ? 0f : 180f);

            // In the air: planes circling over the battle, helicopters hanging back over their own lines.
            for (int i = 0; i < planes; i++)
                QueueDrillUnit("Kestrel", side, new Vector3(side == 0 ? -300f : 300f, 140f + i * 12f, i * 60f - planes * 30f), side == 0 ? 90f : -90f);
            for (int i = 0; i < helis; i++)
                QueueDrillUnit("Hornet", side, new Vector3((i - helis / 2f) * 30f, 45f, side == 0 ? 205f : -170f), side == 0 ? 0f : 180f);
        }

        Big(big ? "BIG BATTLE DRILL: about 200 vehicles (F11 again to clear)" : "BATTLE DRILL: about 100 vehicles (F11 for the big one)");
        AddFeed($"[color={Ui.Hex(Ui.Dim)}]F3 shows the performance readout. Blue is your side: walk up to any blue vehicle and press E to take it.[/color]", true);
    }

    private void QueueDrillUnit(string design, int faction, Vector3 pos, float yaw) =>
        _drillQueue.Enqueue(new DrillUnit { Design = design, Faction = faction, Pos = pos, Yaw = yaw });

    private void ClearDrill()
    {
        _drillQueue.Clear();
        foreach (DrillUnit u in _drillWaiting)
            if (IsInstanceValid(u.Made)) u.Made.Vanish();
        _drillWaiting.Clear();
        foreach (VehicleBody v in _drill)
            if (IsInstanceValid(v))
            {
                if (v == _mount) ExitVehicle(silent: true);
                v.Vanish();
            }

        _drill.Clear();
    }

    /// <summary>How many units ahead of the front of the queue are prepared in the background.</summary>
    private const int DrillPrepareAhead = 8;

    /// <summary>Each frame's time for making drill units, in ms (at least one is made each frame while any are ready).</summary>
    private const double DrillSpawnBudgetMs = 6.0;

    /// <summary>
    /// Brings the queued drill units in, a few each frame (all at once would stall the game for seconds). Each design is
    /// analyzed once in the background; each unit's block model and buoyancy are worked out in the background too
    /// (<see cref="VehicleBody.Prepare"/>); the first units of a design wait off-stage while their look is built over the
    /// frames, then join the battle. Units are made until this frame's few milliseconds are used up.
    /// </summary>
    private void DrillTick()
    {
        NoteDeployFrame();
        // Start every design's analysis at once, and the next few units' preparation once their design's is ready.
        int ahead = 0;
        foreach (DrillUnit u in _drillQueue)
        {
            System.Threading.Tasks.Task<VehicleAnalysis> design = DrillAnalysis(u.Design, u.Faction);
            if (ahead++ >= DrillPrepareAhead || u.Prep != null || !design.IsCompleted) continue;
            Blueprint bp = DrillDesign(u.Design, u.Faction);
            u.Prep = System.Threading.Tasks.Task.Run(() => VehicleBody.Prepare(bp, design.Result));
        }

        // Units whose looks are done join the battle.
        for (int i = _drillWaiting.Count - 1; i >= 0; i--)
        {
            DrillUnit u = _drillWaiting[i];
            if (!IsInstanceValid(u.Made)) _drillWaiting.RemoveAt(i);
            else if (!u.Made.LookPending)
            {
                _drillWaiting.RemoveAt(i);
                EnterDrillUnit(u);
            }
        }

        long started = Perf.Now;
        for (int n = 0; _drillQueue.Count > 0 && (n == 0 || Perf.Ms(Perf.Now - started) < DrillSpawnBudgetMs); n++)
        {
            DrillUnit u = _drillQueue.Peek();
            if (u.Prep == null || !u.Prep.IsCompleted) break;
            _drillQueue.Dequeue();
            if (!u.Prep.IsCompletedSuccessfully)
            {
                GD.PrintErr($"Couldn't prepare a {u.Design} for the drill: {u.Prep.Exception?.InnerException?.Message}");
                continue;
            }

            Blueprint bp = DrillDesign(u.Design, u.Faction);
            // The first of a design makes the look its sisters share: it's built over the next frames while the unit
            // waits off-stage (as are sisters made before it's finished: they share it as it's made).
            bool later = !GridView.LookReady(bp);
            u.Made = MakeUnit(bp, u.Faction, u.Pos, u.Yaw, u.Prep.Result, later);
            u.Prep = null;
            if (u.Made.Staged && u.Made.LookPending) _drillWaiting.Add(u);
            else EnterDrillUnit(u);
        }

        if (_drillLevel == 0)
        {
            _drillChip.Text = "";
            return;
        }

        _drillChip.Text = _drillQueue.Count + _drillWaiting.Count > 0
            ? $"BATTLE DRILL  ·  deploying… {_drillQueue.Count + _drillWaiting.Count} to go"
            : DrillScore();
    }

    private string DrillScore()
    {

        int blue = 0, red = 0;
        foreach (VehicleBody v in _drill)
        {
            if (!IsInstanceValid(v) || !v.IsInsideTree() || v.Model.Blocks.Count == 0 || !v.CanDrive && !v.IsAir && v.Guns.TrueForAll(g => !g.Alive)) continue;
            if (v.Faction == 0) blue++;
            else red++;
        }

        return $"BATTLE DRILL  ·  [blue] {blue}   vs   [red] {red}";
    }

    /// <summary>Puts a made drill unit on the field and gives it its orders.</summary>
    private void EnterDrillUnit(DrillUnit u)
    {
        VehicleBody v = u.Made;
        u.Made = null;
        EnterUnit(v);
        VehicleAnalysis a = v.Analysis;
        Transform3D where = v.Transform;
        int faction = u.Faction;
        Vector3 pos = u.Pos;
        Vector3 enemy = faction == 0 ? new Vector3(0, 0, -130f) : new Vector3(0, 0, 160f);
        if (a.IsNaval)
        {
            v.AiDriving = true;
            v.MoveGoal = faction == 0 ? new Vector3(330f, 0, -200f) : new Vector3(260f, 0, 60f);
            if (u.Design == "Colossus") v.MoveGoal = faction == 0 ? new Vector3(660f, 0, -100f) : new Vector3(700f, 0, -100f);
            v.StopToShoot = u.Design == "Colossus" ? 2400f : 700f;
            v.GoalRadius = 40f;
        }
        else if (a.IsAir)
        {
            if (u.Design == "Kestrel")
            {
                v.Patrols = true;
                v.PatrolCenter = new Vector3(60f, 0, 0);
                v.PatrolRadius = 330f;
                v.PatrolAltitude = pos.Y;
                v.LinearVelocity = -where.Basis.Z * 62f;
                v.SetAirThrottle(0.75f);
            }
        }
        else
        {
            v.AiDriving = true;
            v.MoveGoal = new Vector3(pos.X, 0, enemy.Z + (faction == 0 ? 40f : -40f));
            v.StopToShoot = 330f;
            v.GoalRadius = 20f;
        }
    }

    // ---------- How the deployment went (for the speed runs) ----------

    private ulong _deployStartUs, _deployEndUs;
    private int _deployed;
    private readonly List<double> _deployFrames = new();

    /// <summary>Counts each frame while drill units are still arriving: how long it took, and how smooth.</summary>
    private void NoteDeployFrame()
    {
        bool deploying = _drillQueue.Count + _drillWaiting.Count > 0;
        if (!deploying)
        {
            if (_deployStartUs != 0 && _deployEndUs == 0) _deployEndUs = Time.GetTicksUsec();
            return;
        }

        if (_deployStartUs == 0)
        {
            _deployStartUs = Time.GetTicksUsec();
            _deployed = _drillQueue.Count + _drillWaiting.Count;
            return;
        }

        _deployFrames.Add(FrameClock.Last.Total);
    }

    /// <summary>The speed runs' summary line on how the drill's units arrived (null when there was no drill).</summary>
    public string DeploySummary()
    {
        if (_deployStartUs == 0 || _deployFrames.Count == 0) return null;
        double secs = ((_deployEndUs != 0 ? _deployEndUs : Time.GetTicksUsec()) - _deployStartUs) / 1e6;
        var sorted = new List<double>(_deployFrames);
        sorted.Sort();
        double median = sorted[sorted.Count / 2];
        int twice = _deployFrames.FindAll(f => f > 2 * median).Count, thrice = _deployFrames.FindAll(f => f > 3 * median).Count;
        return $"Deploying the drill: {_deployed} units in {secs:0.0} s{(_deployEndUs == 0 ? " (not finished)" : "")}, {_deployFrames.Count} frames: " +
               $"median {median:0} ms, worst {sorted[^1]:0} ms, {twice} over twice the median, {thrice} over three times; " +
               $"the frames' total {_deployFrames.Sum() / 1000.0:0.0} s";
    }
}
