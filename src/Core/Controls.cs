using System;
using System.Collections.Generic;
using System.Linq;

namespace DreamGame.Core;

/// <summary>How a control's key works. The game's own controls keep theirs; moving parts will let you pick.</summary>
public enum ControlUse
{
    /// <summary>Works while you hold the key.</summary>
    Hold,

    /// <summary>Each press does it once.</summary>
    Press,

    /// <summary>Each press switches it on or off.</summary>
    Toggle,

    /// <summary>Each press moves it a step (a ship's telegraph).</summary>
    Steps,

    /// <summary>One key each way: it moves while you hold a key and stops where you let go (moving parts).</summary>
    TwoKeys,
}

/// <summary>
/// One control on a design's CONTROLS screen: one action, or a pair (one key each way: telegraph astern and ahead,
/// rudder to port and to starboard).
/// </summary>
public sealed class ControlDef
{
    public string Id;
    public string Name;
    public string Category;
    public string What;
    public ControlUse Use;

    /// <summary>The game actions it works: one, or two for a pair (the "down" or "left" one first).</summary>
    public string[] Actions;

    /// <summary>For a pair, what each of its keys does ("Astern", "Ahead").</summary>
    public string[] Labels;

    /// <summary>The game's keys for each action (before the design sets its own).</summary>
    public string[][] DefaultKeys;

    /// <summary>The ways its keys can work, when there's a choice (moving parts: toggle, hold or two keys).</summary>
    public ControlUse[] Modes = Array.Empty<ControlUse>();

    /// <summary>For a moving part's control, which of the design's <see cref="VehicleAnalysis.Movers"/> it works.</summary>
    public int MoverIndex = -1;

    public bool IsPair => Actions.Length == 2;

    public string[] DefaultFor(int slot) => DefaultKeys != null && slot < DefaultKeys.Length ? DefaultKeys[slot] : Array.Empty<string>();
}

/// <summary>
/// What a key does on a design, for the CONTROLS screen: the controls bound to it, and whether it's one of the keys
/// every vehicle shares.
/// </summary>
public sealed class KeyUse
{
    public string Key;
    public readonly List<(ControlDef Control, int Slot)> Controls = new();

    /// <summary>The game's own use of the key in every vehicle (the tactical map, get in and out), or null.</summary>
    public string GameWide;

    /// <summary>What the game puts on this key for parts this design hasn't got (torpedoes on a tank), or null.</summary>
    public string ElsewhereFor;

    /// <summary>The design took the game-wide key for one of its own controls.</summary>
    public bool Taken;

    /// <summary>Two different actions on the key that can't share it, or a game-wide key used without taking it.</summary>
    public bool Clash;
}

/// <summary>
/// The controls on each design and the keys they're on (see "Moving parts and controls" in docs/DESIGN.md). The game's
/// defaults apply unless the design sets its own keys, which are saved in its blueprint; the game puts a design's keys
/// in place while you're in its seat. Keys are named as the game's input names them: "W", "Space", "Key1", "Up",
/// "Bracketleft", "F1"; the mouse as "Mouse:Left", "Mouse:Right", "Mouse:Middle", "Mouse:WheelUp", "Mouse:WheelDown".
/// </summary>
public static class Controls
{
    /// <summary>The game's default keys for every action a design can set.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Defaults = new Dictionary<string, string[]>
    {
        ["move_forward"] = new[] { "W", "Up" },
        ["move_back"] = new[] { "S", "Down" },
        ["steer_left"] = new[] { "A", "Left" },
        ["steer_right"] = new[] { "D", "Right" },
        ["brake"] = new[] { "Space" },
        ["dive"] = new[] { "C" },
        ["fire"] = new[] { "Mouse:Left" },
        ["zoom"] = new[] { "Mouse:Right" },
        ["free_look"] = new[] { "C" },
        ["camera_closer"] = new[] { "Mouse:WheelUp" },
        ["camera_further"] = new[] { "Mouse:WheelDown" },
        ["toggle_ammo"] = new[] { "Q" },
        ["gunner_mode"] = new[] { "G" },
        ["torpedo"] = new[] { "F" },
        ["missile"] = new[] { "X" },
        ["bomb"] = new[] { "B" },
        ["vtol"] = new[] { "V" },
        ["lights"] = new[] { "H" },
        ["smoke"] = new[] { "Z" },
        ["blade"] = new[] { "K" },
        ["emergency_power"] = new[] { "N" },
        ["flight_mode"] = new[] { "U" },
    };

    /// <summary>What the game uses a design action's default key for, said plainly (for keys a design leaves free).</summary>
    private static readonly IReadOnlyDictionary<string, string> ActionNames = new Dictionary<string, string>
    {
        ["torpedo"] = "Torpedoes", ["missile"] = "Missiles", ["bomb"] = "Bombs", ["vtol"] = "Hover", ["lights"] = "Lights",
        ["smoke"] = "Smoke", ["blade"] = "Dozer blade", ["emergency_power"] = "Emergency power", ["flight_mode"] = "Flight mode",
        ["dive"] = "Dive", ["free_look"] = "Free look", ["gunner_mode"] = "Gunner mode", ["toggle_ammo"] = "Ammunition",
        ["brake"] = "Brake", ["fire"] = "Fire", ["zoom"] = "Aim",
    };

    /// <summary>The keys every vehicle shares, and what they do. A design can take one, but has to say so.</summary>
    public static readonly IReadOnlyDictionary<string, string> GameWide = new Dictionary<string, string>
    {
        ["Escape"] = "Menu", ["Tab"] = "Builder", ["E"] = "Get in / out", ["M"] = "Tactical map", ["O"] = "Vehicle options",
        ["P"] = "Plan a zone", ["L"] = "Live fire (range)", ["T"] = "Targets (range)", ["R"] = "Recover (range)",
        ["Backspace"] = "Respawn", ["Key1"] = "Driver's seat", ["Key2"] = "Gunner's seat", ["Key3"] = "Commander's seat",
        ["F1"] = "Help", ["F3"] = "Performance", ["F4"] = "Render scale", ["F9"] = "Time of day", ["F10"] = "Weather", ["F11"] = "Battle drill",
        ["F12"] = "Distant tanks glide",
    };

    // (Not F5 to F8: run from the Godot editor, those are its own run, run scene, pause and stop keys, and it catches
    // them before the game does. F8 used to start the battle drill and stopped the game instead.)

    /// <summary>The game-wide actions and the key each is on (the game takes a design's taken keys off these while you drive it).</summary>
    public static readonly IReadOnlyDictionary<string, string> GameWideActions = new Dictionary<string, string>
    {
        ["interact"] = "E", ["to_builder"] = "Tab", ["tactical_map"] = "M", ["vehicle_options"] = "O", ["zone_planner"] = "P",
        ["live_fire"] = "L", ["reset_targets"] = "T", ["recover"] = "R", ["respawn"] = "Backspace", ["help"] = "F1",
        ["perf_overlay"] = "F3", ["render_scale"] = "F4", ["time_of_day"] = "F9", ["weather"] = "F10", ["battle_drill"] = "F11",
        ["reduced_tier"] = "F12",
    };

    /// <summary>
    /// Actions that may share a key because they never work at the same time: free look is for flying the plane
    /// yourself, descending only when the instructor flies it.
    /// </summary>
    private static readonly (string, string)[] MayShare = { ("free_look", "dive") };

    public static string Describe(ControlUse use) => use switch
    {
        ControlUse.Hold => "Works while you hold the key.",
        ControlUse.Press => "Each press does it once.",
        ControlUse.Toggle => "Each press switches it on or off.",
        ControlUse.TwoKeys => "One key each way: it moves while you hold a key and stops where you let go.",
        _ => "Each press moves it one step.",
    };

    /// <summary>How a moving part's key works, said for moving parts.</summary>
    public static string DescribeMover(ControlUse use) => use switch
    {
        ControlUse.Toggle => "Each press moves it all the way out, and the next brings it back.",
        ControlUse.Hold => "It moves out while you hold the key and goes back when you let go.",
        _ => Describe(use),
    };

    /// <summary>The order categories show in.</summary>
    public static readonly string[] Categories = { "Drive", "Helm", "Flight", "Weapons", "Moving parts", "Systems", "Driving" };

    private static string[] DefaultOf(string action) => Defaults.TryGetValue(action, out string[] d) ? d : Array.Empty<string>();

    private static ControlDef One(string action, string name, string cat, ControlUse use, string what) =>
        new() { Id = action, Name = name, Category = cat, Use = use, What = what, Actions = new[] { action }, DefaultKeys = new[] { DefaultOf(action) } };

    private static ControlDef Pair(string id, string name, string cat, ControlUse use, string what, string a, string la, string b, string lb) =>
        new()
        {
            Id = id, Name = name, Category = cat, Use = use, What = what, Actions = new[] { a, b }, Labels = new[] { la, lb },
            DefaultKeys = new[] { DefaultOf(a), DefaultOf(b) },
        };

    /// <summary>The keys moving parts get unless the design says otherwise: the number keys for parts that go out and back, pairs of bracket-row keys for turntables.</summary>
    private static readonly string[] MoverKeys = { "Key4", "Key5", "Key6", "Key7", "Key8", "Key9", "Key0" };
    private static readonly (string, string)[] MoverPairs = { ("Bracketleft", "Bracketright"), ("Comma", "Period"), ("Semicolon", "Apostrophe"), ("Minus", "Equal") };

    /// <summary>A control for each moving part that can move, keyed by where the part is.</summary>
    private static void AddMovers(List<ControlDef> list, VehicleAnalysis a, Blueprint bp)
    {
        int single = 0, pair = 0;
        for (int i = 0; i < a.Movers.Count; i++)
        {
            MoverInfo m = a.Movers[i];
            if (m.Stuck != null) continue;
            MotionSpec spec = m.Def.Motion;
            bool spin = spec.Kind == MotionKind.Spin;
            ControlUse[] modes = spin ? new[] { ControlUse.TwoKeys } : new[] { ControlUse.Toggle, ControlUse.Hold, ControlUse.TwoKeys };
            string one = !spin && single < MoverKeys.Length ? MoverKeys[single++] : null;
            (string, string)? two = spin && pair < MoverPairs.Length ? MoverPairs[pair++] : null;
            ControlUse use = ModeOf(bp, m.ControlId, modes);
            string[] labels = spec.Kind switch
            {
                MotionKind.Spin => new[] { "Left", "Right" },
                MotionKind.Slide => new[] { "Lower", "Raise" },
                _ => new[] { "Back", "Over" },
            };
            string what = spec.Kind switch
            {
                MotionKind.Swing => $"Swings what's built on it round its pin, up to {spec.Max:0}° either way ({m.Cells} blocks).",
                MotionKind.Slide => $"Pushes what's built on it out by up to {spec.Max:0.##} m ({m.Cells} blocks).",
                _ => $"Turns what's built on it all the way round ({m.Cells} blocks).",
            };
            string[] none = Array.Empty<string>();
            var c = new ControlDef
            {
                Id = m.ControlId, Name = m.Name, Category = "Moving parts", Use = use, What = what, Modes = modes, MoverIndex = i,
            };
            if (use == ControlUse.TwoKeys)
            {
                c.Actions = new[] { m.ControlId + "-", m.ControlId + "+" };
                c.Labels = labels;
                c.DefaultKeys = new[] { two.HasValue ? new[] { two.Value.Item1 } : none, two.HasValue ? new[] { two.Value.Item2 } : one != null ? new[] { one } : none };
            }
            else
            {
                c.Actions = new[] { m.ControlId + "+" };
                c.DefaultKeys = new[] { one != null ? new[] { one } : none };
            }

            list.Add(c);
        }
    }

    /// <summary>How a control's keys work on this design: its own choice if it made one the control allows, else the first allowed.</summary>
    public static ControlUse ModeOf(Blueprint bp, string id, ControlUse[] allowed) =>
        bp?.ControlModes != null && bp.ControlModes.TryGetValue(id, out string s) && Enum.TryParse(s, out ControlUse u) && Array.IndexOf(allowed, u) >= 0
            ? u
            : allowed[0];

    /// <summary>Picks how a control's keys work on a design (its first choice: nothing saved).</summary>
    public static void SetMode(Blueprint bp, ControlDef c, ControlUse use)
    {
        if (c.Modes.Length == 0 || Array.IndexOf(c.Modes, use) < 0) return;
        if (use == c.Modes[0])
        {
            bp.ControlModes?.Remove(c.Id);
            if (bp.ControlModes is { Count: 0 }) bp.ControlModes = null;
            return;
        }

        (bp.ControlModes ??= new Dictionary<string, string>())[c.Id] = use.ToString();
    }

    /// <summary>The controls a design has: driving it (by how it moves), its weapons and systems, and the camera.</summary>
    public static List<ControlDef> For(VehicleAnalysis a, Blueprint bp = null)
    {
        var list = new List<ControlDef>();
        switch (a.Mode)
        {
            case MobilityMode.Ground:
                list.Add(Pair("drive", "Drive", "Drive", ControlUse.Hold, "Forward and reverse.", "move_back", "Reverse", "move_forward", "Forward"));
                list.Add(Pair("steer", "Steer", "Drive", ControlUse.Hold, "Turns while you hold the key.", "steer_left", "Left", "steer_right", "Right"));
                list.Add(One("brake", "Brake", "Drive", ControlUse.Hold, "Brakes while you hold it."));
                break;
            case MobilityMode.Ship or MobilityMode.Submarine or MobilityMode.Airship:
                list.Add(Pair("telegraph", "Telegraph", "Helm", ControlUse.Steps, "Sets the engines: full astern, half astern, stop, slow, half and full ahead.",
                    "move_back", "Astern", "move_forward", "Ahead"));
                list.Add(Pair("rudder", "Rudder", "Helm", ControlUse.Hold, "Turns while you hold the key.", "steer_left", "Port", "steer_right", "Starboard"));
                if (a.Mode == MobilityMode.Ship) list.Add(One("brake", "All stop", "Helm", ControlUse.Press, "Rings the telegraph straight to stop."));
                else if (a.Mode == MobilityMode.Submarine)
                    list.Add(Pair("depth", "Depth", "Helm", ControlUse.Hold, "Dives deeper or rises while you hold the key.", "dive", "Dive", "brake", "Rise"));
                else list.Add(Pair("height", "Height", "Helm", ControlUse.Hold, "Goes down or up while you hold the key.", "dive", "Down", "brake", "Up"));
                break;
            case MobilityMode.Plane:
                list.Add(Pair("throttle", "Throttle", "Flight", ControlUse.Hold, "More or less power while you hold the key.", "move_back", "Less", "move_forward", "More"));
                list.Add(Pair("rudder", "Rudder", "Flight", ControlUse.Hold, "Yaws the nose while you hold the key (the mouse is the stick).", "steer_left", "Left", "steer_right", "Right"));
                list.Add(One("brake", "Wheel brakes", "Flight", ControlUse.Hold, "Brakes on the ground. When the instructor flies, it climbs."));
                list.Add(One("dive", "Descend", "Flight", ControlUse.Hold, "When the instructor flies, it descends."));
                list.Add(One("flight_mode", "Flight mode", "Flight", ControlUse.Toggle, "Swaps between flying it yourself and the instructor flying where you look."));
                break;
            case MobilityMode.Helicopter or MobilityMode.Hover:
                list.Add(Pair("throttle", "Forward and back", "Flight", ControlUse.Hold, "Leans forward or back while you hold the key.", "move_back", "Back", "move_forward", "Forward"));
                list.Add(Pair("rudder", "Turn", "Flight", ControlUse.Hold, "Turns while you hold the key.", "steer_left", "Left", "steer_right", "Right"));
                list.Add(Pair("height", "Height", "Flight", ControlUse.Hold, "Goes down or up while you hold the key.", "dive", "Down", "brake", "Up"));
                break;
        }

        if (a.Mode == MobilityMode.Hover && a.Air.WingAreaM2 > 4f &&
            a.Thrusters.Any(t => t.Direction.Y == 0 && t.Kind is BlockKind.AirPropeller or BlockKind.JetEngine))
            list.Add(One("vtol", "Hover / wing-borne", "Flight", ControlUse.Toggle, "Swaps between hovering and flying on the wings."));
        if (a.Jets > 0 || a.BuiltJets.Count > 0)
            list.Add(One("emergency_power", "Emergency power", "Flight", ControlUse.Toggle, "More push and fuel from the jets, until they overheat."));

        if (a.Guns.Count > 0)
        {
            list.Add(One("fire", "Fire", "Weapons", ControlUse.Hold, "Fires the guns you're aiming."));
            list.Add(One("toggle_ammo", "Next ammunition", "Weapons", ControlUse.Press, "Switches the guns to their next kind of round."));
            if (!a.IsBuilding) list.Add(One("gunner_mode", "Gunner mode", "Weapons", ControlUse.Toggle, "Swaps between driving and aiming the guns."));
        }

        if (a.TorpedoTubes.Count > 0) list.Add(One("torpedo", "Torpedo", "Weapons", ControlUse.Press, "Fires a torpedo."));
        if (a.Missiles.Count > 0) list.Add(One("missile", "Missile", "Weapons", ControlUse.Press, "Launches a missile at the locked target."));
        if (a.BombRacks.Count > 0) list.Add(One("bomb", "Bomb", "Weapons", ControlUse.Press, "Drops a bomb."));
        if (a.Kit.SmokeLaunchers > 0) list.Add(One("smoke", "Smoke", "Weapons", ControlUse.Press, "Fires the smoke launchers."));
        AddMovers(list, a, bp);

        if (a.Kit.Headlights + a.Kit.Searchlights > 0) list.Add(One("lights", "Lights", "Systems", ControlUse.Toggle, "Headlights and searchlights on or off."));
        if (a.Kit.DozerBlades > 0) list.Add(One("blade", "Dozer blade", "Systems", ControlUse.Toggle, "Lowers the blade to dig, raises it to push earth."));

        list.Add(One("zoom", "Aim", "Driving", ControlUse.Hold, "Looks down the sights and zooms in."));
        if (a.Mode == MobilityMode.Plane) list.Add(One("free_look", "Free look", "Driving", ControlUse.Hold, "Frees the camera to look round while you fly."));
        list.Add(Pair("camera", "Camera distance", "Driving", ControlUse.Press, "Brings the camera closer or moves it further away.", "camera_further", "Further", "camera_closer", "Closer"));
        return list;
    }

    /// <summary>The keys an action is on for this design: its own if it set them, otherwise the game's.</summary>
    public static IReadOnlyList<string> KeysOf(Blueprint bp, string action) =>
        bp?.Controls != null && bp.Controls.TryGetValue(action, out List<string> keys) ? keys
        : Defaults.TryGetValue(action, out string[] d) ? d : Array.Empty<string>();

    /// <summary>The keys one of a control's actions is on for this design: its own, or the control's defaults.</summary>
    public static IReadOnlyList<string> KeysOf(Blueprint bp, ControlDef c, int slot) =>
        bp?.Controls != null && bp.Controls.TryGetValue(c.Actions[slot], out List<string> keys) ? keys : c.DefaultFor(slot);

    /// <summary>Sets one of a control's actions' keys (back to its defaults: nothing saved).</summary>
    public static void SetKeys(Blueprint bp, ControlDef c, int slot, IEnumerable<string> keys)
    {
        List<string> list = keys.Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();
        string action = c.Actions[slot];
        if (c.DefaultFor(slot).SequenceEqual(list))
        {
            bp.Controls?.Remove(action);
            if (bp.Controls is { Count: 0 }) bp.Controls = null;
            return;
        }

        (bp.Controls ??= new Dictionary<string, List<string>>())[action] = list;
    }

    /// <summary>Sets an action's keys on a design (back to the game's: nothing saved).</summary>
    public static void SetKeys(Blueprint bp, string action, IEnumerable<string> keys)
    {
        List<string> list = keys.Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();
        bool isDefault = Defaults.TryGetValue(action, out string[] d) && d.SequenceEqual(list);
        if (isDefault)
        {
            bp.Controls?.Remove(action);
            if (bp.Controls is { Count: 0 }) bp.Controls = null;
            return;
        }

        (bp.Controls ??= new Dictionary<string, List<string>>())[action] = list;
    }

    /// <summary>Lets a design use one of the keys every vehicle shares for its own control (or gives it back).</summary>
    public static void Take(Blueprint bp, string key, bool take = true)
    {
        if (take)
        {
            bp.TakenKeys ??= new List<string>();
            if (!bp.TakenKeys.Contains(key)) bp.TakenKeys.Add(key);
        }
        else
        {
            bp.TakenKeys?.Remove(key);
        }

        if (bp.TakenKeys is { Count: 0 }) bp.TakenKeys = null;
    }

    /// <summary>Everything about one key on this design.</summary>
    public static KeyUse Use(Blueprint bp, IReadOnlyList<ControlDef> controls, string key)
    {
        var u = new KeyUse { Key = key };
        foreach (ControlDef c in controls)
            for (int i = 0; i < c.Actions.Length; i++)
                if (KeysOf(bp, c, i).Contains(key))
                    u.Controls.Add((c, i));
        GameWide.TryGetValue(key, out u.GameWide);
        u.Taken = bp?.TakenKeys?.Contains(key) == true;
        var actions = u.Controls.Select(x => x.Control.Actions[x.Slot]).Distinct().ToList();
        bool partClash = actions.Count > 1 && !actions.All(x => actions.All(y => x == y || CanShare(x, y)));
        u.Clash = partClash || u.GameWide != null && u.Controls.Count > 0 && !u.Taken;
        if (u.Controls.Count == 0)
        {
            var ours = new HashSet<string>(controls.SelectMany(c => c.Actions));
            string other = Defaults.Where(kv => kv.Value.Contains(key) && !ours.Contains(kv.Key)).Select(kv => kv.Key).FirstOrDefault();
            if (other != null && ActionNames.TryGetValue(other, out string n)) u.ElsewhereFor = n;
        }

        return u;
    }

    private static bool CanShare(string a, string b) => MayShare.Any(p => p.Item1 == a && p.Item2 == b || p.Item1 == b && p.Item2 == a);

    /// <summary>Every key on this design that clashes, and with what.</summary>
    public static List<KeyUse> Clashes(Blueprint bp, IReadOnlyList<ControlDef> controls) =>
        controls.SelectMany(c => Enumerable.Range(0, c.Actions.Length).SelectMany(i => KeysOf(bp, c, i))).Distinct()
            .Select(k => Use(bp, controls, k)).Where(u => u.Clash).ToList();

    /// <summary>The keys a control is on that clash.</summary>
    public static List<string> ClashingKeys(Blueprint bp, IReadOnlyList<ControlDef> controls, ControlDef c) =>
        Enumerable.Range(0, c.Actions.Length).SelectMany(i => KeysOf(bp, c, i)).Distinct().Where(k => Use(bp, controls, k).Clash).ToList();

    /// <summary>Keys nothing on this design uses and no vehicle shares, to suggest.</summary>
    public static List<string> FreeKeys(Blueprint bp, IReadOnlyList<ControlDef> controls)
    {
        string[] candidates =
        {
            "Key4", "Key5", "Key6", "Key7", "Key8", "Key9", "Key0", "F", "B", "V", "Z", "K", "N", "U", "Y", "I", "J",
            "Bracketleft", "Bracketright", "Semicolon", "Apostrophe", "Comma", "Period", "Slash", "Mouse:Middle",
        };
        return candidates.Where(k => !GameWide.ContainsKey(k) && Use(bp, controls, k).Controls.Count == 0).ToList();
    }

    /// <summary>A key's name as it's printed on the keyboard.</summary>
    public static string Label(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        if (key.StartsWith("Key") && key.Length == 4 && char.IsDigit(key[3])) return key[3..];
        return key switch
        {
            "Up" => "↑", "Down" => "↓", "Left" => "←", "Right" => "→", "Space" => "Space", "Escape" => "Esc", "Backspace" => "Back",
            "Bracketleft" => "[", "Bracketright" => "]", "Semicolon" => ";", "Apostrophe" => "'", "Comma" => ",", "Period" => ".",
            "Slash" => "/", "Backslash" => "\\", "Minus" => "-", "Equal" => "=", "Quoteleft" => "`", "Enter" => "Enter",
            "Mouse:Left" => "LMB", "Mouse:Right" => "RMB", "Mouse:Middle" => "MMB", "Mouse:WheelUp" => "Wheel ↑", "Mouse:WheelDown" => "Wheel ↓",
            _ => key,
        };
    }

    /// <summary>One of a control's actions' keys as one short label ("W / ↑"), or "–" when it has none.</summary>
    public static string LabelOf(Blueprint bp, ControlDef c, int slot)
    {
        IReadOnlyList<string> keys = KeysOf(bp, c, slot);
        return keys.Count == 0 ? "–" : string.Join(" / ", keys.Select(Label));
    }

    /// <summary>An action's keys as one short label ("W / ↑"), or "–" when it has none.</summary>
    public static string LabelOf(Blueprint bp, string action)
    {
        IReadOnlyList<string> keys = KeysOf(bp, action);
        return keys.Count == 0 ? "–" : string.Join(" / ", keys.Select(Label));
    }
}
