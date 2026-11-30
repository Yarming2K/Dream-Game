using System;
using System.Collections.Generic;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Draws a lot of blocks cheaply, for the builder: blocks are grouped into chunks of 16³ cells, and each
/// chunk draws one MultiMesh per mesh and material. Plain armor, frames and gas cells are merged into
/// continuous hull surfaces, as in the game. Changing a block only redraws its chunk and the chunks of
/// its neighbors, at most once a frame, so editing stays quick even on a 300 m design.
/// </summary>
public partial class BatchedBlocks : Node3D
{
    private const int ChunkSize = 16;

    private struct Entry
    {
        public BlockDef Def;
        public int Orientation;
        public float Caliber;
        /// <summary>An overlay over it: 0 none, 1 <see cref="TintOverlay"/> (not attached), 2 <see cref="FloatOverlay"/> (only just touching).</summary>
        public byte Tint;

        public readonly bool Tinted => Tint != 0;
    }

    private readonly Dictionary<Int3, Entry> _entries = new();
    private readonly Dictionary<Int3, Int3> _owner = new();
    private readonly Dictionary<Int3, HashSet<Int3>> _chunks = new();
    private readonly Dictionary<Int3, Node3D> _chunkNodes = new();
    private readonly HashSet<Int3> _dirty = new();
    private readonly List<BlockDef> _surfaceDefs = new();
    private readonly Dictionary<BlockDef, int> _surfaceIndex = new();

    /// <summary>Draw builder markers (facing arrows) on the blocks.</summary>
    public bool Hints = true;

    private Livery _livery;
    private float? _waterline;
    private bool _armorView;

    /// <summary>
    /// Armor view: every block colored by how thick its armor is (grey for parts that aren't armor), so
    /// thin spots stand out.
    /// </summary>
    public bool ArmorView
    {
        get => _armorView;
        set
        {
            if (value == _armorView) return;
            _armorView = value;
            foreach (Int3 key in _chunks.Keys) _dirty.Add(key);
        }
    }

    private bool _dragView;
    private Dictionary<Int3, (float Front, float Back)> _dragFaces = new();

    /// <summary>
    /// Flight view: every face that meets the air head on or leaves it behind colored by the drag it makes (see
    /// <see cref="VehicleAnalysis.DragFaces"/>), everything else plain grey, so a designer sees where the drag is.
    /// </summary>
    public bool DragView
    {
        get => _dragView;
        set
        {
            if (value == _dragView) return;
            _dragView = value;
            foreach (Int3 key in _chunks.Keys) _dirty.Add(key);
        }
    }

    /// <summary>The faces that meet the air, from the design's analysis; while the flight view is on, redraws what changed.</summary>
    public void SetDragFaces(Dictionary<Int3, (float Front, float Back)> faces)
    {
        Dictionary<Int3, (float Front, float Back)> old = _dragFaces;
        _dragFaces = new Dictionary<Int3, (float Front, float Back)>(faces);
        if (!_dragView) return;
        void Touch(Int3 c)
        {
            if (_owner.TryGetValue(c, out Int3 a)) _dirty.Add(ChunkOf(a));
        }

        foreach ((Int3 c, var v) in _dragFaces)
            if (!old.TryGetValue(c, out var was) || was != v) Touch(c);
        foreach (Int3 c in old.Keys)
            if (!_dragFaces.ContainsKey(c)) Touch(c);
    }

    /// <summary>Plain grey for the flight view's faces that make no drag of their own.</summary>
    public static readonly Color DragPlain = new(0.36f, 0.39f, 0.43f);

    /// <summary>
    /// The flight view's color for a face's drag against a flat face (the legend uses the same): green when it's
    /// streamlined (a radar nose, a seeker), through yellow for rounded and orange for sloped, to red for flat.
    /// </summary>
    public static Color DragColor(float k)
    {
        (float at, Color c)[] stops =
        {
            (0.2f, new Color(0.15f, 0.8f, 0.35f)), (0.45f, new Color(0.95f, 0.82f, 0.18f)),
            (0.7f, new Color(1f, 0.5f, 0.12f)), (1f, new Color(0.95f, 0.16f, 0.12f)),
        };
        if (k <= stops[0].at) return stops[0].c;
        for (int i = 1; i < stops.Length; i++)
            if (k <= stops[i].at) return stops[i - 1].c.Lerp(stops[i].c, (k - stops[i - 1].at) / (stops[i].at - stops[i - 1].at));
        return stops[^1].c;
    }

    private static readonly Dictionary<int, StandardMaterial3D> DragMats = new();

    /// <summary>A part's flight-view material: its drag color (in twentieths), or plain grey (k below 0).</summary>
    private static StandardMaterial3D DragMaterial(float k)
    {
        int key = k < 0 ? -1 : (int)MathF.Round(k * 20f);
        if (DragMats.TryGetValue(key, out StandardMaterial3D m)) return m;
        m = new StandardMaterial3D { AlbedoColor = key < 0 ? DragPlain : DragColor(key / 20f), Roughness = 0.7f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        DragMats[key] = m;
        return m;
    }

    private static StandardMaterial3D _dragHull;

    /// <summary>The flight view's hull material: the colors are in the mesh, one per corner (see <see cref="DragTint"/>).</summary>
    private static StandardMaterial3D DragHullMaterial() => _dragHull ??= new StandardMaterial3D
    {
        AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 0.75f, Metallic = 0f,
    };

    /// <summary>A part's drag in the flight view: the most any cell it fills makes at the front or back, or -1.</summary>
    private float DragOfBlock(Int3 anchor, in Entry e)
    {
        float k = -1;
        foreach (Int3 c in Footprint.Cells(e.Def, anchor, e.Orientation))
            if (_dragFaces.TryGetValue(c, out var f)) k = MathF.Max(k, MathF.Max(f.Front, f.Back));
        return k;
    }

    /// <summary>
    /// The flight view's color at a corner of the hull surface: a face turned forward at the front of its column,
    /// or back at the back of it, takes its drag color (blending in as the surface turns to face that way); the
    /// rest stays grey.
    /// </summary>
    private Color DragTint(System.Numerics.Vector3 p, System.Numerics.Vector3 n)
    {
        float cs = Conv.CS;
        var cell = new Int3((int)MathF.Round((p.X - n.X * 0.06f) / cs), (int)MathF.Round((p.Y - n.Y * 0.06f) / cs), (int)MathF.Round((p.Z - n.Z * 0.06f) / cs));
        if (!_dragFaces.TryGetValue(cell, out var f)) return DragPlain;
        if (n.Z < -0.1f && f.Front >= 0) return DragPlain.Lerp(DragColor(f.Front), Mathf.SmoothStep(0.1f, 0.5f, -n.Z));
        if (n.Z > 0.1f && f.Back >= 0) return DragPlain.Lerp(DragColor(f.Back), Mathf.SmoothStep(0.1f, 0.5f, n.Z));
        return DragPlain;
    }

    /// <summary>The armor view's color for a thickness (the legend uses the same).</summary>
    public static Color ArmorColor(float mm)
    {
        (float at, Color c)[] stops =
        {
            (0f, new Color(0.3f, 0.3f, 0.32f)), (25f, new Color(0.25f, 0.5f, 0.95f)), (50f, new Color(0.3f, 0.8f, 0.45f)),
            (80f, new Color(0.95f, 0.82f, 0.25f)), (110f, new Color(1f, 0.5f, 0.15f)), (200f, new Color(0.9f, 0.15f, 0.15f)),
        };
        if (mm <= 0) return stops[0].c;
        for (int i = 1; i < stops.Length; i++)
            if (mm <= stops[i].at) return stops[i - 1].c.Lerp(stops[i].c, (mm - stops[i - 1].at) / (stops[i].at - stops[i - 1].at));
        return stops[^1].c;
    }

    private static readonly Dictionary<string, StandardMaterial3D> ArmorMats = new();

    private static StandardMaterial3D ArmorMaterial(BlockDef def, bool plating)
    {
        string key = $"{def.Id}:{plating}";
        if (ArmorMats.TryGetValue(key, out StandardMaterial3D m)) return m;
        Color c = def.IsArmorLike ? ArmorColor(def.ArmorMm) : new Color(0.24f, 0.24f, 0.25f);
        m = new StandardMaterial3D
        {
            AlbedoColor = c, Roughness = 0.7f, Metallic = 0.1f, VertexColorUseAsAlbedo = plating,
            CullMode = plating ? BaseMaterial3D.CullModeEnum.Back : BaseMaterial3D.CullModeEnum.Disabled,
        };
        return ArmorMats[key] = m;
    }

    /// <summary>Shows the design in a paint job (null or factory for the blocks' own colors); for ships, with the ship rules at <paramref name="waterline"/>.</summary>
    public void SetPaint(Livery livery, float? waterline)
    {
        Livery l = livery != null && !livery.IsFactory ? livery : null;
        float? w = l != null ? waterline : null;
        if (l == _livery && System.Nullable.Equals(w, _waterline)) return;
        _livery = l;
        _waterline = w;
        foreach (Int3 key in _chunks.Keys) _dirty.Add(key);
    }

    public Material TintOverlay;

    /// <summary>The overlay over parts that only just touch the rest (they look as if they float).</summary>
    public Material FloatOverlay;

    public int Count => _entries.Count;

    private static Int3 ChunkOf(Int3 c)
    {
        static int F(int a) => a >= 0 ? a / ChunkSize : -((-a + ChunkSize - 1) / ChunkSize);
        return new Int3(F(c.X), F(c.Y), F(c.Z));
    }

    /// <summary>Blocks drawn as part of a merged hull surface (tinted ones stay separate so the tint shows).</summary>
    private static bool Merges(in Entry e) => !e.Tinted && BlockModels.IsSurface(e.Def);

    private sealed class Grid : IHullGrid
    {
        private readonly BatchedBlocks _b;
        public Grid(BatchedBlocks b) => _b = b;

        private bool At(Int3 c, out Int3 anchor, out Entry e)
        {
            e = default;
            return _b._owner.TryGetValue(c, out anchor) && _b._entries.TryGetValue(anchor, out e);
        }

        public int SurfaceAt(Int3 c) => At(c, out _, out Entry e) && Merges(e) ? _b.SurfaceIndex(e.Def) : -1;
        public int PanelAt(Int3 c) => At(c, out Int3 a, out _) ? GridView.Panel(a) : 0;
        public bool CoversFace(Int3 c, Int3 dir) => At(c, out _, out Entry e) && BlockVisuals.CoversFace(e.Def, e.Orientation, dir);
        public bool Occupied(Int3 c) => _b._owner.ContainsKey(c);
        public float BevelOf(int material) => BlockModels.SurfaceBevel(_b._surfaceDefs[material]);

        public BlockShape ShapeAt(Int3 c, out int orientation)
        {
            bool ok = At(c, out _, out Entry e);
            orientation = ok ? e.Orientation : 0;
            return ok ? e.Def.Shape : BlockShape.Cube;
        }
    }

    private int SurfaceIndex(BlockDef def)
    {
        def = BlockModels.SurfaceDefOf(def);
        if (_surfaceIndex.TryGetValue(def, out int i)) return i;
        _surfaceDefs.Add(def);
        return _surfaceIndex[def] = _surfaceDefs.Count - 1;
    }

    /// <summary>What's in a cell and how it's turned, or nothing (for working out joints).</summary>
    private Placed DefAt(Int3 c) => _owner.TryGetValue(c, out Int3 a) && _entries.TryGetValue(a, out Entry e) ? new Placed(e.Def, e.Orientation) : default;

    public void Set(Int3 anchor, BlockDef def, int orientation, float caliber = 76f, bool tinted = false)
    {
        if (_entries.ContainsKey(anchor)) Remove(anchor);
        var e = new Entry { Def = def, Orientation = orientation, Caliber = caliber, Tint = (byte)(tinted ? 1 : 0) };
        _entries[anchor] = e;
        foreach (Int3 c in Footprint.Cells(def, anchor, orientation)) _owner[c] = anchor;
        Int3 key = ChunkOf(anchor);
        if (!_chunks.TryGetValue(key, out HashSet<Int3> set)) _chunks[key] = set = new HashSet<Int3>();
        set.Add(anchor);
        _dirty.Add(key);
        TouchNeighbors(def, anchor, orientation);
    }

    public void Remove(Int3 anchor)
    {
        if (!_entries.Remove(anchor, out Entry e)) return;
        foreach (Int3 c in Footprint.Cells(e.Def, anchor, e.Orientation))
            if (_owner.TryGetValue(c, out Int3 a) && a == anchor) _owner.Remove(c);
        Int3 key = ChunkOf(anchor);
        if (_chunks.TryGetValue(key, out HashSet<Int3> set)) set.Remove(anchor);
        _dirty.Add(key);
        TouchNeighbors(e.Def, anchor, e.Orientation);
    }

    /// <summary>Marks the chunks of every block next to this one for redrawing (their surfaces depend on it).</summary>
    private void TouchNeighbors(BlockDef def, Int3 anchor, int orientation)
    {
        foreach (Int3 c in Footprint.Cells(def, anchor, orientation))
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
            if (_owner.TryGetValue(c + new Int3(x, y, z), out Int3 a) && a != anchor)
                _dirty.Add(ChunkOf(a));
    }

    public void SetCaliber(Int3 anchor, float caliber)
    {
        if (!_entries.TryGetValue(anchor, out Entry e) || Mathf.Abs(e.Caliber - caliber) < 0.1f) return;
        e.Caliber = caliber;
        _entries[anchor] = e;
        _dirty.Add(ChunkOf(anchor));
    }

    public void SetTint(Int3 anchor, bool tinted) => SetTint(anchor, (byte)(tinted ? 1 : 0));

    /// <summary>Puts an overlay over a block: 0 none, 1 not attached (red), 2 only just touching (yellow).</summary>
    public void SetTint(Int3 anchor, byte tint)
    {
        if (!_entries.TryGetValue(anchor, out Entry e) || e.Tint == tint) return;
        e.Tint = tint;
        _entries[anchor] = e;
        _dirty.Add(ChunkOf(anchor));
        if (BlockModels.IsSurface(e.Def)) TouchNeighbors(e.Def, anchor, e.Orientation);
    }

    public void Clear()
    {
        foreach (Int3 key in _chunks.Keys) _dirty.Add(key);
        _entries.Clear();
        _owner.Clear();
        foreach (HashSet<Int3> set in _chunks.Values) set.Clear();
    }

    public override void _Process(double delta) => Flush();

    public void Flush()
    {
        if (_dirty.Count == 0) return;
        foreach (Int3 key in _dirty) Rebuild(key);
        _dirty.Clear();
    }

    private void Rebuild(Int3 key)
    {
        if (!_chunkNodes.TryGetValue(key, out Node3D node))
        {
            node = new Node3D { Name = $"Chunk{key.X}_{key.Y}_{key.Z}" };
            AddChild(node);
            _chunkNodes[key] = node;
        }

        foreach (Node child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }

        if (!_chunks.TryGetValue(key, out HashSet<Int3> anchors) || anchors.Count == 0) return;
        var groups = new Dictionary<(Mesh, Material, byte), List<(Transform3D xf, int o)>>();
        var surface = new List<Int3>();
        foreach (Int3 a in anchors)
        {
            Entry e = _entries[a];
            if (Merges(e))
            {
                surface.AddRange(Footprint.Cells(e.Def, a, e.Orientation));
                continue;
            }

            Transform3D at = Conv.BlockTransform(a, e.Orientation);
            float dragK = _dragView ? DragOfBlock(a, e) : -1;
            void AddPart(Mesh mesh, Material own, Transform3D local, Paint finish)
            {
                Material mat = _dragView ? DragMaterial(dragK)
                    : _armorView ? ArmorMaterial(e.Def, false)
                    : _livery != null && Liveries.Paints(e.Def, finish) ? Paintwork.Part(e.Def, _livery, finish == Paint.SelfDark, _waterline) : own;
                var gk = (mesh, mat, e.Tint);
                if (!groups.TryGetValue(gk, out List<(Transform3D, int)> list)) groups[gk] = list = new List<(Transform3D, int)>();
                list.Add((at * local, e.Orientation));
            }

            foreach ((Mesh mesh, Material own, Transform3D local, Paint finish) in BlockVisuals.PartsOf(e.Def, e.Caliber, Hints))
                AddPart(mesh, own, local, finish);
            foreach (ModelPart jp in Joints.For(e.Def, a, e.Orientation, e.Caliber, DefAt))
            {
                (Mesh jm, Material jmat, Transform3D jx, Paint jf) = BlockVisuals.PartOf(e.Def, jp);
                AddPart(jm, jmat, jx, jf);
            }
        }

        foreach (((Mesh mesh, Material mat, byte tint), List<(Transform3D xf, int o)> xfs) in groups)
        {
            bool painted = mat is ShaderMaterial;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = painted, Mesh = mesh, InstanceCount = xfs.Count };
            for (int i = 0; i < xfs.Count; i++)
            {
                mm.SetInstanceTransform(i, xfs[i].xf);
                if (painted) mm.SetInstanceCustomData(i, Paintwork.PartData(xfs[i].xf, xfs[i].o));
            }

            var mmi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat };
            Material overlay = tint == 1 ? TintOverlay : tint == 2 ? FloatOverlay : null;
            if (overlay != null) mmi.MaterialOverlay = overlay;
            if (mat is StandardMaterial3D sm && sm.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded)
                mmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            node.AddChild(mmi);
        }

        if (surface.Count == 0) return;
        foreach ((int mat, HullMesher.Surface s) in HullMesher.Build(surface, new Grid(this), Conv.CS))
        {
            if (s.Indices.Count == 0) continue;
            BlockDef def = _surfaceDefs[mat];
            Material m = _dragView ? DragHullMaterial()
                : _armorView ? ArmorMaterial(def, true)
                : def.Glass ? Paintwork.Glass(def, _livery, plating: true)
                : _livery != null && !def.Unpainted ? Paintwork.Plating(def, _livery, _waterline) : BlockVisuals.SurfaceMaterial(def);
            var hull = new MeshInstance3D { Mesh = _dragView ? BlockVisuals.HullMesh(s, DragTint) : BlockVisuals.HullMesh(s), MaterialOverride = m };
            node.AddChild(hull);
        }
    }
}
