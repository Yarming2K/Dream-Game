using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// A benchmark run (see <see cref="Bench"/>): sets the scene up, flies or turns the camera by itself, and once a
/// second writes the frame rate, the renderer's counts and the milliseconds per frame spent in each part of the
/// game to bench.csv. Screenshots at the start, the middle, the end and the slowest moments; a summary.txt at the
/// end (also printed); then it quits.
/// </summary>
public partial class TestRange
{
    private const float BenchWarmup = 4f;

    private string _benchDir;
    private float _benchT, _benchSecond;
    private int _benchFrames, _benchShots;
    private bool _benchLive, _benchDone;
    private float _benchWorstFps = float.MaxValue;
    private StringBuilder _benchCsv;
    private readonly List<(float t, double fps, double[] perf, string heavy, FrameClock.Frame clock, double steps, double gc)> _benchRows = new();
    private System.TimeSpan _benchGc;
    private readonly List<(double nodes, int awake, int shapes, int colliderUpdates, int vehicles, int reduced)> _benchCounts = new();
    private readonly HashSet<int> _benchShotAt = new();

    /// <summary>Physics ray queries over the measured seconds, by who asked (see Rays).</summary>
    private readonly Dictionary<string, long> _benchRays = new();
    private int _benchRaySeconds;

    private void BenchStart()
    {
        _benchDir = Bench.Folder();
        // Per frame, from the frame clock (see FrameClock): physics steps, the physics engine, the game's physics code,
        // its per-frame code, drawing on the processor and on the graphics card, and garbage collection.
        _benchCsv = new StringBuilder("t,fps,frame_ms,physics_steps,engine_ms,physics_code_ms,queued_ms,frame_code_ms,frame_queued_ms,frame_upkeep_ms,draw_cpu_ms,render_ms,draw_gpu_ms,between_ms,other_ms,gc_ms," +
                                      "draw_calls,objects,triangles_m,vehicles,awake_bodies,shapes,collider_updates,shells,tracers,effects,lights,nodes,screenshot," +
                                      string.Join(",", Perf.Names.Select(n => n.Replace(' ', '_') + "_ms")) + "\n");
        for (int i = 0; i < Perf.Names.Length; i++) Perf.Take(i, out _);
        FrameClock.TakeSums(out _);
        _benchGc = System.GC.GetTotalPauseDuration();
        foreach (int s in new[] { 3, (int)(Bench.Seconds / 2), (int)Bench.Seconds - 2 }) _benchShotAt.Add(s);
        if (Bench.Scene == "village" && Mounted)
        {
            _mount.Teleport(new Transform3D(_mount.GlobalTransform.Basis, new Vector3(Terrain.Village.X - 6f, Ground + 1.5f, Terrain.Village.Y - 5f)));
            _follow = _mount.GlobalPosition;
            _dist = 38f;
            for (int i = 0; i < 8; i++) _benchShotAt.Add((int)(BenchWarmup + 1 + i * (Bench.Seconds - BenchWarmup - 2) / 8f));
        }

        if (Bench.Scene == "look")
        {
            // Eight shots on the way round, close in.
            for (int i = 0; i < 8; i++) _benchShotAt.Add((int)(BenchWarmup + 1 + i * (Bench.Seconds - BenchWarmup - 2) / 8f));
            if (Mounted)
            {
                Rect2 plan = _mount.Plan;
                _dist = Mathf.Max(6f, Mathf.Max(plan.Size.X, plan.Size.Y) * 1.1f);
            }
        }
        GD.Print($"[bench] {Bench.Scene} for {Bench.Seconds:0} s · window {GetWindow().Size.X}×{GetWindow().Size.Y} · {Display.Describe()} · results in {_benchDir}");

        if (_atmosphere != null)
        {
            Atmosphere.Time? t = Enum.TryParse(Bench.Time, true, out Atmosphere.Time tt) ? tt : null;
            Atmosphere.Weather? w = Enum.TryParse(Bench.Weather, true, out Atmosphere.Weather ww) ? ww : null;
            if (t != null || w != null) _atmosphere.Set(t, w);
        }

        if (Bench.Scene is "drill" or "bigdrill")
        {
            ToggleDrill();
            if (Bench.Scene == "bigdrill") ToggleDrill();
        }

        VehicleBody.ReducedLog.Reset();
        if (Bench.ShowPerf && _perf != null && !_perf.Visible) _perf.Toggle();
        if (Bench.Scene == "glide") SetupGlide();

        if (Bench.Scene == "jet" && Mounted) _mount.SetAirThrottle(0.9f);

        if (Bench.Scene == "movers")
        {
            if (Bench.Seconds < 50f) Bench.Seconds = 50f;
            // Each part at the end of its move, the drive, and the tailgate lowered at the end.
            foreach (int s in new[] { 7, 10, 12, 14, 17, 24, 30, 34, 42, 47 }) _benchShotAt.Add(s);
            _dist = 16f;
            // On the airstrip, pointing down the runway: 410 m of flat, open ground. (From the firing line, the first
            // run drove into the armor test plates and sat there.)
            if (Mounted)
            {
                _mount.Teleport(new Transform3D(new Basis(Vector3.Up, _stripYaw), StripStart + Vector3.Up * VehicleBody.SpawnHeight(_mount.Analysis)));
                _follow = _mount.GlobalPosition;
            }
        }

        _benchClock = Time.GetTicksUsec();
    }

    /// <summary>
    /// Real time at the start of the second being measured. Frame rates are worked out against it, not the game's
    /// clock: the game's clock never runs more than three physics steps (50 ms) a frame, so when the game falls below
    /// 20 FPS its time just slows down, and FPS from game time stuck at 20 (the battle drill's "20 FPS" was that floor).
    /// </summary>
    private ulong _benchClock;

    /// <summary>The game's clock against real time over the run, for the summary (1 when it keeps up).</summary>
    private double _benchGameTime, _benchRealTime;

    // ---------- The movers scene ----------

    private float _benchDrift, _benchDriftSpeed, _benchTopSpeed, _benchHeightBefore = float.NaN, _benchHeightAfter = float.NaN;
    private readonly List<string> _benchNotes = new();

    /// <summary>
    /// The movers scene's script, each physics step: the tailgate drops (5 s), the crane turns right for 4 s with its
    /// boom still lying flat, so the turn shows (7.5 s), the boom lifts (12 s), the searchlight mast rises (14.5 s); the
    /// tailgate comes back up (18 s); the truck drives in circles with the crane up (20 to 36 s), stops, and lowers
    /// its tailgate standing still (40 s).
    /// Measures how far the moving sections' bodies get from where they're drawn, and whether the lowered tailgate
    /// lifts the truck.
    /// </summary>
    private void BenchDrive()
    {
        if (Bench.Scene != "movers" || _benchDone || !Mounted) return;
        float t = _benchT;
        int Find(string name) => _mount.Analysis.Movers.FindIndex(m => m.Name == name);
        int tail = Find("Hinge 1"), mast = Find("Piston 1"), boom = Find("Hinge 2"), turn = Find("Turntable 1");
        _mount.SetMover(tail, t >= 5f && t < 18f || t >= 40f);
        _mount.SetMover(turn, false, t >= 7.5f && t < 11.5f ? 1f : 0f);
        _mount.SetMover(boom, t >= 12f);
        _mount.SetMover(mast, t >= 14.5f);

        // Down the runway, weaving gently from side to side so the crane is carried round turns as well as straight.
        bool drive = t >= 20f && t < 36f;
        VehicleControls c = _mount.PlayerInput;
        c.Throttle = drive ? 0.8f : 0f;
        c.Steer = drive && t >= 23f ? 0.3f * Mathf.Sin((t - 23f) * Mathf.Tau / 5f) : 0f;
        c.Brake = !drive;
        _mount.PlayerInput = c;

        float speed = _mount.LinearVelocity.Length();
        _benchTopSpeed = Mathf.Max(_benchTopSpeed, speed);
        // (From 3 s, once the truck has settled where it was put.)
        float gap = t >= 3f ? _mount.MoverDrift() : 0f;
        if (gap > _benchDrift)
        {
            _benchDrift = gap;
            _benchDriftSpeed = speed;
        }

        if (t >= 39f && float.IsNaN(_benchHeightBefore)) _benchHeightBefore = _mount.GlobalPosition.Y;
        if (t >= 44f && float.IsNaN(_benchHeightAfter)) _benchHeightAfter = _mount.GlobalPosition.Y;
        if (t >= 45f && _benchNotes.Count == 0) NoteMovers();
    }

    /// <summary>What the movers scene found, for movers.txt and the summary.</summary>
    private void NoteMovers()
    {
        _benchNotes.Add("Moving parts (each should be at the end of its travel; the crane turned 240° right, which reads as 120):");
        foreach (VehicleBody.MoverRt rt in _mount.Movers)
        {
            if (rt == null) continue;
            string unit = rt.Spec.Kind == MotionKind.Slide ? " m" : "°";
            bool spin = rt.Spec.Kind == MotionKind.Spin;
            bool ok = spin ? Mathf.Abs(Mathf.Wrap(rt.Travel - 120f, -180f, 180f)) < 5f : Mathf.Abs(rt.Travel - rt.Spec.Max) < 0.02f * Mathf.Max(1f, rt.Spec.Max);
            _benchNotes.Add($"  {rt.Info.Name}: at {rt.Travel:0.##}{unit} (wanted {(spin ? 120f : rt.Spec.Max):0.##}{unit}) {(ok ? "OK" : "CHECK")}");
        }

        // A body that follows its section is at most a step or two behind it: at speed v, v/60 m a step.
        float allowed = Mathf.Max(0.35f, 3f * _benchDriftSpeed / 60f);
        _benchNotes.Add($"Moving sections vs where they're drawn: worst gap {_benchDrift:0.00} m, at {_benchDriftSpeed * 3.6f:0} km/h " +
                        $"(allowed {allowed:0.00} m) {(_benchDrift <= allowed ? "OK" : "CHECK: a moving part's body isn't following the vehicle")}");
        _benchNotes.Add($"Top speed in the drive: {_benchTopSpeed * 3.6f:0} km/h {(_benchTopSpeed > 3f ? "OK" : "CHECK: the truck barely moved")}");
        float rise = _benchHeightAfter - _benchHeightBefore;
        // (Rounded first: .NET writes a tiny negative number that rounds to zero as "-+0.000".)
        rise = Mathf.Abs(rise) < 0.0005f ? 0f : rise;
        _benchNotes.Add($"Truck height change when the tailgate went down standing still: {rise:+0.000;-0.000;0.000} m " +
                        $"{(Mathf.Abs(rise) < 0.05f ? "OK" : "CHECK: the truck may be resting on its own tailgate")}");
        File.WriteAllLines(Path.Combine(_benchDir, "movers.txt"), _benchNotes);
    }

    /// <summary>Runs before the camera is placed each frame: steers the scene, then measures.</summary>
    private void BenchTick(float dt)
    {
        if (_benchDone) return;
        float before = _benchT;
        _benchT += dt;
        if (Bench.Scene == "look" && before < 6f && _benchT >= 6f) DumpSections();
        // Keep the game from waiting on a click to capture the mouse.
        _holdFire = true;

        switch (Bench.Scene)
        {
            case "deck":
                if (!_benchLive && _benchT > 5f)
                {
                    _benchLive = true;
                    if (!_liveFire) ToggleLiveFire();
                }

                _yaw += dt * 0.12f;
                _pitch = -0.3f;
                break;
            case "jet" when Mounted:
                // Take off down the runway, climb to about 400 m, then circle.
                float alt = _mount.GlobalPosition.Y;
                // Afterburners lit for a stretch in the middle (the halfway screenshot shows the flame).
                _mount.SetAirThrottle(_benchT > Bench.Seconds * 0.35f && _benchT < Bench.Seconds * 0.65f ? 1f : 0.9f);
                if (_benchT < 6f) _pitch = 0.02f;
                else if (alt < 400f) _pitch = 0.22f;
                else _pitch = 0.0f;
                if (alt > 150f) _yaw -= dt * 0.12f;
                break;
            case "look":
                _yaw += dt * Mathf.Tau / Mathf.Max(Bench.Seconds - BenchWarmup, 5f);
                _pitch = -0.32f;
                break;
            case "village":
                _yaw += dt * Mathf.Tau / Mathf.Max(Bench.Seconds - BenchWarmup, 5f);
                _pitch = -0.38f;
                break;
            case "drill" or "bigdrill" or "idle" or "glide":
                _yaw += dt * 0.08f;
                _pitch = -0.12f;
                break;
            case "movers":
                _yaw += dt * 0.15f;
                _pitch = -0.28f;
                break;
        }

        _benchFrames++;
        _benchSecond += dt;
        if (_benchSecond < 1f) return;
        ulong nowUs = Time.GetTicksUsec();
        double real = Math.Max((nowUs - _benchClock) / 1e6, 1e-3);
        _benchClock = nowUs;
        if (_benchT >= BenchWarmup)
        {
            _benchGameTime += _benchSecond;
            _benchRealTime += real;
        }

        _benchSecond = 0;
        int frames = Mathf.Max(_benchFrames, 1);
        _benchFrames = 0;

        // Against the real clock (see _benchClock).
        double fps = frames / real;
        double span = real;
        var perf = new double[Perf.Names.Length];
        for (int i = 0; i < perf.Length; i++) perf[i] = Perf.Take(i, out _) / frames;
        FrameClock.Frame clock = FrameClock.TakeSums(out int clockFrames);
        int colliderUpdates = GridView.ColliderUpdates;
        GridView.ColliderUpdates = 0;
        double steps = clock.Steps / (double)Math.Max(clockFrames, 1);
        System.TimeSpan gcNow = System.GC.GetTotalPauseDuration();
        double gc = (gcNow - _benchGc).TotalMilliseconds / frames;
        _benchGc = gcNow;
        if (_benchT < BenchWarmup)
        {
            Rays.TakeCounts();
            // (Not the first thinks, which include the code being compiled.)
            VehicleBody.SlowestThink.Clear();
            return;
        }

        int vehicles = 0, awake = 0, shapes = 0;
        var heavy = new List<(string name, int batches, int shapes)>();
        foreach (IGridHost h in GridRegistry.Hosts)
        {
            if (h is VehicleBody) vehicles++;
            // (Godot's own count of awake bodies reads 0 with the Jolt physics engine.)
            if (h.Body is RigidBody3D rb && IsInstanceValid(rb) && !rb.Freeze && !rb.Sleeping) awake++;
            if (h.View != null) shapes += h.View.ColliderCount;
            if (h.Body is Node3D hb && IsInstanceValid(hb) && h.View != null && hb.GlobalPosition.DistanceTo(WorldQuery.Viewer) < 400f)
            {
                (int batches, int merged, _) = h.View.Stats();
                heavy.Add((h is VehicleBody hv ? hv.ShortName : hb.Name, batches, merged));
            }
        }

        string heavyText = string.Join(" · ", heavy.OrderByDescending(x => x.batches).Take(3).Select(x => $"{x.name} {x.batches} batches {x.shapes} shapes"));

        // Screenshots: at set times, and the first few times it hits a new low after warming up.
        int second = (int)_benchT;
        string shot = "";
        bool worst = fps < _benchWorstFps * 0.8f && _benchT > BenchWarmup + 2f && _benchShots < 6;
        if (fps < _benchWorstFps) _benchWorstFps = (float)fps;
        if (_benchShotAt.Remove(second) || worst)
        {
            shot = $"shot_{second:000}s{(worst ? "_slow" : "")}.png";
            Image img = GetViewport().GetTexture().GetImage();
            if (img != null)
            {
                if (img.GetWidth() > 1920) img.Resize(1920, img.GetHeight() * 1920 / img.GetWidth(), Image.Interpolation.Bilinear);
                img.SavePng(Path.Combine(_benchDir, shot));
                _benchShots++;
            }

            // (Saving a screenshot takes a good half second: that isn't counted against the next second.)
            _benchClock = Time.GetTicksUsec();
        }

        Combat c = Combat.Instance;
        string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
        _benchCsv.Append(string.Join(",",
            F(_benchT), F(fps), F(1000.0 * span / frames),
            F(steps), F(clock.Engine), F(clock.PhysicsCode), F(clock.Queued), F(clock.FrameCode), F(clock.FrameQueued), F(clock.Upkeep),
            F(clock.DrawCpu), F(clock.Render), F(clock.DrawGpu), F(clock.Between), F(clock.Other), F(gc),
            Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame).ToString("0", CultureInfo.InvariantCulture),
            Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame).ToString("0", CultureInfo.InvariantCulture),
            F(Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1e6),
            vehicles.ToString(CultureInfo.InvariantCulture),
            awake.ToString(CultureInfo.InvariantCulture), shapes.ToString(CultureInfo.InvariantCulture),
            colliderUpdates.ToString(CultureInfo.InvariantCulture),
            (c?.ShellCount ?? 0).ToString(CultureInfo.InvariantCulture),
            (c?.TracersDrawn ?? 0).ToString(CultureInfo.InvariantCulture),
            FxNode.Live.ToString(CultureInfo.InvariantCulture),
            Effects.LightsLive.ToString(CultureInfo.InvariantCulture),
            Performance.GetMonitor(Performance.Monitor.ObjectNodeCount).ToString("0", CultureInfo.InvariantCulture),
            shot) + "," + string.Join(",", perf.Select(F)) + "\n");
        if (shot == "") _benchRows.Add((_benchT, fps, perf, heavyText, clock, steps, gc));
        double nodes = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        _benchCounts.Add((nodes, awake, shapes, colliderUpdates, vehicles, VehicleBody.ReducedNow));
        foreach ((string who, int n) in Rays.TakeCounts()) _benchRays[who] = _benchRays.GetValueOrDefault(who) + n;
        _benchRaySeconds++;

        if (_benchT >= Bench.Seconds) BenchFinish();
    }

    /// <summary>
    /// What's drawn for each section of the machine being looked at (tree.txt next to the screenshots): its
    /// turn, where it is, and every mesh under it with its size, place and switch distances. For tracking
    /// down parts that don't show up.
    /// </summary>
    private void DumpSections()
    {
        VehicleBody v = _vehicle;
        if (v == null || !IsInstanceValid(v)) return;
        var s = new StringBuilder();
        Camera3D cam = GetViewport().GetCamera3D();
        s.AppendLine($"{v.Name} at {v.GlobalPosition}, camera at {cam?.GlobalPosition}, LodDistance {v.View.LodDistance:0}, LodScale {GridView.LodScale}");
        foreach (VehicleBody.GunRt g in v.Guns)
            s.AppendLine($"gun {g.Stats.CaliberMm:0} mm, section {g.Info.Section} -> {g.Info.GunSection}: alive {g.Alive}, barrels {g.Barrels}, pitch {g.Pitch}, aim error {g.AimError}");
        var sectionNodes = new HashSet<Node>(v.Model.Sections.Select(x => (Node)v.View.SectionNode(x.Id)));
        // The hull, then the turrets and guns of the first few weapons (the Colossus has 125 sections).
        var ids = new List<int> { 0 };
        foreach (VehicleBody.GunRt g in v.Guns.OrderByDescending(g => g.Stats.CaliberMm).Take(4))
        {
            if (!ids.Contains(g.Info.Section)) ids.Add(g.Info.Section);
            if (g.Info.GunSection >= 0 && !ids.Contains(g.Info.GunSection)) ids.Add(g.Info.GunSection);
        }

        foreach (Section sec in ids.Select(i => v.Model.Sections[i]))
        {
            Node3D n = v.View.SectionNode(sec.Id);
            Transform3D x = n.GlobalTransform;
            s.AppendLine($"section {sec.Id} {sec.Kind} parent {sec.Parent} angle {sec.Angle} cells {sec.Cells.Count} | node {n.Name} visible {n.Visible}/{n.IsVisibleInTree()} " +
                         $"at {x.Origin} det {x.Basis.Determinant():0.###} children {n.GetChildCount()}");
            int shown = 0;
            void Walk(Node node, string indent)
            {
                foreach (Node c in node.GetChildren())
                {
                    if (shown++ > 40) return;
                    string line = $"{indent}{c.GetClass()} {c.Name}";
                    if (c is GeometryInstance3D gi)
                    {
                        line += $" visible {gi.Visible}/{gi.IsVisibleInTree()} range {gi.VisibilityRangeBegin:0}-{gi.VisibilityRangeEnd:0} shadow {gi.CastShadow} " +
                                $"mat {gi.MaterialOverride?.GetType().Name ?? "-"}";
                        if (gi is MeshInstance3D mi && mi.Mesh != null)
                        {
                            Aabb box = mi.GlobalTransform * mi.Mesh.GetAabb();
                            int verts = mi.Mesh is ArrayMesh am && am.GetSurfaceCount() > 0 ? am.SurfaceGetArrayLen(0) : -1;
                            line += $" mesh {mi.Mesh.GetType().Name} surfaces {mi.Mesh.GetSurfaceCount()} verts {verts} box {box.Position} size {box.Size}";
                        }
                    }

                    s.AppendLine(line);
                    if (!sectionNodes.Contains(c)) Walk(c, indent + "  ");
                }
            }

            Walk(n, "    ");
        }

        File.WriteAllText(Path.Combine(_benchDir, "tree.txt"), s.ToString());
    }

    /// <summary>
    /// Every machine's buoyancy and holes, kept block by block as blocks come and go, against counting them all again: they
    /// should match after a battle's worth of hits, missiles fired and repairs.
    /// </summary>
    private void NoteShipBookkeeping()
    {
        int ships = 0;
        var wrong = new List<string>();
        foreach (IGridHost h in GridRegistry.Hosts)
        {
            if (h is not VehicleBody v || !IsInstanceValid(v)) continue;
            string why = v.CheckFollowedBlocks(out bool changed);
            if (!changed) continue;
            ships++;
            if (why != null) wrong.Add($"{v.ShortName}: {why}");
        }

        if (ships == 0) return;
        _benchNotes.Add(wrong.Count == 0
            ? $"Buoyancy and holes followed block by block on {ships} damaged machines: all match a full recount, OK"
            : $"Buoyancy and holes followed block by block: CHECK, {wrong.Count} of {ships} damaged machines differ from a full recount: {string.Join("; ", wrong.Take(5))}");
    }

    private void BenchFinish()
    {
        _benchDone = true;
        if (Bench.Scene == "glide") NoteGlide();
        if (VehicleBody.ReducedTier) NoteReduced();
        NoteShipBookkeeping();
        File.WriteAllText(Path.Combine(_benchDir, "bench.csv"), _benchCsv.ToString());
        var s = new StringBuilder();
        s.AppendLine($"Scene: {Bench.Scene}, {Bench.Seconds:0} s, window {GetWindow().Size.X}x{GetWindow().Size.Y}" +
                     (Bench.Variant != "" ? $", switches:{Bench.Variant}" : ""));
        s.AppendLine(Display.Describe());
        s.AppendLine($"Graphics: {RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterVendor()}), {OS.GetProcessorName()} x{OS.GetProcessorCount()}");
        if (_benchRows.Count > 0)
        {
            List<double> sorted = _benchRows.Select(r => r.fps).OrderBy(f => f).ToList();
            s.AppendLine($"FPS: average {sorted.Average():0.0}, median {sorted[sorted.Count / 2]:0.0}, worst second {sorted[0]:0.0}, best {sorted[^1]:0.0}");
            var worst = _benchRows.OrderBy(r => r.fps).First();
            s.AppendLine($"Slowest second at {worst.t:0} s ({worst.fps:0.0} FPS). A frame then: {FrameClock.Describe(worst.clock, worst.steps)}; " +
                         $"within those, garbage collection {worst.gc:0.0} ms. In the game's systems: " +
                         string.Join(" · ", Perf.Names.Select((n, i) => $"{n} {worst.perf[i]:0.00} ms")));
            FrameClock.Frame mean = _benchRows.Aggregate(default(FrameClock.Frame), (a, r) => a.Plus(r.clock)).Over(_benchRows.Count);
            s.AppendLine($"Average frame: {FrameClock.Describe(mean, _benchRows.Average(r => r.steps))}; within those, garbage collection {_benchRows.Average(r => r.gc):0.0} ms");
            s.AppendLine("Average per frame in the game's systems: " + string.Join(" · ", Perf.Names.Select((n, i) => $"{n} {_benchRows.Average(r => r.perf[i]):0.00} ms")));
            if (_benchCounts.Count > 0)
                s.AppendLine($"Counts (average): {_benchCounts.Average(x => x.vehicles):0} vehicles ({_benchCounts.Average(x => x.reduced):0} reduced), {_benchCounts.Average(x => x.nodes):0} nodes, " +
                             $"{_benchCounts.Average(x => x.awake):0} bodies awake, {_benchCounts.Average(x => x.shapes):0} collision shapes, " +
                             $"{_benchCounts.Average(x => x.colliderUpdates):0.0} collider updates a second");
            if (worst.heavy != "") s.AppendLine($"Heaviest near the camera then: {worst.heavy}");
            if (VehicleBody.AiByDesign.Count > 0)
            {
                // (Counted from the start, warm-up included; as shares of the whole, by design, with how many there were.)
                double all = VehicleBody.AiByDesign.Values.Sum();
                var count = new Dictionary<string, int>();
                foreach (IGridHost h in GridRegistry.Hosts)
                    if (h is VehicleBody v)
                        count[v.ShortName] = count.GetValueOrDefault(v.ShortName) + 1;
                s.AppendLine("AI gunners' time by design (share of it, and how many at the end): " + string.Join(" · ",
                    VehicleBody.AiByDesign.OrderByDescending(k => k.Value).Take(10)
                        .Select(k => $"{k.Key} {100.0 * k.Value / Math.Max(all, 1):0}% ({count.GetValueOrDefault(k.Key)})")));
            }

            if (VehicleBody.SlowestThink.Count > 0)
                s.AppendLine("Slowest single think by design (ms: picking a target, the rest of the crew's work (firing, watching the sky), torpedoes, missiles, aiming; a garbage-collection pause can land in one, so look for the same design twice): " +
                             string.Join(" · ", VehicleBody.SlowestThink.OrderByDescending(k => k.Value.Total).Take(6).Select(k =>
                                 $"{k.Key} {k.Value.Total:0.0} ({k.Value.Pick:0.0}, {k.Value.Crew:0.0}, {k.Value.Torpedoes:0.0}, {k.Value.Missiles:0.0}, {k.Value.Aim:0.0})")));

            if (DeploySummary() is string deploy) s.AppendLine(deploy);
            System.GCMemoryInfo gcInfo = System.GC.GetGCMemoryInfo();
            s.AppendLine($"Memory: .NET heap {gcInfo.HeapSizeBytes / 1048576.0:0} MB (at most {System.GC.GetTotalMemory(false) / 1048576.0:0} MB in use now), " +
                         $"the whole game {System.Environment.WorkingSet / 1048576.0:0} MB, peak {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0:0} MB; " +
                         $"garbage collector: {(System.Runtime.GCSettings.IsServerGC ? "server (one heap per processor core, collected in parallel)" : "workstation")}, " +
                         $"{System.GC.CollectionCount(0)} young collections, {System.GC.CollectionCount(1)} middle, {System.GC.CollectionCount(2)} full, " +
                         $"{System.GC.GetTotalPauseDuration().TotalMilliseconds / 1000.0:0.0} s paused in all");

            if (_benchRays.Count > 0 && _benchRaySeconds > 0)
                s.AppendLine("Physics ray queries a second, by who asked: " +
                             string.Join(" · ", _benchRays.OrderByDescending(r => r.Value).Select(r => $"{r.Key} {r.Value / (double)_benchRaySeconds:0}")));
        }

        if (_benchRealTime > 0 && _benchGameTime / _benchRealTime < 0.97)
            s.AppendLine($"The game's clock ran at {_benchGameTime / _benchRealTime:0.00}× real time (below 20 FPS the game slows down instead of " +
                         $"dropping steps), so this {Bench.Seconds:0} s run took about {Bench.Seconds * _benchRealTime / Math.Max(_benchGameTime, 1e-3):0} s.");

        foreach (string note in _benchNotes) s.AppendLine(note);

        File.WriteAllText(Path.Combine(_benchDir, "summary.txt"), s.ToString());
        GD.Print("[bench] done\n" + s);
        GetTree().Quit();
    }
}
