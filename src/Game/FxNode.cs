using System;
using System.Collections.Generic;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// A short-lived effect that animates itself over its lifetime, then frees itself. They're all advanced together, once
/// a frame, by <see cref="FxRunner"/>: each having its own _Process was a call from the engine into the game's code per
/// effect per frame, and the big battle drill has thousands alive at once (4116 in a cloud screenshot of it).
/// </summary>
public partial class FxNode : Node3D
{
    public float Life = 0.5f;

    /// <summary>Where the effect started (kept so budget checks don't have to ask the engine).</summary>
    public Vector3 At;
    public Action<float> Animate;
    private float _t;
    private bool _inTree, _done;

    /// <summary>How many effects are alive right now, so busy scenes can skip the small ones.</summary>
    public static int Live { get; private set; }

    private static readonly List<FxNode> All = new();

    public override void _EnterTree()
    {
        Live++;
        _inTree = true;
        if (!_done) All.Add(this);
    }

    public override void _ExitTree()
    {
        Live--;
        _inTree = false;
    }

    /// <summary>Advances every effect in the world by a frame (FxRunner calls this; timed as the Effects system).</summary>
    public static void TickAll(float dt)
    {
        long started = Perf.Now;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            FxNode fx = All[i];
            if (!IsInstanceValid(fx) || !fx._inTree || fx._done)
            {
                All[i] = All[^1];
                All.RemoveAt(All.Count - 1);
                continue;
            }

            // (Paused with the game, as its own _Process would have been.)
            if (!fx.CanProcess()) continue;
            fx._t += dt;
            float u = Mathf.Clamp(fx._t / fx.Life, 0, 1);
            fx.Animate?.Invoke(u);
            if (fx._t < fx.Life) continue;
            fx._done = true;
            fx.QueueFree();
        }

        Perf.Add(Perf.Effects, started);
    }
}

/// <summary>Advances every <see cref="FxNode"/> once a frame (installed with the frame clock).</summary>
public partial class FxRunner : Node
{
    public override void _Process(double delta) => FxNode.TickAll((float)delta);
}
