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
/// (_Process); and, from the renderer's own timers, drawing on the processor and on the graphics card. "Other" is
/// what's left of the frame (Godot's own upkeep, input, and waiting).
/// </summary>
public partial class FrameClock : Node
{
    /// <summary>One frame's numbers (milliseconds, and physics steps).</summary>
    public struct Frame
    {
        public int Steps;
        public double PhysicsCode, Queued, Engine, FrameCode, DrawCpu, DrawGpu, Total;

        /// <summary>What the parts above don't account for (the graphics card works alongside, so it isn't counted).</summary>
        public double Other => System.Math.Max(0, Total - PhysicsCode - Queued - Engine - FrameCode - DrawCpu);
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
    }

    public override void _PhysicsProcess(double delta)
    {
        long t = Stopwatch.GetTimestamp();
        Epoch++;
        CloseEngine(t);
        StepStart = t;
    }

    public override void _Process(double delta)
    {
        long t = Stopwatch.GetTimestamp();
        Epoch++;
        CloseEngine(t);
        // The frame that just ended: its drawing (the renderer's timers are for the last frame it drew).
        _now.DrawCpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(_viewport) + RenderingServer.GetFrameSetupTimeCpu();
        _now.DrawGpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        _now.Total = _lastFrameStart == 0 ? 0 : Ms(t - _lastFrameStart);
        _lastFrameStart = t;
        Last = _now;
        _sum.Steps += _now.Steps;
        _sum.PhysicsCode += _now.PhysicsCode;
        _sum.Queued += _now.Queued;
        _sum.Engine += _now.Engine;
        _sum.FrameCode += _now.FrameCode;
        _sum.DrawCpu += _now.DrawCpu;
        _sum.DrawGpu += _now.DrawGpu;
        _sum.Total += _now.Total;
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

    internal static void FrameCodeEnded(long t) => _now.FrameCode += Ms(t - FrameStart);

    /// <summary>The average frame since the last call (and how many frames that was), then starts again.</summary>
    public static Frame TakeSums(out int frames)
    {
        frames = _sumFrames;
        Frame avg = _sum;
        if (frames > 0)
        {
            avg.PhysicsCode /= frames;
            avg.Queued /= frames;
            avg.Engine /= frames;
            avg.FrameCode /= frames;
            avg.DrawCpu /= frames;
            avg.DrawGpu /= frames;
            avg.Total /= frames;
        }

        _sum = default;
        _sumFrames = 0;
        return avg;
    }

    /// <summary>A frame's numbers as a line of text.</summary>
    public static string Describe(Frame f, double steps) =>
        $"{steps:0.#} physics step{(steps is > 0.95 and < 1.05 ? "" : "s")}: engine {f.Engine:0.0} ms, game physics code {f.PhysicsCode:0.0}, " +
        $"queued work {f.Queued:0.0} · game frame code {f.FrameCode:0.0} · drawing {f.DrawCpu:0.0} ms on the processor, " +
        $"{f.DrawGpu:0.0} on the graphics card · other {f.Other:0.0}";
}
