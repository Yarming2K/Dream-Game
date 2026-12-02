using System.Linq;
using System.Text;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The performance readout (F3): frame rate and frame time, what the renderer drew, how many vehicles,
/// shells, effects and lights are about, and how many milliseconds of each frame went where. Refreshed
/// twice a second. For finding out what makes a big battle slow on your own PC.
/// </summary>
public partial class PerfOverlay : PanelContainer
{
    private RichTextLabel _text;
    private float _timer;
    private int _frames;

    /// <summary>The frame clock's numbers added up since the readout last refreshed.</summary>
    private FrameClock.Frame _clock;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.04f, 0.05f, 0.05f, 0.82f), 6, 10));
        _text = Ui.Rich();
        _text.CustomMinimumSize = new Vector2(560, 0);
        _text.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_text);
        Visible = false;
        // Hitches are caught where the frame clock closes a frame, so each line's parts belong to the frame it's about
        // (caught in the middle of a frame, the game's frame code showed up a frame late).
        FrameClock.Finished += CatchHitches;
    }

    public override void _ExitTree() => FrameClock.Finished -= CatchHitches;

    public void Toggle()
    {
        Visible = !Visible;
        _timer = 0;
        _frames = 0;
        for (int i = 0; i < Perf.Names.Length; i++) Perf.Take(i, out _);
    }

    // ---------- The hitch catcher ----------
    // Always on, even with the readout shut: any frame much longer than the rest is written down with where its time
    // went (the physics engine, scripts, the .NET garbage collector, or which of the game's systems), shown here and
    // kept in hitches.txt in the game's user folder, so a stutter on someone's PC can be traced to its cause.

    /// <summary>A frame longer than this (ms) counts as a hitch.</summary>
    private const double HitchMs = 120;

    private static readonly System.Collections.Generic.List<string> Hitches = new();
    private System.TimeSpan _lastGcPause;
    private int _gen0, _gen1, _gen2, _hitchCount;
    private readonly double[] _frameMs = new double[Perf.Names.Length];

    private void CatchHitches()
    {
        double frame = FrameClock.Last.Total;
        for (int i = 0; i < _frameMs.Length; i++) _frameMs[i] = Perf.TakeFrame(i);
        System.TimeSpan pause = System.GC.GetTotalPauseDuration();
        double gcMs = (pause - _lastGcPause).TotalMilliseconds;
        _lastGcPause = pause;
        int g0 = System.GC.CollectionCount(0), g1 = System.GC.CollectionCount(1), g2 = System.GC.CollectionCount(2);
        (int d0, int d1, int d2) = (g0 - _gen0, g1 - _gen1, g2 - _gen2);
        (_gen0, _gen1, _gen2) = (g0, g1, g2);
        // (The first seconds are loading.)
        if (frame < HitchMs || Time.GetTicksMsec() < 8000) return;

        string systems = string.Join(", ", Enumerable.Range(0, _frameMs.Length).Where(i => _frameMs[i] >= 5)
            .OrderByDescending(i => _frameMs[i]).Select(i => $"{Perf.Names[i]} {_frameMs[i]:0}"));
        FrameClock.Frame fc = FrameClock.Last;
        string line = $"{Time.GetTimeStringFromSystem()}  {frame:0} ms frame: {FrameClock.Describe(fc, fc.Steps)}" +
                      $" · (within those, garbage collection {gcMs:0} ms" + (d0 + d1 + d2 > 0 ? $": gen0 +{d0}, gen1 +{d1}, gen2 +{d2})" : ")") +
                      (systems.Length > 0 ? $" · in the game's systems: {systems}" : "");
        _hitchCount++;
        Hitches.Insert(0, line);
        if (Hitches.Count > 5) Hitches.RemoveAt(5);
        GD.Print("HITCH " + line);
        try
        {
            using FileAccess f = FileAccess.FileExists("user://hitches.txt")
                ? FileAccess.Open("user://hitches.txt", FileAccess.ModeFlags.ReadWrite)
                : FileAccess.Open("user://hitches.txt", FileAccess.ModeFlags.Write);
            if (f != null)
            {
                f.SeekEnd();
                f.StoreLine(line);
            }
        }
        catch (System.Exception)
        {
            // Writing the log is a nicety; never let it break the game.
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _frames++;
        _timer += (float)delta;
        FrameClock.Frame last = FrameClock.Last;
        _clock.Steps += last.Steps;
        _clock.Engine += last.Engine;
        _clock.PhysicsCode += last.PhysicsCode;
        _clock.Queued += last.Queued;
        _clock.FrameCode += last.FrameCode;
        _clock.DrawCpu += last.DrawCpu;
        _clock.DrawGpu += last.DrawGpu;
        _clock.Total += last.Total;
        if (_timer < 0.5f) return;

        int frames = Mathf.Max(_frames, 1);
        _timer = 0;
        _frames = 0;
        FrameClock.Frame avg = _clock;
        _clock = default;
        double fps = Performance.GetMonitor(Performance.Monitor.TimeFps);
        double draws = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        double objects = Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);
        double tris = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
        double nodes = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        double awake = Performance.GetMonitor(Performance.Monitor.Physics3DActiveObjects);

        int vehicles = 0, parked = 0, structures = 0, wrecks = 0, far = 0;
        var heavy = new System.Collections.Generic.List<(string name, int batches, int shapes)>();
        foreach (IGridHost h in GridRegistry.Hosts)
        {
            // What's costing the most to draw and to collide with, near the camera.
            if (h.Body is Node3D hb && IsInstanceValid(hb) && hb.GlobalPosition.DistanceTo(WorldQuery.Viewer) < 400f && h.View != null)
            {
                (int batches, int shapes, _) = h.View.Stats();
                heavy.Add((h is VehicleBody hv ? hv.ShortName : hb.Name, batches, shapes));
            }

            if (h is VehicleBody v)
            {
                vehicles++;
                if (v.Parked) parked++;
                if (IsInstanceValid(v) && v.GlobalPosition.DistanceTo(WorldQuery.Viewer) > v.View.LodDistance) far++;
            }
            else if (h is StructureBody) structures++;
            else wrecks++;
        }

        Combat c = Combat.Instance;
        string Good(double v, double ok, double bad) => Ui.Hex(v <= ok ? Ui.Good : v <= bad ? Ui.Warn : Ui.Bad);
        var sb = new StringBuilder();
        sb.Append($"[b]{fps:0} FPS[/b]  [color={Good(1000.0 / Mathf.Max((float)fps, 1f), 17, 34)}]{1000.0 / Mathf.Max((float)fps, 1f):0.0} ms[/color]");
        sb.Append('\n');
        avg.Engine /= frames;
        avg.PhysicsCode /= frames;
        avg.Queued /= frames;
        avg.FrameCode /= frames;
        avg.DrawCpu /= frames;
        avg.DrawGpu /= frames;
        sb.Append($"[color={Ui.Hex(Ui.Dim)}]A frame: {FrameClock.Describe(avg, avg.Steps / (double)frames)}[/color]\n");
        sb.Append($"Drawn: [b]{draws:0}[/b] draw calls · {objects:0} objects · {tris / 1e6:0.00} M triangles\n");
        sb.Append($"Vehicles [b]{vehicles}[/b] ({far} far model, {parked} parked) · structures {structures} · wrecks {wrecks}\n");
        sb.Append($"Shells [b]{c?.ShellCount ?? 0}[/b] · tracer pieces {c?.TracersDrawn ?? 0} · effects {FxNode.Live} · lights {Effects.LightsLive}\n");
        sb.Append($"Nodes {nodes:0} · bodies awake {awake:0}\n");
        sb.Append($"[color={Ui.Hex(Ui.Dim)}]{Display.Describe()}[/color]\n");
        if (heavy.Count > 0)
            sb.Append($"[color={Ui.Hex(Ui.Dim)}]Heaviest near you: {string.Join(" · ", heavy.OrderByDescending(x => x.batches).Take(3).Select(x => $"{x.name} {x.batches} batches, {x.shapes} shapes"))}[/color]\n");
        sb.Append($"[color={Ui.Hex(Ui.Accent)}]Per frame (ms):[/color] ");
        sb.Append(string.Join(" · ", Enumerable.Range(0, Perf.Names.Length).Select(i =>
        {
            double ms = Perf.Take(i, out _) / frames;
            return $"{Perf.Names[i]} [color={Good(ms, 2, 5)}]{ms:0.00}[/color]";
        })));
        if (Hitches.Count > 0)
        {
            sb.Append($"\n[color={Ui.Hex(Ui.Warn)}]Hitches ({_hitchCount} so far, over {HitchMs:0} ms; all kept in hitches.txt in the game's user folder):[/color]\n");
            foreach (string line in Hitches) sb.Append($"[color={Ui.Hex(Ui.Dim)}]{line}[/color]\n");
        }

        _text.Text = sb.ToString().TrimEnd('\n');
    }
}
