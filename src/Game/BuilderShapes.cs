using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Shapes (K, with the carve tool): drag out a box in empty space and it becomes a shape, a body, nose, strake or
/// hull you keep changing instead of a heap of blocks (see <see cref="Shaping"/>). While a shape is open its box is
/// drawn with a handle on each face: drag one to stretch it that way and it's remade at once, carved and hollow round
/// whatever's inside. The panel sets how its edges are rounded, whether it's hollow, a row kept flat for wings, and
/// whether it's built on both sides; Bake turns it into plain blocks. Click a shape's block (K) to open it again.
/// Enter keeps the changes (one undo step), Esc puts them back.
/// </summary>
public partial class Builder
{
    /// <summary>Which of a shape's edges are carved.</summary>
    private enum ShapeEdges
    {
        All,
        Along,
        Top,
        TopAndUpright,
        Upright,
        Front,
        Back,
    }

    private static readonly string[] ShapeEdgeNames =
    {
        "every edge", "edges along its length", "top edges", "top and upright edges", "upright edges", "front edges", "back edges",
    };

    private readonly Dictionary<int, BlueprintShape> _shapes = new();
    private bool _shaping;
    private BlueprintShape _shapeEdit, _shapeBefore;
    private readonly Dictionary<Int3, BlueprintBlock> _shapeCellsBefore = new();
    private CarveKind _shapeKind = CarveKind.Round;
    private ShapeEdges _shapeEdges = ShapeEdges.All;
    private int _shapeDown = 1, _shapeIn = 1, _shapeStretch = 1;
    private bool _shapeCustom;
    private string _shapePlating = "airframe";
    private PanelContainer _shapePanel;
    private Label _shapeTitle, _shapeDownLabel, _shapeInLabel, _shapeStretchLabel, _shapeEdgesLabel, _shapeFlatLabel, _shapeCount, _shapePlatingLabel;
    private Button _shapeRound, _shapeBevel, _shapeHollow, _shapeMirror;
    private Node3D _shapeMarks;

    // Dragging a face handle: which face (0..5: −X +X −Y +Y −Z +Z), where the mouse started, the box then.
    private int _shapeHandle = -1;
    private Vector2 _shapeDragFrom;
    private Int3 _shapeDragMin, _shapeDragMax;
    private int _shapeDragCells;

    private static readonly Int3[] FaceDirs = { new(-1, 0, 0), new(1, 0, 0), new(0, -1, 0), new(0, 1, 0), new(0, 0, -1), new(0, 0, 1) };
    private static readonly Color ShapeLine = new(0.5f, 0.89f, 1f), ShapeHandle = new(0.92f, 0.98f, 1f), ShapeHandleHot = new(1f, 0.78f, 0.3f);

    private bool ShapeWants(int e) => _shapeEdges switch
    {
        ShapeEdges.All => true,
        ShapeEdges.Along => e is 2 or 3 or 6 or 7,
        ShapeEdges.Top => BoxEdges.IsTop(e),
        ShapeEdges.TopAndUpright => BoxEdges.IsTop(e) || BoxEdges.IsUpright(e),
        ShapeEdges.Upright => BoxEdges.IsUpright(e),
        ShapeEdges.Front => BoxEdges.Faces[e].A == Int3.Forward || BoxEdges.Faces[e].B == Int3.Forward,
        _ => BoxEdges.Faces[e].A == Int3.Back || BoxEdges.Faces[e].B == Int3.Back,
    };

    /// <summary>The carve the panel describes (as the carve tool: Down from top and bottom, In from the sides, In × Stretch along the length).</summary>
    private BoxCarve ShapeCarveFromPanel()
    {
        var carve = new BoxCarve();
        for (int e = 0; e < BoxEdges.Count; e++)
        {
            if (!ShapeWants(e)) continue;
            (Int3 a, Int3 b) = BoxEdges.Faces[e];
            bool alongLength = b == Int3.Forward || b == Int3.Back;
            carve.Set(e, _shapeKind, BoxEdges.IsUpright(e) ? _shapeIn : _shapeDown, alongLength ? _shapeIn * _shapeStretch : _shapeIn);
        }

        return carve;
    }

    /// <summary>Reads the panel's settings back from a shape's carve; if the panel can't describe it, it's "custom" until changed.</summary>
    private void ShapePanelFrom(BoxCarve c)
    {
        int first = Enumerable.Range(0, BoxEdges.Count).FirstOrDefault(e => c.Kind[e] != null, -1);
        if (first < 0)
        {
            _shapeCustom = true;
            return;
        }

        _shapeKind = c.Kind[first] ?? CarveKind.Round;
        int flatEdge = Enumerable.Range(0, BoxEdges.Count).FirstOrDefault(e => c.Kind[e] != null && !BoxEdges.IsUpright(e), -1);
        int upright = Enumerable.Range(0, BoxEdges.Count).FirstOrDefault(e => c.Kind[e] != null && BoxEdges.IsUpright(e), -1);
        if (flatEdge >= 0) _shapeDown = c.ReachA[flatEdge];
        if (upright >= 0) _shapeIn = c.ReachA[upright];
        else if (flatEdge >= 0 && BoxEdges.Faces[flatEdge].B is var fb && fb != Int3.Forward && fb != Int3.Back) _shapeIn = c.ReachB[flatEdge];
        int endEdge = Enumerable.Range(0, BoxEdges.Count).FirstOrDefault(e => c.Kind[e] != null && BoxEdges.Faces[e].B is var eb && (eb == Int3.Forward || eb == Int3.Back), -1);
        _shapeStretch = endEdge >= 0 ? Math.Clamp(c.ReachB[endEdge] / Math.Max(_shapeIn, 1), 1, 4) : 1;
        var set = Enumerable.Range(0, BoxEdges.Count).Where(e => c.Kind[e] != null).ToHashSet();
        _shapeCustom = true;
        foreach (ShapeEdges option in Enum.GetValues<ShapeEdges>())
        {
            _shapeEdges = option;
            if (!Enumerable.Range(0, BoxEdges.Count).Where(ShapeWants).ToHashSet().SetEquals(set)) continue;
            BoxCarve again = ShapeCarveFromPanel();
            _shapeCustom = Enumerable.Range(0, BoxEdges.Count).Any(e => again.Kind[e] != c.Kind[e] || again.ReachA[e] != c.ReachA[e] || again.ReachB[e] != c.ReachB[e]);
            if (!_shapeCustom) return;
        }

        _shapeEdges = ShapeEdges.All;
    }

    // ---------- Starting, changing, keeping ----------

    /// <summary>A new shape filling the box: of the selected plating (or the last one used), every edge rounded, hollow, mirrored if mirror mode is on.</summary>
    private void StartNewShape(Int3 lo, Int3 hi)
    {
        if (_selected != null && Carver.CanCarve(_selected)) _shapePlating = _selected.BaseId ?? _selected.Id;
        var s = new BlueprintShape
        {
            Id = _shapes.Count == 0 ? 1 : _shapes.Keys.Max() + 1, Block = _shapePlating, Min = lo, Max = hi,
            Mirror = _mirror && (hi.X < 0 || lo.X > 0),
        };
        s.Carve = Shaping.DefaultCarve(s.Size);
        BeginShapeEdit(s, isNew: true);
        Toast($"New shape in {BlockCatalog.Get(s.Block).Name}: drag a handle to stretch it, set its edges in the panel. Enter keeps it, Esc puts it back.");
    }

    /// <summary>Opens a shape already in the design to change it.</summary>
    private void EditShape(int id)
    {
        if (!_shapes.TryGetValue(id, out BlueprintShape s)) return;
        BeginShapeEdit(s.Clone(), isNew: false);
        Toast("Changing the shape: drag a handle to stretch it, set its edges in the panel. Enter keeps it, Esc puts it back, Bake makes it plain blocks.");
    }

    private void BeginShapeEdit(BlueprintShape s, bool isNew)
    {
        _shapeBefore = isNew ? null : _shapes[s.Id].Clone();
        _shapeEdit = s;
        _shapeCellsBefore.Clear();
        foreach ((Int3 c, BlueprintBlock b) in _blocks)
            if (b.Shape == s.Id) _shapeCellsBefore[c] = b;
        ShapePanelFrom(s.Carve);
        _shaping = true;
        _shapeHandle = -1;
        _shapePanel.Visible = true;
        Sfx.Play2D(this, SoundId.Tick, -6f, 1.1f);
        RefreshShape();
    }

    /// <summary>Remakes the shape being changed: its old blocks out, its new ones in, round everything else.</summary>
    private void RefreshShape()
    {
        if (!_shaping) return;
        BlueprintShape s = _shapeEdit;
        if (!_shapeCustom) s.Carve = ShapeCarveFromPanel();
        foreach (Int3 a in _blocks.Where(kv => kv.Value.Shape == s.Id).Select(kv => kv.Key).ToList()) SetCell(a, null, false);
        List<BlueprintBlock> made = Shaping.Blocks(s, c => _cells.ContainsKey(c));
        foreach (BlueprintBlock b in made) SetCell(b.Cell, b, false);

        Int3 size = s.Size;
        _shapeTitle.Text = $"SHAPE   {size.X} × {size.Y} × {size.Z}   ({size.X * Conv.CS:0.#} × {size.Y * Conv.CS:0.#} × {size.Z * Conv.CS:0.#} m)";
        _shapePlatingLabel.Text = BlockCatalog.Get(s.Block).Name;
        _shapeRound.SetPressedNoSignal(!_shapeCustom && _shapeKind == CarveKind.Round);
        _shapeBevel.SetPressedNoSignal(!_shapeCustom && _shapeKind == CarveKind.Slope);
        _shapeDownLabel.Text = $"{_shapeDown}";
        _shapeInLabel.Text = $"{_shapeIn}";
        _shapeStretchLabel.Text = $"× {_shapeStretch}";
        _shapeEdgesLabel.Text = _shapeCustom ? "as built" : ShapeEdgeNames[(int)_shapeEdges];
        _shapeHollow.SetPressedNoSignal(s.Hollow);
        _shapeMirror.SetPressedNoSignal(s.Mirror);
        _shapeMirror.Disabled = !(s.Max.X < 0 || s.Min.X > 0);
        _shapeFlatLabel.Text = s.FlatRow < 0 ? "none" : $"row {s.FlatRow - s.Min.Y + 1} of {size.Y}";
        _shapeCount.Text = made.Count == 0 ? "nothing to make: the box is full of other parts"
            : $"{made.Count:N0} block(s){(s.Hollow ? ", hollow" : "")}{(Shaping.Boxes(s).Count > 1 ? ", both sides" : "")}";
        UpdateShapeMarks();
    }

    /// <summary>Keeps the changes: the shape and its blocks, one step to undo.</summary>
    private void FinishShape()
    {
        if (!_shaping) return;
        List<Change> changes = ShapeCellChanges();
        changes.Add(new Change { IsShape = true, ShapeId = _shapeEdit.Id, ShapeBefore = _shapeBefore?.Clone(), ShapeAfter = _shapeEdit.Clone() });
        _shapes[_shapeEdit.Id] = _shapeEdit.Clone();
        EndShape();
        Commit(changes);
        Sfx.Play2D(this, SoundId.PlaceHeavy, -4f, 0.85f);
        Toast("Shape kept. Ctrl+Z takes it back; K and click it to change it again.");
    }

    /// <summary>What the edit did to the design's cells (before the edit against now).</summary>
    private List<Change> ShapeCellChanges()
    {
        var changes = new List<Change>();
        int id = _shapeEdit.Id;
        var now = _blocks.Where(kv => kv.Value.Shape == id).ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach ((Int3 c, BlueprintBlock was) in _shapeCellsBefore)
            if (!now.TryGetValue(c, out BlueprintBlock b) || !ReferenceEquals(b, was)) changes.Add(new Change { Cell = c, Before = was, After = _blocks.GetValueOrDefault(c) });
        foreach ((Int3 c, BlueprintBlock b) in now)
            if (!_shapeCellsBefore.ContainsKey(c)) changes.Add(new Change { Cell = c, Before = null, After = b });
        return changes;
    }

    /// <summary>Puts everything back as it was before the shape was opened.</summary>
    private void CancelShape()
    {
        if (!_shaping) return;
        int id = _shapeEdit.Id;
        foreach (Int3 a in _blocks.Where(kv => kv.Value.Shape == id).Select(kv => kv.Key).ToList()) SetCell(a, null, false);
        foreach ((Int3 c, BlueprintBlock b) in _shapeCellsBefore) SetCell(c, b, false);
        EndShape();
        Toast("Shape put back.");
    }

    /// <summary>Bakes the shape into plain blocks (keeping its changes first): they're no longer remade.</summary>
    private void BakeShape()
    {
        if (!_shaping) return;
        List<Change> changes = ShapeCellChanges();
        int id = _shapeEdit.Id;
        changes.Add(new Change { IsShape = true, ShapeId = id, ShapeBefore = _shapeBefore?.Clone(), ShapeAfter = null });
        foreach ((Int3 c, BlueprintBlock b) in _blocks.Where(kv => kv.Value.Shape == id).ToList())
        {
            var plain = new BlueprintBlock(b.Id, c, b.O);
            SetCell(c, plain, false);
            // (The cell's change records where it ended up: the plain block.)
            int i = changes.FindIndex(ch => !ch.IsShape && ch.Cell == c);
            if (i >= 0) changes[i] = changes[i] with { After = plain };
            else changes.Add(new Change { Cell = c, Before = b, After = plain });
        }

        _shapes.Remove(id);
        EndShape();
        Commit(changes);
        Toast("Baked into plain blocks: carve or change them block by block now. Ctrl+Z takes it back.");
    }

    /// <summary>Takes the shape and all its blocks away.</summary>
    private void DeleteShape()
    {
        if (!_shaping) return;
        int id = _shapeEdit.Id;
        foreach (Int3 a in _blocks.Where(kv => kv.Value.Shape == id).Select(kv => kv.Key).ToList()) SetCell(a, null, false);
        List<Change> changes = ShapeCellChanges();
        changes.Add(new Change { IsShape = true, ShapeId = id, ShapeBefore = _shapeBefore?.Clone(), ShapeAfter = null });
        _shapes.Remove(id);
        EndShape();
        Commit(changes);
        Sfx.Play2D(this, SoundId.Remove, -6f);
        Toast("Shape taken away. Ctrl+Z brings it back.");
    }

    private void EndShape()
    {
        _shaping = false;
        _shapeHandle = -1;
        _shapeEdit = _shapeBefore = null;
        _shapeCellsBefore.Clear();
        if (_shapePanel != null) _shapePanel.Visible = false;
        UpdateShapeMarks();
    }

    private void ShapeAdjust(ref int value, int step, int min, int max)
    {
        value = Math.Clamp(value + step, min, max);
        _shapeCustom = false;
        Sfx.Play2D(this, SoundId.Tick, -8f, 1f + 0.03f * value);
        RefreshShape();
    }

    /// <summary>Moves one face of the shape's box by whole cells (outward positive), keeping it at least a cell and at most the largest size.</summary>
    private void MoveShapeFace(int face, int cells, Int3 fromMin, Int3 fromMax)
    {
        Int3 min = fromMin, max = fromMax;
        switch (face)
        {
            case 0: min = new Int3(Math.Min(fromMin.X - cells, max.X), min.Y, min.Z); break;
            case 1: max = new Int3(Math.Max(fromMax.X + cells, min.X), max.Y, max.Z); break;
            case 2: min = new Int3(min.X, Math.Clamp(fromMin.Y - cells, 0, max.Y), min.Z); break;
            case 3: max = new Int3(max.X, Math.Clamp(fromMax.Y + cells, min.Y, MaxHeight), max.Z); break;
            case 4: min = new Int3(min.X, min.Y, Math.Min(fromMin.Z - cells, max.Z)); break;
            default: max = new Int3(max.X, max.Y, Math.Max(fromMax.Z + cells, min.Z)); break;
        }

        Int3 size = max - min + new Int3(1, 1, 1);
        if (size.X > Shaping.MaxSide || size.Y > Shaping.MaxSide || size.Z > Shaping.MaxSide) return;
        _shapeEdit.Min = min;
        _shapeEdit.Max = max;
        if (_shapeEdit.FlatRow >= 0) _shapeEdit.FlatRow = Math.Clamp(_shapeEdit.FlatRow, min.Y, max.Y);
        RefreshShape();
    }

    private void ShapeSize(int face, int cells)
    {
        MoveShapeFace(face, cells, _shapeEdit.Min, _shapeEdit.Max);
        Sfx.Play2D(this, SoundId.Tick, -8f, 1f);
    }

    // ---------- Handles ----------

    private Vector3 ShapeFaceCenter(int face)
    {
        Vector3 lo = (_shapeEdit.Min.G() - Vector3.One * 0.5f) * Conv.CS, hi = (_shapeEdit.Max.G() + Vector3.One * 0.5f) * Conv.CS;
        Vector3 mid = (lo + hi) / 2;
        Vector3 d = FaceDirs[face].G();
        Vector3 half = (hi - lo) / 2;
        return mid + new Vector3(d.X * half.X, d.Y * half.Y, d.Z * half.Z) + d * 0.25f;
    }

    /// <summary>The face handle under the mouse (within a few pixels on screen), or -1.</summary>
    private int ShapeHandleAt(Vector2 mouse)
    {
        int best = -1;
        float bestD = 18f;
        for (int f = 0; f < 6; f++)
        {
            Vector3 p = ShapeFaceCenter(f);
            if (_cam.IsPositionBehind(p)) continue;
            float d = _cam.UnprojectPosition(p).DistanceTo(mouse);
            if (d < bestD)
            {
                bestD = d;
                best = f;
            }
        }

        return best;
    }

    private void StartShapeDrag(int face, Vector2 mouse)
    {
        _shapeHandle = face;
        _shapeDragFrom = mouse;
        _shapeDragMin = _shapeEdit.Min;
        _shapeDragMax = _shapeEdit.Max;
        _shapeDragCells = 0;
        UpdateShapeMarks();
    }

    /// <summary>Dragging a face handle: how far the mouse has moved along the face's direction on screen, in cells.</summary>
    private void DragShapeHandle(Vector2 mouse)
    {
        Vector3 p = ShapeFaceCenter(_shapeHandle), d = FaceDirs[_shapeHandle].G();
        Vector2 a = _cam.UnprojectPosition(p), b = _cam.UnprojectPosition(p + d);
        Vector2 perMetre = b - a;
        if (perMetre.LengthSquared() < 4f) return; // looking straight down the axis: can't tell
        float metres = (mouse - _shapeDragFrom).Dot(perMetre) / perMetre.LengthSquared();
        int cells = Mathf.RoundToInt(metres / Conv.CS);
        if (cells == _shapeDragCells) return;
        _shapeDragCells = cells;
        MoveShapeFace(_shapeHandle, cells, _shapeDragMin, _shapeDragMax);
        Sfx.Play2D(this, SoundId.Tick, -12f, 1f + 0.02f * cells);
    }

    /// <summary>The open shape's box, its mirror's, and a handle on each face (the one being dragged lit up).</summary>
    private void UpdateShapeMarks()
    {
        if (_shapeMarks == null) return;
        foreach (Node n in _shapeMarks.GetChildren())
        {
            _shapeMarks.RemoveChild(n);
            n.QueueFree();
        }

        _shapeMarks.Visible = _shaping;
        if (!_shaping) return;
        bool first = true;
        foreach ((Int3 lo, Int3 hi, BoxCarve _) in Shaping.Boxes(_shapeEdit))
        {
            Vector3 a = (lo.G() - Vector3.One * 0.5f) * Conv.CS, b = (hi.G() + Vector3.One * 0.5f) * Conv.CS;
            Color line = first ? ShapeLine : new Color(ShapeLine, 0.45f);
            Vector3[] corners = { new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z) };
            foreach ((int i, int j) in new[] { (0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7) })
                Rod(_shapeMarks, corners[i], corners[j], first ? 0.022f : 0.012f, line);
            first = false;
        }

        for (int f = 0; f < 6; f++)
            Mark(_shapeMarks, new BoxMesh { Size = Vector3.One * 0.24f }, f == _shapeHandle ? ShapeHandleHot : ShapeHandle, new Transform3D(Basis.Identity, ShapeFaceCenter(f)));
    }

    // ---------- The panel ----------

    private PanelContainer BuildShapePanel()
    {
        PanelContainer panel = Ui.Card();
        panel.Visible = false;
        VBoxContainer col = Ui.Column(6);
        panel.AddChild(col);
        HBoxContainer head = Ui.Row(8);
        _shapeTitle = Ui.Caption("Shape");
        head.AddChild(_shapeTitle);
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Small("Made of"));
        _shapePlatingLabel = Ui.Value("Airframe");
        head.AddChild(_shapePlatingLabel);
        head.AddChild(Ui.Button("USE PICKED", () =>
        {
            if (_selected == null || !Carver.CanCarve(_selected))
            {
                Toast("Pick a plating block first (armor, airframe, glazing, concrete...), then press this.");
                Sfx.Play2D(this, SoundId.Error, -8f);
                return;
            }

            _shapePlating = _shapeEdit.Block = _selected.BaseId ?? _selected.Id;
            RefreshShape();
        }, "Make the shape of the part you have picked (a plating block)", "GhostButton"));
        col.AddChild(head);

        HBoxContainer edges = Ui.Row(6);
        _shapeRound = Ui.Button("ROUND", () =>
        {
            _shapeKind = CarveKind.Round;
            _shapeCustom = false;
            RefreshShape();
        }, "Round the edges: quarter circles (or ellipses), and domes where three meet", "Pill");
        _shapeBevel = Ui.Button("BEVEL", () =>
        {
            _shapeKind = CarveKind.Slope;
            _shapeCustom = false;
            RefreshShape();
        }, "Cut the edges off flat: one slope from face to face", "Pill");
        _shapeRound.ToggleMode = _shapeBevel.ToggleMode = true;
        edges.AddChild(_shapeRound);
        edges.AddChild(_shapeBevel);
        edges.AddChild(Ui.Spacer());
        edges.AddChild(Ui.Small("Edges"));
        _shapeEdgesLabel = Ui.Value("every edge");
        edges.AddChild(Ui.Button("◀", () =>
        {
            _shapeEdges = (ShapeEdges)(((int)_shapeEdges + 6) % 7);
            _shapeCustom = false;
            RefreshShape();
        }, "Which edges are rounded or bevelled", "GhostButton"));
        edges.AddChild(_shapeEdgesLabel);
        edges.AddChild(Ui.Button("▶", () =>
        {
            _shapeEdges = (ShapeEdges)(((int)_shapeEdges + 1) % 7);
            _shapeCustom = false;
            RefreshShape();
        }, "Which edges are rounded or bevelled", "GhostButton"));
        col.AddChild(edges);

        Label Num(out Label l)
        {
            l = Ui.Value("1");
            l.CustomMinimumSize = new Vector2(26, 0);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            return l;
        }

        HBoxContainer reach = Ui.Row(6);
        reach.AddChild(Ui.Small("Down"));
        reach.AddChild(Ui.Button("−", () => ShapeAdjust(ref _shapeDown, -1, 1, 16), "How far the rounding reaches down from the top (and up from the bottom), in cells", "GhostButton"));
        reach.AddChild(Num(out _shapeDownLabel));
        reach.AddChild(Ui.Button("+", () => ShapeAdjust(ref _shapeDown, 1, 1, 16), "How far the rounding reaches down from the top (and up from the bottom), in cells", "GhostButton"));
        reach.AddChild(Ui.Small("   In"));
        reach.AddChild(Ui.Button("−", () => ShapeAdjust(ref _shapeIn, -1, 1, 16), "How far the rounding reaches in from the sides, front and back, in cells", "GhostButton"));
        reach.AddChild(Num(out _shapeInLabel));
        reach.AddChild(Ui.Button("+", () => ShapeAdjust(ref _shapeIn, 1, 1, 16), "How far the rounding reaches in from the sides, front and back, in cells", "GhostButton"));
        reach.AddChild(Ui.Small("   Front/back"));
        reach.AddChild(Ui.Button("−", () => ShapeAdjust(ref _shapeStretch, -1, 1, 4), "Stretch the rounding along the length: a long nose, a tapering tail", "GhostButton"));
        reach.AddChild(Num(out _shapeStretchLabel));
        reach.AddChild(Ui.Button("+", () => ShapeAdjust(ref _shapeStretch, 1, 1, 4), "Stretch the rounding along the length: a long nose, a tapering tail", "GhostButton"));
        col.AddChild(reach);

        HBoxContainer size = Ui.Row(4);
        size.AddChild(Ui.Small("Size: front"));
        size.AddChild(Ui.Button("+", () => ShapeSize(4, 1), "Longer at the front (or drag the front handle)", "GhostButton"));
        size.AddChild(Ui.Button("−", () => ShapeSize(4, -1), "Shorter at the front", "GhostButton"));
        size.AddChild(Ui.Small("  back"));
        size.AddChild(Ui.Button("+", () => ShapeSize(5, 1), "Longer at the back (or drag the back handle)", "GhostButton"));
        size.AddChild(Ui.Button("−", () => ShapeSize(5, -1), "Shorter at the back", "GhostButton"));
        size.AddChild(Ui.Small("  wider"));
        size.AddChild(Ui.Button("+", () =>
        {
            MoveShapeFace(0, 1, _shapeEdit.Min, _shapeEdit.Max);
            MoveShapeFace(1, 1, _shapeEdit.Min, _shapeEdit.Max);
        }, "A cell wider on each side", "GhostButton"));
        size.AddChild(Ui.Button("−", () =>
        {
            if (_shapeEdit.Size.X <= 2) return;
            MoveShapeFace(0, -1, _shapeEdit.Min, _shapeEdit.Max);
            MoveShapeFace(1, -1, _shapeEdit.Min, _shapeEdit.Max);
        }, "A cell narrower on each side", "GhostButton"));
        size.AddChild(Ui.Small("  top"));
        size.AddChild(Ui.Button("+", () => ShapeSize(3, 1), "Taller (or drag the top handle)", "GhostButton"));
        size.AddChild(Ui.Button("−", () => ShapeSize(3, -1), "Lower", "GhostButton"));
        col.AddChild(size);

        HBoxContainer opts = Ui.Row(6);
        _shapeHollow = Ui.Button("HOLLOW", () =>
        {
            _shapeEdit.Hollow = !_shapeEdit.Hollow;
            RefreshShape();
        }, "A skin one block thick round whatever is inside (lighter), or solid through", "Pill");
        _shapeHollow.ToggleMode = true;
        opts.AddChild(_shapeHollow);
        _shapeMirror = Ui.Button("BOTH SIDES", () =>
        {
            _shapeEdit.Mirror = !_shapeEdit.Mirror;
            RefreshShape();
        }, "Build it again, mirrored, on the other side (for a shape off to one side, like a strake or a nacelle)", "Pill");
        _shapeMirror.ToggleMode = true;
        opts.AddChild(_shapeMirror);
        opts.AddChild(Ui.Spacer());
        opts.AddChild(Ui.Small("Flat row"));
        void Flat(int step)
        {
            BlueprintShape s = _shapeEdit;
            int row = s.FlatRow < 0 ? (step > 0 ? s.Min.Y : s.Max.Y) : s.FlatRow + step;
            s.FlatRow = row < s.Min.Y || row > s.Max.Y ? -1 : row;
            RefreshShape();
        }

        opts.AddChild(Ui.Button("◀", () => Flat(-1), "A row left uncarved the whole length, so wings and strakes attached along it meet a flat side", "GhostButton"));
        _shapeFlatLabel = Ui.Value("none");
        opts.AddChild(_shapeFlatLabel);
        opts.AddChild(Ui.Button("▶", () => Flat(1), "A row left uncarved the whole length, so wings and strakes attached along it meet a flat side", "GhostButton"));
        col.AddChild(opts);

        _shapeCount = Ui.Small("");
        col.AddChild(_shapeCount);
        HBoxContainer act = Ui.Row(8);
        act.AddChild(Ui.Button("DELETE", DeleteShape, "Take the shape and all its blocks away", "GhostButton"));
        act.AddChild(Ui.Button("BAKE", BakeShape, "Turn it into plain blocks you can change one by one (it stops being a shape)", "GhostButton"));
        act.AddChild(Ui.Spacer());
        act.AddChild(Ui.Button("PUT BACK · ESC", CancelShape, "Undo these changes and close", "GhostButton"));
        act.AddChild(Ui.Button("KEEP · ENTER", FinishShape, "Keep the shape as it is now (Ctrl+Z still takes it back)"));
        col.AddChild(act);
        return panel;
    }
}
