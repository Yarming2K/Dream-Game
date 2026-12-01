using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Keyboard and mouse bindings, registered in code so they're easy to read and change. The keys a design's controls
/// are on come from Core's <see cref="Controls"/> (the game's defaults, or the design's own): <see cref="ApplyDesign"/>
/// puts a design's keys in place while you're in its seat and the game's back when you leave.
/// </summary>
public static class GameInput
{
    private static HashSet<string> _taken = new();

    /// <summary>The actions made for the moving parts of the design you're in (one or two per part), erased when you leave.</summary>
    private static readonly List<string> _moverActions = new();

    public static void Register()
    {
        foreach ((string action, string[] keys) in Controls.Defaults) Set(action, keys);
        foreach ((string action, string key) in Controls.GameWideActions) Set(action, new[] { key });
    }

    /// <summary>
    /// Puts a design's keys on its controls (null: the game's), and takes the keys every vehicle shares that the design
    /// uses for its own controls off the game's actions while it's in charge. Its moving parts get actions of their own
    /// ("mover@x,y,z+" and "-"), made here and erased when you leave.
    /// </summary>
    public static void ApplyDesign(Blueprint bp, VehicleAnalysis analysis = null)
    {
        _taken = bp?.TakenKeys != null ? new HashSet<string>(bp.TakenKeys) : new HashSet<string>();
        foreach (string action in Controls.Defaults.Keys) Set(action, Controls.KeysOf(bp, action));
        foreach ((string action, string key) in Controls.GameWideActions) Set(action, _taken.Contains(key) ? Array.Empty<string>() : new[] { key });

        foreach (string action in _moverActions)
            if (InputMap.HasAction(action))
                InputMap.EraseAction(action);
        _moverActions.Clear();
        if (bp == null || analysis == null) return;
        foreach (ControlDef c in Controls.For(analysis, bp).Where(c => c.MoverIndex >= 0))
            for (int i = 0; i < c.Actions.Length; i++)
            {
                Set(c.Actions[i], Controls.KeysOf(bp, c, i));
                _moverActions.Add(c.Actions[i]);
            }
    }

    /// <summary>Whether the design you're in has taken one of the shared keys (the seat keys 1 to 3 are read directly).</summary>
    public static bool TakenByDesign(Key key) => _taken.Contains(key.ToString());

    /// <summary>The key names an input event stands for, as Core names them ("W", "Mouse:Right"), or null.</summary>
    public static string NameOf(InputEvent e) => e switch
    {
        InputEventKey k => k.PhysicalKeycode == Key.None ? null : k.PhysicalKeycode.ToString(),
        InputEventMouseButton mb => mb.ButtonIndex switch
        {
            MouseButton.Left => "Mouse:Left", MouseButton.Right => "Mouse:Right", MouseButton.Middle => "Mouse:Middle",
            MouseButton.WheelUp => "Mouse:WheelUp", MouseButton.WheelDown => "Mouse:WheelDown", _ => null,
        },
        _ => null,
    };

    /// <summary>An action's keys as they're printed ("W / ↑"), for hints on screen.</summary>
    public static string Label(string action)
    {
        if (!InputMap.HasAction(action)) return "";
        var names = InputMap.ActionGetEvents(action).Select(NameOf).Where(n => n != null).ToList();
        return names.Count == 0 ? "–" : string.Join(" / ", names.Select(Controls.Label));
    }

    private static InputEvent EventFor(string key)
    {
        if (key.StartsWith("Mouse:"))
        {
            MouseButton b = key[6..] switch
            {
                "Left" => MouseButton.Left, "Right" => MouseButton.Right, "Middle" => MouseButton.Middle,
                "WheelUp" => MouseButton.WheelUp, "WheelDown" => MouseButton.WheelDown, _ => MouseButton.None,
            };
            return b == MouseButton.None ? null : new InputEventMouseButton { ButtonIndex = b };
        }

        return Enum.TryParse(key, out Key k) && k != Key.None ? new InputEventKey { PhysicalKeycode = k } : null;
    }

    private static void Set(string action, IEnumerable<string> keys)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        InputMap.ActionEraseEvents(action);
        foreach (string key in keys)
            if (EventFor(key) is { } e)
                InputMap.ActionAddEvent(action, e);
    }
}
