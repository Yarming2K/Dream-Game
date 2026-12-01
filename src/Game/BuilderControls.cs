using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The builder's CONTROLS mode (see "Moving parts and controls" in docs/DESIGN.md), switched on the top rail. The
/// design's controls sit on the glass leaning in from the left where the parts usually are; the picked control on the
/// glass on the right where the design's numbers usually are; and the keyboard and mouse along the bottom where the
/// tools usually are, every key labelled with what it does on this design. Click a key chip, then press the key you
/// want (or a mouse button, or roll the wheel): Esc cancels, Backspace clears. The keys are saved in the blueprint
/// and put in place while you're in the design's seat.
/// </summary>
public partial class Builder
{
    private bool _controlsMode;

    /// <summary>The design's own keys (only its <see cref="Blueprint.Controls"/> and <see cref="Blueprint.TakenKeys"/> are used).</summary>
    private readonly Blueprint _ctl = new();

    private List<ControlDef> _ctlList = new();
    private string _ctlSel, _ctlCat = "All", _ctlInfoKey;

    /// <summary>The key chip waiting for a key: which control, which of its two directions, which of its keys.</summary>
    private (string Id, int Slot, int Index)? _capture;

    private VBoxContainer _partsColumn, _ctlLeft, _ctlRows, _ctlCard;
    private Control _designScroll;
    private CurvedRail _toolsRail;
    private Button _buildTab, _controlsTab;
    private HFlowContainer _ctlCats;
    private ScrollContainer _ctlRight;
    private PanelContainer _kbPanel;
    private Label _kbInfo;
    private readonly Dictionary<string, Button> _keycaps = new();
    private float _kbWidth;

    private static readonly Color Warn = Ui.Warn, Note = new(1f, 0.89f, 0.48f);

    // ---------------------------------------------------------------- building the UI

    private Control BuildModeSwitch()
    {
        HBoxContainer row = Ui.Row(0);
        _buildTab = Ui.Button("BUILD", () => SetControlsMode(false), "Build the design: parts and tools", "Pill");
        _controlsTab = Ui.Button("CONTROLS", () => SetControlsMode(true), "Set the keys for this design's controls", "Pill");
        foreach (Button b in new[] { _buildTab, _controlsTab })
        {
            b.ToggleMode = true;
            row.AddChild(b);
        }

        _buildTab.SetPressedNoSignal(true);
        return row;
    }

    private void BuildControlsUi(Control root, PanelContainer left, PanelContainer right)
    {
        // The list, in the left panel beside the parts column.
        _ctlLeft = Ui.Column(10);
        _ctlLeft.Visible = false;
        left.AddChild(_ctlLeft);
        _ctlLeft.AddChild(Ui.Section("Controls"));
        _ctlCats = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _ctlCats.AddThemeConstantOverride("h_separation", 5);
        _ctlCats.AddThemeConstantOverride("v_separation", 5);
        _ctlLeft.AddChild(_ctlCats);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _ctlLeft.AddChild(scroll);
        _ctlRows = Ui.Column(4);
        _ctlRows.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(_ctlRows);
        _ctlLeft.AddChild(Ui.Wrapped("Click a key, then press the one you want (or a mouse button). Esc cancels, Backspace clears.", 12, Ui.Dim));

        // The picked control, in the right panel beside the design's numbers.
        _ctlRight = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Visible = false };
        right.AddChild(_ctlRight);
        _ctlCard = Ui.Column(9);
        _ctlCard.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _ctlCard.CustomMinimumSize = new Vector2(310, 0);
        _ctlRight.AddChild(_ctlCard);

        // The keyboard and mouse along the bottom.
        _kbPanel = new PanelContainer { Visible = false };
        root.AddChild(_kbPanel);
        _kbPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _kbPanel.GrowHorizontal = Control.GrowDirection.Both;
        _kbPanel.GrowVertical = Control.GrowDirection.Begin;
        _kbPanel.OffsetBottom = -8;
        VBoxContainer col = Ui.Column(8);
        _kbPanel.AddChild(col);
        col.AddChild(BuildKeyboard());
        _kbInfo = Ui.Wrapped("", 13, Ui.Dim);
        _kbInfo.CustomMinimumSize = new Vector2(_kbWidth, 36);
        col.AddChild(_kbInfo);
        _kbPanel.Resized += () => _kbPanel.PivotOffset = new Vector2(_kbPanel.Size.X * 0.5f, _kbPanel.Size.Y);
        GetViewport().SizeChanged += FitKeyboard;
    }

    private const float U = 42f, Gap = 4f, KeyH = 40f, FKeyH = 28f;

    /// <summary>The keyboard laid out by hand: each row's keys by width in key units, the modifier keys greyed (combos later).</summary>
    private Control BuildKeyboard()
    {
        (string Code, float W, bool Mod)[][] rows =
        {
            new[] { ("Escape", 1f, false), ("", 0.8f, false), ("F1", 1f, false), ("F2", 1f, false), ("F3", 1f, false), ("F4", 1f, false), ("", 0.5f, false), ("F5", 1f, false), ("F6", 1f, false), ("F7", 1f, false), ("F8", 1f, false), ("", 0.5f, false), ("F9", 1f, false), ("F10", 1f, false), ("F11", 1f, false), ("F12", 1f, false) },
            new[] { ("Quoteleft", 1f, false), ("Key1", 1f, false), ("Key2", 1f, false), ("Key3", 1f, false), ("Key4", 1f, false), ("Key5", 1f, false), ("Key6", 1f, false), ("Key7", 1f, false), ("Key8", 1f, false), ("Key9", 1f, false), ("Key0", 1f, false), ("Minus", 1f, false), ("Equal", 1f, false), ("Backspace", 1.8f, false) },
            new[] { ("Tab", 1.4f, false), ("Q", 1f, false), ("W", 1f, false), ("E", 1f, false), ("R", 1f, false), ("T", 1f, false), ("Y", 1f, false), ("U", 1f, false), ("I", 1f, false), ("O", 1f, false), ("P", 1f, false), ("Bracketleft", 1f, false), ("Bracketright", 1f, false), ("Backslash", 1.4f, false) },
            new[] { ("Caps", 1.7f, true), ("A", 1f, false), ("S", 1f, false), ("D", 1f, false), ("F", 1f, false), ("G", 1f, false), ("H", 1f, false), ("J", 1f, false), ("K", 1f, false), ("L", 1f, false), ("Semicolon", 1f, false), ("Apostrophe", 1f, false), ("Enter", 2.1f, false) },
            new[] { ("Shift", 2.2f, true), ("Z", 1f, false), ("X", 1f, false), ("C", 1f, false), ("V", 1f, false), ("B", 1f, false), ("N", 1f, false), ("M", 1f, false), ("Comma", 1f, false), ("Period", 1f, false), ("Slash", 1f, false), ("Shift", 2.6f, true) },
            new[] { ("Ctrl", 1.5f, true), ("Alt", 1.3f, true), ("Space", 6.4f, false), ("Alt", 1.3f, true), ("Left", 1f, false), ("Up", 1f, false), ("Down", 1f, false), ("Right", 1f, false) },
        };
        var kb = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        float y = 0, rowsW = 0;
        for (int r = 0; r < rows.Length; r++)
        {
            float x = 0, h = r == 0 ? FKeyH : KeyH;
            foreach ((string code, float w, bool mod) in rows[r])
            {
                float width = w * U + (w - 1) * Gap;
                if (code.Length > 0)
                {
                    Button b = mod ? Keycap(code, true) : Keycap(code, false);
                    b.Position = new Vector2(x, y);
                    b.Size = new Vector2(width, h);
                    kb.AddChild(b);
                }

                x += width + Gap;
            }

            rowsW = Mathf.Max(rowsW, x);
            y += h + Gap;
        }

        // The mouse: the two buttons either side of the wheel (up, the middle button, down).
        float mx = rowsW + 2.5f * Gap, top = FKeyH + Gap, tall = 3 * KeyH + 2 * Gap, side = 1.15f * U, mid = 0.95f * U;
        (string Code, float X, float Y, float W, float H)[] mouse =
        {
            ("Mouse:Left", mx, top, side, tall), ("Mouse:WheelUp", mx + side + Gap, top, mid, (tall - 2 * Gap) / 3),
            ("Mouse:Middle", mx + side + Gap, top + (tall + Gap) / 3, mid, (tall - 2 * Gap) / 3),
            ("Mouse:WheelDown", mx + side + Gap, top + 2 * (tall + Gap) / 3, mid, (tall - 2 * Gap) / 3),
            ("Mouse:Right", mx + side + mid + 2 * Gap, top, side, tall),
        };
        foreach ((string code, float x, float yy, float w, float h) in mouse)
        {
            Button b = Keycap(code, false);
            b.Position = new Vector2(x, yy);
            b.Size = new Vector2(w, h);
            kb.AddChild(b);
        }

        Label m = Ui.Caption("Mouse", Ui.Faint);
        m.Position = new Vector2(mx, top + tall + 8);
        kb.AddChild(m);
        _kbWidth = mx + 2 * side + mid + 2 * Gap;
        kb.CustomMinimumSize = new Vector2(_kbWidth, y - Gap);
        return kb;
    }

    private Button Keycap(string code, bool mod)
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.None, ClipText = true, Alignment = HorizontalAlignment.Left, Disabled = mod };
        b.AddThemeFontOverride("font", Ui.HeadingFont);
        b.AddThemeFontSizeOverride("font_size", 11);
        b.TooltipText = mod ? "Key combinations come later" : "";
        if (mod)
        {
            b.Text = code;
            StyleBoxFlat s = KeyStyle(new Color(0, 0, 0, 0), new Color(1, 1, 1, 0.1f));
            b.AddThemeStyleboxOverride("disabled", s);
            b.AddThemeColorOverride("font_disabled_color", Ui.Faint);
            return b;
        }

        b.Pressed += () => OnKeycap(code);
        b.MouseEntered += () => { _ctlInfoKey = code; ShowInfo(); };
        _keycaps[code] = b;
        return b;
    }

    private static StyleBoxFlat KeyStyle(Color bg, Color edge, int width = 1, Color? bottom = null)
    {
        StyleBoxFlat s = Ui.Box(bg, 4, 5, edge, width);
        s.BorderWidthBottom = 3;
        if (bottom.HasValue) s.BorderColor = bottom.Value;
        s.ContentMarginTop = 3;
        s.ContentMarginBottom = 3;
        return s;
    }

    // ---------------------------------------------------------------- mode

    private void SetControlsMode(bool on)
    {
        _buildTab?.SetPressedNoSignal(!on);
        _controlsTab?.SetPressedNoSignal(on);
        if (on == _controlsMode) return;
        _controlsMode = on;
        _capture = null;
        if (on)
        {
            // Put the building tools away.
            if (_shaping) FinishShape();
            if (_carving) FinishCarve();
            if (_pasting) StopPaste();
            SetBoxMode(BoxMode.Off);
            if (_batch.ArmorView) SetArmorView(false);
            if (_batch.DragView) SetFlightView(false);
            foreach (Control c in new Control[] { _carvePanel, _zonePanel, _shapePanel, _armorLegend, _flightLegend })
                if (c != null) c.Visible = false;
        }

        _partsColumn.Visible = !on;
        _designScroll.Visible = !on;
        _toolsRail.Visible = !on;
        _ctlLeft.Visible = on;
        _ctlRight.Visible = on;
        _kbPanel.Visible = on;
        if (on)
        {
            FitKeyboard();
            RefreshControls();
            Toast("CONTROLS: click a key on the left, then press the one you want.");
        }

        Sfx.Play2D(this, SoundId.Tick, -8f);
    }

    private void FitKeyboard()
    {
        if (_kbPanel == null) return;
        float avail = GetViewport().GetVisibleRect().Size.X - 2 * 372f;
        float s = Mathf.Clamp(avail / (_kbWidth + 30f), 0.55f, 1f);
        _kbPanel.Scale = new Vector2(s, s);
    }

    // ---------------------------------------------------------------- state

    /// <summary>A copy of a design's keys: its own keys, the shared keys it took, and how its moving parts' keys work.</summary>
    public sealed class KeyState
    {
        public Dictionary<string, List<string>> Keys;
        public List<string> Taken;
        public Dictionary<string, string> Modes;

        public static KeyState Of(Blueprint bp) => new()
        {
            Keys = bp.Controls?.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()), Taken = bp.TakenKeys?.ToList(),
            Modes = bp.ControlModes?.ToDictionary(kv => kv.Key, kv => kv.Value),
        };

        public void ApplyTo(Blueprint bp)
        {
            bp.Controls = Keys?.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
            bp.TakenKeys = Taken?.ToList();
            bp.ControlModes = Modes?.ToDictionary(kv => kv.Key, kv => kv.Value);
        }
    }

    private KeyState ControlsState() => KeyState.Of(_ctl);

    private void SetControlsState(KeyState s)
    {
        (s ?? new KeyState()).ApplyTo(_ctl);
        if (_controlsMode) RefreshControls();
    }

    /// <summary>Changes the design's keys as one undoable step.</summary>
    private void EditControls(Action<Blueprint> edit, string toast)
    {
        KeyState before = ControlsState();
        edit(_ctl);
        Commit(new List<Change> { new() { IsControls = true, KeysBefore = before, KeysAfter = ControlsState() } });
        if (toast != null) Toast(toast);
        Sfx.Play2D(this, SoundId.Tick, -6f);
        RefreshControls();
    }

    /// <summary>How a control's keys work, as the screen says it.</summary>
    private static string UseName(ControlUse u) => u switch
    {
        ControlUse.TwoKeys => "two keys", ControlUse.Steps => "steps", _ => u.ToString().ToLowerInvariant(),
    };

    private ControlDef Picked => _ctlList.FirstOrDefault(c => c.Id == _ctlSel) ?? _ctlList.FirstOrDefault();

    // ---------------------------------------------------------------- input

    public override void _Input(InputEvent e)
    {
        if (!_controlsMode || Typing()) return;
        if (_capture != null)
        {
            if (e is InputEventKey { Pressed: true, Echo: false } k)
            {
                if (k.PhysicalKeycode == Key.Escape) StopCapture();
                else if (k.PhysicalKeycode is Key.Backspace or Key.Delete) AssignCaptured(null);
                else if (k.PhysicalKeycode is Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.Capslock) return;
                else AssignCaptured(k.PhysicalKeycode.ToString());
                GetViewport().SetInputAsHandled();
            }
            else if (e is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.Right or MouseButton.Middle or MouseButton.WheelUp or MouseButton.WheelDown)
            {
                AssignCaptured(GameInput.NameOf(mb));
                GetViewport().SetInputAsHandled();
            }

            return;
        }

        // Not waiting for a key: pressing one shows what it does on this design (the building shortcuts are off here).
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            bool ctrl = key.CtrlPressed || key.MetaPressed;
            if (ctrl && key.PhysicalKeycode is Key.Z or Key.Y or Key.S) return;
            if (key.PhysicalKeycode == Key.Tab) return;
            if (key.PhysicalKeycode == Key.Escape)
            {
                SetControlsMode(false);
                GetViewport().SetInputAsHandled();
                return;
            }

            ShowKey(key.PhysicalKeycode.ToString());
            GetViewport().SetInputAsHandled();
        }
    }

    private void StartCapture(string id, int slot, int index)
    {
        _ctlSel = id;
        _capture = (id, slot, index);
        Sfx.Play2D(this, SoundId.Tick, -10f, 1.2f);
        RefreshControls();
    }

    private void StopCapture()
    {
        _capture = null;
        RefreshControls();
    }

    private void AssignCaptured(string key)
    {
        if (_capture is not { } cap) return;
        ControlDef c = _ctlList.FirstOrDefault(x => x.Id == cap.Id);
        _capture = null;
        if (c == null)
        {
            RefreshControls();
            return;
        }

        int slot = cap.Slot;
        List<string> keys = Controls.KeysOf(_ctl, c, slot).ToList();
        if (key == null)
        {
            if (cap.Index < keys.Count) keys.RemoveAt(cap.Index);
        }
        else
        {
            keys.Remove(key);
            if (cap.Index < keys.Count) keys[cap.Index] = key;
            else keys.Add(key);
        }

        _ctlInfoKey = key;
        string what = c.IsPair ? $"{c.Name} ({c.Labels[cap.Slot].ToLowerInvariant()})" : c.Name;
        EditControls(bp => Controls.SetKeys(bp, c, slot, keys), key == null ? $"{what}: key cleared." : $"{what}: {Controls.Label(key)}");
        // A two-key control asks for its other direction when that has no key yet.
        if (key != null && c.IsPair && slot == 0 && Controls.KeysOf(_ctl, c, 1).Count == 0) StartCapture(c.Id, 1, 0);
    }

    private void OnKeycap(string code)
    {
        if (_capture != null)
        {
            AssignCaptured(code);
            return;
        }

        ShowKey(code);
    }

    /// <summary>Shows what a key does on this design, and picks the control on it.</summary>
    private void ShowKey(string code)
    {
        _ctlInfoKey = code;
        KeyUse u = Controls.Use(_ctl, _ctlList, code);
        if (u.Controls.Count > 0) _ctlSel = u.Controls[0].Control.Id;
        RefreshControls();
        if (_keycaps.TryGetValue(code, out Button b))
        {
            Tween t = b.CreateTween();
            b.Modulate = new Color(1.6f, 1.6f, 1.6f);
            t.TweenProperty(b, "modulate", Colors.White, 0.4f);
        }
    }

    // ---------------------------------------------------------------- showing it

    private void RefreshControls()
    {
        if (_ctlRows == null) return;
        _ctlList = _analysis != null ? Controls.For(_analysis, _ctl) : new List<ControlDef>();
        if (_ctlSel != null && _ctlList.All(c => c.Id != _ctlSel)) _ctlSel = null;
        RefreshCategories();
        RefreshRows();
        RefreshCard();
        RefreshKeyboard();
        ShowInfo();
    }

    private void RefreshCategories()
    {
        foreach (Node n in _ctlCats.GetChildren()) n.QueueFree();
        var cats = new List<string> { "All" };
        cats.AddRange(Controls.Categories.Where(c => _ctlList.Any(x => x.Category == c)));
        if (!cats.Contains(_ctlCat)) _ctlCat = "All";
        foreach (string cat in cats)
        {
            int n = cat == "All" ? _ctlList.Count : _ctlList.Count(c => c.Category == cat);
            Button b = Ui.Button($"{cat.ToUpperInvariant()} {n}", () =>
            {
                _ctlCat = cat;
                RefreshControls();
            }, null, "Pill");
            b.ToggleMode = true;
            b.SetPressedNoSignal(cat == _ctlCat);
            _ctlCats.AddChild(b);
        }
    }

    private void RefreshRows()
    {
        foreach (Node n in _ctlRows.GetChildren()) n.QueueFree();
        if (_ctlList.Count == 0)
        {
            _ctlRows.AddChild(Ui.Wrapped("Add a seat, guns or other working parts: their controls show up here.", 13, Ui.Dim));
            return;
        }

        ControlDef picked = Picked;
        foreach (string cat in Controls.Categories)
        {
            if (_ctlCat != "All" && _ctlCat != cat) continue;
            List<ControlDef> inCat = _ctlList.Where(c => c.Category == cat).ToList();
            if (inCat.Count == 0) continue;
            _ctlRows.AddChild(Ui.Caption(cat, Ui.Faint));
            foreach (ControlDef c in inCat) _ctlRows.AddChild(Row(c, c == picked));
        }
    }

    private Control Row(ControlDef c, bool picked)
    {
        bool clash = Controls.ClashingKeys(_ctl, _ctlList, c).Count > 0;
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        StyleBoxFlat bg = Ui.Box(new Color(Ui.Accent, picked ? 0.15f : 0.03f), 4, 7, picked ? Ui.Accent : new Color(0, 0, 0, 0), 1);
        if (clash)
        {
            bg.BorderWidthLeft = 3;
            bg.BorderColor = picked ? Ui.Accent : Warn;
        }

        panel.AddThemeStyleboxOverride("panel", bg);
        panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                _ctlSel = c.Id;
                RefreshControls();
            }
        };
        HBoxContainer row = Ui.Row(8);
        panel.AddChild(row);
        VBoxContainer names = Ui.Column(0);
        names.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        Label name = Ui.Label(c.Name, 14, Ui.Text);
        name.AddThemeFontOverride("font", Ui.BodyBoldFont);
        name.ClipText = true;
        names.AddChild(name);
        names.AddChild(Ui.Label(UseName(c.Use) + (clash ? "  ·  clash" : ""), 11, clash ? Warn : Ui.Dim));
        row.AddChild(names);
        HBoxContainer chips = Ui.Row(3);
        for (int slot = 0; slot < c.Actions.Length; slot++)
        {
            if (c.IsPair) chips.AddChild(Ui.Label(Arrow(c, slot), 11, Ui.Faint));
            AddChips(chips, c, slot, false);
        }

        row.AddChild(chips);
        return panel;
    }

    /// <summary>Which way a pair's key goes, as an arrow.</summary>
    private static string Arrow(ControlDef c, int slot) => c.Labels[slot] switch
    {
        "Left" or "Port" => "◀", "Right" or "Starboard" => "▶", "Further" => "－", "Closer" => "＋",
        _ => slot == 0 ? "▼" : "▲",
    };

    /// <summary>A chip for each key one direction of a control is on (click to change it), and a "+" for another.</summary>
    private void AddChips(HBoxContainer box, ControlDef c, int slot, bool big)
    {
        IReadOnlyList<string> keys = Controls.KeysOf(_ctl, c, slot);
        for (int i = 0; i <= keys.Count && i < 2; i++)
        {
            bool waiting = _capture is { } cap && cap.Id == c.Id && cap.Slot == slot && cap.Index == i;
            bool add = i == keys.Count;
            if (add && !waiting && keys.Count > 0 && !big) continue;
            string key = add ? null : keys[i];
            bool clash = key != null && Controls.Use(_ctl, _ctlList, key).Clash;
            string text = waiting ? "PRESS A KEY" : add ? (keys.Count == 0 ? "SET" : "+") : Controls.Label(key);
            int index = i;
            Button b = Ui.Button(text, () => StartCapture(c.Id, slot, index),
                add ? "Add a key" : $"{Controls.Label(key)}: click, then press another key", "Pill");
            b.AddThemeFontSizeOverride("font_size", big ? 15 : 12);
            b.CustomMinimumSize = new Vector2(big ? 44 : 30, big ? 34 : 0);
            if (waiting) b.AddThemeColorOverride("font_color", Note);
            else if (clash) b.AddThemeColorOverride("font_color", Warn);
            else if (add) b.AddThemeColorOverride("font_color", Ui.Faint);
            else b.AddThemeColorOverride("font_color", Ui.Text);
            if (waiting || clash)
            {
                StyleBoxFlat s = Ui.Box(new Color(waiting ? Note : Warn, 0.14f), 4, 8, waiting ? Note : Warn, 1);
                b.AddThemeStyleboxOverride("normal", s);
                b.AddThemeStyleboxOverride("hover", s);
            }

            box.AddChild(b);
        }
    }

    private void RefreshCard()
    {
        foreach (Node n in _ctlCard.GetChildren()) n.QueueFree();
        _ctlCard.AddChild(Ui.Section("Control"));
        ControlDef c = Picked;
        if (c == null)
        {
            _ctlCard.AddChild(Ui.Wrapped("This design has no controls yet.", 13, Ui.Dim));
        }
        else
        {
            _ctlCard.AddChild(Ui.Caption($"{c.Category} · {UseName(c.Use)}", Ui.Faint));
            Label title = Ui.Label(c.Name, 22, Ui.Text);
            title.AddThemeFontOverride("font", Ui.HeadingBoldFont);
            _ctlCard.AddChild(title);
            _ctlCard.AddChild(Ui.Wrapped(c.What, 14, Ui.Dim));
            for (int slot = 0; slot < c.Actions.Length; slot++)
            {
                HBoxContainer line = Ui.Row(6);
                line.AddChild(Ui.Caption(c.IsPair ? c.Labels[slot] : "Keys", Ui.Dim));
                AddChips(line, c, slot, true);
                _ctlCard.AddChild(line);
            }

            if (c.Modes.Length > 1)
            {
                // How a moving part's keys work: one key out and back, held out, or a key each way.
                HBoxContainer modes = Ui.Row(4);
                modes.AddChild(Ui.Caption("Works", Ui.Dim));
                foreach (ControlUse use in c.Modes)
                {
                    ControlUse u = use;
                    Button m = Ui.Button(UseName(u), () => EditControls(bp => Controls.SetMode(bp, c, u), $"{c.Name}: {UseName(u)}."),
                        Controls.DescribeMover(u), "Pill");
                    m.AddThemeFontSizeOverride("font_size", 13);
                    if (u == c.Use)
                    {
                        m.AddThemeColorOverride("font_color", Note);
                        StyleBoxFlat on = Ui.Box(new Color(Note, 0.14f), 4, 8, Note, 1);
                        m.AddThemeStyleboxOverride("normal", on);
                        m.AddThemeStyleboxOverride("hover", on);
                    }

                    modes.AddChild(m);
                }

                _ctlCard.AddChild(modes);
            }

            _ctlCard.AddChild(Ui.Wrapped(c.MoverIndex >= 0 ? Controls.DescribeMover(c.Use) : Controls.Describe(c.Use), 13, Ui.Dim));
            if (c.MoverIndex >= 0 && _analysis.Movers[c.MoverIndex] is { Overloaded: true } heavy)
                _ctlCard.AddChild(Ui.Wrapped($"It carries {heavy.CarriedKg / 1000f:0.#} t and can only move {heavy.Def.Motion.LoadKg / 1000f:0.#} t: it won't budge.", 13, Warn));
            foreach (string key in Controls.ClashingKeys(_ctl, _ctlList, c)) _ctlCard.AddChild(ClashNote(c, key));
            HBoxContainer buttons = Ui.Row(6);
            bool isDefault = c.Actions.All(a => _ctl.Controls == null || !_ctl.Controls.ContainsKey(a));
            Button def = Ui.Button("Game default", () => EditControls(bp =>
            {
                for (int i = 0; i < c.Actions.Length; i++) Controls.SetKeys(bp, c, i, c.DefaultFor(i));
            }, $"{c.Name}: back to the game's keys."), "The keys the game gives it", "Pill");
            def.Disabled = isDefault;
            buttons.AddChild(def);
            buttons.AddChild(Ui.Button("Clear keys", () => EditControls(bp =>
            {
                for (int i = 0; i < c.Actions.Length; i++) Controls.SetKeys(bp, c, i, Array.Empty<string>());
            }, $"{c.Name}: no keys."), "Take every key off this control", "Pill"));
            _ctlCard.AddChild(buttons);
        }

        _ctlCard.AddChild(new HSeparator());
        _ctlCard.AddChild(Ui.Section("This design"));
        int clashes = _ctlList.Count(x => Controls.ClashingKeys(_ctl, _ctlList, x).Count > 0);
        int unset = _ctlList.Count(x => Enumerable.Range(0, x.Actions.Length).All(i => Controls.KeysOf(_ctl, x, i).Count == 0));
        _ctlCard.AddChild(Ui.Label($"{_ctlList.Count} controls  ·  {(clashes == 0 ? "no clashes" : $"{clashes} to sort out")}  ·  {unset} with no key", 13,
            clashes > 0 ? Warn : Ui.Dim));
        if (c != null)
        {
            _ctlCard.AddChild(Ui.Wrapped($"Free on this design (click one to give it to {c.Name}):", 12, Ui.Dim));
            var free = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            free.AddThemeConstantOverride("h_separation", 4);
            free.AddThemeConstantOverride("v_separation", 4);
            foreach (string k in Controls.FreeKeys(_ctl, _ctlList))
            {
                string key = k;
                Button b = Ui.Button(Controls.Label(key), () =>
                {
                    if (_capture == null) _capture = (c.Id, 0, 0);
                    AssignCaptured(key);
                }, null, "Pill");
                b.AddThemeFontSizeOverride("font_size", 12);
                free.AddChild(b);
            }

            _ctlCard.AddChild(free);
        }

        _ctlCard.AddChild(Ui.Button("All to the game's keys", () => EditControls(bp =>
        {
            bp.Controls = null;
            bp.TakenKeys = null;
            bp.ControlModes = null;
        }, "Every control is back on the game's keys."), "Undo brings them back", "Pill"));
        _ctlCard.AddChild(Ui.Wrapped("The keys are saved with the design and work while you're in its seat. The striped keys on the keyboard " +
                                     "work the same in every vehicle. Open the vehicle's options (O) to check them while you drive.", 12, Ui.Faint));
    }

    /// <summary>What's wrong with one of a control's keys, and buttons to settle it.</summary>
    private Control ClashNote(ControlDef c, string key)
    {
        KeyUse u = Controls.Use(_ctl, _ctlList, key);
        PanelContainer note = Ui.Card();
        note.AddThemeStyleboxOverride("panel", Ui.Box(new Color(Warn, 0.12f), 4, 9, Warn, 1));
        VBoxContainer col = Ui.Column(6);
        note.AddChild(col);
        int slot = Enumerable.Range(0, c.Actions.Length).FirstOrDefault(i => Controls.KeysOf(_ctl, c, i).Contains(key), -1);
        int index = slot >= 0 ? Controls.KeysOf(_ctl, c, slot).ToList().IndexOf(key) : 0;
        HFlowContainer buttons = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("h_separation", 6);
        buttons.AddThemeConstantOverride("v_separation", 6);
        var others = u.Controls.Where(x => x.Control != c).Select(x => x.Control).Distinct().ToList();
        if (u.GameWide != null && !u.Taken && others.Count == 0)
        {
            col.AddChild(Ui.Wrapped($"{Controls.Label(key)} is the game's {u.GameWide} key in every vehicle.", 13, Ui.Text));
            buttons.AddChild(Ui.Button($"On this design, {Controls.Label(key)} works the {c.Name.ToLowerInvariant()}",
                () => EditControls(bp => Controls.Take(bp, key), $"{Controls.Label(key)} works the {c.Name.ToLowerInvariant()} on this design."), null, "Pill"));
        }
        else
        {
            col.AddChild(Ui.Wrapped($"{Controls.Label(key)} also works {string.Join(", ", others.Select(o => o.Name))}: one press does both.", 13, Ui.Text));
            foreach (ControlDef o in others.Take(1))
                buttons.AddChild(Ui.Button($"Take it from {o.Name}", () => EditControls(bp =>
                {
                    for (int i = 0; i < o.Actions.Length; i++) Controls.SetKeys(bp, o, i, Controls.KeysOf(bp, o, i).Where(k => k != key).ToList());
                }, $"{Controls.Label(key)} works the {c.Name.ToLowerInvariant()} now."), null, "Pill"));
        }

        if (slot >= 0) buttons.AddChild(Ui.Button("Pick another key", () => StartCapture(c.Id, slot, index), null, "Pill"));
        col.AddChild(buttons);
        return note;
    }

    private void RefreshKeyboard()
    {
        ControlDef picked = Picked;
        var pickedKeys = new HashSet<string>(picked == null ? Enumerable.Empty<string>()
            : Enumerable.Range(0, picked.Actions.Length).SelectMany(i => Controls.KeysOf(_ctl, picked, i)));
        foreach ((string code, Button b) in _keycaps)
        {
            KeyUse u = Controls.Use(_ctl, _ctlList, code);
            string under;
            StyleBoxFlat style;
            Color ink;
            if (u.Controls.Count > 0)
            {
                under = string.Join(" + ", u.Controls.Select(x => x.Control.IsPair ? x.Control.Labels[x.Slot] : x.Control.Name).Distinct());
                if (u.GameWide != null && !u.Taken) under += " · " + u.GameWide;
                style = u.Clash ? KeyStyle(new Color(Warn, 0.15f), Warn) : KeyStyle(new Color(Ui.Accent, 0.16f), Ui.Accent);
                ink = u.Clash ? Warn : Ui.AccentBright;
            }
            else if (u.GameWide != null)
            {
                under = u.GameWide;
                style = KeyStyle(new Color(1, 1, 1, 0.07f), new Color(1, 1, 1, 0.3f));
                ink = Ui.Text;
            }
            else if (u.ElsewhereFor != null)
            {
                under = u.ElsewhereFor + " (none)";
                style = KeyStyle(new Color(0, 0, 0, 0), new Color(1, 1, 1, 0.12f));
                ink = Ui.Faint;
            }
            else
            {
                under = "";
                style = KeyStyle(new Color(Ui.Accent, 0.03f), new Color(Ui.Accent, 0.26f));
                ink = Ui.Dim;
            }

            if (pickedKeys.Contains(code))
            {
                style.BorderColor = Note;
                style.SetBorderWidthAll(2);
                style.BorderWidthBottom = 3;
            }

            if (_capture != null) style.BorderColor = style.BorderColor.Lerp(Note, 0.35f);
            b.Text = Controls.Label(code) + (under.Length > 0 ? "\n" + under.ToUpperInvariant() : "");
            b.TooltipText = under.Length > 0 ? $"{Controls.Label(code)}: {under}" : $"{Controls.Label(code)}: free";
            foreach (string s in new[] { "normal", "hover", "pressed", "hover_pressed" }) b.AddThemeStyleboxOverride(s, style);
            foreach (string s in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" }) b.AddThemeColorOverride(s, ink);
        }
    }

    private void ShowInfo()
    {
        if (_kbInfo == null) return;
        if (_capture is { } cap && _ctlList.FirstOrDefault(c => c.Id == cap.Id) is { } wc)
        {
            string dir = wc.IsPair ? $" ({wc.Labels[cap.Slot].ToLowerInvariant()})" : "";
            _kbInfo.Text = $"Press the key for {wc.Name}{dir}, click one here, or click, roll or press a mouse button. Esc cancels, Backspace clears.";
            _kbInfo.AddThemeColorOverride("font_color", Note);
            return;
        }

        _kbInfo.AddThemeColorOverride("font_color", Ui.Dim);
        if (_ctlInfoKey == null)
        {
            _kbInfo.Text = "Cyan: this design's controls.  Grey: the game's keys in every vehicle.  Faint: free here (the game uses them for parts this design hasn't got).  Amber: a clash.";
            return;
        }

        KeyUse u = Controls.Use(_ctl, _ctlList, _ctlInfoKey);
        string say = Controls.Label(_ctlInfoKey) + ": ";
        if (u.Controls.Count > 0)
            say += string.Join(", ", u.Controls.Select(x => x.Control.Name + (x.Control.IsPair ? " (" + x.Control.Labels[x.Slot].ToLowerInvariant() + ")" : ""))) + ". ";
        if (u.GameWide != null) say += u.Taken ? $"Every other vehicle uses it for {u.GameWide}; this design took it. " : $"The game's {u.GameWide} key in every vehicle. ";
        else if (u.ElsewhereFor != null) say += $"The game puts {u.ElsewhereFor.ToLowerInvariant()} here; this design has none, so it's free. ";
        if (u.Controls.Count == 0 && u.GameWide == null && u.ElsewhereFor == null) say += "Free.";
        if (u.Clash) say += " Clash: pick the control on the left to sort it out.";
        _kbInfo.Text = say;
    }
}
