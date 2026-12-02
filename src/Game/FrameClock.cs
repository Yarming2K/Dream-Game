using System.Diagnostics;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Where each frame's time goes, measured exactly (for the F3 readout, the hitch catcher and the benchmarks). Two
/// nodes bracket the game's code: this one runs before every other node, <see cref="FrameClockEnd"/> after. That
/// gives, for each frame: how many physics steps ran (below 60 FPS, more than one: up to three); the game's own
/// physics code (every node's _PhysicsProcess); the work it queued during the step, done straight after it
/// (rebuilding looks and colliders after hits, and other deferred calls); the physics engine's time (Jolt's step,
/// handing the bodies' new places back, and passing those on to every node they carry); the game's per-frame code
/// (_Process); the work queued during that code, done straight after it (each redrawn piece of the HUD draws itself
/// here); Godot's upkeep after the frame's code (timers, and deleting the nodes freed that frame, such as spent shells
/// and debris); the whole of the renderer's frame (of which "drawing" is the part its own timers see; the rest is
/// uploading changed meshes and the 2D layer, and handing the picture over); and the time between frames (reading
/// input, and the physics engine handing the last step's results to the bodies before the first step's code).
/// "Other" is what's left, which should now be next to nothing.
/// </summary>
public partial class FrameClock : Node
{
    /// <summary>One frame's numbers (milliseconds, and physics steps).</summary>
    public struct Frame
    {
        public int Steps;
        public double PhysicsCode, Queued, Engine, FrameCode, DrawCpu, DrawGpu, Total;

        /// <summary>
        /// After the frame's code: the work it queued (redrawn HUD pieces draw here); Godot's upkeep up to the renderer
        /// (timers, deleting freed nodes); the renderer's whole frame (<see cref="DrawCpu"/> is the part of it the
        /// renderer's own timers see); and from there to the next frame's first step (input, and the physics engine
        /// handing back the last step's results).
        /// </summary>
        public double FrameQueued, Upkeep, Render, Between;

        /// <summary>What the parts above don't account for (the graphics card works alongside, so it isn't counted).</summary>
        public double Other => System.Math.Max(0, Total - PhysicsCode - Queued - Engine - FrameCode - FrameQueued - Upkeep - System.Math.Max(Render, DrawCpu) - Between);

        /// <summary>The renderer's frame beyond what its own timers see (uploads, the 2D layer, handing the picture over).</summary>
        public double RenderRest => System.Math.Max(0, Render - DrawCpu);

        public Frame Plus(Frame o) => new()
        {
            Steps = Steps + o.Steps, PhysicsCode = PhysicsCode + o.PhysicsCode, Queued = Queued + o.Queued, Engine = Engine + o.Engine,
            FrameCode = FrameCode + o.FrameCode, DrawCpu = DrawCpu + o.DrawCpu, DrawGpu = DrawGpu + o.DrawGpu, Total = Total + o.Total,
            FrameQueued = FrameQueued + o.FrameQueued, Upkeep = Upkeep + o.Upkeep, Render = Render + o.Render, Between = Between + o.Between,
        };

        /// <summary>Every time divided by n (the steps too, rounded: use the sum's steps / n for the average).</summary>
        public Frame Over(double n)
        {
            if (n <= 0) return this;
            return new Frame
            {
                Steps = (int)System.Math.Round(Steps / n), PhysicsCode = PhysicsCode / n, Queued = Queued / n, Engine = Engine / n,
                FrameCode = FrameCode / n, DrawCpu = DrawCpu / n, DrawGpu = DrawGpu / n, Total = Total / n,
                FrameQueued = FrameQueued / n, Upkeep = Upkeep / n, Render = Render / n, Between = Between / n,
            };
        }
    }

    /// <summary>Raised at the start of each frame, once <see cref="Last"/> holds the frame that just ended (the hitch catcher listens).</summary>
    public static event System.Action Finished;

    /// <summary>
    /// Counts up at the start of every physics step and every frame: when bodies may have moved since. Code that keeps
    /// a body's place for the rest of a step reads it again when this changes.
    /// </summary>
    public static ulong Epoch = 1;

    /// <summary>The last finished frame.</summary>
    public static Frame Last;

    /// <summary>Running sums since <see cref="TakeSums"/> was last called, and how many frames they cover.</summary>
    private static Frame _sum;
    private static int _sumFrames;

    // The frame being gathered.
    private static Frame _now;
    internal static long StepStart, EngineFrom, FrameStart;
    private static long _lastFrameStart;
    private Rid _viewport;

    internal static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    /// <summary>Puts the clock in the scene (once, under the game's root node).</summary>
    public static void Install(Node root)
    {
        root.AddChild(new FrameClock { Name = "FrameClock" });
        root.AddChild(new FrameClockEnd { Name = "FrameClockEnd" });
    }

    public override void _Ready()
    {
        ProcessPriority = int.MinValue;
        ProcessPhysicsPriority = int.MinValue;
        ProcessMode = ProcessModeEnum.Always;
        _viewport = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);
        RenderingServer.FramePreDraw += PreDraw;
        RenderingServer.FramePostDraw += PostDraw;
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= PreDraw;
        RenderingServer.FramePostDraw -= PostDraw;
    }

    // After the frame's code: where the queued work ended, and where the renderer's frame began and ended.
    private static long _frameCodeEnd, _upkeepFrom, _drawFrom, _betweenFrom;

    /// <summary>Called deferred from the frame's last node: the work queued during the frame's code is done.</summary>
    internal static void FrameQueuedDone()
    {
        long t = Stopwatch.GetTimestamp();
        if (_frameCodeEnd != 0) _now.FrameQueued += Ms(t - _frameCodeEnd);
        _frameCodeEnd = 0;
        _upkeepFrom = t;
    }

    private static void PreDraw()
    {
        long t = Stopwatch.GetTimestamp();
        CloseUpkeep(t);
        _drawFrom = t;
    }

    /// <summary>
    /// Upkeep ends where the renderer starts, or, when it doesn't draw (a minimised window, or no screen at all), at the
    /// next physics step or frame. (Left open until the next frame, it counted that frame's physics steps a second
    /// time: found running the game without a screen in the cloud.)
    /// </summary>
    private static void CloseUpkeep(long t)
    {
        if (_upkeepFrom == 0) return;
        _now.Upkeep += Ms(t - _upkeepFrom);
        _upkeepFrom = 0;
    }

    private static void PostDraw()
    {
        long t = Stopwatch.GetTimestamp();
        if (_drawFrom != 0) _now.Render += Ms(t - _drawFrom);
        _drawFrom = 0;
        _betweenFrom = t;
    }

    /// <summary>The first thing after the renderer's frame (a step or the next frame's code): the time between frames ends.</summary>
    private static void CloseBetween(long t)
    {
        if (_betweenFrom == 0) return;
        _now.Between += Ms(t - _betweenFrom);
        _betweenFrom = 0;
    }

    public override void _PhysicsProcess(double delta)
    {
        long t = Stopwatch.GetTimestamp();
        Epoch++;
        CloseBetween(t);
        CloseUpkeep(t);
        CloseEngine(t);
        StepStart = t;
    }

    public override void _Process(double delta)
    {
        long t = Stopwatch.GetTimestamp();
        Epoch++;
        CloseBetween(t);
        CloseEngine(t);
        CloseUpkeep(t);
        // The frame that just ended: its drawing (the renderer's timers are for the last frame it drew).
        _now.DrawCpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(_viewport) + RenderingServer.GetFrameSetupTimeCpu();
        _now.DrawGpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        _now.Total = _lastFrameStart == 0 ? 0 : Ms(t - _lastFrameStart);
        _lastFrameStart = t;
        Last = _now;
        _sum = _sum.Plus(_now);
        _sumFrames++;
        _now = default;
        FrameStart = t;
        Finished?.Invoke();
    }

    /// <summary>The physics engine's time runs from the end of one step's code to whatever runs next.</summary>
    private static void CloseEngine(long t)
    {
        if (EngineFrom == 0) return;
        _now.Engine += Ms(t - EngineFrom);
        EngineFrom = 0;
    }

    internal static void StepEnded(long t)
    {
        _now.PhysicsCode += Ms(t - StepStart);
        _now.Steps++;
        _queuedFrom = t;
        EngineFrom = 0;
    }

    private static long _queuedFrom;

    /// <summary>Called deferred from the step's last node: the queued work before it is done; the engine's time starts.</summary>
    internal static void QueuedDone()
    {
        long t = Stopwatch.GetTimestamp();
        if (_queuedFrom != 0) _now.Queued += Ms(t - _queuedFrom);
        _queuedFrom = 0;
        EngineFrom = t;
    }

    internal static void FrameCodeEnded(long t)
    {
        _now.FrameCode += Ms(t - FrameStart);
        _frameCodeEnd = t;
    }

    /// <summary>The average frame since the last call (and how many frames that was), then starts again.</summary>
    public static Frame TakeSums(out int frames)
    {
        frames = _sumFrames;
        Frame avg = _sum.Over(frames);
        avg.Steps = _sum.Steps;
        _sum = default;
        _sumFrames = 0;
        return avg;
    }

    /// <summary>A frame's numbers as a line of text.</summary>
    public static string Describe(Frame f, double steps) =>
        $"{steps:0.#} physics step{(steps is > 0.95 and < 1.05 ? "" : "s")}: engine {f.Engine:0.0} ms, game physics code {f.PhysicsCode:0.0}, " +
        $"queued work {f.Queued:0.0} · game frame code {f.FrameCode:0.0}, its queued work and HUD drawing {f.FrameQueued:0.0} · " +
        $"upkeep (timers, freeing nodes) {f.Upkeep:0.0} · drawing {f.DrawCpu:0.0} ms on the processor (the renderer's whole frame {f.Render:0.0}), " +
        $"{f.DrawGpu:0.0} on the graphics card · between frames (input, physics results) {f.Between:0.0} · other {f.Other:0.0}";
}
