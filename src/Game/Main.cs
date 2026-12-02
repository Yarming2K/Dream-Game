using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>Starts the game in the builder and switches between building and the test range.</summary>
public partial class Main : Node
{
    private Builder _builder;
    private TestRange _range;

    public override void _Ready()
    {
        // Ask .NET's garbage collector to avoid long full collections while the game runs (it does more of its
        // cleaning in the background instead of stopping the game).
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
        GameInput.Register();
        Sfx.SetupBuses();
        FrameClock.Install(this);
        AddChild(new FxRunner { Name = "FxRunner" });
        Bench.Parse(OS.GetCmdlineUserArgs());
        if (Bench.PhysicsHz > 0)
        {
            // Trying a different physics rate (benchmarks only): drawn smoothly between steps by Godot's interpolation.
            Engine.PhysicsTicksPerSecond = Bench.PhysicsHz;
            GetTree().PhysicsInterpolation = true;
        }

        Display.FullRes = Bench.FullRes;
        Window w = GetWindow();
        Display.Fit(w);
        w.SizeChanged += () => Display.Fit(w);
        if (Bench.Active)
        {
            // A benchmark run goes straight to the range and quits when it's done.
            _range = new TestRange();
            _range.Setup(Bench.Design());
            _range.ExitRequested += () => GetTree().Quit();
            AddChild(_range);
            return;
        }

        _builder = new Builder();
        _builder.TestDriveRequested += bp => Callable.From(() => StartTestDrive(bp)).CallDeferred();
        _builder.WorldDriveRequested += bp => Callable.From(() => StartTestDrive(bp, true)).CallDeferred();
        AddChild(_builder);
        // The campaign world is made in the background while you build (it takes a few seconds), ready for WORLD.
        _world = System.Threading.Tasks.Task.Run(() => WorldMap.Generate(WorldSeed));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!e.IsActionPressed("render_scale")) return;
        Display.FullRes = !Display.FullRes;
        Display.Fit(GetWindow());
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The campaign world's seed (one world for now).</summary>
    public const int WorldSeed = 1;

    private System.Threading.Tasks.Task<WorldMap> _world;

    private void StartTestDrive(Blueprint bp, bool world = false)
    {
        if (_range != null) return;
        WorldMap map = null;
        if (world)
        {
            _world ??= System.Threading.Tasks.Task.Run(() => WorldMap.Generate(WorldSeed));
            map = _world.Result;
        }

        RemoveChild(_builder);
        _range = new TestRange();
        _range.Setup(bp, map);
        _range.ExitRequested += () => Callable.From(BackToBuilder).CallDeferred();
        AddChild(_range);
    }

    private void BackToBuilder()
    {
        if (_range == null) return;
        RemoveChild(_range);
        _range.QueueFree();
        _range = null;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        AddChild(_builder);
    }
}
