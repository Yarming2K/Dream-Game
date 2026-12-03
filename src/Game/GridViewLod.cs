using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Two things that keep a hundred vehicles affordable to draw:
/// <list type="bullet">
/// <item><b>Shared looks.</b> Vehicles built from the same design start out with the very same meshes, so
/// they share them instead of each building and storing its own. A vehicle only gets meshes of its own for
/// the parts of it that get damaged.</item>
/// <item><b>A far model.</b> Each section (hull, turret, gun) also gets a single low-detail mesh: its plating
/// as flat panels and its other parts in simple shapes, in their own colors, drawn in one go. Past a
/// distance that depends on the vehicle's size the detailed batches are switched off and the far model is
/// shown instead, so a tank on the horizon costs a few draw calls instead of dozens. The far model sits a
/// few centimeters inside the real surface, so where the two overlap during the switch the detailed one
/// is the one you see. It's rebuilt (now and then, and only while it's being looked at) after damage.</item>
/// <item><b>Far models by the chunk, for big machines.</b> A section longer than a couple of chunks (a
/// battleship's hull, a long fort wall) gets a far model for each 8 m chunk instead of one for the whole,
/// and each chunk switches on its own distance. So the far end of a 300 m ship is drawn simply while the
/// end you're standing on is in full detail, and damage only redoes the far model of the chunk it hit.</item>
/// <item><b>Detail by size.</b> Small parts (bolts, rails, handles, fittings) are drawn out to 90 m and
/// interior items (bunks, lockers, lamps, consoles) out to 45 m: past that they're a pixel or behind a
/// wall. Neither casts a shadow.</item>
/// </list>
/// </summary>
public sealed partial class GridView
{
    /// <summary>How far a batch stays drawn: to the far model's distance, or less for small parts and interior items.</summary>
    private enum Tier { Normal, Small, Inside }

    private const float SmallRangeM = 90f, InsideRangeM = 45f;

    /// <summary>A chunk of a big section switches to its far model about this far away (it's 8 m across).</summary>
    private const float ChunkLodM = 280f, ChunkHalfM = 8f;

    private static Tier TierOf(BlockDef def) => def.Kind switch
    {
        BlockKind.Bunk or BlockKind.FirstAid or BlockKind.Locker or BlockKind.Workbench or BlockKind.Lamp or BlockKind.CommandConsole => Tier.Inside,
        BlockKind.Detail or BlockKind.Stairs or BlockKind.SupplyCrate or BlockKind.DriverSeat or BlockKind.GunnerSeat or BlockKind.CommanderSeat
            or BlockKind.Loader or BlockKind.AmmoFeed => Tier.Small,
        _ => Tier.Normal,
    };

    private static readonly Dictionary<Mesh, Aabb> MeshBoxes = new();

    /// <summary>A part under 14 cm across, once placed.</summary>
    private static bool IsSmall(Mesh mesh, in Transform3D local)
    {
        if (!MeshBoxes.TryGetValue(mesh, out Aabb box)) MeshBoxes[mesh] = box = mesh.GetAabb();
        Vector3 size = (local * box).Size;
        return Mathf.Max(size.X, Mathf.Max(size.Y, size.Z)) < 0.14f;
    }

    private sealed class Piece
    {
        public Resource Res;
        public Material Mat;
        public bool ShadowOff;
        public Tier Tier;

        public GeometryInstance3D Instance() => Res is MultiMesh mm
            ? new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Mat, CastShadow = ShadowOff ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On }
            : new MeshInstance3D { Mesh = (Mesh)Res, MaterialOverride = Mat, CastShadow = ShadowOff ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On };
    }

    private sealed class SharedLook
    {
        public readonly Dictionary<(int, Int3), List<Piece>> Chunks = new();
        public readonly Dictionary<int, ArrayMesh> Far = new();
        public readonly Dictionary<(int, Int3), ArrayMesh> ChunkFar = new();

        /// <summary>Every piece made (the first machine's look built all of it).</summary>
        public bool Complete;
    }

    private static readonly ConditionalWeakTable<object, SharedLook> SharedLooks = new();
    private static readonly Dictionary<Mesh, (Vector3[] v, Vector3[] n, int[] i)> MeshData = new();
    private static StandardMaterial3D _farMaterial;

    private SharedLook _shared;

    /// <summary>The first machine of its design: it makes the meshes the others share.</summary>
    private bool _sharedFresh;
    private bool _building;
    private bool _lod;
    private float _nearEnd, _farBegin;
    private MeshInstance3D[] _far;
    private bool[] _farDirty;
    private bool[] _chunked;
    private readonly Dictionary<(int, Int3), MeshInstance3D> _chunkFar = new();
    private readonly HashSet<Chunk> _farDirtyChunks = new();
    private bool _farTimer;
    private ulong _farBuiltMs;

    /// <summary>Beyond about this distance from the camera the far model takes over.</summary>
    public float LodDistance { get; private set; }

    /// <summary>
    /// Stretches every switch distance (looking through a zoomed sight makes far things big on screen, so
    /// they need their detail further out). Apply a change with <see cref="RefreshLod"/>.
    /// </summary>
    public static float LodScale = 1f;

    private readonly List<(GeometryInstance3D g, float end)> _nearNodes = new();
    private float _appliedScale = 1f;

    private void SetupLod(object shareKey, bool lod)
    {
        _lod = lod;
        _appliedScale = LodScale;
        if (shareKey != null)
        {
            _sharedFresh = !SharedLooks.TryGetValue(shareKey, out _);
            _shared = SharedLooks.GetValue(shareKey, _ => new SharedLook());
        }
        if (!lod) return;
        float r = BoundingRadius();
        // Big things are big on screen, but their far model is too: past 8 m across they switch sooner
        // for their size than a tank does.
        LodDistance = Mathf.Clamp(r * (r > 8f ? 25f : 40f), 150f, 1600f);
        _nearEnd = LodDistance + r;
        _farBegin = Mathf.Max(LodDistance - r, 1f);
        _far = new MeshInstance3D[Model.Sections.Count];
        _farDirty = new bool[Model.Sections.Count];
        _chunked = new bool[Model.Sections.Count];
        foreach (Section s in Model.Sections)
        {
            if (s.Cells.Count == 0) continue;
            Int3 size = s.Max - s.Min;
            _chunked[s.Id] = Math.Max(size.X, Math.Max(size.Y, size.Z)) >= 2 * ChunkSize && ChunkLodM < LodDistance;
        }
    }

    /// <summary>How far away a section's detailed parts of a tier stop being drawn.</summary>
    private float NearEnd(int section, Tier tier)
    {
        if (!_lod) return 0f;
        float end = _chunked[section] ? ChunkLodM + ChunkHalfM : _nearEnd;
        return tier switch
        {
            Tier.Small => Mathf.Min(end, SmallRangeM),
            Tier.Inside => Mathf.Min(end, InsideRangeM),
            _ => end,
        };
    }

    /// <summary>Switches the detailed parts under a node off past <paramref name="end"/> meters.</summary>
    private void ApplyNear(Node n, float end)
    {
        if (!_lod) return;
        if (n is GeometryInstance3D g)
        {
            g.VisibilityRangeEnd = end * LodScale;
            g.VisibilityRangeEndMargin = 4f;
            _nearNodes.Add((g, end));
        }

        foreach (Node c in n.GetChildren()) ApplyNear(c, end);
    }

    private void BuildAllFar()
    {
        if (!_lod) return;
        // A big machine the game spawns (a battleship: 150,000 blocks) has its far model built a piece at a time over the
        // next frames, within Pump's budget, like its detailed meshes: built at once it was most of a 1.3 s stall when
        // the battleships arrived in the big drill (the owner's PC; 1.5 s each in a cloud run, nearly all far model).
        bool spread = _staged || SpreadBigBuilds && Model.Blocks.Count >= SpreadFarBlocks;
        var farQueue = _staged ? StagedFar : FarPending;
        // Each section's own blocks, sorted out once: a battleship has 125 sections (its turrets and guns), and each
        // looking through all of the ship's blocks, six times over (a pass per face direction), took most of a second.
        Dictionary<int, List<BlockInstance>> bySection = null;
        foreach (Section s in Model.Sections)
        {
            if (_chunked[s.Id]) continue;
            if (_shared != null && _shared.Far.TryGetValue(s.Id, out ArrayMesh cached))
            {
                SetFar(s.Id, cached);
                continue;
            }

            bySection ??= BlocksBySection();
            List<BlockInstance> own = bySection.TryGetValue(s.Id, out List<BlockInstance> l) ? l : new List<BlockInstance>();
            if (spread)
            {
                farQueue.Enqueue((this, s.Id, null, own));
                LookPieceWaiting();
                continue;
            }

            ArrayMesh mesh = BuildFarMesh(s.Id, own);
            if (_shared != null) _shared.Far[s.Id] = mesh;
            SetFar(s.Id, mesh);
        }

        foreach (Chunk c in _chunks.Values)
        {
            if (!_chunked[c.Section]) continue;
            if (_shared != null && _shared.ChunkFar.TryGetValue(c.Key, out ArrayMesh cached))
            {
                SetChunkFar(c, cached);
                continue;
            }

            if (spread)
            {
                farQueue.Enqueue((this, c.Section, c, null));
                LookPieceWaiting();
                continue;
            }

            ArrayMesh mesh = BuildFarMesh(c.Section, c.Blocks);
            if (_shared != null) _shared.ChunkFar[c.Key] = mesh;
            SetChunkFar(c, mesh);
        }

        _farBuiltMs = Time.GetTicksMsec();
    }

    /// <summary>How many blocks make a machine the game spawns big enough to build its far model over several frames.</summary>
    private const int SpreadFarBlocks = 1500;

    /// <summary>Far models waiting to be built: a whole section's (with its blocks) or one chunk's.</summary>
    private static readonly Queue<(GridView View, int Section, Chunk Chunk, List<BlockInstance> Blocks)> FarPending = new();

    /// <summary>The same for machines waiting off-stage for their looks (built first: see <see cref="StagedPending"/>).</summary>
    private static readonly Queue<(GridView View, int Section, Chunk Chunk, List<BlockInstance> Blocks)> StagedFar = new();

    /// <summary>Builds one waiting far model piece from a queue; false when there are none.</summary>
    private static bool BuildOneFar(Queue<(GridView View, int Section, Chunk Chunk, List<BlockInstance> Blocks)> queue)
    {
        while (queue.Count > 0)
        {
            (GridView v, int section, Chunk c, List<BlockInstance> blocks) = queue.Dequeue();
            v.LookPieceDone();
            if (!GodotObject.IsInstanceValid(v.Body)) continue;
            // (A sister machine that was waiting with it may have made the same piece by now.)
            if (c == null)
            {
                if (v._shared == null || !v._shared.Far.TryGetValue(section, out ArrayMesh mesh))
                {
                    mesh = v.BuildFarMesh(section, blocks);
                    if (v._shared != null) v._shared.Far[section] = mesh;
                }

                v.SetFar(section, mesh);
            }
            else
            {
                if (!v._chunks.ContainsKey(c.Key)) continue;
                if (v._shared == null || !v._shared.ChunkFar.TryGetValue(c.Key, out ArrayMesh mesh))
                {
                    mesh = v.BuildFarMesh(c.Section, c.Blocks);
                    if (v._shared != null) v._shared.ChunkFar[c.Key] = mesh;
                }

                v.SetChunkFar(c, mesh);
            }

            return true;
        }

        return false;
    }

    private void SetChunkFar(Chunk c, ArrayMesh mesh)
    {
        if (_chunkFar.Remove(c.Key, out MeshInstance3D old) && GodotObject.IsInstanceValid(old)) old.QueueFree();
        if (mesh == null) return;
        var mi = new MeshInstance3D
        {
            Name = "FarChunk", Mesh = mesh, MaterialOverride = FarMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityRangeBegin = (ChunkLodM - ChunkHalfM) * LodScale, VisibilityRangeBeginMargin = 4f,
        };
        _sections[c.Section].AddChild(mi);
        _chunkFar[c.Key] = mi;
    }

    private void SetFar(int section, ArrayMesh mesh)
    {
        if (_far[section] != null && GodotObject.IsInstanceValid(_far[section])) _far[section].QueueFree();
        _far[section] = null;
        if (mesh == null) return;
        var mi = new MeshInstance3D
        {
            Name = "Far", Mesh = mesh, MaterialOverride = FarMaterial, VisibilityRangeBegin = _farBegin * LodScale, VisibilityRangeBeginMargin = 4f,
        };
        _sections[section].AddChild(mi);
        _far[section] = mi;
    }

    // Two-sided, like the blocks' own materials: some part shapes (slopes) are wound either way round.
    private static StandardMaterial3D FarMaterial => _farMaterial ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.72f, Metallic = 0.25f,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    /// <summary>Re-applies the switch distances after <see cref="LodScale"/> changed.</summary>
    public void RefreshLod()
    {
        if (!_lod || Mathf.IsEqualApprox(_appliedScale, LodScale)) return;
        _appliedScale = LodScale;
        _nearNodes.RemoveAll(n => !GodotObject.IsInstanceValid(n.g));
        foreach ((GeometryInstance3D g, float end) in _nearNodes) g.VisibilityRangeEnd = end * LodScale;
        foreach (MeshInstance3D f in _far)
            if (f != null && GodotObject.IsInstanceValid(f)) f.VisibilityRangeBegin = _farBegin * LodScale;
        foreach (MeshInstance3D f in _chunkFar.Values)
            if (GodotObject.IsInstanceValid(f)) f.VisibilityRangeBegin = (ChunkLodM - ChunkHalfM) * LodScale;
    }

    /// <summary>A section's (or one chunk's) detailed look changed (damage, repairs): its far model needs redoing at some point.</summary>
    private void FarChanged(int section, Chunk chunk)
    {
        if (!_lod || _building) return;
        if (_chunked[section] && chunk != null) _farDirtyChunks.Add(chunk);
        else _farDirty[section] = true;
        TryRebuildFar();
    }

    private void TryRebuildFar()
    {
        if (!GodotObject.IsInstanceValid(Body) || !Body.IsInsideTree()) return;
        if (Time.GetTicksMsec() - _farBuiltMs > 3000)
        {
            // A chunk's far model is small: it's redone whether or not anyone is looking.
            foreach (Chunk c in _farDirtyChunks) SetChunkFar(c, BuildFarMesh(c.Section, c.Blocks));
            _farDirtyChunks.Clear();
            // A whole section's only when it can be seen.
            if (Body.GlobalPosition.DistanceTo(WorldQuery.Viewer) > _farBegin - 50f)
                for (int i = 0; i < _farDirty.Length; i++)
                {
                    if (!_farDirty[i]) continue;
                    _farDirty[i] = false;
                    if (_chunked[i])
                    {
                        foreach (Chunk c in _chunks.Values)
                            if (c.Section == i) SetChunkFar(c, BuildFarMesh(i, c.Blocks));
                    }
                    else SetFar(i, BuildFarMesh(i, Model.Instances.Where(b => b.Section == i).ToList()));
                }

            _farBuiltMs = Time.GetTicksMsec();
        }

        if (_farTimer || (_farDirtyChunks.Count == 0 && !Array.Exists(_farDirty, d => d))) return;
        _farTimer = true;
        Body.GetTree().CreateTimer(3.0).Timeout += () =>
        {
            _farTimer = false;
            if (GodotObject.IsInstanceValid(Body)) TryRebuildFar();
        };
    }

    private static readonly Int3[] Dirs =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
    };

    private static int Axis(Int3 d) => d.X != 0 ? 0 : d.Y != 0 ? 1 : 2;
    private static int Get(Int3 c, int axis) => axis == 0 ? c.X : axis == 1 ? c.Y : c.Z;

    private static Vector3 Make(int axis, float a, int uAxis, float u, int vAxis, float v)
    {
        var p = new float[3];
        p[axis] = a;
        p[uAxis] = u;
        p[vAxis] = v;
        return new Vector3(p[0], p[1], p[2]);
    }

    /// <summary>
    /// The far model of one section, or of the given blocks of it (one chunk): plating as merged flat
    /// panels, everything else in simple shapes.
    /// </summary>
    /// <summary>The machine's blocks, by the section each is in.</summary>
    private Dictionary<int, List<BlockInstance>> BlocksBySection()
    {
        var by = new Dictionary<int, List<BlockInstance>>();
        foreach (BlockInstance b in Model.Instances)
        {
            if (!by.TryGetValue(b.Section, out List<BlockInstance> list)) by[b.Section] = list = new List<BlockInstance>();
            list.Add(b);
        }

        return by;
    }

    private ArrayMesh BuildFarMesh(int sectionId, IEnumerable<BlockInstance> blocks)
    {
        long started = Perf.Now;
        Section s = Model.Sections[sectionId];
        var grid = new SectionGrid(this, sectionId);
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var cols = new List<Color>();
        var idx = new List<int>();
        const float inset = 0.03f;

        // Plating: every exposed face, merged into the biggest rectangles of one color. A painted pattern can't
        // be one flat color over a big panel, so then panels stay small and each corner takes the pattern's color.
        var palette = new List<Color>();
        var paletteDefs = new List<BlockDef>();
        var paletteIndex = new Dictionary<BlockDef, int>();
        int maxRun = _livery != null && _livery.Pattern != LiveryPattern.Plain || _waterline.HasValue ? 2 : int.MaxValue;
        foreach (Int3 d in Dirs)
        {
            int axis = Axis(d), uAxis = (axis + 1) % 3, vAxis = (axis + 2) % 3;
            int sign = Get(d, axis);
            var layers = new Dictionary<int, Dictionary<(int, int), int>>();
            foreach (BlockInstance b in blocks)
            foreach (Int3 c in b.Cells)
            {
                if (b.Section != sectionId || !b.Alive || !BlockModels.IsSurface(b.Def) || grid.CoversFace(c + d, new Int3(-d.X, -d.Y, -d.Z))) continue;
                BlockDef sd = BlockModels.SurfaceDefOf(b.Def);
                if (!paletteIndex.TryGetValue(sd, out int color))
                {
                    color = palette.Count;
                    // A touch darker than the block's color: the real plating is shaded into its corners.
                    palette.Add(new Color(sd.ColorR * FarShade, sd.ColorG * FarShade, sd.ColorB * FarShade));
                    paletteDefs.Add(sd);
                    paletteIndex[sd] = color;
                }

                int layer = Get(c, axis);
                if (!layers.TryGetValue(layer, out Dictionary<(int, int), int> mask)) layers[layer] = mask = new Dictionary<(int, int), int>();
                mask[(Get(c, uAxis), Get(c, vAxis))] = color;
            }

            Vector3 n = d.G();
            foreach ((int layer, Dictionary<(int, int), int> mask) in layers)
            {
                var used = new HashSet<(int, int)>();
                var keys = new List<(int, int)>(mask.Keys);
                keys.Sort();
                foreach ((int u0, int v0) in keys)
                {
                    if (used.Contains((u0, v0))) continue;
                    int color = mask[(u0, v0)];
                    int w = 1;
                    while (w < maxRun && mask.TryGetValue((u0 + w, v0), out int c2) && c2 == color && !used.Contains((u0 + w, v0))) w++;
                    int h = 1;
                    while (h < maxRun)
                    {
                        bool row = true;
                        for (int k = 0; k < w && row; k++)
                            row = mask.TryGetValue((u0 + k, v0 + h), out int c3) && c3 == color && !used.Contains((u0 + k, v0 + h));
                        if (!row) break;
                        h++;
                    }

                    for (int a = 0; a < w; a++)
                    for (int b = 0; b < h; b++)
                        used.Add((u0 + a, v0 + b));

                    float plane = (layer + 0.5f * sign) * CS - sign * inset;
                    // Sunk a little along the normal only: panels next to each other still meet exactly, and at
                    // corners the panels cross, so there are no gaps.
                    float ua = (u0 - 0.5f) * CS, ub = (u0 + w - 0.5f) * CS;
                    float va = (v0 - 0.5f) * CS, vb = (v0 + h - 0.5f) * CS;
                    int first = verts.Count;
                    Quad(verts, norms, cols, idx, n, palette[color],
                        Make(axis, plane, uAxis, ua, vAxis, va), Make(axis, plane, uAxis, ub, vAxis, va),
                        Make(axis, plane, uAxis, ub, vAxis, vb), Make(axis, plane, uAxis, ua, vAxis, vb));
                    if (_livery != null || paletteDefs[color].Glass)
                        for (int q = first; q < verts.Count; q++)
                            cols[q] = Paintwork.FarColor(paletteDefs[color], _livery, _waterline, verts[q].N(), n.N(), true, palette[color]) * FarShade;
                }
            }
        }

        // Shaped plating (slopes, corners...) and everything else that can be seen from outside, in their own
        // shapes, leaving out the tiny bits.
        foreach (BlockInstance b in blocks)
        {
            if (b.Section != sectionId || !b.Alive || (BlockModels.IsSurface(b.Def) && b.Def.Shape == BlockShape.Cube) || Enclosed(b, grid)) continue;
            // Small fittings and interior items aren't in the far model at all.
            if (TierOf(b.Def) != Tier.Normal) continue;
            Transform3D at = Conv.BlockTransform(b.Cell, b.Orientation);
            bool shapedPlate = BlockModels.IsSurface(b.Def);
            // The simple shapes, not the part library's detailed meshes: this is the far model.
            foreach ((Mesh mesh, Material mat, Transform3D local, Paint finish) in BlockVisuals.PartsOf(b.Def, CaliberOf(b), simple: true))
            {
                Transform3D xf = at * local;
                Aabb box = xf * AabbOf(mesh);
                if (Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z)) < 0.09f) continue;
                Color own = shapedPlate ? new Color(b.Def.ColorR * FarShade, b.Def.ColorG * FarShade, b.Def.ColorB * FarShade) : ColorOf(mat);
                bool painted = (_livery != null && Liveries.Paints(b.Def, finish)) || b.Def.Glass;
                BlockDef def = b.Def;
                Append(verts, norms, cols, idx, Simplified(mesh), xf, own,
                    painted ? (p, nrm) => Paintwork.FarColor(def, _livery, _waterline, p.N(), nrm.N(), shapedPlate, own) : null);
            }
        }

        Perf.Add(Perf.Visuals, started);
        if (idx.Count == 0) return null;
        return MeshMaker.Make(verts.ToArray(), norms.ToArray(), cols.ToArray(), idx.ToArray());
    }

    private const float CS = Conv.CS;
    private const float FarShade = 0.9f;

    private static readonly Dictionary<Mesh, Mesh> Simpler = new();

    /// <summary>Round parts with fewer sides for the far model (nobody can count a wheel's sides from 200 m).</summary>
    private static Mesh Simplified(Mesh m)
    {
        if (Simpler.TryGetValue(m, out Mesh s)) return s;
        s = m switch
        {
            CylinderMesh c when c.RadialSegments > 8 => new CylinderMesh
            {
                TopRadius = c.TopRadius, BottomRadius = c.BottomRadius, Height = c.Height, RadialSegments = 8, Rings = 0,
                CapTop = c.CapTop, CapBottom = c.CapBottom,
            },
            TorusMesh t when t.Rings > 12 => new TorusMesh { InnerRadius = t.InnerRadius, OuterRadius = t.OuterRadius, Rings = 12, RingSegments = 4 },
            SphereMesh sp when sp.RadialSegments > 8 => new SphereMesh { Radius = sp.Radius, Height = sp.Height, RadialSegments = 8, Rings = 4 },
            _ => m,
        };
        return Simpler[m] = s;
    }

    /// <summary>True when plating covers every side of a block, so it can't be seen from outside.</summary>
    private static bool Enclosed(BlockInstance b, SectionGrid grid)
    {
        var own = new HashSet<Int3>(b.Cells);
        foreach (Int3 c in b.Cells)
        foreach (Int3 d in Dirs)
        {
            Int3 nb = c + d;
            if (own.Contains(nb)) continue;
            if (!grid.CoversFace(nb, new Int3(-d.X, -d.Y, -d.Z))) return false;
        }

        return true;
    }

    private static readonly Dictionary<Mesh, Aabb> Aabbs = new();
    private static readonly Dictionary<Material, Color> FarColors = new();

    /// <summary>
    /// A part's bounds, asked of the engine once per part (asking for every part of every far model was a quarter of
    /// a far model's time in a cloud trace of the battle drill's arrivals).
    /// </summary>
    private static Aabb AabbOf(Mesh m)
    {
        if (!Aabbs.TryGetValue(m, out Aabb box)) Aabbs[m] = box = m.GetAabb();
        return box;
    }

    /// <summary>A material's color for the far model, read once per material.</summary>
    private static Color ColorOf(Material m)
    {
        if (!FarColors.TryGetValue(m, out Color c)) FarColors[m] = c = ColorOfNow(m);
        return c;
    }

    private static Color ColorOfNow(Material m) => m switch
    {
        BaseMaterial3D bm when bm.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded => bm.AlbedoColor,
        BaseMaterial3D bm when bm.EmissionEnabled => bm.Emission,
        BaseMaterial3D bm => bm.AlbedoColor,
        // Plain parts in the weathering shader carry their color as a parameter.
        ShaderMaterial sm when sm.GetShaderParameter("color_a").VariantType == Variant.Type.Color => sm.GetShaderParameter("color_a").AsColor(),
        _ => new Color(0.5f, 0.5f, 0.5f),
    };

    /// <summary>One quad facing <paramref name="n"/>, wound the way Godot draws front faces.</summary>
    private static void Quad(List<Vector3> v, List<Vector3> n, List<Color> c, List<int> idx, Vector3 normal, Color color,
        Vector3 a, Vector3 b, Vector3 cc, Vector3 d)
    {
        int i = v.Count;
        v.Add(a);
        v.Add(b);
        v.Add(cc);
        v.Add(d);
        for (int k = 0; k < 4; k++)
        {
            n.Add(normal);
            c.Add(color);
        }

        bool ccw = (b - a).Cross(cc - a).Dot(normal) > 0;
        if (ccw)
        {
            idx.Add(i);
            idx.Add(i + 2);
            idx.Add(i + 1);
            idx.Add(i);
            idx.Add(i + 3);
            idx.Add(i + 2);
        }
        else
        {
            idx.Add(i);
            idx.Add(i + 1);
            idx.Add(i + 2);
            idx.Add(i);
            idx.Add(i + 2);
            idx.Add(i + 3);
        }
    }

    /// <summary>Copies a mesh's triangles in, placed by <paramref name="xf"/>, in one color.</summary>
    private static void Append(List<Vector3> v, List<Vector3> n, List<Color> c, List<int> idx, Mesh mesh, in Transform3D xf, Color color,
        Func<Vector3, Vector3, Color> colorAt = null)
    {
        if (!MeshData.TryGetValue(mesh, out (Vector3[] v, Vector3[] n, int[] i) data))
        {
            var vs = new List<Vector3>();
            var ns = new List<Vector3>();
            var ids = new List<int>();
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                Godot.Collections.Array arr = mesh.SurfaceGetArrays(s);
                Vector3[] sv = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                Variant normals = arr[(int)Mesh.ArrayType.Normal], indices = arr[(int)Mesh.ArrayType.Index];
                Vector3[] sn = normals.VariantType == Variant.Type.Nil ? Array.Empty<Vector3>() : normals.AsVector3Array();
                int[] si = indices.VariantType == Variant.Type.Nil ? Array.Empty<int>() : indices.AsInt32Array();
                int baseIndex = vs.Count;
                vs.AddRange(sv);
                for (int k = 0; k < sv.Length; k++) ns.Add(k < sn.Length ? sn[k] : Vector3.Up);
                if (si.Length == 0)
                    for (int k = 0; k < sv.Length; k++) ids.Add(baseIndex + k);
                else
                    foreach (int k in si) ids.Add(baseIndex + k);
            }

            data = (vs.ToArray(), ns.ToArray(), ids.ToArray());
            MeshData[mesh] = data;
        }

        int first = v.Count;
        Basis nb = xf.Basis.Inverse().Transposed();
        for (int k = 0; k < data.v.Length; k++)
        {
            Vector3 p = xf * data.v[k];
            Vector3 q = (nb * data.n[k]).Normalized();
            v.Add(p);
            n.Add(q);
            c.Add(colorAt != null ? colorAt(p, q) : color);
        }

        // A mirrored placement flips the winding; flip it back.
        bool mirrored = xf.Basis.Determinant() < 0;
        for (int t = 0; t + 2 < data.i.Length; t += 3)
        {
            idx.Add(first + data.i[t]);
            idx.Add(first + data.i[mirrored ? t + 2 : t + 1]);
            idx.Add(first + data.i[mirrored ? t + 1 : t + 2]);
        }
    }
}
