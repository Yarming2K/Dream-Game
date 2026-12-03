using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Puts a <see cref="GridModel"/> on screen and into physics, in a way that holds up for machines of
/// hundreds of thousands of blocks:
/// <list type="bullet">
/// <item>One node per section, so turrets and guns can turn.</item>
/// <item>Blocks are drawn in batches: per chunk of 16³ cells, one MultiMesh for each mesh and material.
/// Blocks that animate (wheels, propellers, rotors, control surfaces, bomb racks) keep their own nodes.</item>
/// <item>Plain armor, frames and gas cells are merged into continuous hull surfaces (see <see cref="HullMesher"/>),
/// so a wall of blocks reads as one plate with chamfered outer edges and shaded corners.</item>
/// <item>Colliders are merged: each chunk's solid cells become as few boxes as possible. Wedges keep their
/// own shapes.</item>
/// </list>
/// When blocks are destroyed or welded back, only their chunks are rebuilt, once per frame.
/// </summary>
public sealed partial class GridView
{
    private const int ChunkSize = 16;

    private struct BlockNodes
    {
        public Node3D Visual;
        public CollisionShape3D Collider;
    }

    private sealed class Chunk
    {
        public int Section;
        public (int, Int3) Key;
        public Node3D Node;
        public readonly HashSet<BlockInstance> Blocks = new();
        public bool VisualDirty;

        /// <summary>Waiting in the rebuild queue for close-up damage (so it's queued once).</summary>
        public bool Queued;
    }

    /// <summary>The blocks whose collision is merged into boxes together (see <see cref="ColliderBoxes"/>).</summary>
    private sealed class ColliderGroup
    {
        public int Section;
        public readonly HashSet<BlockInstance> Blocks = new();
        public readonly List<(CollisionShape3D shape, Transform3D local)> Colliders = new();
    }

    private readonly Dictionary<(int, Int3), ColliderGroup> _colGroups = new();
    private readonly Dictionary<BlockInstance, ColliderGroup> _colOf = new();
    private readonly HashSet<ColliderGroup> _colDirty = new();

    /// <summary>Per section: big enough that its boxes merge over bigger groups.</summary>
    private bool[] _bigCollision;

    /// <summary>Slopes, wedges and corners collide as whole cells (see <see cref="ColliderBoxes.Merges"/>).</summary>
    private readonly bool _boxSlopes;

    public readonly PhysicsBody3D Body;
    public readonly GridModel Model;
    private readonly Node3D[] _sections;
    private readonly float[] _syncedAngle;
    private readonly Dictionary<BlockInstance, BlockNodes> _nodes = new();
    private readonly Dictionary<(int, Int3), Chunk> _chunks = new();
    private readonly Dictionary<BlockInstance, Chunk> _chunkOf = new();
    private readonly HashSet<Chunk> _dirty = new();
    private readonly Func<Int3, float> _caliberOf;
    private readonly List<BlockDef> _surfaceDefs = new();
    private readonly Dictionary<BlockDef, int> _surfaceIndex = new();
    private bool _flushQueued;
    private readonly Livery _livery;
    private readonly float? _waterline;
    private readonly Transform3D[] _toBody;

    /// <summary>While it's first made: time making its meshes and its colliders (Perf ticks), for the [build] log.</summary>
    private long _buildMeshTicks, _buildColliderTicks;

    /// <summary>
    /// When each section last turned (or slid), when its place on the body was last worked out, and that place in the
    /// world for this physics step: a section's place is worked out again only when it or one above it has moved
    /// (see <see cref="SectionWorldFast"/>).
    /// </summary>
    private readonly long[] _turnedAt, _toBodyAt, _worldAt;

    private readonly ulong[] _worldEpoch;
    private readonly Transform3D[] _world;
    private long _turns = 1;

    /// <summary>
    /// For each section that a moving part moves: a body of its own that follows the section (so moving it never makes
    /// the physics engine rebuild the vehicle's whole shape, and whatever stands on it is carried along). Null for the
    /// rest, whose colliders are on <see cref="Body"/>.
    /// </summary>
    private readonly AnimatableBody3D[] _sectionBodies;
    private readonly bool _hasSectionBodies;
    private bool _sectionBodiesDirty;

    /// <summary>The physics body a section's colliders are on.</summary>
    public PhysicsBody3D BodyOf(int section) => _sectionBodies[section] ?? Body;

    /// <summary>A section's moving-part body, or null.</summary>
    public AnimatableBody3D SectionBody(int section) => _sectionBodies[section];

    /// <summary>Takes each moving-part body out of the physics world and puts it back where its section is now (after a teleport).</summary>
    public void ReseatSectionBodies()
    {
        foreach (AnimatableBody3D sb in _sectionBodies)
        {
            if (sb == null || !GodotObject.IsInstanceValid(sb) || sb.GetParent() is not { } parent) continue;
            parent.RemoveChild(sb);
            parent.AddChild(sb);
        }
    }

    /// <summary>The moving-part bodies' ids, for rays that should pass through the machine's own parts.</summary>
    public IEnumerable<Rid> SectionBodyRids => _sectionBodies.Where(b => b != null).Select(b => b.GetRid());

    /// <summary>Where a collider goes on its body: on a section's own body it's in the section's frame, else the body's.</summary>
    private Transform3D OnBody(int section, Transform3D local) => _sectionBodies[section] != null ? local : SectionToBody(section) * local;
    private ulong _bodyFrame = ulong.MaxValue;
    private Transform3D _bodyXf;

    /// <summary>One section of the grid, as the hull mesher sees it.</summary>
    private sealed class SectionGrid : IHullGrid
    {
        private readonly GridView _v;
        private readonly Dictionary<Int3, BlockInstance> _cells;

        public SectionGrid(GridView v, int section)
        {
            _v = v;
            _cells = v.Model.Sections[section].Cells;
        }

        private BlockInstance At(Int3 c) => _cells.TryGetValue(c, out BlockInstance b) && b.Alive ? b : null;
        public int SurfaceAt(Int3 c) => At(c) is { } b && BlockModels.IsSurface(b.Def) ? _v.SurfaceIndex(b.Def) : -1;
        public int PanelAt(Int3 c) => At(c) is { } b ? Panel(b.Cell) : 0;
        public bool CoversFace(Int3 c, Int3 dir) => At(c) is { } b && BlockVisuals.CoversFace(b.Def, b.Orientation, dir);
        public bool Occupied(Int3 c) => At(c) != null;
        public float BevelOf(int material) => BlockModels.SurfaceBevel(_v._surfaceDefs[material]);

        public BlockShape ShapeAt(Int3 c, out int orientation)
        {
            BlockInstance b = At(c);
            orientation = b?.Orientation ?? 0;
            return b?.Def.Shape ?? BlockShape.Cube;
        }
    }

    /// <summary>A stable number per block, so each panel gets its own slight tint.</summary>
    public static int Panel(Int3 anchor) => anchor.X * 73856093 ^ anchor.Y * 19349663 ^ anchor.Z * 83492791;

    private int SurfaceIndex(BlockDef def)
    {
        def = BlockModels.SurfaceDefOf(def);
        if (_surfaceIndex.TryGetValue(def, out int i)) return i;
        _surfaceDefs.Add(def);
        return _surfaceIndex[def] = _surfaceDefs.Count - 1;
    }

    /// <param name="shareKey">Grids made from the same design pass the same key (the blueprint) and share their meshes.</param>
    /// <param name="lod">Draw a simpler far model at a distance (vehicles and structures; not short-lived wreckage).</param>
    /// <param name="livery">The paint job (null or factory for the blocks' own colors).</param>
    /// <param name="waterline">For ships: the waterline's height in the vehicle's frame, for the ship paint rules.</param>
    public GridView(PhysicsBody3D body, GridModel model, Func<Int3, float> caliberOf = null, object shareKey = null, bool lod = false,
        Livery livery = null, float? waterline = null, float wear = 0.7f, float mud = 0.5f, bool boxSlopes = false)
    {
        _boxSlopes = boxSlopes;
        _wear = wear;
        _mud = mud;
        Body = body;
        Model = model;
        _caliberOf = caliberOf;
        _livery = livery != null && !livery.IsFactory ? livery : null;
        _waterline = _livery != null ? waterline : null;
        _sections = new Node3D[model.Sections.Count];
        _syncedAngle = new float[model.Sections.Count];
        _bigCollision = new bool[model.Sections.Count];
        foreach (Section s in model.Sections)
            _bigCollision[s.Id] = s.Cells.Count > 0 && ColliderBoxes.IsBig(s.Min, s.Max);
        _heavyCollision = _bigCollision.Any(x => x);
        _toBody = new Transform3D[model.Sections.Count];
        _turnedAt = new long[model.Sections.Count];
        _toBodyAt = new long[model.Sections.Count];
        _worldAt = new long[model.Sections.Count];
        _worldEpoch = new ulong[model.Sections.Count];
        _world = new Transform3D[model.Sections.Count];
        _poseStale = new bool[model.Sections.Count];
        System.Array.Fill(_turnedAt, 1);
        _sectionBodies = new AnimatableBody3D[model.Sections.Count];
        foreach (Section s in model.Sections)
        {
            var node = new Node3D { Name = $"{s.Kind}{s.Id}" };
            Node parent = s.Parent < 0 ? body : _sections[s.Parent];
            parent.AddChild(node);
            node.Transform = Conv.SectionLocal(s);
            _sections[s.Id] = node;
            if (s.Parent < 0 && VisualsPerFrame && body is RigidBody3D)
            {
                _visualsPerFrame = true;
                node.TopLevel = true;
                node.Transform = body.Transform;
                VisualRoots.Add(this);
            }

            if (s.Kind == SectionKind.Mover)
            {
                // Not synced to physics: synced, Godot only follows the body's own moves, and it would be left behind
                // when the vehicle drives off. Unsynced, it follows every change to where it is, the vehicle's moves
                // included, and the physics engine still moves it as a kinematic body (carrying what's on it).
                // Directly under the physics body (not under the section's node, which carries the look and may be
                // moved only once a frame), placed where its section is every physics step (SyncColliders).
                var sb = new AnimatableBody3D
                {
                    Name = $"MoverBody{s.Id}", SyncToPhysics = false, CollisionLayer = body.CollisionLayer, CollisionMask = body.CollisionMask,
                };
                sb.SetMeta("vehicle", body);
                body.AddChild(sb);
                sb.Transform = SectionToBody(s.Id);
                _sectionBodies[s.Id] = sb;
            }
        }

        // A moving section never pushes the rest of its own machine, or another moving section of it.
        var bodies = _sectionBodies.Where(x => x != null).ToList();
        _hasSectionBodies = bodies.Count > 0;
        foreach (AnimatableBody3D sb in bodies)
        {
            sb.AddCollisionExceptionWith(body);
            body.AddCollisionExceptionWith(sb);
            foreach (AnimatableBody3D other in bodies)
                if (other != sb) sb.AddCollisionExceptionWith(other);
        }

        SetupLod(shareKey, lod);
        // (Not a big machine: it joins at once and fills in over the frames, as before, rather than holding up the
        // others' looks behind its thousands of pieces.)
        _staged = BuildLookLater && Model.Blocks.Count < BigBuildBlocks;
        _building = true;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (BlockInstance b in model.Instances) Place(b);
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        Flush();
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
        _building = false;
        BuildAllFar();
        if (_lookPending == 0 && _shared != null) _shared.Complete = true;
        long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
        // A slow build is written to the log with where its time went (the battleship's arrival stalled the big drill
        // for over a second on the owner's PC).
        double Ms(long a, long b) => (b - a) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (Ms(t0, t3) > 50)
            GD.Print($"[build] {body.Name}: {model.Blocks.Count} blocks in {Ms(t0, t3):0} ms: placing {Ms(t0, t1):0}, meshes and colliders {Ms(t1, t2):0} " +
                     $"(meshes {Perf.Ms(_buildMeshTicks):0}, colliders {Perf.Ms(_buildColliderTicks):0}{(_shared != null && _sharedFresh ? ", first of its design" : "")}), far model {Ms(t2, t3):0}");
    }

    /// <summary>How many draw batches and collider shapes this grid uses (for checking performance).</summary>
    public (int batches, int shapes, int animated) Stats()
    {
        int batches = 0, shapes = 0;
        foreach (Chunk c in _chunks.Values) batches += c.Node?.GetChildCount() ?? 0;
        foreach (ColliderGroup g in _colGroups.Values) shapes += g.Colliders.Count;

        foreach (BlockNodes n in _nodes.Values)
            if (n.Collider != null) shapes++;
        return (batches, shapes, _nodes.Count);
    }

    /// <summary>Puts a block that was added after spawning (welded back on) on screen and into physics.</summary>
    public void AddBlock(BlockInstance b)
    {
        if (_chunkOf.ContainsKey(b)) return;
        Place(b);
        TouchNeighbors(b);
        QueueFlush();
    }

    private static Int3 ChunkKey(Int3 cell) =>
        new(FloorDiv(cell.X, ChunkSize), FloorDiv(cell.Y, ChunkSize), FloorDiv(cell.Z, ChunkSize));

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    private float CaliberOf(BlockInstance b) => _caliberOf?.Invoke(b.Cell) ?? 76f;

    private void Place(BlockInstance b)
    {
        var key = (b.Section, ChunkKey(b.Cell));
        if (!_chunks.TryGetValue(key, out Chunk chunk))
        {
            chunk = new Chunk { Section = b.Section, Key = key };
            _chunks[key] = chunk;
        }

        chunk.Blocks.Add(b);
        _chunkOf[b] = chunk;

        var nodes = new BlockNodes();
        if (BlockVisuals.IsAnimated(b.Def))
        {
            nodes.Visual = BlockVisuals.Create(b.Def, CaliberOf(b), livery: _livery);
            nodes.Visual.Transform = Conv.BlockTransform(b.Cell, b.Orientation);
            // Axles out to whatever the wheel hangs from (they move with the wheel). Wheels turn with the body's
            // axes whatever way they were placed, so their neighbors are looked for unturned.
            foreach (ModelPart jp in Joints.For(b.Def, b.Cell, b.Def.IsWheelLike ? 0 : b.Orientation, CaliberOf(b), DefAt(b.Section)))
            {
                // (A mount that stays with the body is drawn with the chunk instead.)
                if (jp.Node == Joints.Fixed) continue;
                (Mesh jm, Material jmat, Transform3D jx, _) = BlockVisuals.PartOf(b.Def, jp);
                nodes.Visual.AddChild(new MeshInstance3D { Mesh = jm, MaterialOverride = jmat, Transform = jx });
            }

            if (b.Def.IsWheelLike) chunk.VisualDirty = true;

            ApplyNear(nodes.Visual, NearEnd(b.Section, Tier.Normal));
            _sections[b.Section].AddChild(nodes.Visual);
            FarChanged(b.Section, chunk);
        }
        else
        {
            chunk.VisualDirty = true;
        }

        bool big = _bigCollision[b.Section];
        if (ColliderBoxes.Merges(b.Def, _boxSlopes || big))
        {
            var gk = (b.Section, ColliderBoxes.GroupOf(b.Cell, big));
            if (!_colGroups.TryGetValue(gk, out ColliderGroup g)) _colGroups[gk] = g = new ColliderGroup { Section = b.Section };
            g.Blocks.Add(b);
            _colOf[b] = g;
            _colDirty.Add(g);
        }
        else if (b.Def.HasCollider)
        {
            nodes.Collider = new CollisionShape3D { Shape = BlockVisuals.ShapeOf(b.Def) };
            nodes.Collider.Transform = OnBody(b.Section, Conv.BlockTransform(b.Cell, b.Orientation));
            BodyOf(b.Section).AddChild(nodes.Collider);
        }

        if (nodes.Visual != null || nodes.Collider != null) _nodes[b] = nodes;
        if (chunk.VisualDirty) _dirty.Add(chunk);
    }

    // ---------- Collider changes, a few at a time ----------
    // Every change to a body's collision shapes makes the physics engine rebuild that body's whole shape on its next
    // step, and in a battle blocks are shot away all the time. So once a machine is made, its collider changes are
    // gathered and made together at most twice a second. Shells don't use colliders (they test blocks), so the only
    // difference is that for up to half a second something can bump into a block that's just gone.

    /// <summary>For comparing in benchmarks (--colliders-now): every collider change is made at once, as before.</summary>
    public static bool CollidersNow;

    /// <summary>Collider changes made since last read (each rebuilds a body's shape in the physics engine).</summary>
    public static int ColliderUpdates;

    private const ulong ColliderDelayMs = 500;
    private static readonly HashSet<GridView> ColliderWork = new();
    private readonly List<CollisionShape3D> _goneColliders = new();
    private ulong _collidersDue;

    private void LaterColliders()
    {
        if (ColliderWork.Add(this)) _collidersDue = Time.GetTicksMsec() + ColliderDelayMs;
    }

    /// <summary>Makes every machine's gathered collider changes that are due (each frame).</summary>
    public static void PumpColliders()
    {
        if (ColliderWork.Count == 0) return;
        ulong now = Time.GetTicksMsec();
        List<GridView> due = null;
        foreach (GridView v in ColliderWork)
            if (now >= v._collidersDue)
                (due ??= new List<GridView>()).Add(v);
        if (due == null) return;
        foreach (GridView v in due) v.FlushColliders();
    }

    /// <summary>Makes this machine's gathered collider changes now (also before pieces break off it: they mustn't overlap).</summary>
    public void FlushColliders()
    {
        ColliderWork.Remove(this);
        if (_goneColliders.Count == 0 && _colDirty.Count == 0) return;
        ColliderUpdates++;
        foreach (CollisionShape3D shape in _goneColliders)
        {
            if (!GodotObject.IsInstanceValid(shape)) continue;
            shape.GetParent()?.RemoveChild(shape);
            shape.QueueFree();
        }

        _goneColliders.Clear();
        if (!GodotObject.IsInstanceValid(Body)) return;
        foreach (ColliderGroup g in _colDirty) RebuildColliders(g);
        _colDirty.Clear();
    }

    /// <summary>How many collision shapes the machine has (for the benchmarks).</summary>
    public int ColliderCount
    {
        get
        {
            int n = 0;
            foreach (ColliderGroup g in _colGroups.Values) n += g.Colliders.Count;
            foreach (BlockNodes b in _nodes.Values)
                if (b.Collider != null)
                    n++;
            return n;
        }
    }

    public void RemoveBlock(BlockInstance b)
    {
        if (_nodes.Remove(b, out BlockNodes n))
        {
            if (n.Visual != null && GodotObject.IsInstanceValid(n.Visual)) n.Visual.QueueFree();
            if (n.Collider != null && GodotObject.IsInstanceValid(n.Collider))
            {
                if (_building || CollidersNow)
                {
                    n.Collider.GetParent()?.RemoveChild(n.Collider);
                    n.Collider.QueueFree();
                }
                else
                {
                    _goneColliders.Add(n.Collider);
                    LaterColliders();
                }
            }
        }

        if (_colOf.Remove(b, out ColliderGroup group))
        {
            group.Blocks.Remove(b);
            _colDirty.Add(group);
        }

        if (!_chunkOf.Remove(b, out Chunk chunk))
        {
            QueueFlush();
            return;
        }

        chunk.Blocks.Remove(b);
        if (!BlockVisuals.IsAnimated(b.Def) || b.Def.IsWheelLike) chunk.VisualDirty = true;
        else FarChanged(b.Section, chunk);
        TouchNeighbors(b);
        _dirty.Add(chunk);
        QueueFlush();
    }

    /// <summary>True if every face of the block is against solid, opaque plate (armor or frame cubes, not glass).</summary>
    private bool Enclosed(BlockInstance b)
    {
        Dictionary<Int3, BlockInstance> cells = Model.Sections[b.Section].Cells;
        foreach (Int3 c in b.Cells)
        foreach (Int3 d in Int3.Directions)
        {
            Int3 n = c + d;
            if (!cells.TryGetValue(n, out BlockInstance o) || !o.Alive) return false;
            if (o == b) continue;
            if (o.Def.Kind is not (BlockKind.Armor or BlockKind.Frame) || o.Def.Glass || o.Def.Shape != BlockShape.Cube) return false;
        }

        return true;
    }

    /// <summary>
    /// Marks for redrawing every chunk holding a block next to this one (diagonals too): their hull
    /// surfaces, chamfers and corner shading change when a neighbor comes or goes, and so do wing roots and canopy sills.
    /// </summary>
    private void TouchNeighbors(BlockInstance b)
    {
        Dictionary<Int3, BlockInstance> cells = Model.Sections[b.Section].Cells;
        foreach (Int3 c in b.Cells)
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
        {
            if (!cells.TryGetValue(c + new Int3(x, y, z), out BlockInstance nb) || nb == b) continue;
            if (!_chunkOf.TryGetValue(nb, out Chunk ch) || ch.VisualDirty || !BlockModels.IsSurface(nb.Def) && !Joints.Fits(nb.Def)) continue;
            ch.VisualDirty = true;
            _dirty.Add(ch);
        }
    }

    private void QueueFlush()
    {
        if (_flushQueued) return;
        _flushQueued = true;
        Callable.From(Flush).CallDeferred();
    }

    /// <summary>
    /// While set, a big machine being made (a battleship) gets its detailed meshes built a few at a time over the next
    /// frames (see <see cref="Pump"/>) instead of all at once: spawning two battleships in the big battle drill stalled
    /// the game for nearly 3 s each. Its far model and its colliders are made at once as before. Set for machines the
    /// game spawns itself (drill units, deployed units, targets), not for the player's own.
    /// </summary>
    public static bool SpreadBigBuilds;

    /// <summary>
    /// While set, the machine being made gets its whole look (detailed meshes and far model) built over the next frames,
    /// and the spawner keeps it out of the world until it's done (<see cref="Staged"/>, <see cref="LookPending"/>; a big
    /// machine is spread as <see cref="SpreadBigBuilds"/> says instead, and joins at once). For the
    /// first machine of a design, which makes the meshes its sisters share: built at once, that was 60 to 190 ms
    /// for a tank or a patrol boat in a cloud run of the battle drill, up to three of them in one frame.
    /// </summary>
    public static bool BuildLookLater;

    /// <summary>Pieces of this machine's look still waiting to be built (detailed chunks and far model pieces).</summary>
    private int _lookPending;

    /// <summary>Made with <see cref="BuildLookLater"/>: waiting off-stage for its look.</summary>
    private bool _staged;

    /// <summary>Pieces waiting for machines that are off-stage until they're done.</summary>
    private static int _stagedWaiting;

    /// <summary>Made with <see cref="BuildLookLater"/>: to be kept out of the world until <see cref="LookPending"/> is false.</summary>
    public bool Staged => _staged;

    /// <summary>Its look is still being built over the frames (it was made with <see cref="BuildLookLater"/> or is big).</summary>
    public bool LookPending => _lookPending > 0;

    /// <summary>Whether machines of this design (the key their spawner passed) can share a finished look straight away.</summary>
    public static bool LookReady(object shareKey) => shareKey != null && SharedLooks.TryGetValue(shareKey, out SharedLook l) && l.Complete;

    /// <summary>Each frame's building budget while machines wait off-stage for their looks (ms).</summary>
    private const double StagedBudgetMs = 10.0;

    private void LookPieceWaiting()
    {
        _lookPending++;
        if (_staged) _stagedWaiting++;
    }

    private void LookPieceDone()
    {
        _lookPending--;
        if (_staged) _stagedWaiting--;
        if (_lookPending == 0 && _shared != null) _shared.Complete = true;
    }

    /// <summary>How many blocks make a machine big enough to spread its building over frames.</summary>
    private const int BigBuildBlocks = 4000;

    /// <summary>Why a chunk is waiting for its detailed meshes.</summary>
    private enum Wait
    {
        /// <summary>A big machine's first build (may use the meshes its design shares).</summary>
        Fresh,

        /// <summary>Damage done far off, seen from close up again (its far model is already right).</summary>
        Stale,

        /// <summary>Damage close up: its far model needs redoing too.</summary>
        Damage,
    }

    /// <summary>Chunks waiting for their detailed meshes.</summary>
    private static readonly Queue<(GridView View, Chunk Chunk, Wait Why)> Pending = new();

    /// <summary>
    /// Chunks of machines waiting off-stage for their looks (<see cref="BuildLookLater"/>): built before anything else,
    /// so units joining the battle don't queue behind a battleship's thousands of pieces or the damage being redone.
    /// </summary>
    private static readonly Queue<(GridView View, Chunk Chunk, Wait Why)> StagedPending = new();

    /// <summary>
    /// The machine whose damage shows at once (the one you're in, set each frame by the scene); every other machine's
    /// close-up damage is rebuilt within <see cref="Pump"/>'s few milliseconds a frame. Rebuilding each hit straight
    /// away was 20 to 38 ms a frame in the big drill's opening volleys (a cloud run).
    /// </summary>
    public static GridView Focus;

    /// <summary>For comparing (--rebuild-now): every close-up hit rebuilt at once, as before.</summary>
    public static bool RebuildNow;

    // Damage far away: a machine too far off for its detailed meshes to be drawn (only its far model shows) has the far
    // model updated after a hit, and its detailed meshes rebuilt only once the camera comes near enough to see them.
    // Rebuilding them straight away after every hit was 14 ms a frame in the big drill.
    private readonly HashSet<Chunk> _stale = new();
    private static readonly HashSet<GridView> StaleViews = new();
    private static ulong _staleCheckMs;

    /// <summary>Too far from the camera for its detailed meshes to be drawn (with some room to spare).</summary>
    private bool FarFromViewer()
    {
        if (!_lod || !GodotObject.IsInstanceValid(Body) || !Body.IsInsideTree()) return false;
        float near = _nearEnd * LodScale + 40f;
        return Body.GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer) > near * near;
    }

    /// <summary>Queues the damage rebuilds of machines the camera has come near (a few times a second).</summary>
    private static void CheckStale()
    {
        if (StaleViews.Count == 0) return;
        ulong now = Time.GetTicksMsec();
        if (now < _staleCheckMs) return;
        _staleCheckMs = now + 250;
        List<GridView> done = null;
        foreach (GridView v in StaleViews)
        {
            bool gone = !GodotObject.IsInstanceValid(v.Body);
            if (!gone && v.FarFromViewer()) continue;
            if (!gone)
                foreach (Chunk c in v._stale)
                    Pending.Enqueue((v, c, Wait.Stale));
            v._stale.Clear();
            (done ??= new List<GridView>()).Add(v);
        }

        if (done != null)
            foreach (GridView v in done)
                StaleViews.Remove(v);
    }

    /// <summary>Chunks still waiting for their detailed meshes.</summary>
    public static int PendingChunks => Pending.Count;

    /// <summary>Builds waiting chunks' detailed meshes for up to <paramref name="budgetMs"/> of this frame.</summary>
    public static void Pump(double budgetMs)
    {
        CheckStale();
        // (More while machines are waiting off-stage for their looks: they join the battle when they're done.)
        if (_stagedWaiting > 0) budgetMs = Math.Max(budgetMs, StagedBudgetMs);
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        double Spent() => (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        // Machines waiting off-stage first: their detailed meshes, then their far models.
        while (StagedPending.Count > 0)
        {
            (GridView v, Chunk c, _) = StagedPending.Dequeue();
            v.LookPieceDone();
            if (!c.VisualDirty || !GodotObject.IsInstanceValid(v.Body) || !v._chunks.ContainsKey(c.Key)) continue;
            v.RebuildVisual(c, share: true, initial: true);
            c.VisualDirty = false;
            if (Spent() > budgetMs) return;
        }

        while (Spent() < budgetMs && BuildOneFar(StagedFar))
        {
        }

        if (Spent() >= budgetMs) return;
        while (Pending.Count > 0)
        {
            (GridView v, Chunk c, Wait why) = Pending.Dequeue();
            if (why == Wait.Damage) c.Queued = false;
            if (why == Wait.Fresh) v.LookPieceDone();
            if (!c.VisualDirty || !GodotObject.IsInstanceValid(v.Body) || !v._chunks.ContainsKey(c.Key)) continue;
            // (A first build may use the meshes shared by machines of its design; a damaged chunk can't. Only damage
            // done close up still needs its far model redone.)
            v.RebuildVisual(c, share: why == Wait.Fresh, initial: why != Wait.Damage);
            c.VisualDirty = false;
            if (Spent() > budgetMs) return;
        }

        // Then big machines' far models, a piece at a time, in what's left of the budget.
        while (Spent() < budgetMs && BuildOneFar(FarPending))
        {
        }
    }

    /// <summary>Rebuilds the batches and merged colliders of every chunk that changed.</summary>
    public void Flush()
    {
        _flushQueued = false;
        if (!GodotObject.IsInstanceValid(Body)) return;
        _nearNodes.RemoveAll(n => !GodotObject.IsInstanceValid(n.g));
        bool spread = _building && (_staged || SpreadBigBuilds && Model.Blocks.Count >= BigBuildBlocks);
        bool far = !_building && _dirty.Count > 0 && FarFromViewer();
        foreach (Chunk c in _dirty)
        {
            if (c.VisualDirty && spread)
            {
                (_staged ? StagedPending : Pending).Enqueue((this, c, Wait.Fresh));
                LookPieceWaiting();
                continue;
            }

            // Too far off to see its detail: the far model now, the detailed meshes when the camera comes near.
            if (c.VisualDirty && far && !_chunked[c.Section])
            {
                FarChanged(c.Section, c);
                if (_stale.Add(c)) StaleViews.Add(this);
                continue;
            }

            // Close up: at once for the machine you're in (and while a machine is being made), else within the next
            // frames' budget (it stays dirty, so it's queued once however many hits it takes meanwhile).
            if (c.VisualDirty && !_building && this != Focus && !RebuildNow)
            {
                if (!c.Queued) Pending.Enqueue((this, c, Wait.Damage));
                c.Queued = true;
                continue;
            }

            if (c.VisualDirty)
            {
                long v0 = Perf.Now;
                RebuildVisual(c);
                if (_building) _buildMeshTicks += Perf.Now - v0;
            }

            c.VisualDirty = false;
        }

        _dirty.Clear();
        if (_colDirty.Count == 0) return;
        if (_building || CollidersNow)
        {
            long c0 = Perf.Now;
            foreach (ColliderGroup g in _colDirty) RebuildColliders(g);
            if (_building) _buildColliderTicks += Perf.Now - c0;
            _colDirty.Clear();
            ColliderUpdates++;
        }
        else
        {
            LaterColliders();
        }
    }

    /// <param name="share">Use and fill the meshes shared by machines of the same design (while it's being made).</param>
    /// <param name="initial">Its first build (spread over frames): its far model is already right.</param>
    private void RebuildVisual(Chunk c, bool? share = null, bool initial = false)
    {
        bool sharing = (share ?? _building) && _shared != null;
        if (c.Node == null)
        {
            c.Node = new Node3D { Name = "Batch" };
            _sections[c.Section].AddChild(c.Node);
        }

        foreach (Node child in c.Node.GetChildren())
        {
            c.Node.RemoveChild(child);
            child.QueueFree();
        }

        // A vehicle fresh from a design it shares with others reuses their meshes.
        if (sharing && _shared.Chunks.TryGetValue(c.Key, out List<Piece> pieces))
        {
            foreach (Piece piece in pieces)
            {
                GeometryInstance3D g = Weathered(piece.Instance());
                ApplyNear(g, NearEnd(c.Section, piece.Tier));
                c.Node.AddChild(g);
            }

            return;
        }

        long started = Perf.Now;
        if (!initial) FarChanged(c.Section, c);
        List<Piece> made = sharing ? new List<Piece>() : null;
        var groups = new Dictionary<(Mesh, Material, Tier), List<(Transform3D xf, int o)>>();
        var surface = new List<Int3>();
        foreach (BlockInstance b in c.Blocks)
        {
            if (!b.Alive) continue;
            if (BlockVisuals.IsAnimated(b.Def))
            {
                // A wheel's mount stays with the body while the wheel springs, steers and spins.
                if (b.Def.IsWheelLike)
                    foreach (ModelPart jp in Joints.For(b.Def, b.Cell, 0, CaliberOf(b), DefAt(c.Section)))
                    {
                        if (jp.Node != Joints.Fixed) continue;
                        (Mesh jm, Material jmat, Transform3D jx, Paint jf) = BlockVisuals.PartOf(b.Def, jp);
                        Material mm = _livery != null && Liveries.Paints(b.Def, jf) ? Paintwork.Part(b.Def, _livery, jf == Paint.SelfDark, _waterline) : jmat;
                        var gk = (jm, mm, Tier.Normal);
                        if (!groups.TryGetValue(gk, out List<(Transform3D, int)> gl)) groups[gk] = gl = new List<(Transform3D, int)>();
                        gl.Add((Conv.BlockTransform(b.Cell, 0) * jx, 0));
                    }

                continue;
            }

            if (BlockModels.IsSurface(b.Def))
            {
                surface.AddRange(b.Cells);
                continue;
            }

            // Machinery walled in on every side by solid plate can't be seen from anywhere: not drawn. It
            // comes back as soon as a neighbor is shot away.
            if (Enclosed(b)) continue;

            Transform3D at = Conv.BlockTransform(b.Cell, b.Orientation);
            Tier blockTier = TierOf(b.Def);
            void AddPart(Mesh mesh, Material own, Transform3D local, Paint finish)
            {
                Material mat = _livery != null && Liveries.Paints(b.Def, finish) ? Paintwork.Part(b.Def, _livery, finish == Paint.SelfDark, _waterline) : own;
                // Small parts (bolts, rails, handles) and the things inside drop out sooner than the rest.
                Tier tier = blockTier == Tier.Normal && IsSmall(mesh, local) ? Tier.Small : blockTier;
                if (!groups.TryGetValue((mesh, mat, tier), out List<(Transform3D, int)> list)) groups[(mesh, mat, tier)] = list = new List<(Transform3D, int)>();
                list.Add((at * local, b.Orientation));
            }

            foreach ((Mesh mesh, Material own, Transform3D local, Paint finish) in BlockVisuals.PartsOf(b.Def, CaliberOf(b)))
                AddPart(mesh, own, local, finish);
            foreach (ModelPart jp in Joints.For(b.Def, b.Cell, b.Orientation, CaliberOf(b), DefAt(c.Section)))
            {
                (Mesh jm, Material jmat, Transform3D jx, Paint jf) = BlockVisuals.PartOf(b.Def, jp);
                AddPart(jm, jmat, jx, jf);
            }
        }

        // Every part that shares a material and a detail tier is baked into one mesh, already in place: one draw
        // call per material (and one per shadow split) instead of one per kind of part. A battleship near the camera
        // was about 2,700 batches this way.
        var byMaterial = new Dictionary<(Material, Tier), List<(Mesh, List<(Transform3D, int)>)>>();
        foreach (((Mesh mesh, Material mat, Tier tier), List<(Transform3D xf, int o)> xfs) in groups)
        {
            if (!byMaterial.TryGetValue((mat, tier), out var list)) byMaterial[(mat, tier)] = list = new List<(Mesh, List<(Transform3D, int)>)>();
            list.Add((mesh, xfs));
        }

        foreach (((Material mat, Tier tier), var parts) in byMaterial)
        {
            ArrayMesh baked = Bake(parts);
            if (baked == null) continue;
            var piece = new Piece
            {
                Res = baked, Mat = mat, Tier = tier,
                // Small parts' and interior items' shadows can't be made out; leaving them out of the shadow
                // passes saves drawing them again for every shadow split.
                ShadowOff = tier != Tier.Normal || mat is StandardMaterial3D sm && sm.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded,
            };
            made?.Add(piece);
            GeometryInstance3D g = Weathered(piece.Instance());
            ApplyNear(g, NearEnd(c.Section, tier));
            c.Node.AddChild(g);
            // A mesh nobody else will share: its C# handle let go now (the instance keeps the mesh), not on the
            // finalizer thread later.
            if (made == null) baked.Dispose();
        }

        if (surface.Count > 0)
            foreach ((int mat, HullMesher.Surface s) in HullMesher.Build(surface, new SectionGrid(this, c.Section), Conv.CS))
            {
                if (s.Indices.Count == 0) continue;
                var piece = new Piece { Res = BlockVisuals.HullMesh(s), Mat = PlatingMaterial(_surfaceDefs[mat]) };
                made?.Add(piece);
                GeometryInstance3D g = Weathered(piece.Instance());
                ApplyNear(g, NearEnd(c.Section, Tier.Normal));
                c.Node.AddChild(g);
                if (made == null) piece.Res.Dispose();
            }

        if (made != null) _shared.Chunks[c.Key] = made;
        Perf.Add(Perf.Visuals, started);
    }

    private readonly float _wear, _mud;

    private static readonly Dictionary<Mesh, (Vector3[] v, Vector3[] n, Color[] c, int[] i)> BakeData = new();

    /// <summary>A mesh's vertices, normals, colours and triangles (all its surfaces together), kept for baking.</summary>
    private static (Vector3[] v, Vector3[] n, Color[] c, int[] i) DataOf(Mesh mesh)
    {
        if (BakeData.TryGetValue(mesh, out var d)) return d;
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var c = new List<Color>();
        var idx = new List<int>();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            Godot.Collections.Array arr = mesh.SurfaceGetArrays(s);
            Vector3[] sv = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] sn = arr[(int)Mesh.ArrayType.Normal].AsVector3Array();
            Color[] sc = arr[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil ? Array.Empty<Color>() : arr[(int)Mesh.ArrayType.Color].AsColorArray();
            int[] si = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? Array.Empty<int>() : arr[(int)Mesh.ArrayType.Index].AsInt32Array();
            int b = v.Count;
            v.AddRange(sv);
            for (int k = 0; k < sv.Length; k++)
            {
                n.Add(k < sn.Length ? sn[k] : Vector3.Up);
                c.Add(k < sc.Length ? sc[k] : Colors.White);
            }

            if (si.Length == 0)
                for (int k = 0; k < sv.Length; k++) idx.Add(b + k);
            else
                foreach (int k in si) idx.Add(b + k);
        }

        return BakeData[mesh] = (v.ToArray(), n.ToArray(), c.ToArray(), idx.ToArray());
    }

    /// <summary>Copies every placed instance of each mesh into one mesh in the section's frame.</summary>
    private static ArrayMesh Bake(List<(Mesh mesh, List<(Transform3D xf, int o)> xfs)> parts)
    {
        int nv = 0, ni = 0;
        foreach ((Mesh mesh, List<(Transform3D, int)> xfs) in parts)
        {
            var d = DataOf(mesh);
            nv += d.v.Length * xfs.Count;
            ni += d.i.Length * xfs.Count;
        }

        if (nv == 0 || ni == 0) return null;
        var verts = new Vector3[nv];
        var norms = new Vector3[nv];
        var cols = new Color[nv];
        var idx = new int[ni];
        int vo = 0, io = 0;
        foreach ((Mesh mesh, List<(Transform3D xf, int o)> xfs) in parts)
        {
            var d = DataOf(mesh);
            foreach ((Transform3D xf, _) in xfs)
            {
                Basis nb = xf.Basis.Inverse().Transposed();
                for (int k = 0; k < d.v.Length; k++)
                {
                    verts[vo + k] = xf * d.v[k];
                    norms[vo + k] = (nb * d.n[k]).Normalized();
                    cols[vo + k] = d.c[k];
                }

                for (int k = 0; k < d.i.Length; k++) idx[io + k] = vo + d.i[k];
                vo += d.v.Length;
                io += d.i.Length;
            }
        }

        return MeshMaker.Make(verts, norms, cols, idx);
    }

    /// <summary>How worn and how muddy this machine is (the shader's per-instance settings).</summary>
    private GeometryInstance3D Weathered(GeometryInstance3D g)
    {
        if (g.MaterialOverride is ShaderMaterial)
        {
            g.SetInstanceShaderParameter("wear_amount", _wear);
            g.SetInstanceShaderParameter("mud_amount", _mud);
        }

        return g;
    }

    /// <summary>What's in a cell of a section and how it's turned (for working out joints), or nothing.</summary>
    private Func<Int3, Placed> DefAt(int section)
    {
        Dictionary<Int3, BlockInstance> cells = Model.Sections[section].Cells;
        return c => cells.TryGetValue(c, out BlockInstance x) && x.Alive ? new Placed(x.Def, x.Orientation) : default;
    }

    /// <summary>The material for a merged surface: glass as framed panes, plating in the paint job, or the block's own.</summary>
    private Material PlatingMaterial(BlockDef def)
    {
        if (def.Glass) return Paintwork.Glass(def, _livery, plating: true);
        return _livery != null && !def.Unpainted ? Paintwork.Plating(def, _livery, _waterline) : BlockVisuals.SurfaceMaterial(def);
    }

    /// <summary>Merges the chunk's solid cells into boxes: runs along X, then rows along Z, then layers along Y.</summary>
    private void RebuildColliders(ColliderGroup g)
    {
        foreach ((CollisionShape3D shape, _) in g.Colliders)
        {
            if (!GodotObject.IsInstanceValid(shape)) continue;
            shape.GetParent()?.RemoveChild(shape);
            shape.QueueFree();
        }

        g.Colliders.Clear();
        var solid = new List<Int3>();
        foreach (BlockInstance b in g.Blocks)
            if (b.Alive)
                solid.AddRange(b.Cells);
        if (solid.Count == 0) return;
        PhysicsBody3D onto = BodyOf(g.Section);
        foreach ((Int3 min, Int3 size) in ColliderBoxes.Merge(solid))
        {
            Vector3 extent = new Vector3(size.X, size.Y, size.Z) * Conv.CS;
            Vector3 center = (min.G() + new Vector3(size.X - 1, size.Y - 1, size.Z - 1) * 0.5f) * Conv.CS;
            var local = new Transform3D(Basis.Identity, center);
            var shape = new CollisionShape3D { Shape = BoxOfSize(extent), Transform = OnBody(g.Section, local) };
            onto.AddChild(shape);
            g.Colliders.Add((shape, local));
        }
    }

    private static readonly Dictionary<Vector3, BoxShape3D> Boxes = new();

    /// <summary>
    /// A box shape of this size, one per size, shared by every collider that size (nothing changes a collider's shape
    /// once it's made: a changed group gets new colliders). A battleship has thousands of boxes but few sizes.
    /// </summary>
    private static BoxShape3D BoxOfSize(Vector3 size)
    {
        if (!Boxes.TryGetValue(size, out BoxShape3D box)) Boxes[size] = box = new BoxShape3D { Size = size };
        return box;
    }

    public Node3D SectionNode(int id) => _sections[id];

    /// <summary>The block's own node, for blocks that animate (wheels, propellers, flaps...). Null for batched blocks.</summary>
    public Node3D VisualOf(BlockInstance b) => _nodes.TryGetValue(b, out BlockNodes n) ? n.Visual : null;

    /// <summary>Where a section is in the world right now.</summary>
    public Transform3D SectionGlobal(int id) => _visualsPerFrame ? SectionWorldFast(id) : _sections[id].GlobalTransform;

    /// <summary>
    /// A machine's look (every section node and what's under it) is moved once a frame, not with every physics step.
    /// Every time the physics engine moves a body, Godot passes the move on to every node under it, and a tank has
    /// hundreds of visual pieces; below 60 FPS that happened up to three times a frame for every machine, and it was
    /// more than half of what looked like the physics engine's time in the big drill (75 ms of a frame down to 32). The
    /// hull's node stands apart from the body (top level) and is put where the body is each frame; where sections are
    /// is worked out from the body (SectionWorldFast), and what has to follow the body exactly (colliders, moving parts'
    /// bodies) hangs from the body itself. Off (the old way) with --visuals-every-step, for comparing.
    /// </summary>
    public static bool VisualsPerFrame = true;

    private readonly bool _visualsPerFrame;
    private static readonly HashSet<GridView> VisualRoots = new();

    /// <summary>Puts this machine's look where its body is now (before marking a hit on it, so the mark lands where the hit was).</summary>
    public void SyncVisualRoot()
    {
        if (!_visualsPerFrame || !GodotObject.IsInstanceValid(Body) || !Body.IsInsideTree()) return;
        _syncedXf = Body.GlobalTransform;
        _sections[0].GlobalTransform = _syncedXf;
        FlushPoses();
    }

    /// <summary>Where the look was last put: a machine that hasn't moved since (parked, or at rest) isn't moved again.</summary>
    private Transform3D _syncedXf = new(Basis.Identity, new Vector3(float.NaN, 0, 0));

    /// <summary>Puts each machine's look where its body is (each frame, when looks are moved once a frame).</summary>
    public static void SyncVisualRoots()
    {
        if (VisualRoots.Count == 0) return;
        List<GridView> gone = null;
        foreach (GridView v in VisualRoots)
        {
            if (!GodotObject.IsInstanceValid(v.Body) || !GodotObject.IsInstanceValid(v._sections[0]))
            {
                (gone ??= new List<GridView>()).Add(v);
                continue;
            }

            if (!v.Body.IsInsideTree()) continue;
            // (Moving the look passes the move on to every visual piece under it: not worth it when nothing moved.)
            Transform3D xf = v.Body.GlobalTransform;
            if (xf == v._syncedXf) continue;
            v._syncedXf = xf;
            v._sections[0].GlobalTransform = xf;
        }

        if (gone != null)
            foreach (GridView v in gone)
                VisualRoots.Remove(v);

        foreach (GridView v in Posed) v.FlushPoses();
        Posed.Clear();
    }

    /// <summary>A section's placement relative to the body, combining every turn above it.</summary>
    public Transform3D SectionToBody(int id)
    {
        Transform3D t = Transform3D.Identity;
        for (int s = id; s >= 0; s = Model.Sections[s].Parent)
            t = Conv.SectionLocal(Model.Sections[s]) * t;
        return t;
    }

    /// <summary>Poses a moving part's section: a turn (radians) round its axis through its pivot, and a slide (cells).</summary>
    public void SetPose(int sectionId, float angle, System.Numerics.Vector3 shift)
    {
        Section s = Model.Sections[sectionId];
        if (s.Angle == angle && s.Shift == shift) return;
        s.Angle = angle;
        s.Shift = shift;
        Turned(sectionId);
        _sectionBodiesDirty = true;
    }

    public void SetAngle(int sectionId, float angle)
    {
        Section s = Model.Sections[sectionId];
        if (s.Angle == angle) return;
        s.Angle = angle;
        Turned(sectionId);
        _sectionBodiesDirty = _sectionBodiesDirty || _hasSectionBodies;
    }

    /// <summary>
    /// Sections whose look hasn't been turned to match yet. Where a machine's look is moved once a frame, so are its
    /// turrets and guns: AI crews turn them every physics step (up to three a frame), and turning a section's node
    /// passes the move on to every visual piece on it. The cloud profile of the battle drill with battleships had that
    /// at 2.8% of all the time sampled, as much as the rest of their aiming put together.
    /// </summary>
    private readonly bool[] _poseStale;

    private bool _posePending;
    private static readonly List<GridView> Posed = new();

    private void Turned(int id)
    {
        _turnedAt[id] = ++_turns;
        if (!_visualsPerFrame)
        {
            _sections[id].Transform = Conv.SectionLocal(Model.Sections[id]);
            return;
        }

        _poseStale[id] = true;
        if (_posePending) return;
        _posePending = true;
        Posed.Add(this);
    }

    /// <summary>Turns the look of every section that turned since last time.</summary>
    private void FlushPoses()
    {
        if (!_posePending) return;
        _posePending = false;
        for (int i = 0; i < _poseStale.Length; i++)
        {
            if (!_poseStale[i]) continue;
            _poseStale[i] = false;
            if (GodotObject.IsInstanceValid(_sections[i])) _sections[i].Transform = Conv.SectionLocal(Model.Sections[i]);
        }
    }

    /// <summary>
    /// Where a section is in the world, worked out in C# from the body's place at the start of this physics
    /// step and the turret angles, without asking the engine for every section. Good for shell and blast tests.
    /// </summary>
    public Transform3D SectionWorldFast(int id)
    {
        // (Read again at the start of each physics step and each frame: asking Godot for the physics frame number on
        // every call was over 1% of the big drill.)
        ulong f = FrameClock.Epoch;
        if (f != _bodyFrame)
        {
            _bodyFrame = f;
            _bodyXf = Body.GlobalTransform;
        }

        // (Every section's place used to be worked out again whenever any turret or gun turned: a battleship's crews
        // turning a dozen guns each step, each followed by a look at where it now points, did that a few dozen times a
        // step over every section; the profile had it at 2.9% of all the time sampled. Now only what moved is redone,
        // and a section's place in the world is kept for the rest of the step.)
        long turned = TurnedAbove(id);
        if (_worldEpoch[id] == f && _worldAt[id] == turned) return _world[id];
        _worldEpoch[id] = f;
        _worldAt[id] = turned;
        return _world[id] = _bodyXf * ToBody(id);
    }

    /// <summary>The last time this section or any above it turned.</summary>
    private long TurnedAbove(int id)
    {
        long t = 0;
        for (int i = id; i >= 0; i = Model.Sections[i].Parent)
            if (_turnedAt[i] > t) t = _turnedAt[i];
        return t;
    }

    /// <summary>A section's place on the body, worked out again only when it or one above it has turned since.</summary>
    private Transform3D ToBody(int id)
    {
        long turned = TurnedAbove(id);
        if (_toBodyAt[id] == turned) return _toBody[id];
        Section s = Model.Sections[id];
        _toBody[id] = (s.Parent >= 0 ? ToBody(s.Parent) : Transform3D.Identity) * Conv.SectionLocal(s);
        _toBodyAt[id] = turned;
        return _toBody[id];
    }

    /// <summary>Whether a ray passes close enough to a section's blocks to be worth walking through them.</summary>
    public bool RayNearSection(Section s, in Transform3D sectionWorld, Vector3 from, Vector3 dir, float len)
    {
        Vector3 lo = s.Min.G() * Conv.CS, hi = s.Max.G() * Conv.CS;
        Vector3 center = sectionWorld * ((lo + hi) * 0.5f);
        float radius = (hi - lo).Length() * 0.5f + Conv.CS * 1.5f;
        float t = Mathf.Clamp((center - from).Dot(dir), 0f, len);
        return (from + dir * t).DistanceSquaredTo(center) <= radius * radius;
    }

    /// <summary>
    /// Moves turret colliders to match the visuals. Physics engines rebuild a body's shape when a collider
    /// moves, so this only happens once a section has turned a few degrees.
    /// </summary>
    private bool[] _syncDirty;
    private bool _heavyCollision;
    private ulong _lastSyncMs;
    private const ulong HeavySyncMs = 2000;
    private float _syncNear = -1f;

    public void SyncColliders(bool force = false)
    {
        // Moving parts' bodies go where their sections are posed now.
        if (_sectionBodiesDirty)
        {
            _sectionBodiesDirty = false;
            for (int i = 0; i < _sectionBodies.Length; i++)
                if (_sectionBodies[i] is { } sb && GodotObject.IsInstanceValid(sb))
                    sb.Transform = SectionToBody(i);
        }

        // Out of reach of the camera nobody walks on its turrets or bumps them, so they're left where they were: every
        // move makes the physics engine rebuild the body's whole shape, and two hundred machines in a battle, or a
        // battleship's forty turrets, did that so often the game froze for a moment every second. They catch up when
        // you come close.
        if (!force)
        {
            if (_syncNear < 0) _syncNear = BoundingRadius() + 60f;
            if (Body.GlobalPosition.DistanceSquaredTo(WorldQuery.Viewer) > _syncNear * _syncNear) return;
        }

        // Every collider move makes the physics engine rebuild the body's whole shape. A big machine has hundreds
        // of boxes and dozens of turrets tracking targets, so even close by it catches its turret colliders up only
        // every two seconds (they trail the guns a little; you can walk on them).
        if (!force && _heavyCollision)
        {
            ulong now = Time.GetTicksMsec();
            if (now - _lastSyncMs < HeavySyncMs) return;
            _lastSyncMs = now;
        }

        _syncDirty ??= new bool[Model.Sections.Count];
        bool[] dirty = _syncDirty;
        System.Array.Clear(dirty);
        bool any = false;
        foreach (Section s in Model.Sections)
        {
            bool parentDirty = s.Parent >= 0 && dirty[s.Parent];
            if (s.Kind == SectionKind.Hull && !force) continue;
            // (A moving part's section has a body of its own that follows it.)
            if (_sectionBodies[s.Id] != null) continue;
            if (!force && !parentDirty && MathF.Abs(s.Angle - _syncedAngle[s.Id]) < Mathf.DegToRad(3f)) continue;
            dirty[s.Id] = true;
            _syncedAngle[s.Id] = s.Angle;
            any = true;
        }

        if (!any) return;
        foreach (ColliderGroup g in _colGroups.Values)
        {
            if (!dirty[g.Section]) continue;
            Transform3D toBody = SectionToBody(g.Section);
            foreach ((CollisionShape3D shape, Transform3D local) in g.Colliders)
                if (GodotObject.IsInstanceValid(shape)) shape.Transform = toBody * local;
        }

        foreach (KeyValuePair<BlockInstance, BlockNodes> kv in _nodes)
        {
            if (kv.Value.Collider == null || !dirty[kv.Key.Section]) continue;
            kv.Value.Collider.Transform = SectionToBody(kv.Key.Section) * Conv.BlockTransform(kv.Key.Cell, kv.Key.Orientation);
        }
    }

    /// <summary>World-space center of a block, following any turret or gun turn.</summary>
    public Vector3 BlockWorldPos(BlockInstance b) => SectionGlobal(b.Section) * (b.Center.G() * Conv.CS);

    /// <summary>Radius around the body origin that contains every block, however its turrets are turned.</summary>
    public float BoundingRadius()
    {
        return Model.MaxReach() * Conv.CS + Conv.CS * 2f;
    }
}
