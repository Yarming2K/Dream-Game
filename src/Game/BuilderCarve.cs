using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The carve tool: drag out a box round part of a design (a turret, a hull, a nose, a bow) and its plating is cut to
/// rounded or bevelled edges of any size (see <see cref="Carver"/>). A panel sets the shape, which edges, and how far
/// the cut reaches; the design shows the result as you change them. Enter keeps it (one undo step), Esc puts it back.
/// </summary>
public partial class Builder
{
    /// <summary>Which edges of the box the carve cuts.</summary>
    private enum CarveEdges
    {
        Open,
        TopAndUpright,
        Top,
        Upright,
        Front,
        Back,
        Sides,
    }

    private static readonly string[] CarveEdgeNames =
    {
        "every open edge", "top and upright edges", "top edges", "upright edges", "front edges", "back edges", "side edges",
    };

    private bool _carving;
    private Int3 _carveLo, _carveHi;
    private bool _carveMirrored;
    private bool[] _carveOpen;
    private readonly Dictionary<Int3, BlueprintBlock> _carveBefore = new();
    private CarveKind _carveKind = CarveKind.Round;
    private CarveEdges _carveEdges = CarveEdges.Open;
    private int _carveDown = 1, _carveIn = 2, _carveStretch = 1;
    private PanelContainer _carvePanel;
    private Label _carveTitle, _carveDownLabel, _carveInLabel, _carveStretchLabel, _carveEdgesLabel, _carveCount;
    private Button _carveRound, _carveSlope;

    /// <summary>Starts carving the box: remembers what's in it (and in its mirror image), then shows the first cut.</summary>
    private void StartCarve(Int3 lo, Int3 hi)
    {
        _carveLo = lo;
        _carveHi = hi;
        Int3 mlo = new(-hi.X, lo.Y, lo.Z), mhi = new(-lo.X, hi.Y, hi.Z);
        _carveMirrored = _mirror && (mhi.X < lo.X || mlo.X > hi.X);
        _carveBefore.Clear();
        foreach ((Int3 a, Int3 b) in CarveBoxes())
            for (int x = a.X; x <= b.X; x++)
            for (int y = a.Y; y <= b.Y; y++)
            for (int z = a.Z; z <= b.Z; z++)
                if (_cells.TryGetValue(new Int3(x, y, z), out BlueprintBlock bb) && bb.Cell == new Int3(x, y, z))
                    _carveBefore[bb.Cell] = bb;
        if (!_carveBefore.Values.Any(b => b.Shape == 0 && Carver.CanCarve(DefOf(b))))
        {
            Toast("Nothing to carve in that box: carving cuts plain plating (armor, airframe, glazing, concrete...).");
            Sfx.Play2D(this, SoundId.Error, -8f);
            return;
        }

        _carveOpen = Carver.OpenEdges(_cells, lo, hi);
        Int3 dims = hi - lo + new Int3(1, 1, 1);
        // Sensible first sizes for the box: a cell or two, never past half of it.
        _carveDown = Math.Clamp(dims.Y / 3, 1, 4);
        _carveIn = Math.Clamp(Math.Min(dims.X, dims.Z) / 3, 1, 4);
        _carveStretch = 1;
        _carving = true;
        _carvePanel.Visible = true;
        _carveTitle.Text = $"CARVE   {dims.X} × {dims.Y} × {dims.Z}";
        Toast("Carving: pick the shape, the edges and how far it cuts. The design shows it as you go. Enter keeps it, Esc puts it back.");
        RefreshCarve();
    }

    private IEnumerable<(Int3, Int3)> CarveBoxes()
    {
        yield return (_carveLo, _carveHi);
        if (_carveMirrored) yield return (new Int3(-_carveHi.X, _carveLo.Y, _carveLo.Z), new Int3(-_carveLo.X, _carveHi.Y, _carveHi.Z));
    }

    /// <summary>Whether an edge is one the chosen set cuts.</summary>
    private bool CarveWants(int e)
    {
        (Int3 a, Int3 b) = BoxEdges.Faces[e];
        bool front = a == Int3.Forward || b == Int3.Forward, back = a == Int3.Back || b == Int3.Back;
        return _carveEdges switch
        {
            CarveEdges.Open => _carveOpen[e],
            CarveEdges.TopAndUpright => BoxEdges.IsTop(e) || BoxEdges.IsUpright(e),
            CarveEdges.Top => BoxEdges.IsTop(e),
            CarveEdges.Upright => BoxEdges.IsUpright(e),
            CarveEdges.Front => front,
            CarveEdges.Back => back,
            _ => !BoxEdges.IsUpright(e) && !front && !back,
        };
    }

    /// <summary>The carve the panel describes: top and bottom edges cut down by Down and in by In; edges on the front and back reach In × Stretch back.</summary>
    private BoxCarve CurrentCarve()
    {
        var carve = new BoxCarve();
        for (int e = 0; e < BoxEdges.Count; e++)
        {
            if (!CarveWants(e)) continue;
            (Int3 a, Int3 b) = BoxEdges.Faces[e];
            bool alongLength = b == Int3.Forward || b == Int3.Back;
            int reachB = alongLength ? _carveIn * _carveStretch : _carveIn;
            carve.Set(e, _carveKind, BoxEdges.IsUpright(e) ? _carveIn : _carveDown, reachB);
        }

        return carve;
    }

    /// <summary>Puts the box back as it was, then cuts it as the panel says.</summary>
    private void RefreshCarve()
    {
        if (!_carving) return;
        RestoreCarveBoxes();
        BoxCarve carve = CurrentCarve();
        int changed = 0;
        bool first = true;
        foreach ((Int3 a, Int3 b) in CarveBoxes())
        {
            // (A shape's blocks are left to the shape: carving them here would be undone the next time it's remade.)
            var plain = new Dictionary<Int3, BlueprintBlock>();
            for (int x = a.X; x <= b.X; x++)
            for (int y = a.Y; y <= b.Y; y++)
            for (int z = a.Z; z <= b.Z; z++)
                if (_cells.TryGetValue(new Int3(x, y, z), out BlueprintBlock pb) && pb.Shape == 0)
                    plain[new Int3(x, y, z)] = pb;
            foreach (Carver.Change ch in Carver.Plan(plain, a, b, first ? carve : carve.MirroredX()))
            {
                SetCell(ch.Cell, ch.New, false);
                changed++;
            }

            first = false;
        }

        _carveRound.SetPressedNoSignal(_carveKind == CarveKind.Round);
        _carveSlope.SetPressedNoSignal(_carveKind == CarveKind.Slope);
        _carveDownLabel.Text = $"{_carveDown}";
        _carveInLabel.Text = $"{_carveIn}";
        _carveStretchLabel.Text = $"× {_carveStretch}";
        _carveEdgesLabel.Text = CarveEdgeNames[(int)_carveEdges];
        _carveCount.Text = changed == 0 ? "the cut misses the plating: make it bigger, or pick other edges"
            : $"{changed} block(s) reshaped · {_carveDown * Conv.CS:0.#} m down, {_carveIn * Conv.CS:0.#} m in";
    }

    private void RestoreCarveBoxes()
    {
        foreach ((Int3 a, Int3 b) in CarveBoxes())
            for (int x = a.X; x <= b.X; x++)
            for (int y = a.Y; y <= b.Y; y++)
            for (int z = a.Z; z <= b.Z; z++)
            {
                var c = new Int3(x, y, z);
                _carveBefore.TryGetValue(c, out BlueprintBlock was);
                _blocks.TryGetValue(c, out BlueprintBlock now);
                if (!ReferenceEquals(was, now)) SetCell(c, was, false);
            }
    }

    /// <summary>Keeps the carve: one step to undo.</summary>
    private void FinishCarve()
    {
        if (!_carving) return;
        var changes = new List<Change>();
        foreach ((Int3 c, BlueprintBlock was) in _carveBefore)
        {
            _blocks.TryGetValue(c, out BlueprintBlock now);
            if (!ReferenceEquals(was, now)) changes.Add(new Change { Cell = c, Before = was, After = now });
        }

        EndCarve();
        Commit(changes);
        if (changes.Count > 0) Sfx.Play2D(this, SoundId.PlaceHeavy, -4f, 0.8f);
        Toast(changes.Count > 0 ? $"Carved {changes.Count:N0} block(s). Ctrl+Z takes it back." : "Nothing changed.");
    }

    private void CancelCarve()
    {
        if (!_carving) return;
        RestoreCarveBoxes();
        EndCarve();
        Toast("Carve put back.");
    }

    private void EndCarve()
    {
        _carving = false;
        _carveBefore.Clear();
        if (_carvePanel != null) _carvePanel.Visible = false;
    }

    private void CarveAdjust(ref int value, int step, int min, int max)
    {
        value = Math.Clamp(value + step, min, max);
        Sfx.Play2D(this, SoundId.Tick, -8f, 1f + 0.03f * value);
        RefreshCarve();
    }

    /// <summary>The carve panel: the shape, the edges, how far it cuts, and keep or put back.</summary>
    private PanelContainer BuildCarvePanel()
    {
        PanelContainer panel = Ui.Card();
        panel.Visible = false;
        VBoxContainer col = Ui.Column(6);
        panel.AddChild(col);
        _carveTitle = Ui.Caption("Carve");
        col.AddChild(_carveTitle);

        HBoxContainer shape = Ui.Row(6);
        _carveRound = Ui.Button("ROUND", () =>
        {
            _carveKind = CarveKind.Round;
            RefreshCarve();
        }, "Round the edges off: quarter circles (or ellipses), and domes where three meet", "Pill");
        _carveSlope = Ui.Button("BEVEL", () =>
        {
            _carveKind = CarveKind.Slope;
            RefreshCarve();
        }, "Cut the edges off flat: one slope from face to face, any angle", "Pill");
        _carveRound.ToggleMode = _carveSlope.ToggleMode = true;
        shape.AddChild(_carveRound);
        shape.AddChild(_carveSlope);
        shape.AddChild(Ui.Spacer());
        shape.AddChild(Ui.Small("Edges"));
        _carveEdgesLabel = Ui.Value("every open edge");
        shape.AddChild(Ui.Button("◀", () =>
        {
            _carveEdges = (CarveEdges)(((int)_carveEdges + 6) % 7);
            RefreshCarve();
        }, "Which edges to cut", "GhostButton"));
        shape.AddChild(_carveEdgesLabel);
        shape.AddChild(Ui.Button("▶", () =>
        {
            _carveEdges = (CarveEdges)(((int)_carveEdges + 1) % 7);
            RefreshCarve();
        }, "Which edges to cut", "GhostButton"));
        col.AddChild(shape);

        HBoxContainer sizes = Ui.Row(6);
        Label Num(out Label l)
        {
            l = Ui.Value("1");
            l.CustomMinimumSize = new Vector2(26, 0);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            return l;
        }

        sizes.AddChild(Ui.Small("Down"));
        sizes.AddChild(Ui.Button("−", () => CarveAdjust(ref _carveDown, -1, 1, 16), "How far the cut reaches down from the top (and up from the bottom), in cells", "GhostButton"));
        sizes.AddChild(Num(out _carveDownLabel));
        sizes.AddChild(Ui.Button("+", () => CarveAdjust(ref _carveDown, 1, 1, 16), "How far the cut reaches down from the top (and up from the bottom), in cells", "GhostButton"));
        sizes.AddChild(Ui.Small("   In"));
        sizes.AddChild(Ui.Button("−", () => CarveAdjust(ref _carveIn, -1, 1, 16), "How far the cut reaches in from the sides, front and back, in cells", "GhostButton"));
        sizes.AddChild(Num(out _carveInLabel));
        sizes.AddChild(Ui.Button("+", () => CarveAdjust(ref _carveIn, 1, 1, 16), "How far the cut reaches in from the sides, front and back, in cells", "GhostButton"));
        sizes.AddChild(Ui.Small("   Front/back"));
        sizes.AddChild(Ui.Button("−", () => CarveAdjust(ref _carveStretch, -1, 1, 4), "Stretch the cut along the length: a long glacis, a pointed bow", "GhostButton"));
        sizes.AddChild(Num(out _carveStretchLabel));
        sizes.AddChild(Ui.Button("+", () => CarveAdjust(ref _carveStretch, 1, 1, 4), "Stretch the cut along the length: a long glacis, a pointed bow", "GhostButton"));
        col.AddChild(sizes);

        _carveCount = Ui.Small("");
        col.AddChild(_carveCount);
        HBoxContainer act = Ui.Row(8);
        act.AddChild(Ui.Spacer());
        act.AddChild(Ui.Button("PUT BACK · ESC", CancelCarve, "Undo this carve and close", "GhostButton"));
        act.AddChild(Ui.Button("KEEP · ENTER", FinishCarve, "Keep the carve (Ctrl+Z still takes it back)"));
        col.AddChild(act);
        return panel;
    }
}
