using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Zones (Z): areas of the design set aside for other vehicles (see <see cref="Zones"/>). Drag a box on a deck and it
/// becomes the zone kind picked in the panel: a runway, parking, a hangar, a lift, a helipad or a vehicle park. A flat
/// box gets the usual clear height for its kind (a hangar up to its ceiling; a lift from the hangar floor up through
/// the deck above). Click inside a zone to pick it: R turns it, Delete takes it away. The panel shows its size, what
/// its floor holds, the catapults and arrester wires in it, what's wrong, and which example designs fit and how.
/// Zones are saved with the design and undone like blocks.
/// </summary>
public partial class Builder
{
    private readonly List<BlueprintZone> _zones = new();
    private List<ZoneInfo> _zoneInfos = new();
    private ZoneKind _zoneKind = ZoneKind.Runway;
    private BlueprintZone _zoneSel;
    private Node3D _zoneMarks;
    private PanelContainer _zonePanel;
    private VBoxContainer _zoneBody;
    private Label _zoneHelp;
    private readonly Dictionary<ZoneKind, Button> _zoneKindButtons = new();
    private Button _zoneButton;

    /// <summary>The player's name for the design's role, or null for the one worked out (see <see cref="Classes"/>).</summary>
    private string _role;


    private static Color ZoneColor(ZoneKind k) => k switch
    {
        ZoneKind.Runway => new Color(0.45f, 0.85f, 1f),
        ZoneKind.Parking => new Color(1f, 0.8f, 0.3f),
        ZoneKind.Hangar => new Color(0.75f, 0.58f, 1f),
        ZoneKind.Lift => new Color(0.5f, 1f, 0.6f),
        ZoneKind.Helipad => new Color(1f, 0.56f, 0.46f),
        _ => new Color(0.62f, 0.95f, 0.86f),
    };

    private static void StartGuests() => ZoneGuests.Start();

    // ---------- Keeping the zones ----------

    private List<BlueprintZone> CloneZones() => _zones.Select(z => z.Clone()).ToList();

    /// <summary>Puts the zones as they were (undo, loading a design), keeping the picked one if it's still there.</summary>
    private void SetZones(List<BlueprintZone> zones)
    {
        int keep = _zoneSel?.Id ?? -1;
        _zones.Clear();
        if (zones != null) _zones.AddRange(zones.Select(z => z.Clone()));
        _zoneSel = _zones.FirstOrDefault(z => z.Id == keep);
        RefreshZones();
    }

    /// <summary>Records a change to the zones as one undo step.</summary>
    private void CommitZones(List<BlueprintZone> before)
    {
        Commit(new List<Change> { new() { IsZones = true, ZonesBefore = before, ZonesAfter = CloneZones() } });
        RefreshZones();
        // (A runway or hangar can change what the design is: a ship with one is a carrier.)
        if (_analysis != null) RebuildDashboard(_analysis);
    }

    /// <summary>Works the zones out again (after an edit, or once the design has been analyzed) and redraws them.</summary>
    private void RefreshZones()
    {
        _zoneInfos = _analysis != null && _zones.Count > 0 ? Zones.Analyze(_analysis, _zones) : new List<ZoneInfo>();
        UpdateZoneMarks();
        RefreshZonePanel();
    }

    private ZoneInfo InfoOf(BlueprintZone z) => _zoneInfos.FirstOrDefault(i => i.Source == z);

    // ---------- The tool ----------

    private void ApplyZoneBox(Int3 lo, Int3 hi)
    {
        // A click (one cell) inside a zone, or on the floor just under one, picks it.
        if (lo == hi)
        {
            BlueprintZone hit = _zones.LastOrDefault(z => z.Contains(lo) || z.Contains(lo + Int3.Up));
            if (hit != null)
            {
                SelectZone(hit);
                Sfx.Play2D(this, SoundId.Tick, -8f, 1.1f);
                return;
            }
        }

        if (hi.Y == lo.Y) hi = new Int3(hi.X, ZoneTop(_zoneKind, lo, hi), hi.Z);
        List<BlueprintZone> before = CloneZones();
        // A runway points along its longer side (forward, toward −z, if it runs fore and aft).
        int dir = hi.X - lo.X > hi.Z - lo.Z ? 1 : 0;
        BlueprintZone zone = BlueprintZone.Box(_zoneKind, lo, hi, dir);
        zone.Id = _zones.Count == 0 ? 1 : _zones.Max(z => z.Id) + 1;
        _zones.Add(zone);
        _zoneSel = zone;
        CommitZones(before);
        Toast($"{Zones.KindName(zone.Kind)} added: {Size(zone)}. Click inside it to pick it; R turns it, Delete takes it away.");
        Sfx.Play2D(this, SoundId.Reload, -8f, 1.2f);
    }

    /// <summary>
    /// How high a zone drawn flat reaches: up to the ceiling for a hangar, from the floor up through the deck above to
    /// the open air for a lift, and 6 m (or to anything lower overhead) for everything else.
    /// </summary>
    private int ZoneTop(ZoneKind kind, Int3 lo, Int3 hi)
    {
        bool Layer(int y)
        {
            for (int x = lo.X; x <= hi.X; x++)
            for (int z = lo.Z; z <= hi.Z; z++)
                if (_cells.ContainsKey(new Int3(x, y, z))) return true;
            return false;
        }

        int ceiling = lo.Y;
        while (ceiling < Math.Min(lo.Y + 80, MaxHeight) && !Layer(ceiling + 1)) ceiling++;
        if (kind == ZoneKind.Lift)
        {
            // Through the deck: past every layer with something in it, to the first clear one above.
            int y = ceiling + 1;
            while (y < MaxHeight && Layer(y)) y++;
            return y > ceiling + 1 ? y : lo.Y + 11;
        }

        return kind == ZoneKind.Hangar ? ceiling : Math.Min(ceiling, lo.Y + 11);
    }

    private void SelectZone(BlueprintZone z)
    {
        _zoneSel = z;
        UpdateZoneMarks();
        RefreshZonePanel();
    }

    private void TurnZone(int by)
    {
        if (_zoneSel == null) return;
        List<BlueprintZone> before = CloneZones();
        _zoneSel.Dir = ((_zoneSel.Dir + by) % 4 + 4) % 4;
        CommitZones(before);
        Sfx.Play2D(this, SoundId.Tick, -8f, 1f + 0.05f * _zoneSel.Dir);
    }

    private void DeleteZone()
    {
        if (_zoneSel == null) return;
        List<BlueprintZone> before = CloneZones();
        string what = Zones.KindName(_zoneSel.Kind);
        _zones.Remove(_zoneSel);
        _zoneSel = null;
        CommitZones(before);
        Toast($"{what} removed.");
        Sfx.Play2D(this, SoundId.Tick, -6f, 0.8f);
    }

    /// <summary>Keys while the zone tool is on: R turns the picked zone, Delete removes it. True if the key was used.</summary>
    private bool HandleZoneKey(InputEventKey k)
    {
        switch (k.PhysicalKeycode)
        {
            case Key.R when _zoneSel != null:
                TurnZone(k.ShiftPressed ? -1 : 1);
                return true;
            case Key.Delete or Key.Backspace when _zoneSel != null:
                DeleteZone();
                return true;
            case Key.Escape when _zoneSel != null:
                SelectZone(null);
                return true;
            case Key.Z when !(k.CtrlPressed || k.MetaPressed):
                SetBoxMode(BoxMode.Off);
                return true;
        }

        return false;
    }

    private static string Size(BlueprintZone z)
    {
        float cs = Blueprint.CellSize;
        bool alongZ = z.Forward.Z != 0;
        float l = (alongZ ? z.Z1 - z.Z0 + 1 : z.X1 - z.X0 + 1) * cs, w = (alongZ ? z.X1 - z.X0 + 1 : z.Z1 - z.Z0 + 1) * cs, h = (z.Y1 - z.Y0 + 1) * cs;
        return $"{l:0.#} × {w:0.#} m, {h:0.#} m clear";
    }

    // ---------- Drawing ----------

    private void UpdateZoneMarks()
    {
        if (_zoneMarks == null) return;
        foreach (Node n in _zoneMarks.GetChildren())
        {
            _zoneMarks.RemoveChild(n);
            n.QueueFree();
        }

        bool tool = _boxMode == BoxMode.Zone;
        float cs = Conv.CS;
        foreach (BlueprintZone z in _zones)
        {
            bool sel = z == _zoneSel;
            ZoneInfo info = InfoOf(z);
            Color c = ZoneColor(z.Kind);
            Vector3 a = (z.Min.G() - Vector3.One * 0.5f) * cs, b = (z.Max.G() + Vector3.One * 0.5f) * cs;
            Vector3 size = b - a, mid = (a + b) * 0.5f;

            // The space itself, faint; brighter while the tool is on.
            _zoneMarks.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size }, Position = mid, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(c, sel ? 0.2f : tool ? 0.12f : 0.06f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    NoDepthTest = sel, RenderPriority = 3,
                },
            });

            // Its edges, and its floor outlined.
            Vector3[] k =
            {
                new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z),
                new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z),
            };
            float r = sel ? 0.05f : 0.025f;
            Color edge = new(c, sel ? 1f : tool ? 0.8f : 0.45f);
            foreach ((int i, int j) in new[] { (0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7) })
                Rod(_zoneMarks, k[i], k[j], r, edge);

            // Which way it points: an arrow down the middle of its floor (a runway's: the way aircraft take off).
            Vector3 f = new(z.Forward.X, 0, z.Forward.Z);
            float half = (f.X != 0 ? size.X : size.Z) * 0.5f;
            Vector3 floor = new(mid.X, a.Y + 0.05f, mid.Z);
            Vector3 from = floor - f * half * 0.7f, to = floor + f * half * 0.7f;
            float shaft = Mathf.Clamp(half * 0.012f, 0.04f, 0.4f);
            Rod(_zoneMarks, from, to - f * shaft * 6f, shaft, edge);
            Mark(_zoneMarks, new CylinderMesh { TopRadius = 0, BottomRadius = shaft * 3.2f, Height = shaft * 6f, RadialSegments = 14, Rings = 1 }, edge,
                new Transform3D(Along(f), to - f * shaft * 3f));

            bool bad = info != null && info.Problems.Count > 0;
            _zoneMarks.AddChild(new Label3D
            {
                Text = $"{(z.Name ?? Zones.KindName(z.Kind)).ToUpperInvariant()}{(bad ? "  ⚠" : "")}\n{Size(z)}",
                FontSize = 40, PixelSize = Mathf.Clamp(size.Length() * 0.0006f, 0.008f, 0.05f), Font = Ui.BodyBoldFont, OutlineSize = 10,
                NoDepthTest = true, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Modulate = bad ? new Color(1f, 0.75f, 0.35f, sel || tool ? 1f : 0.6f) : new Color(c, sel || tool ? 1f : 0.6f),
                Position = new Vector3(mid.X, b.Y + 0.6f, mid.Z),
            });
        }
    }

    // ---------- The panel ----------

    private PanelContainer BuildZonePanel()
    {
        PanelContainer panel = Ui.Card();
        panel.Visible = false;
        panel.CustomMinimumSize = new Vector2(560, 0);
        VBoxContainer col = Ui.Column(6);
        panel.AddChild(col);
        HBoxContainer head = Ui.Row(8);
        head.AddChild(Ui.Caption("Zones"));
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Small("New zone:"));
        col.AddChild(head);

        HBoxContainer kinds = Ui.Row(5);
        foreach (ZoneKind kind in Zones.OnDesigns)
        {
            ZoneKind kk = kind;
            Button b = Ui.Button(Zones.KindName(kind).ToUpperInvariant(), () =>
            {
                _zoneKind = kk;
                RefreshZonePanel();
            }, Zones.KindHelp(kind), "Pill");
            b.ToggleMode = true;
            _zoneKindButtons[kind] = b;
            kinds.AddChild(b);
        }

        col.AddChild(kinds);
        _zoneHelp = Ui.Wrapped("", 13, Ui.Dim);
        col.AddChild(_zoneHelp);
        _zoneBody = Ui.Column(4);
        col.AddChild(_zoneBody);
        return panel;
    }

    private void RefreshZonePanel()
    {
        if (_zonePanel == null) return;
        _zonePanel.Visible = _boxMode == BoxMode.Zone;
        foreach ((ZoneKind k, Button b) in _zoneKindButtons) b.SetPressedNoSignal(k == _zoneKind);
        _zoneHelp.Text = $"Drag a box on a deck for a new {Zones.KindName(_zoneKind).ToLowerInvariant()}: {Zones.KindHelp(_zoneKind)} " +
                         "Drawn flat, it gets the usual height. Click inside a zone to pick it.";
        foreach (Node n in _zoneBody.GetChildren()) n.QueueFree();
        if (_zoneSel == null)
        {
            if (_zones.Count > 0) _zoneBody.AddChild(Ui.Small($"{_zones.Count} zone(s) on this design."));
            return;
        }

        ZoneInfo info = InfoOf(_zoneSel);
        HBoxContainer title = Ui.Row(8);
        title.AddChild(Ui.Value($"{Zones.KindName(_zoneSel.Kind)} · {Size(_zoneSel)}", ZoneColor(_zoneSel.Kind)));
        title.AddChild(Ui.Spacer());
        title.AddChild(Ui.Button("TURN · R", () => TurnZone(1), "Turn it: which way aircraft take off and land (runways), which way noses face (parking)", "GhostButton"));
        title.AddChild(Ui.Button("DELETE · DEL", DeleteZone, "Take this zone away (the deck stays)", "GhostButton"));
        _zoneBody.AddChild(title);
        if (info == null)
        {
            _zoneBody.AddChild(Ui.Small("Working it out..."));
            return;
        }

        var facts = new List<string>();
        if (!float.IsInfinity(info.FloorRatingT)) facts.Add($"floor holds {info.FloorRatingT:0} t ({info.WeakestFloor})");
        if (info.Catapults.Count > 0) facts.Add($"{info.Catapults.Count} catapult(s): {string.Join(", ", info.Catapults.Select(c => $"{c.StrokeM:0} m"))}");
        if (info.Kind == ZoneKind.Runway) facts.Add(info.Wires.Count > 0 ? $"{info.Wires.Count} arrester wire(s)" : "no arrester wires");
        if (info.Kind == ZoneKind.Hangar) facts.Add(info.Lifts.Count > 0 ? $"{info.Lifts.Count} lift(s)" : "no lift");
        if (facts.Count > 0) _zoneBody.AddChild(Ui.Small(string.Join(" · ", facts)));
        foreach (string p in info.Problems) _zoneBody.AddChild(Ui.Wrapped("⚠ " + p, 13, Ui.Warn));

        // What fits: the examples it takes, best first.
        ZoneGuests.AddFits(_zoneBody, info, () => Callable.From(RefreshZonePanel).CallDeferred());
    }

    // ---------- The design's class (in the dashboard) ----------

    /// <summary>The design's class line: its size class and role, with a box to rename the role.</summary>
    private Control ClassRow(VehicleAnalysis a)
    {
        DesignClass cls = Classes.Of(a, new Blueprint { Zones = _zones, Role = _role });
        VBoxContainer col = Ui.Column(2);
        HBoxContainer row = Ui.Row(8);
        row.AddChild(Ui.Small("Class"));
        row.AddChild(Ui.Value(cls.Name, Ui.Accent));
        row.AddChild(Ui.Spacer());
        var edit = new LineEdit
        {
            Text = _role ?? "", PlaceholderText = cls.AutoRole.Length > 0 ? cls.AutoRole : "Role", CustomMinimumSize = new Vector2(150, 0),
            TooltipText = "What it's for, in your words (\"Escort\", \"Breakthrough tank\"). Empty: worked out from its parts. The size class always comes from the design.",
        };
        edit.TextSubmitted += text =>
        {
            _role = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            edit.ReleaseFocus();
            if (_analysis != null) RebuildDashboard(_analysis);
        };
        row.AddChild(edit);
        col.AddChild(row);
        col.AddChild(Ui.Small($"{cls.SizeName} for its kind ({Classes.Measure(a.Mode)}) · role {(cls.Role == cls.AutoRole ? "from its parts" : "yours")}"));
        if (_zones.Count > 0)
        {
            int problems = _zoneInfos.Sum(i => i.Problems.Count);
            col.AddChild(Ui.Small($"{_zones.Count} zone(s): {string.Join(", ", _zones.GroupBy(z => z.Kind).Select(g => $"{g.Count()} {Zones.KindName(g.Key).ToLowerInvariant()}"))}" +
                                  (problems > 0 ? $" · {problems} to look at (Z)" : ""), problems > 0 ? Ui.Warn : Ui.Dim));
        }

        return col;
    }
}
