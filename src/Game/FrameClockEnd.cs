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

    public override void _PhysicsProcess(double delta) => FrameClock.StepEnded(Stopwatch.GetTimestamp());

    public override void _Process(double delta) => FrameClock.FrameCodeEnded(Stopwatch.GetTimestamp());
}
