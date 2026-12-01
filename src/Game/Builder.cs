using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The vehicle builder: place blocks on a grid with an orbit camera, see live stats and plain-English
/// warnings, save and load blueprints, and jump into a test drive.
/// </summary>
public partial class Builder : Node3D
{
    /// <summary>The build area: 320 m across and 80 m high, room for machines of scale.</summary>
    public const int Reach = 320;
    public const int MaxHeight = 160;

    /// <summary>Designs bigger than this are analyzed on a background thread, so editing never stalls.</summary>
    private const int AsyncAnalysisCells = 6000;

    /// <summary>The most cells one box fill or clear may touch.</summary>
    private const int MaxBoxCells = 400_000;
    private const string SaveDir = "user://blueprints";

    public event Action<Blueprint> TestDriveRequested;

    /// <summary>Drive this design in the campaign world instead of on the test range.</summary>
    public event Action<Blueprint> WorldDriveRequested;

    /// <summary>Every filled cell (big blocks under each of their cells), and each block by its anchor.</summary>
    private readonly Dictionary<Int3, BlueprintBlock> _cells = new();
    private readonly Dictionary<Int3, BlueprintBlock> _blocks = new();
    private readonly HashSet<Int3> _tinted = new();
    private BatchedBlocks _batch;
    private Int3 _min, _max;
    private bool _boundsDirty = true;
    private int _popsThisFrame;
    private System.Threading.Tasks.Task<VehicleAnalysis> _analysisTask;
    private bool _analysisAgain;

    // Box tool: drag out a box to fill solid, fill as a hollow shell, or clear.
    private enum BoxMode
    {
        Off,
        Fill,
        Hollow,
        Clear,

        /// <summary>Drag out a box to copy what's in it (then paste it anywhere, turned or flipped).</summary>
        Copy,

        /// <summary>Drag out a box round part of the design to round or bevel its edges (see BuilderCarve).</summary>
        Carve,

        /// <summary>Drag out a box on a deck to set it aside for other vehicles: a runway, parking, a hangar... (see BuilderZones).</summary>
        Zone,
    }

    private BoxMode _boxMode;

    // Copy and paste: the clipboard, and whether clicks place it.
    private Clip _clip;
    private bool _pasting;
    private Node3D _clipGhost;
    private bool _clipGhostOk = true;
    private Button _savePartButton;
    private Button _armorButton;
    private PanelContainer _armorLegend;
    private const string PartsDir = "user://blueprints/parts";
    private const int MaxGhostBlocks = 500;
    private bool _boxActive;
    private Int3 _boxStart, _boxEnd;
    private int _boxLift;
    private MeshInstance3D _boxPreview;
    private Label3D _boxLabel;
    private Button _boxButton;
    private string _name = "Untitled";

    /// <summary>The design's paint job id, or null for the default (factory colors; naval grey on ships).</summary>
    private string _paint;
    private OptionButton _paintPicker;

    // The design's overlay style (null: whatever the cockpit comes with), and its picker.
    private string _overlay;
    private OptionButton _overlayPicker;
    private VehicleAnalysis _analysis;

    // Tutorials: the cards, how far the camera has been moved by hand (for the boot camp's first step), and glowing
    // boxes where the boot camp's parts go.
    private TutorialOverlay _tutorial;
    private float _camTravel;
    private int _boxPlaced;
    private Node3D _spotMarks;
    private Label3D _spotLabel;
    private ShaderMaterial _spotMat;
    private bool _dirty = true;
    private bool _paletteDirty;

    // Camera: the goal values follow input; the current values glide toward them.
    private Camera3D _cam;
    private Vector3 _target = new(0, 0.8f, 0), _goalTarget = new(0, 0.8f, 0);
    private float _yaw = Mathf.DegToRad(140f), _goalYaw = Mathf.DegToRad(140f);
    private float _pitch = Mathf.DegToRad(28f), _goalPitch = Mathf.DegToRad(28f);
    private float _dist = 14f, _goalDist = 14f;

    // Tools
    private BlockDef _selected;
    private int _orientation;
    private bool _mirror = true;
    private int _category;
    private Node3D _ghost, _ghostMirror, _comMarker, _outline;
    private MeshInstance3D _waterline;
    private Label3D _waterlineLabel;
    private StandardMaterial3D _outlineMat;
    private string _ghostKey = "";

    // Mouse state
    private bool _rmbDown, _mmbDown, _lmbDown, _dragged;
    private Vector2 _pressPos;
    private Int3 _paintStart, _paintNormal;
    private List<Change> _stroke;

    private struct Change
    {
        public Int3 Cell;
        public BlueprintBlock Before;
        public BlueprintBlock After;

        /// <summary>A change to a shape's record rather than a cell (see BuilderShapes): the shape before and after (null: none).</summary>
        public bool IsShape;
        public int ShapeId;
        public BlueprintShape ShapeBefore, ShapeAfter;

        /// <summary>A change to the zones (see BuilderZones): all of them before and after.</summary>
        public bool IsZones;
        public List<BlueprintZone> ZonesBefore, ZonesAfter;

        /// <summary>A change to the design's keys (see BuilderControls): all of them before and after.</summary>
        public bool IsControls;
        public Dictionary<string, List<string>> ControlsBefore, ControlsAfter;
        public List<string> TakenBefore, TakenAfter;
    }

    private readonly Stack<List<Change>> _undo = new();
    private readonly Stack<List<Change>> _redo = new();

    // UI
    private LineEdit _nameEdit;
    private VBoxContainer _dash;
    private HFlowContainer _categoryFlow;
    private GridContainer _tileGrid;
    private VBoxContainer _partCard;
    private PanelContainer _toast;
    private Label _toastLabel;
    private float _toastTime;
    private PanelContainer _help;
    private Button _mirrorButton;
    private MenuButton _loadButton;
    private readonly List<Action> _loadActions = new();
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        Scenery.AddSkyAndSun(this, false);
        BuildFloor();
        _batch = new BatchedBlocks { Name = "Blocks", TintOverlay = BlockVisuals.LooseOverlay, FloatOverlay = BlockVisuals.FloatOverlay };
        AddChild(_batch);
        _boxPreview = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One }, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = Shaders.Hologram(new Color(0.35f, 1f, 0.5f), 0.6f),
        };
        AddChild(_boxPreview);
        _boxLabel = new Label3D
        {
            FontSize = 44, PixelSize = 0.01f, Font = Ui.BodyBoldFont, OutlineSize = 10, NoDepthTest = true,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Visible = false, Modulate = new Color(0.8f, 1f, 0.85f),
        };
        AddChild(_boxLabel);
        _cam = new Camera3D { Fov = 50f, Far = 4000f };
        AddChild(_cam);
        _cam.MakeCurrent();
        _comMarker = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.25f, 0.6f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                NoDepthTest = true, RenderPriority = 10,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_comMarker);
        _flightMarks = new Node3D { Name = "FlightMarks", Visible = false };
        AddChild(_flightMarks);
        _shapeMarks = new Node3D { Name = "ShapeMarks", Visible = false };
        AddChild(_shapeMarks);
        _zoneMarks = new Node3D { Name = "ZoneMarks" };
        AddChild(_zoneMarks);

        // Ships: where the sea will come up to, so you can see what's under water.
        _waterline = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = Vector2.One },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.18f, 0.55f, 0.78f, 0.3f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false,
        };
        AddChild(_waterline);
        _waterlineLabel = new Label3D
        {
            Text = "waterline", FontSize = 40, PixelSize = 0.006f, Font = Ui.BodyBoldFont, OutlineSize = 8,
            Modulate = new Color(0.55f, 0.85f, 1f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Visible = false,
        };
        AddChild(_waterlineLabel);
        _outline = BuildOutline();
        AddChild(_outline);

        var icons = new Node { Name = "Icons" };
        AddChild(icons);
        PartIcons.Init(icons);
        PartIcons.Updated += () => _paletteDirty = true;
        foreach (BlockDef d in BlockCatalog.All)
            if (d.BaseId == null || d.BaseId == d.Id) PartIcons.Get(d);

        BuildUi();
        _selected = BlockCatalog.All[0];
        RefreshPalette();
        LoadBlueprint(ExampleDesigns.Warden(), recordUndo: false, animate: false);
        Toast("Loaded the example Warden tank. Press Tab to drive it, or start changing it.");
        SnapCamera();
        // The very first game: a welcome with the boot camp on offer. After that, the builder's tip (once).
        if (!Tutorial.Progress.Welcomed) _tutorial.ShowWelcome();
        else _tutorial.ShowTip("builder");
    }

    /// <summary>Starts a boot camp course: its unfinished design replaces the one in the builder (Undo brings it back).</summary>
    private void StartBootCamp(TutorialCourse course)
    {
        Tutorial.StartBootCamp(course);
        _help.Visible = false;
        LoadBlueprint(course.Starter(), recordUndo: true, animate: true);
        _camTravel = 0f;
        _boxPlaced = 0;
        if (_boxMode != BoxMode.Off) SetBoxMode(BoxMode.Off);
        Toast("Boot camp: follow the card at the top. Undo (Ctrl+Z) brings your old design back.");
    }

    /// <summary>
    /// "Pick it for me": the part the step still needs (the first glowing box that's empty), turned the way that spot
    /// wants it, or the step's part if it has no boxes.
    /// </summary>
    private void PickForStep(TutorialStep step)
    {
        TutorialSpot? next = step.Spots.Where(sp => !_cells.ContainsKey(sp.Cell)).Cast<TutorialSpot?>().FirstOrDefault();
        string id = next?.Part ?? step.Part;
        if (id == null || !BlockCatalog.TryGet(id, out BlockDef d)) return;
        Select(d);
        if (next.HasValue) Rotate(next.Value.O);
        Toast($"{d.Name} picked{(next.HasValue ? ": click in the glowing box" : "")}.");
    }

    /// <summary>
    /// Glowing boxes where the boot camp's current step wants its parts, with the first one's name over it; gone once
    /// each spot is filled, or when the step isn't about placing parts.
    /// </summary>
    private void UpdateSpotMarks()
    {
        TutorialStep step = Tutorial.Running ? Tutorial.Camp.Current : null;
        bool any = step != null && step.Place == TutorialPlace.Builder && step.Spots.Count > 0;
        if (_spotMarks == null)
        {
            if (!any) return;
            _spotMarks = new Node3D { Name = "BootCampSpots" };
            AddChild(_spotMarks);
            _spotMat = Shaders.Hologram(new Color(0.5f, 0.89f, 1f), 0.9f);
            _spotLabel = new Label3D
            {
                FontSize = 44, PixelSize = 0.008f, Font = Ui.HeadingBoldFont, OutlineSize = 10, NoDepthTest = true,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Modulate = new Color(0.75f, 0.95f, 1f),
            };
            _spotMarks.AddChild(_spotLabel);
        }

        _spotMarks.Visible = any;
        if (!any) return;
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 5f);
        int shown = 0;
        string first = null;
        Vector3 firstAt = default;
        foreach (TutorialSpot spot in step.Spots)
        {
            if (_cells.ContainsKey(spot.Cell)) continue;
            MeshInstance3D box;
            if (shown + 1 < _spotMarks.GetChildCount()) box = _spotMarks.GetChild<MeshInstance3D>(shown + 1);
            else
            {
                box = new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * Conv.CS }, MaterialOverride = _spotMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                _spotMarks.AddChild(box);
            }

            box.Visible = true;
            box.Position = Conv.CellPos(spot.Cell);
            box.Scale = Vector3.One * pulse;
            if (first == null)
            {
                first = BlockCatalog.TryGet(spot.Part, out BlockDef d) ? d.Name : spot.Part;
                firstAt = box.Position;
            }

            shown++;
        }

        for (int i = shown + 1; i < _spotMarks.GetChildCount(); i++) _spotMarks.GetChild<Node3D>(i).Visible = false;
        _spotLabel.Visible = first != null;
        if (first != null)
        {
            _spotLabel.Text = first;
            _spotLabel.Position = firstAt + Vector3.Up * (Conv.CS * 1.4f);
        }
    }

    public override void _EnterTree()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Callable.From(() =>
        {
            if (_cam != null && _cam.IsInsideTree()) _cam.MakeCurrent();
        }).CallDeferred();
    }

    private void BuildFloor()
    {
        float size = Reach * 2f * Conv.CS + 40f;
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(size, size) },
            Position = new Vector3(0, -Conv.CS * 0.5f - 0.002f, 0),
            MaterialOverride = Shaders.GridFloor(),
        });
        AddChild(new Label3D
        {
            Text = "FRONT", FontSize = 110, PixelSize = 0.008f, Position = new Vector3(0, -0.24f, -8.5f), Font = Ui.HeadingBoldFont,
            RotationDegrees = new Vector3(-90, 0, 0), Modulate = new Color(0.45f, 0.7f, 1f, 0.55f), OutlineSize = 0,
        });
        AddChild(new Label3D
        {
            Text = "^", FontSize = 160, PixelSize = 0.008f, Position = new Vector3(0, -0.24f, -7.2f), Font = Ui.HeadingBoldFont,
            RotationDegrees = new Vector3(-90, 0, 0), Modulate = new Color(0.45f, 0.7f, 1f, 0.45f), OutlineSize = 0,
        });
    }

    /// <summary>A crisp box outline (twelve thin bars) that shows which block is under the cursor.</summary>
    private Node3D BuildOutline()
    {
        _outlineMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 1, 1, 0.9f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = 5,
        };
        var root = new Node3D { Name = "Outline", Visible = false };
        float h = Conv.CS * 0.52f, t = 0.012f;
        for (int axis = 0; axis < 3; axis++)
        for (int a = -1; a <= 1; a += 2)
        for (int b = -1; b <= 1; b += 2)
        {
            var size = new Vector3(t, t, t);
            size[axis] = h * 2f + t;
            var pos = Vector3.Zero;
            pos[(axis + 1) % 3] = a * h;
            pos[(axis + 2) % 3] = b * h;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size }, MaterialOverride = _outlineMat, Position = pos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        return root;
    }

    // ---------- Editing ----------

    private static BlockDef DefOf(BlueprintBlock b) => BlockCatalog.Get(b.Id);

    /// <summary>Puts a block at its anchor (or takes away whatever block has that anchor, with null).</summary>
    private void SetCell(Int3 anchor, BlueprintBlock b, bool animate)
    {
        if (_blocks.TryGetValue(anchor, out BlueprintBlock old))
        {
            foreach (Int3 c in Footprint.Cells(DefOf(old), old.Cell, old.O)) _cells.Remove(c);
            _blocks.Remove(anchor);
            _tinted.Remove(anchor);
            _batch.Remove(anchor);
            if (animate) Pop(old, appearing: false);
        }

        if (b != null)
        {
            BlockDef def = DefOf(b);
            foreach (Int3 c in Footprint.Cells(def, b.Cell, b.O)) _cells[c] = b;
            _blocks[anchor] = b;
            _batch.Set(anchor, def, b.O);
            if (animate) Pop(b, appearing: true);
            if (!_boundsDirty)
            {
                foreach (Int3 c in Footprint.Cells(def, b.Cell, b.O))
                {
                    _min = Int3.Min(_min, c);
                    _max = Int3.Max(_max, c);
                }
            }
        }
        else
        {
            _boundsDirty = true;
        }

        _dirty = true;
    }

    /// <summary>A quick flash where a block appears or disappears (the blocks themselves are drawn in batches).</summary>
    private void Pop(BlueprintBlock b, bool appearing)
    {
        if (_popsThisFrame++ > 24) return;
        Node3D v = BlockVisuals.Create(DefOf(b), 76f);
        BlockVisuals.SetOverride(v, appearing ? BlockVisuals.GhostOk : BlockVisuals.GhostBad);
        v.Transform = Conv.BlockTransform(b.Cell, b.O);
        AddChild(v);
        Tween tw = v.CreateTween();
        if (appearing)
            tw.TweenProperty(v, "scale", Vector3.One * 1.06f, 0.16).From(Vector3.One * 0.55f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        else
            tw.TweenProperty(v, "scale", Vector3.One * 0.05f, 0.12).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tw.TweenCallback(Callable.From(v.QueueFree));
    }

    private bool InBounds(Int3 c) => Math.Abs(c.X) <= Reach && Math.Abs(c.Z) <= Reach && c.Y >= 0 && c.Y <= MaxHeight;

    /// <summary>Whether a block fits here: every cell it would fill is inside the build area and empty.</summary>
    private bool Fits(BlockDef def, Int3 anchor, int o)
    {
        foreach (Int3 c in Footprint.Cells(def, anchor, o))
            if (!InBounds(c) || _cells.ContainsKey(c)) return false;
        return true;
    }

    /// <summary>The anchor of the mirror image of a block (big blocks with an even size need nudging to land exactly).</summary>
    private static Int3 MirrorAnchor(BlockDef def, Int3 anchor, int o) => Footprint.MirrorAnchor(def, anchor, o);

    private bool Place(Int3 anchor, List<Change> into)
    {
        bool placed = PlaceOne(_selected, anchor, _orientation, into);
        if (_mirror)
        {
            BlockDef md = BlockCatalog.MirrorOf(_selected, _orientation, out int mo);
            PlaceOne(md, MirrorAnchor(_selected, anchor, _orientation), mo, into);
        }
        if (placed)
            Sfx.Play2D(this, _selected.MassKg >= 200 ? SoundId.PlaceHeavy : SoundId.PlaceLight, -4f, _rng.RandfRange(0.92f, 1.08f));
        return placed;
    }

    private bool PlaceOne(BlockDef def, Int3 anchor, int o, List<Change> into, bool animate = true)
    {
        if (!Fits(def, anchor, o)) return false;
        var b = new BlueprintBlock(def.Id, anchor, o);
        into.Add(new Change { Cell = anchor, Before = null, After = b });
        SetCell(anchor, b, animate);
        return true;
    }

    private void Remove(Int3 c)
    {
        var changes = new List<Change>();
        if (_cells.TryGetValue(c, out BlueprintBlock b))
        {
            Int3 anchor = b.Cell;
            RemoveOne(anchor, changes, true);
            if (_mirror)
            {
                Int3 ma = MirrorAnchor(DefOf(b), anchor, b.O);
                if (_cells.TryGetValue(ma, out BlueprintBlock mb) || _cells.TryGetValue(new Int3(-c.X, c.Y, c.Z), out mb))
                    RemoveOne(mb.Cell, changes, true);
            }
        }

        if (changes.Count > 0) Sfx.Play2D(this, SoundId.Remove, -5f, _rng.RandfRange(0.92f, 1.1f));
        Commit(changes);
    }

    /// <summary>Takes away the block filling cell <paramref name="c"/> (any of its cells will do).</summary>
    private void RemoveOne(Int3 c, List<Change> into, bool animate)
    {
        if (!_cells.TryGetValue(c, out BlueprintBlock old)) return;
        into.Add(new Change { Cell = old.Cell, Before = old, After = null });
        SetCell(old.Cell, null, animate);
    }

    private void Commit(List<Change> changes)
    {
        if (changes == null || changes.Count == 0) return;
        _undo.Push(changes);
        _redo.Clear();
    }

    private void Undo(bool redo)
    {
        Stack<List<Change>> from = redo ? _redo : _undo, to = redo ? _undo : _redo;
        if (from.Count == 0)
        {
            Toast(redo ? "Nothing to redo." : "Nothing to undo.");
            Sfx.Play2D(this, SoundId.Error, -12f);
            return;
        }

        List<Change> changes = from.Pop();
        bool animate = changes.Count <= 24;
        IEnumerable<Change> order = redo ? changes : Enumerable.Reverse(changes);
        foreach (Change ch in order)
        {
            if (ch.IsZones)
            {
                SetZones(redo ? ch.ZonesAfter : ch.ZonesBefore);
                continue;
            }

            if (ch.IsControls)
            {
                if (redo) SetControlsState(ch.ControlsAfter, ch.TakenAfter);
                else SetControlsState(ch.ControlsBefore, ch.TakenBefore);
                continue;
            }

            if (!ch.IsShape)
            {
                SetCell(ch.Cell, redo ? ch.After : ch.Before, animate);
                continue;
            }

            BlueprintShape shape = redo ? ch.ShapeAfter : ch.ShapeBefore;
            if (shape == null) _shapes.Remove(ch.ShapeId);
            else _shapes[ch.ShapeId] = shape.Clone();
        }
        to.Push(changes);
        Sfx.Play2D(this, SoundId.Tick, -6f, redo ? 1.15f : 0.9f);
    }

    private void LoadBlueprint(Blueprint bp, bool recordUndo = true, bool animate = false)
    {
        var changes = new List<Change>();
        if (_shaping) CancelShape();
        foreach (Int3 a in _blocks.Keys.ToList()) RemoveOne(a, changes, false);
        foreach ((int id, BlueprintShape old) in _shapes) changes.Add(new Change { IsShape = true, ShapeId = id, ShapeBefore = old.Clone() });
        _shapes.Clear();
        foreach (BlueprintShape sh in bp.Shapes ?? new List<BlueprintShape>())
        {
            _shapes[sh.Id] = sh.Clone();
            changes.Add(new Change { IsShape = true, ShapeId = sh.Id, ShapeAfter = sh.Clone() });
        }

        foreach (BlueprintBlock b in bp.Blocks)
        {
            var copy = new BlueprintBlock(b.Id, b.Cell, b.O) { Shape = _shapes.ContainsKey(b.Shape) ? b.Shape : 0 };
            if (!BlockCatalog.TryGet(b.Id, out BlockDef def) || !Fits(def, b.Cell, b.O)) continue;
            changes.Add(new Change { Cell = b.Cell, Before = null, After = copy });
            SetCell(b.Cell, copy, animate);
        }

        changes.Add(new Change { IsZones = true, ZonesBefore = CloneZones(), ZonesAfter = bp.Zones?.Select(z => z.Clone()).ToList() ?? new List<BlueprintZone>() });
        _zoneSel = null;
        SetZones(bp.Zones);
        _role = bp.Role;
        var keysBefore = ControlsState();
        changes.Add(new Change
        {
            IsControls = true, ControlsBefore = keysBefore.Keys, TakenBefore = keysBefore.Taken,
            ControlsAfter = bp.Controls?.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()), TakenAfter = bp.TakenKeys?.ToList(),
        });
        SetControlsState(bp.Controls, bp.TakenKeys);
        if (recordUndo) Commit(changes);
        _name = bp.Name;
        if (_nameEdit != null) _nameEdit.Text = _name;
        SetPaint(bp.Paint);
        SetOverlay(bp.Overlay);
        FocusCamera();
    }

    public Blueprint CurrentBlueprint()
    {
        Blueprint bp = Blueprint.FromCellMap(_name, _blocks.Values);
        bp.Paint = _paint;
        bp.Overlay = _overlay;
        bp.Shapes = _shapes.Count > 0 ? _shapes.Values.OrderBy(sh => sh.Id).Select(sh => sh.Clone()).ToList() : null;
        bp.Zones = _zones.Count > 0 ? CloneZones() : null;
        bp.Role = _role;
        (bp.Controls, bp.TakenKeys) = ControlsState();
        return bp;
    }

    /// <summary>Picks how the design's instruments are drawn when it's driven (null: whatever its cockpit comes with).</summary>
    private void SetOverlay(string id)
    {
        _overlay = string.IsNullOrEmpty(id) ? null : id;
        _overlayPicker?.Select(Math.Max(0, Array.IndexOf(Overlays.Choices, Overlays.FromId(_overlay))));
        if (_selected != null && IsCockpit(_selected)) BuildPartCard(_selected);
    }

    /// <summary>Blocks you drive from: canopies and the pilot's and driver's seats. Their cards offer the overlay style.</summary>
    private static bool IsCockpit(BlockDef d) => d.Id.StartsWith("canopy_") || d.Id is "pilot_seat" or "driver_seat";

    /// <summary>Picks the design's paint job and shows it on the design.</summary>
    private void SetPaint(string id)
    {
        _paint = string.IsNullOrEmpty(id) ? null : id;
        if (_paintPicker != null)
        {
            int index = _paint == null ? 0 : Liveries.All.FindIndex(l => l.Id == _paint) + 1;
            _paintPicker.Select(Math.Max(index, 0));
        }

        ApplyPaint();
    }

    private void ApplyPaint()
    {
        bool naval = _analysis?.IsNaval ?? false;
        Livery l = Liveries.For(new Blueprint { Paint = _paint }, naval);
        // (Ships get grey decks and waterline bands; submarines are one color all over.)
        _batch?.SetPaint(l, _analysis?.Mode == MobilityMode.Ship ? _analysis.Water.WaterlineY : null);
    }

    /// <summary>The box around every filled cell (kept up to date as blocks are added; recounted after removals).</summary>
    private (Int3 min, Int3 max) Bounds()
    {
        if (_boundsDirty)
        {
            _boundsDirty = false;
            bool first = true;
            foreach (Int3 c in _cells.Keys)
            {
                if (first)
                {
                    _min = _max = c;
                    first = false;
                    continue;
                }

                _min = Int3.Min(_min, c);
                _max = Int3.Max(_max, c);
            }

            if (first) _min = _max = Int3.Zero;
        }

        return (_min, _max);
    }

    // ---------- Picking ----------

    private bool PickCell(out Int3 hitCell, out Int3 normal, out bool onBlock)
    {
        hitCell = default;
        normal = Int3.Up;
        onBlock = false;
        Vector2 m = GetViewport().GetMousePosition();
        Vector3 o = _cam.ProjectRayOrigin(m);
        Vector3 d = _cam.ProjectRayNormal(m);

        if (_cells.Count > 0)
        {
            (Int3 min, Int3 max) = Bounds();
            var hits = new List<RayCellHit>(1);
            GridRaycast.Cast(new BlueprintShapeLookup(_cells), min, max, (o / Conv.CS).N(), d.N(), 8000f, hits, firstOnly: true);
            if (hits.Count > 0)
            {
                hitCell = hits[0].Cell;
                normal = Int3.DominantAxis(hits[0].Normal);
                onBlock = true;
                return true;
            }
        }

        // The floor sits at the bottom of the y = 0 row.
        float floorY = -Conv.CS * 0.5f;
        if (d.Y >= -1e-4f) return false;
        float t = (floorY - o.Y) / d.Y;
        Vector3 p = o + d * t;
        hitCell = new Int3(Mathf.RoundToInt(p.X / Conv.CS), -1, Mathf.RoundToInt(p.Z / Conv.CS));
        normal = Int3.Up;
        return Math.Abs(hitCell.X) <= Reach && Math.Abs(hitCell.Z) <= Reach;
    }

    /// <summary>
    /// Where the selected block would go: against the face under the cursor. A big block sits out from the
    /// face by however far it reaches back from its anchor.
    /// </summary>
    private bool PlacementTarget(out Int3 anchor)
    {
        anchor = default;
        if (!PickCell(out Int3 hit, out Int3 n, out _)) return false;
        anchor = hit + n * (1 + Footprint.Reach(_selected, _orientation, -n));
        return Fits(_selected, anchor, _orientation);
    }

    private bool OverUi() => GetViewport().GuiGetHoveredControl() != null;

    private bool Typing() => GetViewport().GuiGetFocusOwner() is LineEdit;

    // ---------- Input ----------

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton mb:
                HandleMouseButton(mb);
                break;
            case InputEventMouseMotion mm:
                HandleMouseMotion(mm);
                break;
            case InputEventKey { Pressed: true } key:
                HandleKey(key);
                break;
        }
    }

    private void HandleMouseButton(InputEventMouseButton mb)
    {
        // Clicking the 3D view takes keyboard focus away from the name box, so shortcut keys work again.
        if (mb.Pressed) GetViewport().GuiReleaseFocus();
        // In CONTROLS mode the mouse only moves the camera: no placing, removing or picking.
        if (_controlsMode && mb.ButtonIndex == MouseButton.Left) return;
        switch (mb.ButtonIndex)
        {
            case MouseButton.WheelUp when mb.Pressed && _boxActive:
                _boxLift++;
                break;
            case MouseButton.WheelDown when mb.Pressed && _boxActive:
                _boxLift--;
                break;
            case MouseButton.WheelUp when mb.Pressed:
                _goalDist = Mathf.Clamp(_goalDist * 0.88f, 3f, 700f);
                _camTravel += 0.15f;
                break;
            case MouseButton.WheelDown when mb.Pressed:
                _goalDist = Mathf.Clamp(_goalDist * 1.12f, 3f, 700f);
                _camTravel += 0.15f;
                break;
            case MouseButton.Left when _shaping:
                if (mb.Pressed && !OverUi())
                {
                    int handle = ShapeHandleAt(mb.Position);
                    if (handle >= 0) StartShapeDrag(handle, mb.Position);
                    else FinishShape(); // clicking back into the design keeps the shape
                }
                else if (!mb.Pressed && _shapeHandle >= 0)
                {
                    _shapeHandle = -1;
                    UpdateShapeMarks();
                }

                break;
            case MouseButton.Left when _carving:
                // Clicking back into the design keeps the carve.
                if (mb.Pressed && !OverUi()) FinishCarve();
                break;
            case MouseButton.Left when _pasting && _boxMode == BoxMode.Off:
                if (mb.Pressed && !OverUi()) PasteHere();
                break;
            case MouseButton.Left when _boxMode != BoxMode.Off:
                if (mb.Pressed && BoxCorner(out Int3 corner))
                {
                    _boxActive = true;
                    _boxStart = _boxEnd = corner;
                    _boxLift = 0;
                }
                else if (!mb.Pressed && _boxActive)
                {
                    _boxActive = false;
                    ApplyBox();
                }

                break;
            case MouseButton.Left:
                if (mb.Pressed)
                {
                    _lmbDown = true;
                    if (PlacementTarget(out Int3 target))
                    {
                        _stroke = new List<Change>();
                        PickCell(out _, out Int3 faceNormal, out _);
                        _paintStart = target;
                        _paintNormal = faceNormal;
                        Place(target, _stroke);
                    }
                    else if (PickCell(out _, out _, out _))
                    {
                        Sfx.Play2D(this, SoundId.Error, -10f);
                    }
                }
                else
                {
                    _lmbDown = false;
                    Commit(_stroke);
                    _stroke = null;
                }

                break;
            case MouseButton.Right:
                if (mb.Pressed)
                {
                    _rmbDown = true;
                    _dragged = false;
                    _pressPos = mb.Position;
                }
                else if (_rmbDown)
                {
                    _rmbDown = false;
                    // While pasting, a right click (not a drag to turn the camera) stops pasting instead of removing.
                    if (_pasting && !_dragged) StopPaste();
                    else if (!_dragged && !_controlsMode && PickCell(out Int3 removeCell, out _, out bool onBlockR) && onBlockR) Remove(removeCell);
                }

                break;
            case MouseButton.Middle:
                if (mb.Pressed)
                {
                    _mmbDown = true;
                    _dragged = false;
                    _pressPos = mb.Position;
                }
                else if (_mmbDown)
                {
                    _mmbDown = false;
                    if (!_dragged && !_controlsMode && PickCell(out Int3 pickCell, out _, out bool onBlockM) && onBlockM)
                    {
                        BlueprintBlock b = _cells[pickCell];
                        Select(BlockCatalog.Get(b.Id));
                        _orientation = b.O;
                        Toast($"Copied {_selected.Name}.");
                    }
                }

                break;
        }
    }

    private void HandleMouseMotion(InputEventMouseMotion mm)
    {
        if ((_rmbDown || _mmbDown) && mm.Position.DistanceTo(_pressPos) > 4f) _dragged = true;
        if (_rmbDown && _dragged)
        {
            _goalYaw -= mm.Relative.X * 0.006f;
            _goalPitch = Mathf.Clamp(_goalPitch + mm.Relative.Y * 0.006f, Mathf.DegToRad(-10f), Mathf.DegToRad(88f));
            _camTravel += mm.Relative.Length() * 0.006f;
        }
        else if (_mmbDown && _dragged)
        {
            Basis b = _cam.GlobalTransform.Basis;
            _goalTarget += (-b.X * mm.Relative.X + b.Y * mm.Relative.Y) * _dist * 0.0016f;
            _camTravel += mm.Relative.Length() * 0.004f;
        }
        else if (_shaping && _shapeHandle >= 0)
        {
            DragShapeHandle(mm.Position);
        }
        else if (_boxActive)
        {
            if (BoxCorner(out Int3 corner)) _boxEnd = corner;
        }
        else if (_lmbDown && _stroke != null && PlacementTarget(out Int3 c))
        {
            // Painting: stay on the layer the stroke started on.
            Int3 rel = c - _paintStart;
            int along = rel.X * _paintNormal.X + rel.Y * _paintNormal.Y + rel.Z * _paintNormal.Z;
            if (along == 0) Place(c, _stroke);
        }
    }

    private void HandleKey(InputEventKey k)
    {
        bool ctrl = k.CtrlPressed || k.MetaPressed;
        int dir = k.ShiftPressed ? -1 : 1;
        if (_shaping)
        {
            switch (k.PhysicalKeycode)
            {
                case Key.Enter or Key.KpEnter:
                    FinishShape();
                    return;
                case Key.Escape:
                case Key.Z when ctrl:
                    CancelShape();
                    return;
            }
        }

        if (_carving)
        {
            switch (k.PhysicalKeycode)
            {
                case Key.Enter or Key.KpEnter:
                    FinishCarve();
                    return;
                case Key.Escape:
                case Key.Z when ctrl:
                    CancelCarve();
                    return;
            }
        }

        if (_boxMode == BoxMode.Zone && HandleZoneKey(k)) return;

        if (_pasting && !ctrl)
        {
            switch (k.PhysicalKeycode)
            {
                case Key.R:
                    SetClip(_clip.Turned(1, dir));
                    return;
                case Key.T:
                    SetClip(_clip.Turned(0, dir));
                    return;
                case Key.G:
                    SetClip(_clip.Turned(2, dir));
                    return;
                case Key.H:
                    SetClip(_clip.Flipped());
                    Toast("Flipped left to right.");
                    return;
                case Key.Escape:
                    StopPaste();
                    return;
            }
        }

        switch (k.PhysicalKeycode)
        {
            case Key.C when ctrl:
                SetBoxMode(BoxMode.Copy);
                break;
            case Key.V when ctrl:
                if (_clip != null) StartPaste(_clip);
                else Toast("Nothing copied yet: Ctrl+C, then drag out a box round what you want.");
                break;
            case Key.Z when ctrl:
                Undo(redo: k.ShiftPressed);
                break;
            case Key.Z:
                SetBoxMode(_boxMode == BoxMode.Zone ? BoxMode.Off : BoxMode.Zone);
                break;
            case Key.Y when ctrl:
                Undo(redo: true);
                break;
            case Key.S when ctrl:
                Save();
                break;
            case Key.R:
                Rotate(Orientations.RotateAroundY(_orientation, dir));
                break;
            case Key.T:
                Rotate(Orientations.RotateAroundX(_orientation, dir));
                break;
            case Key.G:
                Rotate(Orientations.RotateAroundZ(_orientation, dir));
                break;
            case Key.V:
                CycleShape(dir);
                break;
            case Key.O:
                SetArmorView(!_batch.ArmorView);
                break;
            case Key.L:
                SetFlightView(!_batch.DragView);
                break;
            case Key.M:
                SetMirror(!_mirror);
                Sfx.Play2D(this, SoundId.Tick, -6f);
                break;
            case Key.B:
                SetBoxMode((BoxMode)(((int)_boxMode + 1) % 6));
                break;
            case Key.K:
                SetBoxMode(_boxMode == BoxMode.Carve ? BoxMode.Off : BoxMode.Carve);
                break;
            case Key.F:
                FocusCamera();
                break;
            case Key.Tab:
                RequestTestDrive();
                break;
            case Key.F1:
                _help.Visible = !_help.Visible;
                break;
            case Key.Escape:
                _help.Visible = false;
                break;
            case Key.Bracketleft:
                SetCategory((_category + BlockCatalog.Categories.Length - 1) % BlockCatalog.Categories.Length);
                break;
            case Key.Bracketright:
                SetCategory((_category + 1) % BlockCatalog.Categories.Length);
                break;
            default:
                if (k.PhysicalKeycode >= Key.Key1 && k.PhysicalKeycode <= Key.Key9)
                {
                    List<BlockDef> defs = BlockCatalog.InCategory(BlockCatalog.Categories[_category]);
                    int i = (int)(k.PhysicalKeycode - Key.Key1);
                    if (i < defs.Count) Select(defs[i]);
                }

                break;
        }
    }

    /// <summary>Armor and glazing come in several shapes (slope, shallow slope, corners, round...): V steps through them.</summary>
    private void CycleShape(int dir)
    {
        List<BlockDef> shapes = BlockCatalog.VariantsOf(_selected);
        if (shapes.Count < 2)
        {
            Toast($"{_selected.Name} only comes in one shape.");
            return;
        }

        int i = shapes.IndexOf(_selected);
        BlockDef next = shapes[(i + dir + shapes.Count) % shapes.Count];
        Select(next);
        Toast($"Shape: {Shapes.NameOf(next.Shape)}  ({shapes.IndexOf(next) + 1} of {shapes.Count})");
        if (_ghost != null)
        {
            _ghost.Scale = Vector3.One * 0.85f;
            _ghost.CreateTween().TweenProperty(_ghost, "scale", Vector3.One, 0.12).SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
        }
    }

    private void Rotate(int orientation)
    {
        _orientation = orientation;
        Sfx.Play2D(this, SoundId.Tick, -8f, _rng.RandfRange(1f, 1.15f));
        if (_ghost != null)
        {
            _ghost.Scale = Vector3.One * 0.85f;
            _ghost.CreateTween().TweenProperty(_ghost, "scale", Vector3.One, 0.12).SetTrans(Tween.TransitionType.Back)
                .SetEase(Tween.EaseType.Out);
        }
    }

    // ---------- Frame ----------

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _popsThisFrame = 0;
        if (_dirty)
        {
            _dirty = false;
            // Big designs are analyzed in the background; the dashboard catches up a moment later.
            if (_cells.Count < AsyncAnalysisCells && _analysisTask == null) ApplyAnalysis(VehicleAnalysis.Analyze(_cells));
            else if (_analysisTask == null) StartAnalysis();
            else _analysisAgain = true;
        }

        if (_analysisTask is { IsCompleted: true })
        {
            VehicleAnalysis done = _analysisTask.IsFaulted ? null : _analysisTask.Result;
            _analysisTask = null;
            if (done != null) ApplyAnalysis(done);
            if (_analysisAgain)
            {
                _analysisAgain = false;
                StartAnalysis();
            }
        }

        UpdateBoxPreview();

        if (_paletteDirty)
        {
            _paletteDirty = false;
            RefreshPalette();
        }

        MoveCamera(dt);
        UpdateGhost();
        _tutorial?.Tick(TutorialFacts.FromDesign(_analysis, _camTravel > 1.2f, cell => _cells.TryGetValue(cell, out BlueprintBlock b) ? b.Id : null, _boxPlaced), dt);
        UpdateSpotMarks();
        if (_toastTime > 0)
        {
            _toastTime -= dt;
            _toast.Modulate = new Color(1, 1, 1, Mathf.Clamp(_toastTime * 2f, 0, 1));
            _toast.Visible = _toastTime > 0;
        }
    }

    private void MoveCamera(float dt)
    {
        if (!Typing() && !Input.IsKeyPressed(Key.Ctrl))
        {
            var fwd = new Vector3(-Mathf.Sin(_goalYaw), 0, -Mathf.Cos(_goalYaw));
            var right = new Vector3(Mathf.Cos(_goalYaw), 0, -Mathf.Sin(_goalYaw));
            Vector3 move = Vector3.Zero;
            if (Input.IsPhysicalKeyPressed(Key.W)) move += fwd;
            if (Input.IsPhysicalKeyPressed(Key.S)) move -= fwd;
            if (Input.IsPhysicalKeyPressed(Key.D)) move += right;
            if (Input.IsPhysicalKeyPressed(Key.A)) move -= right;
            if (Input.IsPhysicalKeyPressed(Key.E)) move += Vector3.Up;
            if (Input.IsPhysicalKeyPressed(Key.Q)) move -= Vector3.Up;
            if (move != Vector3.Zero) _goalTarget += move.Normalized() * Mathf.Max(_goalDist * 0.9f, 4f) * dt;
        }

        float k = 1f - Mathf.Exp(-dt * 14f);
        _target = _target.Lerp(_goalTarget, k);
        _yaw = Mathf.Lerp(_yaw, _goalYaw, k);
        _pitch = Mathf.Lerp(_pitch, _goalPitch, k);
        _dist = Mathf.Lerp(_dist, _goalDist, k);
        ApplyCamera();
    }

    private void ApplyCamera()
    {
        var offset = new Vector3(Mathf.Cos(_pitch) * Mathf.Sin(_yaw), Mathf.Sin(_pitch), Mathf.Cos(_pitch) * Mathf.Cos(_yaw));
        _cam.Position = _target + offset * _dist;
        _cam.LookAt(_target, Vector3.Up);
    }

    private void SnapCamera()
    {
        _target = _goalTarget;
        _yaw = _goalYaw;
        _pitch = _goalPitch;
        _dist = _goalDist;
        ApplyCamera();
    }

    private void FocusCamera()
    {
        if (_cells.Count == 0)
        {
            _goalTarget = new Vector3(0, 0.8f, 0);
        }
        else
        {
            (Int3 min, Int3 max) = Bounds();
            _goalTarget = (min.G() + max.G()) * 0.5f * Conv.CS;
            _goalDist = Mathf.Clamp((max - min).ToVector3().Length() * Conv.CS * 1.7f + 4f, 6f, 600f);
        }
    }

    private void UpdateGhost()
    {
        bool picked = PickCell(out Int3 hit, out Int3 n, out bool onBlock);
        bool free = picked && !OverUi() && !_mmbDown && !(_rmbDown && _dragged);

        // Outline the block under the cursor; it turns red while right-click would remove it.
        _outline.Visible = free && onBlock && !_boxActive;
        if (_outline.Visible)
        {
            // Outline the whole block under the cursor, big ones included.
            BlueprintBlock under = _cells[hit];
            BlockDef ud = DefOf(under);
            _outline.Position = Footprint.Center(ud, under.Cell, under.O).G() * Conv.CS;
            Vector3 size = Orientations.Apply(under.O, ud.Size.ToVector3()).G().Abs();
            _outline.Scale = size;
            _outlineMat.AlbedoColor = _rmbDown ? new Color(1f, 0.35f, 0.3f, 1f) : new Color(1, 1, 1, 0.75f);
        }

        if (_clipGhost != null)
        {
            bool showClip = _pasting && free && _boxMode == BoxMode.Off;
            _clipGhost.Visible = showClip;
            if (showClip)
            {
                Int3 baseCell = hit + n;
                _clipGhost.Position = Conv.CellPos(_clip.Origin(baseCell));
                bool fits = ClipFits(baseCell);
                if (fits != _clipGhostOk)
                {
                    _clipGhostOk = fits;
                    BlockVisuals.SetOverride(_clipGhost, fits ? BlockVisuals.GhostOk : BlockVisuals.GhostBad);
                }
            }
        }

        bool show = free && !_rmbDown && _boxMode == BoxMode.Off && !_pasting;
        Int3 cell = show ? hit + n * (1 + Footprint.Reach(_selected, _orientation, -n)) : default;
        string key = $"{_selected.Id}:{_orientation}";
        if (key != _ghostKey)
        {
            _ghost?.QueueFree();
            _ghostMirror?.QueueFree();
            _ghost = BlockVisuals.Create(_selected, 76f, hints: true);
            _ghostMirror = BlockVisuals.Create(_selected, 76f, hints: true);
            AddChild(_ghost);
            AddChild(_ghostMirror);
            _ghostKey = key;
        }

        bool ok = show && Fits(_selected, cell, _orientation);
        _ghost.Visible = show && !_controlsMode;
        if (show)
        {
            _ghost.Position = Conv.CellPos(cell);
            _ghost.Basis = Conv.BasisOf(_orientation).Scaled(_ghost.Basis.Scale);
            BlockVisuals.SetOverride(_ghost, ok ? BlockVisuals.GhostOk : BlockVisuals.GhostBad);
        }

        Int3 mc = MirrorAnchor(_selected, cell, _orientation);
        int mo = Orientations.MirrorOf(_selected, _orientation);
        bool overlapsSelf = Footprint.Cells(_selected, mc, mo).Any(x => Footprint.Cells(_selected, cell, _orientation).Contains(x));
        bool mirrorShow = show && _mirror && !overlapsSelf;
        _ghostMirror.Visible = mirrorShow && !_controlsMode;
        if (mirrorShow)
        {
            _ghostMirror.Transform = Conv.BlockTransform(mc, mo);
            bool mok = Fits(_selected, mc, mo);
            BlockVisuals.SetOverride(_ghostMirror, mok ? BlockVisuals.GhostOk : BlockVisuals.GhostBad);
        }
    }

    private void StartAnalysis()
    {
        var snapshot = new Dictionary<Int3, BlueprintBlock>(_cells);
        _analysisTask = System.Threading.Tasks.Task.Run(() => VehicleAnalysis.Analyze(snapshot));
    }

    private void ApplyAnalysis(VehicleAnalysis a)
    {
        _analysis = a;
        if (_controlsMode) RefreshControls();

        // Barrels take the caliber of the gun they belong to.
        foreach (GunInfo g in _analysis.Guns)
        {
            foreach (Int3 c in g.Barrels)
                if (_blocks.ContainsKey(c)) _batch.SetCaliber(c, g.Stats.CaliberMm);
            if (g.Brake.HasValue && _blocks.ContainsKey(g.Brake.Value)) _batch.SetCaliber(g.Brake.Value, g.Stats.CaliberMm);
        }

        // Tint blocks that aren't attached red, and parts that only just touch the rest (they'd look as if they
        // float) yellow.
        var tint = new Dictionary<Int3, byte>();
        foreach (Int3 c in _analysis.Floating)
            if (_cells.TryGetValue(c, out BlueprintBlock b)) tint[b.Cell] = 2;
        foreach (Int3 c in _analysis.Disconnected)
            if (_cells.TryGetValue(c, out BlueprintBlock b)) tint[b.Cell] = 1;
        foreach (Int3 a0 in _tinted.Where(x => !tint.ContainsKey(x)).ToList())
        {
            _batch.SetTint(a0, (byte)0);
            _tinted.Remove(a0);
        }

        foreach ((Int3 a1, byte t) in tint)
        {
            _tinted.Add(a1);
            _batch.SetTint(a1, t);
        }

        _comMarker.Visible = _cells.Count > 0;
        _comMarker.Position = _analysis.CenterOfMass.G();
        _batch.SetDragFaces(_analysis.DragFaces);
        UpdateFlightMarks(_analysis);
        ApplyPaint();
        UpdateWaterline(_analysis);
        RefreshZones();
        RebuildDashboard(_analysis);
    }

    private void UpdateWaterline(VehicleAnalysis a)
    {
        bool show = a.IsNaval && a.Cells.Count > 0;
        _waterline.Visible = _waterlineLabel.Visible = show;
        if (!show) return;
        float cs = Conv.CS;
        float w = (a.Max.X - a.Min.X + 5) * cs, l = (a.Max.Z - a.Min.Z + 5) * cs;
        var center = new Vector3((a.Min.X + a.Max.X) * 0.5f * cs, a.Water.WaterlineY, (a.Min.Z + a.Max.Z) * 0.5f * cs);
        _waterline.Position = center;
        _waterline.Scale = new Vector3(w, 1, l);
        _waterlineLabel.Position = center + new Vector3(w * 0.5f + 0.4f, 0.15f, 0);
        _waterlineLabel.Text = a.Water.Floats ? $"waterline · {a.Water.DraftM:0.0} m draft" : "sinks";
    }

    // ---------- Armor view ----------

    private void SetArmorView(bool on)
    {
        if (on && _batch.DragView) SetFlightView(false);
        _batch.ArmorView = on;
        _armorButton?.SetPressedNoSignal(on);
        if (_armorLegend != null) _armorLegend.Visible = on;
        Toast(on ? "Armor view: blocks colored by thickness. Slopes count as thicker than they look. O turns it off." : "Armor view off.");
        Sfx.Play2D(this, SoundId.Tick, -6f, on ? 1.1f : 0.9f);
    }

    private PanelContainer BuildArmorLegend()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        HBoxContainer row = Ui.Row(8);
        panel.AddChild(row);
        row.AddChild(Ui.Caption("Armor"));
        foreach ((float mm, string label) in new[] { (5f, "<10"), (25f, "25"), (50f, "50"), (80f, "80"), (110f, "110"), (200f, "200+ mm") })
        {
            row.AddChild(new ColorRect { Color = BatchedBlocks.ArmorColor(mm), CustomMinimumSize = new Vector2(18, 14), MouseFilter = Control.MouseFilterEnum.Ignore });
            row.AddChild(Ui.Small(label));
        }

        row.AddChild(new ColorRect { Color = new Color(0.24f, 0.24f, 0.25f), CustomMinimumSize = new Vector2(18, 14), MouseFilter = Control.MouseFilterEnum.Ignore });
        row.AddChild(Ui.Small("not armor"));
        return panel;
    }

    // ---------- Copy and paste ----------

    private void StartPaste(Clip clip)
    {
        _pasting = true;
        SetClip(clip);
        if (_savePartButton != null) _savePartButton.Disabled = false;
    }

    private void StopPaste()
    {
        _pasting = false;
        if (_clipGhost != null) _clipGhost.Visible = false;
        Toast("Stopped pasting. Ctrl+V pastes again.");
    }

    /// <summary>Sets the clipboard and rebuilds its see-through preview (a plain box for very big pieces).</summary>
    private void SetClip(Clip clip)
    {
        _clip = clip;
        _clipGhost?.QueueFree();
        _clipGhost = new Node3D { Name = "ClipGhost", Visible = false };
        AddChild(_clipGhost);
        if (clip.Count <= MaxGhostBlocks)
        {
            foreach (BlueprintBlock b in clip.Blocks)
            {
                Node3D v = BlockVisuals.Create(BlockCatalog.Get(b.Id), 76f);
                v.Transform = Conv.BlockTransform(b.Cell, b.O);
                _clipGhost.AddChild(v);
            }
        }
        else
        {
            Vector3 size = clip.Size.G() * Conv.CS;
            _clipGhost.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = size * 0.5f - Vector3.One * Conv.CS * 0.5f });
        }

        _clipGhostOk = true;
        BlockVisuals.SetOverride(_clipGhost, BlockVisuals.GhostOk);
        Sfx.Play2D(this, SoundId.Tick, -8f, 1.05f);
    }

    private bool ClipFits(Int3 baseCell)
    {
        foreach ((BlockDef def, Int3 anchor, int o) in _clip.PlacedAt(baseCell))
            if (!Fits(def, anchor, o)) return false;
        return true;
    }

    private void PasteHere()
    {
        if (_clip == null || !PickCell(out Int3 hit, out Int3 n, out _)) return;
        Int3 baseCell = hit + n;
        if (!ClipFits(baseCell))
        {
            Toast("It doesn't fit there: something's in the way, or it goes outside the build area.");
            Sfx.Play2D(this, SoundId.Error, -8f);
            return;
        }

        var changes = new List<Change>();
        bool animate = _clip.Count <= 24;
        foreach ((BlockDef def, Int3 anchor, int o) in _clip.PlacedAt(baseCell))
        {
            PlaceOne(def, anchor, o, changes, animate);
            if (_mirror) PlaceOne(BlockCatalog.MirrorOf(def, o, out int mo), MirrorAnchor(def, anchor, o), mo, changes, animate);
        }

        Commit(changes);
        Sfx.Play2D(this, SoundId.PlaceHeavy, -3f, 0.9f);
        Toast($"Pasted {changes.Count:N0} block(s). Ctrl+Z takes it back.");
    }

    /// <summary>Keeps the clipboard as a part in the parts folder (it shows up under Open, Parts).</summary>
    private void SavePart()
    {
        if (_clip == null) return;
        DirAccess.MakeDirRecursiveAbsolute(PartsDir);
        int n = 1;
        while (FileAccess.FileExists($"{PartsDir}/part-{n}.json")) n++;
        string name = $"Part {n}";
        using FileAccess f = FileAccess.Open($"{PartsDir}/part-{n}.json", FileAccess.ModeFlags.Write);
        f?.StoreString(_clip.ToBlueprint(name).ToJson());
        Toast($"Saved \"{name}\" ({_clip.Count} blocks). Open, Parts brings it back to paste.");
        Sfx.Play2D(this, SoundId.Reload, -6f);
    }

    // ---------- Box tool ----------

    private void SetBoxMode(BoxMode mode)
    {
        if (_carving) FinishCarve();
        if (_shaping) FinishShape();
        _boxMode = mode;
        _boxActive = false;
        if (_boxButton != null)
        {
            _boxButton.Text = mode is BoxMode.Off or BoxMode.Zone ? "BOX · B" : $"BOX: {mode.ToString().ToUpperInvariant()} · B";
            _boxButton.SetPressedNoSignal(mode is not (BoxMode.Off or BoxMode.Zone));
        }

        _zoneButton?.SetPressedNoSignal(mode == BoxMode.Zone);
        if (mode == BoxMode.Zone) StartGuests();
        else _zoneSel = null;
        UpdateZoneMarks();
        RefreshZonePanel();

        Toast(mode switch
        {
            BoxMode.Fill => "Box fill: drag out a box to fill it with the selected block. Mouse wheel while dragging makes it taller.",
            BoxMode.Hollow => "Hollow box: drag out a box to build just its walls, floor and roof (a hull in one go).",
            BoxMode.Clear => "Box clear: drag out a box to remove everything in it.",
            BoxMode.Copy => "Box copy: drag out a box round what you want to copy. Then click to paste it (R T G turn it, H flips it).",
            BoxMode.Carve => "Shape: drag a box in empty space to make a shape you keep changing (drag its handles, set its edges). Drag one round plating already there to carve it. Click a shape to change it.",
            BoxMode.Zone => "Zones: pick a kind in the panel, then drag a box on a deck. Click inside a zone to pick it; R turns it, Delete removes it. Z again to finish.",
            _ => "Box tool off.",
        });
        Sfx.Play2D(this, SoundId.Tick, -6f, 0.8f + 0.1f * (int)mode);
    }

    /// <summary>The cell under the cursor for a box corner: in front of the face for filling, the block itself for clearing.</summary>
    private bool BoxCorner(out Int3 corner)
    {
        corner = default;
        if (OverUi() || !PickCell(out Int3 hit, out Int3 n, out bool onBlock)) return false;
        corner = _boxMode is BoxMode.Clear or BoxMode.Copy or BoxMode.Carve && onBlock ? hit : hit + n;
        corner = new Int3(Math.Clamp(corner.X, -Reach, Reach), Math.Clamp(corner.Y, 0, MaxHeight), Math.Clamp(corner.Z, -Reach, Reach));
        return true;
    }

    private (Int3 lo, Int3 hi) BoxRange()
    {
        Int3 lo = Int3.Min(_boxStart, _boxEnd), hi = Int3.Max(_boxStart, _boxEnd);
        if (_boxLift > 0) hi = new Int3(hi.X, Math.Min(hi.Y + _boxLift, MaxHeight), hi.Z);
        else if (_boxLift < 0) lo = new Int3(lo.X, Math.Max(lo.Y + _boxLift, 0), lo.Z);
        return (lo, hi);
    }

    private void UpdateBoxPreview()
    {
        _boxPreview.Visible = _boxLabel.Visible = _boxActive;
        if (!_boxActive) return;
        (Int3 lo, Int3 hi) = BoxRange();
        Int3 dims = hi - lo + new Int3(1, 1, 1);
        Vector3 center = (lo.G() + hi.G()) * 0.5f * Conv.CS;
        _boxPreview.Position = center;
        _boxPreview.Scale = dims.G() * Conv.CS + Vector3.One * 0.02f;
        _boxLabel.Position = center + Vector3.Up * (dims.Y * Conv.CS * 0.5f + 0.6f);
        string what = _boxMode switch
        {
            BoxMode.Clear => "clear", BoxMode.Hollow => "hollow", BoxMode.Copy => "copy", BoxMode.Carve => "shape / carve",
            BoxMode.Zone => Zones.KindName(_zoneKind).ToLowerInvariant(), _ => "fill",
        };
        _boxLabel.Text = $"{what}  {dims.X} × {dims.Y} × {dims.Z}  ({dims.X * Conv.CS:0.#} × {dims.Y * Conv.CS:0.#} × {dims.Z * Conv.CS:0.#} m)";
        _boxLabel.Modulate = _boxMode == BoxMode.Clear ? new Color(1f, 0.6f, 0.55f) : new Color(0.8f, 1f, 0.85f);
    }

    private void ApplyBox()
    {
        (Int3 lo, Int3 hi) = BoxRange();
        if (_boxMode == BoxMode.Zone)
        {
            ApplyZoneBox(lo, hi);
            return;
        }

        Int3 dims = hi - lo + new Int3(1, 1, 1);
        long volume = (long)dims.X * dims.Y * dims.Z;
        if (volume > MaxBoxCells)
        {
            Toast($"That box is {volume:N0} cells; the most is {MaxBoxCells:N0}. Do it in parts.");
            Sfx.Play2D(this, SoundId.Error, -8f);
            return;
        }

        var changes = new List<Change>();
        bool Inside(Int3 c, Int3 a, Int3 b) => c.X >= a.X && c.Y >= a.Y && c.Z >= a.Z && c.X <= b.X && c.Y <= b.Y && c.Z <= b.Z;
        if (_boxMode == BoxMode.Carve)
        {
            if (lo == hi && _cells.TryGetValue(lo, out BlueprintBlock clicked) && clicked.Shape != 0 && _shapes.ContainsKey(clicked.Shape))
            {
                EditShape(clicked.Shape);
                return;
            }

            bool plating = false;
            for (int x = lo.X; x <= hi.X && !plating; x++)
            for (int y = lo.Y; y <= hi.Y && !plating; y++)
            for (int z = lo.Z; z <= hi.Z && !plating; z++)
                plating = _cells.TryGetValue(new Int3(x, y, z), out BlueprintBlock pb) && pb.Shape == 0 && Carver.CanCarve(DefOf(pb));
            if (plating) StartCarve(lo, hi);
            else StartNewShape(lo, hi);
            return;
        }

        if (_boxMode == BoxMode.Copy)
        {
            var picked = new HashSet<Int3>();
            foreach ((Int3 c, BlueprintBlock bb) in _cells)
                if (Inside(c, lo, hi)) picked.Add(bb.Cell);
            if (picked.Count == 0)
            {
                Toast("Nothing in that box to copy.");
                return;
            }

            SetBoxMode(BoxMode.Off);
            StartPaste(Clip.From(picked.Select(a => _blocks[a])));
            Toast($"Copied {picked.Count:N0} block(s). Click to paste · R T G turn · H flip · Esc or right click stops · \"Save part\" keeps it.");
            return;
        }

        if (_boxMode == BoxMode.Clear)
        {
            var boxes = new List<(Int3, Int3)> { (lo, hi) };
            if (_mirror) boxes.Add((new Int3(-hi.X, lo.Y, lo.Z), new Int3(-lo.X, hi.Y, hi.Z)));
            var anchors = new HashSet<Int3>();
            foreach ((Int3 a, Int3 b) in boxes)
            {
                if (volume < _cells.Count)
                {
                    for (int x = a.X; x <= b.X; x++)
                    for (int y = a.Y; y <= b.Y; y++)
                    for (int z = a.Z; z <= b.Z; z++)
                        if (_cells.TryGetValue(new Int3(x, y, z), out BlueprintBlock bb)) anchors.Add(bb.Cell);
                }
                else
                {
                    foreach ((Int3 c, BlueprintBlock bb) in _cells)
                        if (Inside(c, a, b)) anchors.Add(bb.Cell);
                }
            }

            foreach (Int3 a in anchors) RemoveOne(a, changes, false);
            if (changes.Count > 0) Sfx.Play2D(this, SoundId.Remove, -3f, 0.8f);
            Toast(changes.Count > 0 ? $"Removed {changes.Count:N0} block(s)." : "Nothing in that box.");
            Commit(changes);
            return;
        }

        // Step through the box a block's width at a time, so big blocks tile it too.
        Int3 offMin = default, offMax = default;
        bool first = true;
        foreach (Int3 c in Footprint.Cells(_selected, Int3.Zero, _orientation))
        {
            offMin = first ? c : Int3.Min(offMin, c);
            offMax = first ? c : Int3.Max(offMax, c);
            first = false;
        }

        Int3 ext = offMax - offMin + new Int3(1, 1, 1);
        BlockDef mdef = BlockCatalog.MirrorOf(_selected, _orientation, out int mo);
        for (int x = lo.X; x + ext.X - 1 <= hi.X; x += ext.X)
        for (int y = lo.Y; y + ext.Y - 1 <= hi.Y; y += ext.Y)
        for (int z = lo.Z; z + ext.Z - 1 <= hi.Z; z += ext.Z)
        {
            if (_boxMode == BoxMode.Hollow)
            {
                bool interior = x > lo.X && x + ext.X - 1 < hi.X && y > lo.Y && y + ext.Y - 1 < hi.Y && z > lo.Z && z + ext.Z - 1 < hi.Z;
                if (interior) continue;
            }

            Int3 anchor = new Int3(x, y, z) - offMin;
            PlaceOne(_selected, anchor, _orientation, changes, animate: false);
            if (_mirror) PlaceOne(mdef, MirrorAnchor(_selected, anchor, _orientation), mo, changes, animate: false);
        }

        if (changes.Count > 0) Sfx.Play2D(this, _selected.MassKg >= 200 ? SoundId.PlaceHeavy : SoundId.PlaceLight, -2f, 0.85f);
        _boxPlaced += changes.Count;
        Toast(changes.Count > 0 ? $"Placed {changes.Count:N0} block(s)." : "No room in that box.");
        Commit(changes);
    }

    // ---------- UI: layout ----------

    private void BuildUi()
    {
        Control root = Ui.Root(this);

        // The top rail, bowed like the top of a visor: undo, save, open and paint on the left, the design's name in the
        // middle, the overlay, help and the drive buttons on the right.
        var top = new CurvedRail { Bow = 22f, Band = 52f };
        root.AddChild(top);
        top.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        top.GrowHorizontal = Control.GrowDirection.Both;
        top.OffsetTop = 6;
        top.AddChild(Ui.Button("Undo", () => Undo(false), "Undo (Ctrl+Z)", "GhostButton"));
        top.AddChild(Ui.Button("Redo", () => Undo(true), "Redo (Ctrl+Y)", "GhostButton"));
        top.AddChild(Ui.Button("Save", Save, "Save to your blueprints folder (Ctrl+S)"));
        _loadButton = new MenuButton
        {
            Text = "Open", TooltipText = "A new design, an example, one of your saved designs or parts, or the blueprints folder",
            ThemeTypeVariation = "Button", FocusMode = Control.FocusModeEnum.None,
        };
        _loadButton.AboutToPopup += FillLoadMenu;
        _loadButton.GetPopup().IdPressed += id =>
        {
            if (id >= 0 && id < _loadActions.Count) _loadActions[(int)id]();
        };
        top.AddChild(_loadButton);
        _paintPicker = new OptionButton
        {
            FocusMode = Control.FocusModeEnum.None, TooltipText = "Paint job. Ships always get red below the waterline and grey decks.",
            FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(170, 0),
        };
        _paintPicker.AddItem("Paint: default");
        foreach (Livery l in Liveries.All) _paintPicker.AddItem("Paint: " + l.Name);
        for (int i = 0; i < Liveries.All.Count; i++) _paintPicker.SetItemTooltip(i + 1, Liveries.All[i].Description);
        _paintPicker.SetItemTooltip(0, "Factory colors, or naval grey for ships.");
        _paintPicker.ItemSelected += i =>
        {
            SetPaint(i == 0 ? null : Liveries.All[(int)i - 1].Id);
            Sfx.Play2D(this, SoundId.Tick, -8f);
        };
        top.AddChild(_paintPicker);

        HBoxContainer nameBox = Ui.Row(8);
        Label title = Ui.Title("BUILDER");
        title.AddThemeColorOverride("font_color", Ui.Accent);
        title.AddThemeFontSizeOverride("font_size", 17);
        nameBox.AddChild(title);
        _nameEdit = new LineEdit { Text = _name, CustomMinimumSize = new Vector2(240, 0), PlaceholderText = "Name your design" };
        _nameEdit.TextChanged += t => _name = string.IsNullOrWhiteSpace(t) ? "Untitled" : t.Trim();
        _nameEdit.TextSubmitted += _ => _nameEdit.ReleaseFocus();
        nameBox.AddChild(_nameEdit);
        nameBox.AddChild(BuildModeSwitch());
        top.AddChild(nameBox);

        _overlayPicker = new OptionButton
        {
            FocusMode = Control.FocusModeEnum.None, TooltipText = "How the instruments are drawn when you drive it. Each cockpit comes with a style; pick another here.",
            FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(180, 0),
        };
        foreach (OverlayStyle o in Overlays.Choices)
        {
            bool built = o == OverlayStyle.Auto || Overlays.IsBuilt(o);
            _overlayPicker.AddItem("Overlay: " + Overlays.Name(o) + (built ? "" : " (soon)"));
            int i = _overlayPicker.ItemCount - 1;
            _overlayPicker.SetItemTooltip(i, Overlays.Describe(o));
            _overlayPicker.SetItemDisabled(i, !built);
        }

        _overlayPicker.ItemSelected += i =>
        {
            SetOverlay(Overlays.Id(Overlays.Choices[(int)i]));
            Sfx.Play2D(this, SoundId.Tick, -8f);
        };
        top.AddChild(_overlayPicker);
        top.AddChild(Ui.Button("Help", () => _help.Visible = !_help.Visible, "Controls and how designs work (F1)", "GhostButton"));
        top.AddChild(Ui.Button("TEST DRIVE", () => RequestTestDrive(), "Drive this design on the test range (Tab)", "PrimaryButton"));
        top.AddChild(Ui.Button("WORLD", () => RequestTestDrive(true), "Take this design out into the campaign world: islands with mountains, fjords, canyons and a volcano", "PrimaryButton"));

        // Parts on the left, on a glass panel leaning in toward you.
        var leftTilt = new TiltedPanel { Hinge = Hinge.Left, Angle = 18f, Name = "PartsPanel" };
        root.AddChild(leftTilt);
        leftTilt.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        leftTilt.OffsetLeft = 12;
        leftTilt.OffsetRight = 12 + 300;
        leftTilt.OffsetTop = 96;
        leftTilt.OffsetBottom = -12;
        var left = new PanelContainer();
        leftTilt.Content.AddChild(left);
        left.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        VBoxContainer lcol = Ui.Column(10);
        left.AddChild(lcol);
        _partsColumn = lcol;
        lcol.AddChild(Ui.Section("Parts"));
        _categoryFlow = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _categoryFlow.AddThemeConstantOverride("h_separation", 5);
        _categoryFlow.AddThemeConstantOverride("v_separation", 5);
        lcol.AddChild(_categoryFlow);
        // The tiles and the part card scroll (the wheel, or drag the bar), under the categories that stay put.
        var partsScroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        lcol.AddChild(partsScroll);
        VBoxContainer partsCol = Ui.Column(10);
        partsCol.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        partsScroll.AddChild(partsCol);
        _tileGrid = new GridContainer { Columns = 3, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tileGrid.AddThemeConstantOverride("h_separation", 6);
        _tileGrid.AddThemeConstantOverride("v_separation", 6);
        partsCol.AddChild(_tileGrid);
        partsCol.AddChild(new HSeparator());
        _partCard = Ui.Column(8);
        partsCol.AddChild(_partCard);

        // The design's numbers on the right, leaning in the other way.
        var rightTilt = new TiltedPanel { Hinge = Hinge.Right, Angle = 18f, Name = "DesignPanel" };
        root.AddChild(rightTilt);
        rightTilt.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        rightTilt.OffsetLeft = -352;
        rightTilt.OffsetRight = -12;
        rightTilt.OffsetTop = 96;
        rightTilt.OffsetBottom = -12;
        rightTilt.GrowHorizontal = Control.GrowDirection.Begin;
        var right = new PanelContainer();
        rightTilt.Content.AddChild(right);
        right.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        right.AddChild(scroll);
        _designScroll = scroll;
        _dash = Ui.Column(10);
        _dash.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _dash.CustomMinimumSize = new Vector2(310, 0);
        scroll.AddChild(_dash);

        // The tools on a curved rail along the bottom: the mouse buttons as reminders, the rest as buttons.
        var tools = new CurvedRail { Bottom = true, Bow = 18f, Band = 46f };
        root.AddChild(tools);
        _toolsRail = tools;
        tools.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        tools.GrowHorizontal = Control.GrowDirection.Both;
        tools.GrowVertical = Control.GrowDirection.Begin;
        tools.OffsetBottom = -4;
        foreach ((string key, string what) in new[] { ("LMB", "place"), ("RMB", "remove"), ("MMB", "pick") })
        {
            HBoxContainer pair = Ui.Row(5);
            pair.AddChild(Ui.Chip(null, key, Ui.Accent));
            pair.AddChild(Ui.Small(what));
            tools.AddChild(pair);
        }

        _boxButton = Ui.Button("BOX · B", () => SetBoxMode((BoxMode)(((int)_boxMode + 1) % 6)),
            "Box tool (B): drag out a box to fill it, build a hollow shell, clear it, copy it or carve it", "Pill");
        _boxButton.ToggleMode = true;
        tools.AddChild(_boxButton);
        tools.AddChild(Ui.Button("COPY · CTRL C", () => SetBoxMode(BoxMode.Copy), "Copy (Ctrl+C): drag out a box round part of the design, then click to paste it", "Pill"));
        tools.AddChild(Ui.Button("SHAPE · K", () => SetBoxMode(_boxMode == BoxMode.Carve ? BoxMode.Off : BoxMode.Carve),
            "Shape (K): drag a box in empty space to make a shape you keep changing (a body, a nose, a strake); round a box of plating already there to carve it; click a shape to change it", "Pill"));
        _zoneButton = Ui.Button("ZONES · Z", () => SetBoxMode(_boxMode == BoxMode.Zone ? BoxMode.Off : BoxMode.Zone),
            "Zones (Z): drag a box on a deck to set it aside for other vehicles: a runway, parking, a hangar, a lift, a helipad or a vehicle park", "Pill");
        _zoneButton.ToggleMode = true;
        tools.AddChild(_zoneButton);
        _mirrorButton = Ui.Button("MIRROR · M", () => SetMirror(!_mirror), "Build both sides at once (M)", "Pill");
        _mirrorButton.ToggleMode = true;
        tools.AddChild(_mirrorButton);
        _armorButton = Ui.Button("ARMOR · O", () => SetArmorView(!_batch.ArmorView), "Armor view (O): color every block by how thick its armor is", "Pill");
        _armorButton.ToggleMode = true;
        tools.AddChild(_armorButton);
        _flightButton = Ui.Button("FLIGHT · L", () => SetFlightView(!_batch.DragView),
            "Flight view (L): faces colored by their drag; weight, lift, thrust and wheels marked; what they mean in the panel", "Pill");
        _flightButton.ToggleMode = true;
        tools.AddChild(_flightButton);
        tools.AddChild(Ui.Button("SHAPE · V", () => CycleShape(1), "Next shape for armor and glazing (V, Shift+V goes back)", "Pill"));
        tools.AddChild(Ui.Button("TURN · R T G", () => Rotate(Orientations.RotateAroundY(_orientation, 1)), "Turn the part (R round the up axis, T the side, G the front)", "Pill"));
        tools.AddChild(Ui.Button("FOCUS · F", FocusCamera, "Bring the camera back to the design (F)", "Pill"));
        SetMirror(_mirror);
        BuildControlsUi(root, left, right);

        _carvePanel = BuildCarvePanel();
        root.AddChild(_carvePanel);
        _carvePanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _carvePanel.GrowHorizontal = Control.GrowDirection.Both;
        _carvePanel.GrowVertical = Control.GrowDirection.Begin;
        _carvePanel.OffsetBottom = -100;

        _zonePanel = BuildZonePanel();
        root.AddChild(_zonePanel);
        _zonePanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _zonePanel.GrowHorizontal = Control.GrowDirection.Both;
        _zonePanel.GrowVertical = Control.GrowDirection.Begin;
        _zonePanel.OffsetBottom = -100;

        _shapePanel = BuildShapePanel();
        root.AddChild(_shapePanel);
        _shapePanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _shapePanel.GrowHorizontal = Control.GrowDirection.Both;
        _shapePanel.GrowVertical = Control.GrowDirection.Begin;
        _shapePanel.OffsetBottom = -100;

        _armorLegend = BuildArmorLegend();
        root.AddChild(_armorLegend);
        _armorLegend.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _armorLegend.GrowHorizontal = Control.GrowDirection.Both;
        _armorLegend.GrowVertical = Control.GrowDirection.Begin;
        _armorLegend.OffsetBottom = -96;

        _flightLegend = BuildFlightLegend();
        root.AddChild(_flightLegend);
        _flightLegend.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _flightLegend.GrowHorizontal = Control.GrowDirection.Both;
        _flightLegend.GrowVertical = Control.GrowDirection.Begin;
        _flightLegend.OffsetBottom = -96;

        _toast = Ui.Card("Toast");
        _toast.Visible = false;
        _toast.MouseFilter = Control.MouseFilterEnum.Ignore;
        root.AddChild(_toast);
        _toast.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        _toast.GrowHorizontal = Control.GrowDirection.Both;
        _toast.OffsetTop = 104;
        _toastLabel = Ui.Label("", 16);
        _toast.AddChild(_toastLabel);

        _help = new PanelContainer { Visible = false };
        root.AddChild(_help);
        _help.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        _help.GrowHorizontal = Control.GrowDirection.Both;
        _help.GrowVertical = Control.GrowDirection.Both;
        VBoxContainer helpCol = Ui.Column(10);
        _help.AddChild(helpCol);
        helpCol.AddChild(Ui.Title("HOW TO BUILD"));
        RichTextLabel helpText = Ui.Rich();
        helpText.CustomMinimumSize = new Vector2(600, 0);
        helpText.Text = HelpText;
        helpCol.AddChild(helpText);
        HBoxContainer helpButtons = Ui.Row(8);
        helpCol.AddChild(helpButtons);
        helpButtons.AddChild(Ui.Button("Got it", () => _help.Visible = false, null, "PrimaryButton"));
        helpButtons.AddChild(Ui.Button("Boot camp", () =>
        {
            _help.Visible = false;
            _tutorial.ShowCourses();
        }, "Courses for land, sea, air and structures: fit the parts that make a design work, then try it on the range"));

        // Tutorials: the boot camp card, first-time tips and the welcome, under the top rail.
        _tutorial = new TutorialOverlay(104f, false) { StartCamp = StartBootCamp, PickPart = PickForStep };
        root.AddChild(_tutorial);
        _tutorial.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    private const string HelpText =
        "[b][color=#7fe3ff]Building[/color][/b]\n" +
        "[table=2]" +
        "[cell]Left click  [/cell][cell]place a block (hold and drag to paint a row)[/cell]" +
        "[cell]Right click[/cell][cell]remove a block[/cell]" +
        "[cell]Middle click[/cell][cell]copy the block under the cursor[/cell]" +
        "[cell]R / T / G[/cell][cell]rotate around the up / side / front axis (Shift turns the other way)[/cell]" +
        "[cell]O[/cell][cell]armor view: every block colored by its armor thickness, to find weak spots[/cell]" +
        "[cell]L[/cell][cell]flight view: faces colored by their drag; weight, lift, thrust and wheels marked, and what they mean[/cell]" +
        "[cell]Ctrl+C / Ctrl+V[/cell][cell]copy: drag out a box round part of the design; paste: click to place it. While pasting, R T G turn it, H flips it, Esc or right click stops. Save part keeps it for later.[/cell]" +
        "[cell]V[/cell][cell]next shape, for armor and glazing: slope, shallow slope (two blocks), outer and inner corners, rounded edge, half block, plate, octagon (Shift goes back)[/cell]" +
        "[cell]M[/cell][cell]mirror mode: build both sides at once[/cell]" +
        "[cell]B[/cell][cell]box tool: drag out a box to fill it, build a hollow shell (a hull in one go), or clear it. Mouse wheel while dragging makes it taller[/cell]" +
        "[cell]K[/cell][cell]shape: drag a box in empty space and it becomes a shape you keep changing: drag the handles on its faces to stretch it, and set its edges (round or bevel, how far down and in, a front/back stretch), hollow, a flat row for wings, both sides. Click a shape to change it again; Bake makes it plain blocks. A box round plating already there carves it instead. Enter keeps it, Esc puts it back[/cell]" +
        "[cell]Z[/cell][cell]zones: pick a kind (runway, parking, hangar, lift, helipad, vehicle park) and drag a box on a deck to set it aside for other vehicles. Click inside a zone to pick it; R turns it, Delete removes it. The panel says what fits and why not. Catapult tracks and arrester wires (Sea) go in a runway's floor[/cell]" +
        "[cell]1-9,  [ ][/cell][cell]pick a block / switch category[/cell]" +
        "[cell]Ctrl+Z / Ctrl+Y[/cell][cell]undo / redo[/cell]" +
        "[/table]\n" +
        "[b][color=#7fe3ff]Camera[/color][/b]\n" +
        "[table=2]" +
        "[cell]Right drag[/cell][cell]orbit[/cell]" +
        "[cell]Middle drag[/cell][cell]pan[/cell]" +
        "[cell]W A S D, Q / E[/cell][cell]move around, down / up[/cell]" +
        "[cell]Mouse wheel[/cell][cell]zoom[/cell]" +
        "[cell]F[/cell][cell]focus on the design[/cell]" +
        "[/table]\n" +
        "[b][color=#7fe3ff]How designs work[/color][/b]\n" +
        "The front of the vehicle faces the FRONT arrow. Every vehicle needs a driver seat, an engine, a fuel tank, " +
        "and wheels or tracks on the bottom row.\n" +
        "A gun is a breech with barrel segments in a line in front of it (the yellow arrow). Loaders and propellant must touch " +
        "the breech. Ammo racks must touch it too, or connect through ammo feeds, other racks or a turret ring.\n" +
        "Everything you build on top of a turret ring, connected to the block on top of it, turns as a turret.\n" +
        "The pink dot is the center of mass. Red blocks aren't attached and will fall off.\n" +
        "Big blocks (sizes in brackets, like Belt Armor 4×4×2 or the 406 mm Breech 3×3×3) fill several cells and share one health pool. " +
        "They're what make machines of scale buildable: the build area is 320 m across.";

    private void SetMirror(bool on)
    {
        _mirror = on;
        if (_mirrorButton == null) return;
        _mirrorButton.SetPressedNoSignal(on);
        _mirrorButton.Text = on ? "MIRROR ON · M" : "MIRROR · M";
    }

    private void SetCategory(int i)
    {
        _category = i;
        Sfx.Play2D(this, SoundId.Tick, -9f, 1.1f);
        RefreshPalette();
    }

    private void Select(BlockDef def)
    {
        if (def != _selected) Sfx.Play2D(this, SoundId.Tick, -8f);
        _selected = def;
        _category = Array.IndexOf(BlockCatalog.Categories, def.Category);
        RefreshPalette();
    }

    private void RefreshPalette()
    {
        foreach (Node n in _categoryFlow.GetChildren()) n.QueueFree();
        foreach (Node n in _tileGrid.GetChildren()) n.QueueFree();

        var catGroup = new ButtonGroup();
        for (int i = 0; i < BlockCatalog.Categories.Length; i++)
        {
            int idx = i;
            Button b = Ui.Button(BlockCatalog.Categories[i].ToUpperInvariant(), () => SetCategory(idx), "[ and ] switch category", "Pill");
            b.ToggleMode = true;
            b.ButtonGroup = catGroup;
            b.SetPressedNoSignal(i == _category);
            _categoryFlow.AddChild(b);
        }

        var group = new ButtonGroup();
        List<BlockDef> defs = BlockCatalog.InCategory(BlockCatalog.Categories[_category]);
        for (int i = 0; i < defs.Count; i++)
        {
            BlockDef d = defs[i];
            var tile = new Button
            {
                ToggleMode = true, ButtonGroup = group, ThemeTypeVariation = "Tile", FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(84, 106), TooltipText = d.Description,
            };
            bool chosen = d == _selected || (d.BaseId != null && d.BaseId == _selected.BaseId);
            tile.SetPressedNoSignal(chosen);
            tile.Pressed += () => Select(d);

            var icon = new TextureRect
            {
                Texture = PartIcons.Get(d), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            tile.AddChild(icon);
            icon.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            icon.OffsetLeft = 6;
            icon.OffsetRight = -6;
            icon.OffsetTop = 4;
            icon.OffsetBottom = -32;

            Label name = Ui.Label(d.Name, 12, chosen ? Ui.AccentBright : Ui.Text);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.VerticalAlignment = VerticalAlignment.Center;
            name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            tile.AddChild(name);
            name.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
            name.OffsetTop = -34;
            name.OffsetBottom = -3;
            name.OffsetLeft = 3;
            name.OffsetRight = -3;

            if (i < 9)
            {
                Label num = Ui.Caption((i + 1).ToString());
                tile.AddChild(num);
                num.Position = new Vector2(7, 4);
            }

            _tileGrid.AddChild(tile);
        }

        BuildPartCard(_selected);
    }

    private void BuildPartCard(BlockDef d)
    {
        foreach (Node n in _partCard.GetChildren()) n.QueueFree();
        HBoxContainer head = Ui.Row(8);
        head.AddChild(Ui.Heading(d.Name, Ui.AccentBright));
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Caption(d.Category));
        _partCard.AddChild(head);
        _partCard.AddChild(Ui.Wrapped(d.Description, 14, Ui.Dim));

        // A cockpit brings an overlay style: show which, and let the design pick another.
        if (IsCockpit(d))
        {
            OverlayStyle brings = Overlays.CockpitDefault(new[] { d.Id }), pickNow = Overlays.FromId(_overlay);
            _partCard.AddChild(Ui.Caption($"Overlay: comes with {Overlays.Name(brings)}" + (Overlays.IsBuilt(brings) ? "" : " (shows as the Ring for now)")));
            var styleRow = new HFlowContainer();
            styleRow.AddThemeConstantOverride("h_separation", 4);
            styleRow.AddThemeConstantOverride("v_separation", 4);
            foreach (OverlayStyle o in Overlays.Choices)
            {
                OverlayStyle style = o;
                bool built = o == OverlayStyle.Auto || Overlays.IsBuilt(o);
                var b = new Button
                {
                    Text = o == OverlayStyle.Auto ? "From cockpit" : Overlays.Name(o), ToggleMode = true, Disabled = !built,
                    FocusMode = Control.FocusModeEnum.None, TooltipText = Overlays.Describe(o),
                };
                b.SetPressedNoSignal(o == pickNow);
                b.Pressed += () => SetOverlay(Overlays.Id(style));
                styleRow.AddChild(b);
            }

            _partCard.AddChild(styleRow);
        }

        // The shapes this block comes in, to pick from directly (V steps through them).
        List<BlockDef> shapes = BlockCatalog.VariantsOf(d);
        if (shapes.Count > 1)
        {
            var shapeRow = new HFlowContainer();
            shapeRow.AddThemeConstantOverride("h_separation", 4);
            shapeRow.AddThemeConstantOverride("v_separation", 4);
            foreach (BlockDef v in shapes)
            {
                BlockDef pick = v;
                var b = new Button
                {
                    ToggleMode = true, ThemeTypeVariation = "Tile", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(44, 44),
                    TooltipText = Shapes.NameOf(v.Shape) + "  (V)",
                };
                b.SetPressedNoSignal(v == d);
                b.Pressed += () => Select(pick);
                var ic = new TextureRect
                {
                    Texture = PartIcons.Get(v), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                b.AddChild(ic);
                ic.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                shapeRow.AddChild(b);
            }

            _partCard.AddChild(Ui.Caption("Shape: " + Shapes.NameOf(d.Shape)));
            _partCard.AddChild(shapeRow);
        }

        var chips = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("h_separation", 5);
        chips.AddThemeConstantOverride("v_separation", 5);
        chips.AddChild(Ui.Chip("Mass", $"{d.MassKg:0} kg"));
        chips.AddChild(Ui.Chip("HP", $"{d.Hp:0}"));
        chips.AddChild(Ui.Chip("Armor", $"{d.ArmorMm:0} mm"));
        if (d.PowerKw > 0) chips.AddChild(Ui.Chip("Power", $"{d.PowerKw:0} kW", Ui.Accent));
        if (d.FuelL > 0) chips.AddChild(Ui.Chip("Fuel", $"{d.FuelL:0} L"));
        if (d.Breech != null)
        {
            chips.AddChild(Ui.Chip("Caliber", $"{d.Breech.CaliberMm:0} mm", Ui.Accent));
            chips.AddChild(Ui.Chip("Reload", $"{d.Breech.ReloadS:0.0} s"));
            chips.AddChild(Ui.Chip("Base pen", $"{d.Breech.BasePenMm:0} mm"));
        }

        if (d.AmmoUnits > 0) chips.AddChild(Ui.Chip("Holds", $"{d.AmmoUnits} units"));
        if (d.HeVulnerability > 1) chips.AddChild(Ui.Chip("Weak to", "HE", Ui.Warn));
        if (d.DeathExplosionDamage > 0 || d.Kind == BlockKind.AmmoRack) chips.AddChild(Ui.Chip(null, "Explodes", Ui.Bad));
        _partCard.AddChild(chips);
        if (d.AmmoUnits > 0) _partCard.AddChild(Ui.Small("One 37 mm shell takes 1 unit, 76 mm takes 4, 120 mm takes 8."));
    }

    // ---------- UI: dashboard ----------

    private static Control StatTile(string caption, string value, string unit, Color color)
    {
        PanelContainer card = Ui.Card();
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        VBoxContainer col = Ui.Column(0);
        card.AddChild(col);
        col.AddChild(Ui.Caption(caption));
        HBoxContainer row = Ui.Row(4);
        row.AddChild(Ui.Value(value, color));
        Label u = Ui.Small(unit);
        u.SizeFlagsVertical = Control.SizeFlags.ShrinkEnd;
        row.AddChild(u);
        col.AddChild(row);
        return card;
    }

    private static Control ArmorRow(string side, ArmorProfile p)
    {
        HBoxContainer row = Ui.Row(8);
        Label name = Ui.Small(side);
        name.CustomMinimumSize = new Vector2(48, 0);
        row.AddChild(name);
        var bar = new StatBar();
        if (p.Samples > 0) bar.Set(p.AvgMm, 200f, Ui.Grade(p.AvgMm, 40, 90), p.MinMm);
        row.AddChild(bar);
        Label v = Ui.Label(p.Samples > 0 ? $"{p.AvgMm:0} mm" : "-", 14);
        v.AddThemeFontOverride("font", Ui.BodyBoldFont);
        v.CustomMinimumSize = new Vector2(62, 0);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(v);
        return row;
    }

    private static HFlowContainer ChipFlow()
    {
        var f = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        f.AddThemeConstantOverride("h_separation", 5);
        f.AddThemeConstantOverride("v_separation", 5);
        return f;
    }

    /// <summary>What kind of aircraft it is, how it lifts, and which way each control surface steers it.</summary>
    private void AirSection(VehicleAnalysis a)
    {
        AirStats s = a.Air;
        _dash.AddChild(Ui.Section(VehicleAnalysis.ModeName(a.Mode)));
        HFlowContainer chips = ChipFlow();
        float weightT = a.MassKg / 1000f;
        switch (a.Mode)
        {
            case MobilityMode.Plane:
                _dash.AddChild(Ui.Small("Wing panels lift with speed. Control surfaces steer it: at the wingtips they roll, on the tailplane they pitch, upright on the fin they turn."));
                chips.AddChild(Ui.Chip("Wing", $"{s.WingAreaM2:0} m²"));
                chips.AddChild(Ui.Chip("Push", $"{s.StaticThrustN / 1000f:0.0} kN"));
                chips.AddChild(Ui.Chip("Roll", s.HasRoll ? "yes" : "no", s.HasRoll ? Ui.Good : Ui.Bad));
                chips.AddChild(Ui.Chip("Pitch", s.HasPitch ? "yes" : "no", s.HasPitch ? Ui.Good : Ui.Bad));
                chips.AddChild(Ui.Chip("Turn", s.HasYaw ? "yes" : "no", s.HasYaw ? Ui.Good : Ui.Warn));
                chips.AddChild(Ui.Chip("Balance", s.StaticMarginM >= 0 ? "stable" : "nose-up", s.StaticMarginM >= 0 ? Ui.Good : Ui.Warn));
                // Slopes and rounded blocks at the nose and tail let the air slide past: less drag, more speed.
                chips.AddChild(Ui.Chip("Streamlined", $"{s.Streamlining * 100f:0}%", s.Streamlining >= 0.15f ? Ui.Good : s.Streamlining >= 0.05f ? Ui.Text : Ui.Warn));
                // Swivelling nozzles steer with the engines' exhaust.
                if (s.VectorPitchNm > 0) chips.AddChild(Ui.Chip("Thrust vectoring", s.VectorYaw ? "pitch & yaw" : "pitch", Ui.Accent));
                break;
            case MobilityMode.Airship:
                _dash.AddChild(Ui.Small("Gas cells hold it up; it vents or tops up gas to hold the height you order."));
                chips.AddChild(Ui.Chip("Gas lift", $"{s.GasLiftKg / 1000f:0.0} t", s.CanFly ? Ui.Good : Ui.Bad));
                chips.AddChild(Ui.Chip("Weight", $"{weightT:0.0} t"));
                chips.AddChild(Ui.Chip("Push", $"{s.StaticThrustN / 1000f:0.0} kN"));
                break;
            default:
                _dash.AddChild(Ui.Small("Rotors and lift fans hold it up; it tilts to move and stops when you let go."));
                chips.AddChild(Ui.Chip("Can lift", $"{s.HoverThrustN / GunMath.Gravity / 1000f:0.0} t", s.CanFly ? Ui.Good : Ui.Bad));
                chips.AddChild(Ui.Chip("Weight", $"{weightT:0.0} t"));
                chips.AddChild(Ui.Chip("Spare lift", $"{(s.HoverThrustN / GunMath.Gravity / Mathf.Max(a.MassKg, 1f) - 1f) * 100f:0}%",
                    s.HoverThrustN > a.MassKg * GunMath.Gravity * 1.2f ? Ui.Good : Ui.Warn));
                break;
        }

        if (s.Bombs > 0) chips.AddChild(Ui.Chip("Bombs", $"{s.Bombs}", Ui.Accent));
        // Stealth skin and weapons carried inside: spotted only from this share of the usual range.
        if (a.Signature < 0.99f) chips.AddChild(Ui.Chip("Seen from", $"{a.Signature * 100f:0}% of the range", a.Signature < 0.6f ? Ui.Good : Ui.Text));
        if (a.Seats.Any(x => x.Remote)) chips.AddChild(Ui.Chip("Flown", "by remote", Ui.Info));
        _dash.AddChild(chips);
    }

    /// <summary>Each jet built from parts: its push, what the afterburner adds, fuel, and how it holds up with speed.</summary>
    private void JetSection(VehicleAnalysis a)
    {
        _dash.AddChild(Ui.Section("Jets"));
        foreach (var same in a.BuiltJets.GroupBy(j => (j.Runs, j.Stats.Compressors, j.Stats.Turbines, j.Stats.Afterburners, j.Stats.Fan,
                     j.Stats.RampIntake, j.Stats.VariableNozzle, j.Problem)))
        {
            BuiltJet j = same.First();
            JetStats s = j.Stats;
            int n = same.Count();
            PanelContainer card = Ui.Card();
            VBoxContainer col = Ui.Column(6);
            card.AddChild(col);
            HBoxContainer top = Ui.Row(8);
            string kind = s.Fan ? "Turbofan" : "Turbojet";
            string parts = $"{s.Compressors} compressor{(s.Compressors == 1 ? "" : "s")}, {s.Turbines} turbine{(s.Turbines == 1 ? "" : "s")}" +
                           (s.Afterburners > 0 ? $", {s.Afterburners} afterburner" + (s.Afterburners > 1 ? "s" : "") : "");
            top.AddChild(Ui.Heading(n > 1 ? $"{kind} × {n}" : kind));
            top.AddChild(Ui.Spacer());
            top.AddChild(Ui.Caption(j.Runs ? parts : "Not ready", j.Runs ? Ui.Info : Ui.Bad));
            col.AddChild(top);
            if (j.Runs)
            {
                HFlowContainer chips = ChipFlow();
                chips.AddChild(Ui.Chip("Push", $"{s.DryThrustN / 1000f:0.0} kN", Ui.Accent));
                if (s.HasAfterburner) chips.AddChild(Ui.Chip("Afterburner", $"{s.Thrust(1, 0, true) / 1000f:0.0} kN"));
                chips.AddChild(Ui.Chip("Fuel", $"{s.FuelLps:0.00} L/s" + (s.HasAfterburner ? $" ({s.FuelPerSecond(1, true):0.0} burning)" : "")));
                chips.AddChild(Ui.Chip("At 1,000 km/h", $"{s.SpeedFactor(278f) * 100f:0}%", s.SpeedFactor(278f) >= 1f ? Ui.Good : Ui.Warn));
                chips.AddChild(Ui.Chip("At 2,000 km/h", $"{s.SpeedFactor(556f) * 100f:0}%", s.SpeedFactor(556f) >= 1f ? Ui.Good : Ui.Warn));
                chips.AddChild(Ui.Chip("Weight", $"{s.MassKg:0} kg · {s.DryThrustN / GunMath.Gravity / s.MassKg:0.0}× its weight"));
                col.AddChild(chips);
            }

            if (j.Problem != null) col.AddChild(Ui.Wrapped(j.Problem, 14, j.Runs ? Ui.Warn : Ui.Bad));
            _dash.AddChild(card);
        }
    }

    private void MissileSection(VehicleAnalysis a)
    {
        _dash.AddChild(Ui.Section("Missiles"));
        // Missiles built the same share a card.
        bool Box(MissileInfo x) => x.IsVls && a.Defs[x.Rail].LaunchTiltDeg > 0;
        foreach (var same in a.Missiles.GroupBy(x => (x.Valid, Parts: x.Parts.Count, x.Vls, Box: Box(x), x.Stats.Seeker, x.Stats.BurnoutSpeed, x.Stats.Damage, x.Problem)))
        {
            MissileInfo m = same.First();
            int n = same.Count();
            PanelContainer card = Ui.Card();
            VBoxContainer col = Ui.Column(6);
            card.AddChild(col);
            HBoxContainer top = Ui.Row(8);
            string kind = !m.Valid ? "Not ready" : m.Stats.Seeker switch
            {
                SeekerKind.Optical => "Optical: flies to your crosshair",
                SeekerKind.TopAttack => "Top attack: dives onto your crosshair from above",
                SeekerKind.Radar => "Radar: chases aircraft",
                SeekerKind.Navigation => "Cruise: flies itself to your crosshair",
                _ => "Unguided rocket",
            };
            // Launch cells and box launchers hold ready-made missiles; the rest are built from parts.
            string name = Box(m) ? $"Box launcher: {a.Defs[m.Rail].AmmoUnits} air-defence missiles"
                : m.IsVls ? (m.Vls == VlsLoad.Sam ? "Launch cell: air-defence missile" : "Launch cell: strike missile")
                : $"{m.Parts.Count}-part missile";
            top.AddChild(Ui.Heading(n > 1 ? $"{name} × {n}" : name));
            top.AddChild(Ui.Spacer());
            top.AddChild(Ui.Caption(kind, m.Valid ? Ui.Info : Ui.Bad));
            col.AddChild(top);
            if (m.Valid)
            {
                HFlowContainer chips = ChipFlow();
                chips.AddChild(Ui.Chip("Speed", $"{m.Stats.BurnoutSpeed * 3.6f:0} km/h", Ui.Accent));
                chips.AddChild(Ui.Chip("Reach", $"{m.Stats.RangeM:0} m"));
                chips.AddChild(Ui.Chip("Blast", $"{m.Stats.Damage:0} · {m.Stats.RadiusM:0.0} m"));
                chips.AddChild(Ui.Chip("Turns", m.Stats.MaxTurnAccel > 0 ? $"{m.Stats.MaxTurnAccel / GunMath.Gravity:0} g" : "no", m.Stats.MaxTurnAccel > 0 ? Ui.Text : Ui.Dim));
                col.AddChild(chips);
            }
            else if (m.Problem != null)
            {
                col.AddChild(Ui.Wrapped(m.Problem, 14, Ui.Bad));
            }

            _dash.AddChild(card);
        }
    }

    /// <summary>How the hull floats, how much flooding it can take, and (submarines) whether it can dive and come back up.</summary>
    private void HullSection(VehicleAnalysis a)
    {
        HydroStats w = a.Water;
        _dash.AddChild(Ui.Section(a.Mode == MobilityMode.Submarine ? "Hull and ballast" : "Hull"));
        _dash.AddChild(Ui.Small("Ships float on the sealed air inside their hulls. The blue plane is the waterline."));
        HFlowContainer chips = ChipFlow();
        chips.AddChild(Ui.Chip("Keeps afloat", $"{w.DisplacementT:0} t", w.Floats ? Ui.Text : Ui.Bad));
        chips.AddChild(Ui.Chip("Draft", w.Floats ? $"{w.DraftM:0.0} m" : "-"));
        var real = a.Compartments.Where(c => !c.IsBallast && c.Cells.Count > 8).ToList();
        chips.AddChild(Ui.Chip("Compartments", $"{real.Count}", real.Count > 1 ? Ui.Text : Ui.Warn));
        chips.AddChild(Ui.Chip("Pumps", $"{a.Pumps}", a.Pumps > 0 ? Ui.Text : Ui.Dim));
        if (a.Mode == MobilityMode.Submarine)
        {
            chips.AddChild(Ui.Chip("Ballast", $"{w.BallastT:0.0} t", Ui.Info));
            chips.AddChild(Ui.Chip("Dives", w.CanDive ? "yes" : "no", w.CanDive ? Ui.Good : Ui.Bad));
            chips.AddChild(Ui.Chip("Surfaces", w.CanSurface ? "yes" : "no", w.CanSurface ? Ui.Good : Ui.Bad));
        }

        if (a.TorpedoTubes.Count > 0)
            chips.AddChild(Ui.Chip("Torpedoes", $"{a.TorpedoTubes.Sum(t => t.Rounds)} in {a.TorpedoTubes.Count} tube{(a.TorpedoTubes.Count == 1 ? "" : "s")}", Ui.Accent));
        _dash.AddChild(chips);

        // Damage control: does she stay up with any one compartment flooded?
        if (!w.Floats || real.Count == 0) return;
        var cells = a.Defs.Where(kv => !a.Disconnected.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        int survives = 0;
        foreach (Compartment c in real)
        {
            c.Water = c.CapacityM3;
            if (Hydro.Analyze(cells, a.Compartments, a.MassKg).Floats) survives++;
            c.Water = 0;
        }

        string text = survives == real.Count
            ? "Stays afloat with any one compartment flooded."
            : $"Sinks if {real.Count - survives} of its {real.Count} compartments floods. Add bulkheads (inner walls) or more sealed space.";
        _dash.AddChild(Ui.Wrapped(text, 14, survives == real.Count ? Ui.Good : Ui.Warn));
    }

    private void RebuildDashboard(VehicleAnalysis a)
    {
        foreach (Node n in _dash.GetChildren()) n.QueueFree();

        HBoxContainer head = Ui.Row(8);
        Label title = Ui.Title(_name);
        title.ClipText = true;
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(title);
        int errors = a.ErrorCount, warnings = a.Warnings.Count(w => w.Severity == Severity.Warning);
        if (a.Cells.Count == 0) head.AddChild(Ui.Chip(null, "EMPTY", Ui.Dim));
        else if (errors > 0) head.AddChild(Ui.Chip(null, $"{errors} TO FIX", Ui.Bad));
        else if (warnings > 0) head.AddChild(Ui.Chip(null, "DRIVABLE", Ui.Warn));
        else head.AddChild(Ui.Chip(null, "READY", Ui.Good));
        _dash.AddChild(head);
        if (a.Cells.Count > 0) _dash.AddChild(ClassRow(a));

        var grid = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        grid.AddChild(StatTile("Mass", $"{a.MassKg / 1000f:0.0}", "t", Ui.Text));
        grid.AddChild(StatTile("Top speed", $"{a.TopSpeedKmh:0}", "km/h", Ui.Grade(a.TopSpeedKmh, 20, 35)));
        grid.AddChild(StatTile("Power", $"{a.PowerToWeight:0.0}", "kW/t", Ui.Grade(a.PowerToWeight, 8, 12)));
        if (a.IsAir)
            grid.AddChild(a.Mode switch
            {
                MobilityMode.Plane => StatTile("Stalls below", $"{a.Air.StallSpeedMs * 3.6f:0}", "km/h", Ui.Grade(200f - a.Air.StallSpeedMs * 3.6f, 20f, 50f)),
                MobilityMode.Airship => StatTile("Gas lift", $"{a.Air.GasLiftKg / 1000f:0.0}", "t", a.Air.CanFly ? Ui.Good : Ui.Bad),
                _ => StatTile("Can lift", $"{a.Air.HoverThrustN / GunMath.Gravity / 1000f:0.0}", "t", a.Air.CanFly ? Ui.Good : Ui.Bad),
            });
        else if (a.IsNaval)
            grid.AddChild(a.Water.Floats
                ? StatTile("Freeboard", $"{a.Water.FreeboardM:0.0}", "m", Ui.Grade(a.Water.FreeboardM, 0.5f, 1.2f))
                : StatTile("Freeboard", "sinks", "", Ui.Bad));
        else
            grid.AddChild(a.Wheels.Count > 0
                ? StatTile("Tips over at", $"{a.TipAngleDeg:0}", "°", Ui.Grade(a.TipAngleDeg, 30, 40))
                : StatTile("Tips over at", "-", "", Ui.Dim));
        grid.AddChild(StatTile("Fuel", $"{a.FuelL:0}", "L", a.FuelL > 0 ? Ui.Text : Ui.Bad));
        grid.AddChild(StatTile("Blocks", $"{a.Anchors.Count}", "", Ui.Text));
        _dash.AddChild(grid);

        if (a.IsNaval) HullSection(a);
        if (_batch.DragView && a.Mode == MobilityMode.Plane) FlightViewSection(a);
        if (a.IsAir) AirSection(a);
        if (a.Missiles.Count > 0) MissileSection(a);
        if (a.BuiltJets.Count > 0) JetSection(a);

        _dash.AddChild(Ui.Section("Armor"));
        _dash.AddChild(Ui.Small("How much armor a shell must get through to reach the insides. The tick is the weakest spot."));
        VBoxContainer armor = Ui.Column(5);
        armor.AddChild(ArmorRow("Front", a.Front));
        armor.AddChild(ArmorRow("Sides", a.LeftSide.AvgMm <= a.RightSide.AvgMm ? a.LeftSide : a.RightSide));
        armor.AddChild(ArmorRow("Rear", a.Rear));
        armor.AddChild(ArmorRow("Top", a.Top));
        _dash.AddChild(armor);

        if (a.Guns.Count > 0)
        {
            _dash.AddChild(Ui.Section("Weapons"));
            // Guns that are built the same share a card ("406 mm × 12"), so a battleship's battery stays readable.
            var kinds = a.Guns.GroupBy(g => (g.Label, g.Valid, Barrels: g.Barrels.Count, Brake: g.Brake.HasValue, g.Loaders, g.Propellants,
                    Fixed: g.Section == 0, g.ApRounds, g.HeRounds, g.FlakRounds))
                .OrderByDescending(k => k.First().BreechDef.Breech.CaliberMm);
            foreach (var kind in kinds)
            {
                GunInfo g = kind.First();
                int n = kind.Count();
                PanelContainer card = Ui.Card();
                VBoxContainer col = Ui.Column(6);
                card.AddChild(col);
                HBoxContainer top = Ui.Row(8);
                top.AddChild(Ui.Heading(n > 1 ? $"{g.Label} × {n}" : g.Label));
                top.AddChild(Ui.Spacer());
                top.AddChild(Ui.Caption(g.Section == 0 ? "Fixed in hull" : n > 1 ? "Turrets" : "Turret"));
                col.AddChild(top);
                if (!g.Valid)
                {
                    col.AddChild(Ui.Wrapped("Not a working gun yet: it needs barrel segments in front of the breech.", 14, Ui.Bad));
                    _dash.AddChild(card);
                    continue;
                }

                GunStats s = g.Stats;
                float pen500 = GunMath.PenAtSpeed(g.BreechDef.Breech, GunMath.SpeedAtRange(s.MuzzleVelocity, s.DragK, 500));
                col.AddChild(Ui.Small($"{g.Barrels.Count} barrel{(g.Barrels.Count == 1 ? "" : "s")}{(g.Brake.HasValue ? " + brake" : "")} · " +
                                      $"{g.Loaders} loader{(g.Loaders == 1 ? "" : "s")} · {g.Propellants} propellant{(n > 1 ? " (each)" : "")}"));
                HFlowContainer chips = ChipFlow();
                chips.AddChild(Ui.Chip("Pen", $"{s.ApPenMm:0} mm", Ui.Accent));
                chips.AddChild(Ui.Chip("At 500 m", $"{pen500:0} mm"));
                chips.AddChild(Ui.Chip("Speed", $"{s.MuzzleVelocity:0} m/s"));
                chips.AddChild(Ui.Chip("Reload", $"{s.ReloadS:0.0} s"));
                bool flakOnly = g.FlakRounds > 0 && g.ApRounds == 0;
                if (!flakOnly) chips.AddChild(Ui.Chip("AP", $"{g.ApRounds}", g.ApRounds > 0 ? Ui.Text : Ui.Bad));
                chips.AddChild(Ui.Chip("HE", $"{g.HeRounds}", g.HeRounds > 0 ? Ui.Text : Ui.Dim));
                if (g.FlakRounds > 0) chips.AddChild(Ui.Chip("Flak", $"{g.FlakRounds}"));
                col.AddChild(chips);
                _dash.AddChild(card);
            }
        }

        if (a.Turrets.Count > 0)
        {
            _dash.AddChild(Ui.Section("Turrets"));
            if (a.Turrets.Count <= 4)
            {
                for (int i = 0; i < a.Turrets.Count; i++)
                {
                    TurretInfo t = a.Turrets[i];
                    _dash.AddChild(Ui.Small($"Turret {i + 1}: {t.Blocks} blocks · {t.MassKg / 1000f:0.0} t · turns {t.TraverseDegPerSec:0}°/s"));
                }
            }
            else
            {
                foreach (var same in a.Turrets.GroupBy(t => (t.Blocks, Tonnes: MathF.Round(t.MassKg / 100f) / 10f, Turn: MathF.Round(t.TraverseDegPerSec)))
                             .OrderByDescending(k => k.Key.Tonnes))
                    _dash.AddChild(Ui.Small($"{same.Count()} × {same.Key.Blocks} blocks · {same.Key.Tonnes:0.0} t · turn{(same.Count() == 1 ? "s" : "")} {same.Key.Turn:0}°/s"));
            }
        }

        _dash.AddChild(Ui.Section("Problems"));
        if (a.Warnings.Count == 0)
        {
            _dash.AddChild(Ui.Wrapped("None. Ready to drive: press Tab.", 14, Ui.Good));
            return;
        }

        foreach (DesignWarning w in a.Warnings.OrderBy(w => w.Severity))
        {
            Color c = w.Severity switch { Severity.Error => Ui.Bad, Severity.Warning => Ui.Warn, _ => Ui.Info };
            HBoxContainer row = Ui.Row(8);
            row.AddChild(new ColorRect { Color = c, CustomMinimumSize = new Vector2(3, 0), SizeFlagsVertical = Control.SizeFlags.Fill });
            Label text = Ui.Wrapped(w.Text, 14, w.Severity == Severity.Info ? Ui.Dim : Ui.Text);
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(text);
            _dash.AddChild(row);
        }
    }

    // ---------- Actions ----------

    private void Toast(string text)
    {
        if (_toast == null) return;
        _toastLabel.Text = text;
        _toastTime = 4f;
        _toast.Visible = true;
        _toast.Modulate = Colors.White;
    }

    private void NewDesign()
    {
        LoadBlueprint(new Blueprint { Name = "New design" });
        Toast("Empty design. Undo (Ctrl+Z) brings the old one back.");
    }

    private static string FileNameFor(string name)
    {
        var sb = new StringBuilder();
        foreach (char ch in name.Trim())
            sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
        string s = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(s) ? "design" : s;
    }

    private void Save()
    {
        DirAccess.MakeDirRecursiveAbsolute(SaveDir);
        string path = $"{SaveDir}/{FileNameFor(_name)}.json";
        using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null)
        {
            Toast($"Couldn't save: {FileAccess.GetOpenError()}");
            Sfx.Play2D(this, SoundId.Error, -8f);
            return;
        }

        f.StoreString(CurrentBlueprint().ToJson());
        Sfx.Play2D(this, SoundId.Reload, -8f);
        Toast($"Saved \"{_name}\". Open, blueprints folder shows where it went.");
    }

    private void OpenFolder()
    {
        DirAccess.MakeDirRecursiveAbsolute(SaveDir);
        OS.ShellOpen(ProjectSettings.GlobalizePath(SaveDir));
    }

    private void FillLoadMenu()
    {
        PopupMenu menu = _loadButton.GetPopup();
        menu.Clear();
        _loadActions.Clear();
        menu.AddItem("New empty design", _loadActions.Count);
        _loadActions.Add(NewDesign);
        menu.AddItem("Save the copied part (to paste later)", _loadActions.Count);
        _loadActions.Add(SavePart);
        menu.SetItemDisabled(menu.ItemCount - 1, _clip == null);
        menu.AddItem("Open the blueprints folder (to share designs)", _loadActions.Count);
        _loadActions.Add(OpenFolder);
        // The examples, grouped by front so new ones sit beside their kind.
        foreach ((string front, Blueprint[] designs) in ExampleDesigns.ByFront.Append(("Buildings", ExampleDesigns.Buildings.ToArray())))
        {
            menu.AddSeparator($"Examples: {front.ToLowerInvariant()}");
            foreach (Blueprint ex in designs)
            {
                Blueprint copy = ex;
                menu.AddItem(ex.Name, _loadActions.Count);
                _loadActions.Add(() =>
                {
                    LoadBlueprint(copy, animate: true);
                    Toast($"Loaded example \"{copy.Name}\". Undo (Ctrl+Z) to go back.");
                });
            }
        }

        DirAccess.MakeDirRecursiveAbsolute(SaveDir);
        string[] files = DirAccess.GetFilesAt(SaveDir).Where(f => f.EndsWith(".json")).OrderBy(f => f).ToArray();
        if (files.Length > 0) menu.AddSeparator("Your designs");
        foreach (string file in files)
        {
            string path = $"{SaveDir}/{file}";
            menu.AddItem(file[..^5], _loadActions.Count);
            _loadActions.Add(() => LoadFile(path));
        }

        // Saved parts load onto the clipboard, to paste into the design.
        DirAccess.MakeDirRecursiveAbsolute(PartsDir);
        string[] parts = DirAccess.GetFilesAt(PartsDir).Where(f => f.EndsWith(".json")).OrderBy(f => f).ToArray();
        if (parts.Length > 0) menu.AddSeparator("Parts (to paste)");
        foreach (string file in parts)
        {
            string path = $"{PartsDir}/{file}";
            menu.AddItem(file[..^5], _loadActions.Count);
            _loadActions.Add(() =>
            {
                try
                {
                    Blueprint bp = Blueprint.FromJson(FileAccess.GetFileAsString(path));
                    StartPaste(Clip.From(bp.Blocks));
                    Toast($"\"{bp.Name}\" is ready to paste: click to place it, R T G turn it, H flips it.");
                }
                catch (FormatException e)
                {
                    Toast(e.Message);
                }
            });
        }
    }

    private void LoadFile(string path)
    {
        try
        {
            var problems = new List<string>();
            Blueprint bp = Blueprint.FromJson(FileAccess.GetFileAsString(path), problems);
            LoadBlueprint(bp, animate: true);
            Toast(problems.Count > 0 ? string.Join(" ", problems) : $"Loaded \"{bp.Name}\".");
        }
        catch (FormatException e)
        {
            Toast(e.Message);
            Sfx.Play2D(this, SoundId.Error, -8f);
        }
    }

    private void RequestTestDrive(bool world = false)
    {
        Blueprint bp = CurrentBlueprint();
        VehicleAnalysis a = VehicleAnalysis.Analyze(bp);
        DesignWarning firstError = a.Warnings.FirstOrDefault(w => w.Severity == Severity.Error);
        if (!a.CanDrive || a.ErrorCount > 0)
        {
            Toast("Can't drive yet: " + (firstError.Text ?? "it needs a driver seat, engine, fuel and wheels."));
            Sfx.Play2D(this, SoundId.Error, -6f);
            return;
        }

        if (world) WorldDriveRequested?.Invoke(bp);
        else TestDriveRequested?.Invoke(bp);
    }
}
