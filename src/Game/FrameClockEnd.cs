using System.Diagnostics;
using Godot;

namespace DreamGame.Game;

/// <summary>The other half of <see cref="FrameClock"/>: runs after every other node, each physics step and each frame.</summary>
public partial class FrameClockEnd : Node
{
    public override void _Ready()
    {
        ProcessPriority = int.MaxValue;
        ProcessPhysicsPriority = int.MaxValue;
        ProcessMode = ProcessModeEnum.Always;
    }

    // (Cached: a new Callable every step would be garbage.)
    private static readonly Callable QueuedDone = Callable.From(FrameClock.QueuedDone);
    private static readonly Callable FrameQueuedDone = Callable.From(FrameClock.FrameQueuedDone);

    public override void _PhysicsProcess(double delta)
    {
        FrameClock.StepEnded(Stopwatch.GetTimestamp());
        // Deferred calls run in the order they were queued, straight after the step's nodes: this one goes last, so
        // when it runs, the work the step queued (rebuilt looks and colliders after hits) is done.
        QueuedDone.CallDeferred();
    }

    public override void _Process(double delta)
    {
        FrameClock.FrameCodeEnded(Stopwatch.GetTimestamp());
        // The same after the frame's code: the redraws it asked for (the HUD's pieces draw themselves then) come first.
        FrameQueuedDone.CallDeferred();
    }
}
