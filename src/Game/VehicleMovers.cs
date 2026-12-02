using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Moving parts at work (see "Moving parts and controls" in docs/DESIGN.md): hinges, pistons and rams, lift rails and
/// turntables move what's built on them as one stiff section. The section has a body of its own that follows it (set
/// up in <see cref="GridView"/>), so it collides and carries whatever stands on it, and moving it never makes the
/// physics engine rebuild the vehicle's shape. The part's own moving pieces (its top plate, a ram's tubes, a
/// carriage) are posed the same way, from <see cref="MotionSpec.Pose"/>.
/// </summary>
public partial class VehicleBody
{
    public sealed class MoverRt
    {
        public MoverInfo Info;
        public BlockInstance Block;
        public MotionSpec Spec;

        /// <summary>Where it is now and where it's going: degrees for hinges and turntables, meters for slides.</summary>
        public float Travel, Target;

        /// <summary>How its keys work on this design, and what they say: out (toggle or held), or which way (two keys).</summary>
        public ControlUse Use;
        public bool Out;
        public float Drive;
        public bool WasMoving;
        public readonly List<(Node3D Node, Vector3 At, string Name)> Nodes = new();
    }

    /// <summary>One for each of the design's moving parts (null for those that can't move), in the analysis's order.</summary>
    private MoverRt[] _movers = System.Array.Empty<MoverRt>();
    private List<ControlDef> _moverControls = new();

    public IReadOnlyList<MoverRt> Movers => _movers;

    private void SetupMovers()
    {
        _movers = new MoverRt[Analysis.Movers.Count];
        _moverControls = Controls.For(Analysis, Blueprint).Where(c => c.MoverIndex >= 0).ToList();
        for (int i = 0; i < Analysis.Movers.Count; i++)
        {
            MoverInfo m = Analysis.Movers[i];
            if (m.Section < 0 || !Model.Blocks.TryGetValue(m.Anchor, out BlockInstance b)) continue;
            var rt = new MoverRt { Info = m, Block = b, Spec = m.Def.Motion };
            FindNodes(rt);
            _movers[i] = rt;
        }

        foreach (ControlDef c in _moverControls)
            if (_movers[c.MoverIndex] is { } rt)
                rt.Use = c.Use;
    }

    /// <summary>The part's own moving pieces in its model: the face that carries the section, and a ram's tubes.</summary>
    private void FindNodes(MoverRt rt)
    {
        rt.Nodes.Clear();
        if (View.VisualOf(rt.Block) is not { } visual) return;
        foreach (Node child in visual.GetChildren())
        {
            string name = child.Name;
            if (child is Node3D n && (name == MotionSpec.Node || name.StartsWith("Stage"))) rt.Nodes.Add((n, n.Position, name));
        }
    }

    /// <summary>
    /// Reads the keys of the design's moving parts (from any seat you're in). Returns something to tell you, or null:
    /// a part that's too heavily loaded, or wrecked, doesn't move.
    /// </summary>
    public string MoverInput()
    {
        string say = null;
        foreach (ControlDef c in _moverControls)
        {
            if (_movers[c.MoverIndex] is not { } rt || !c.Actions.All(a => InputMap.HasAction(a))) continue;
            bool pressedNow = c.Actions.Any(a => Input.IsActionJustPressed(a));
            switch (rt.Use)
            {
                case ControlUse.Toggle:
                    if (Input.IsActionJustPressed(c.Actions[0])) rt.Out = !rt.Out;
                    break;
                case ControlUse.Hold:
                    rt.Out = Input.IsActionPressed(c.Actions[0]);
                    break;
                default:
                    rt.Drive = Input.GetAxis(c.Actions[0], c.Actions[1]);
                    break;
            }

            if (!pressedNow) continue;
            if (!rt.Block.Alive) say = $"{rt.Info.Name} is wrecked: it stays where it is";
            else if (rt.Info.Overloaded)
                say = $"{rt.Info.Name} can't move it: {rt.Info.CarriedKg / 1000f:0.#} t on a part that moves {rt.Spec.LoadKg / 1000f:0.#} t";
        }

        return say;
    }

    /// <summary>Lets go of every moving part's keys (you got out): held parts go back, the rest stay where they are.</summary>
    public void ReleaseMovers()
    {
        foreach (MoverRt rt in _movers)
        {
            if (rt == null) continue;
            rt.Drive = 0;
            if (rt.Use == ControlUse.Hold) rt.Out = false;
        }
    }

    /// <summary>For scripted runs (the movers benchmark): sends a part out or back, or sets which way a turntable turns.</summary>
    public void SetMover(int index, bool outward, float drive = 0f)
    {
        if (index < 0 || index >= _movers.Length || _movers[index] is not { } rt) return;
        rt.Out = outward;
        rt.Drive = drive;
    }

    /// <summary>
    /// For checking: the furthest any moving section's body is, in the physics engine, from where its section is drawn
    /// (m), measured at its origin and at points 3 m out along each axis. A body that follows properly is at most a
    /// physics step behind; one left behind drifts away by metres.
    /// </summary>
    public float MoverDrift()
    {
        float worst = 0f;
        foreach (MoverRt rt in _movers)
        {
            if (rt == null || View.SectionBody(rt.Info.Section) is not { } body) continue;
            Transform3D physics = PhysicsServer3D.BodyGetState(body.GetRid(), PhysicsServer3D.BodyState.Transform).AsTransform3D();
            Transform3D drawn = View.SectionGlobal(rt.Info.Section);
            foreach (Vector3 p in new[] { Vector3.Zero, new Vector3(3, 0, 0), new Vector3(0, 3, 0), new Vector3(0, 0, 3) })
                worst = Mathf.Max(worst, (physics * p).DistanceTo(drawn * p));
        }

        return worst;
    }

    private void MoverTick(float dt)
    {
        foreach (MoverRt rt in _movers)
        {
            if (rt == null || rt.Info.Overloaded) continue;
            if (!rt.Block.Alive)
            {
                // Welded back, it takes up where it was.
                if (!Model.Blocks.TryGetValue(rt.Info.Anchor, out BlockInstance again) || !again.Alive || again == rt.Block) continue;
                rt.Block = again;
                FindNodes(rt);
                Pose(rt);
            }

            MotionSpec s = rt.Spec;
            if (rt.Use == ControlUse.TwoKeys)
            {
                // Moves while a key is held, and stops where you let go.
                // (A turntable's "right" key turns it clockwise seen from above: the way that lowers its angle.)
                float drive = s.Kind == MotionKind.Spin ? -rt.Drive : rt.Drive;
                if (drive == 0) rt.Target = rt.Travel;
                else if (s.Endless) rt.Target = rt.Travel + drive * s.Speed * dt;
                else rt.Target = drive > 0 ? s.Max : s.Min;
            }
            else
            {
                rt.Target = rt.Out ? s.Max : 0f;
            }

            if (Mathf.IsEqualApprox(rt.Travel, rt.Target))
            {
                if (rt.WasMoving && !s.Endless && rt.Use != ControlUse.TwoKeys) EndStop(rt);
                rt.WasMoving = false;
                continue;
            }

            rt.WasMoving = true;
            rt.Travel = Mathf.MoveToward(rt.Travel, rt.Target, s.Speed * dt);
            if (s.Endless) rt.Travel = Mathf.Wrap(rt.Travel, -180f, 180f);
            Pose(rt);
        }
    }

    /// <summary>Puts the part's section and its own moving pieces where its travel says.</summary>
    private void Pose(MoverRt rt)
    {
        MoverInfo m = rt.Info;
        if (rt.Spec.Kind == MotionKind.Slide)
            View.SetPose(m.Section, 0f, m.Axis * (rt.Travel / Blueprint.CellSize));
        else
            View.SetPose(m.Section, Mathf.DegToRad(rt.Travel), System.Numerics.Vector3.Zero);
        foreach ((Node3D node, Vector3 rest, string name) in rt.Nodes)
            if (IsInstanceValid(node))
                node.Transform = new Transform3D(Basis.Identity, rest) * BlockVisuals.ToTransform(rt.Spec.Pose(name, rt.Travel));
    }

    /// <summary>A part reaching the end of its travel clunks (heard aboard).</summary>
    private void EndStop(MoverRt rt)
    {
        if (PlayerSeat == null && GlobalPosition.DistanceTo(WorldQuery.Viewer) > 60f) return;
        Sfx.At(GetParent<Node3D>(), View.BlockWorldPos(rt.Block), SoundId.PlaceHeavy, -10f, 0.6f, 8f, delayByDistance: false);
    }

    /// <summary>
    /// Moves the machine somewhere at once (recovering it, placing it). Its moving parts' bodies are taken out of the
    /// physics world and put back at the new place: otherwise the engine sweeps them there in one step as if they'd
    /// moved that far that fast (for a moment they were still where the machine had been, and anything in their way
    /// would be thrown).
    /// </summary>
    public void Teleport(Transform3D to)
    {
        GlobalTransform = to;
        View.ReseatSectionBodies();
    }

    /// <summary>The machine's own physics bodies (itself and its moving parts' sections), for rays that shouldn't meet it.</summary>
    public Godot.Collections.Array<Rid> OwnRids()
    {
        // (Made once and kept: a new Godot array on every ray was garbage for .NET to clean up. The bodies' ids
        // don't change, even when a teleport takes them out of the world and puts them back.)
        if (_ownRids != null) return _ownRids;
        _ownRids = new Godot.Collections.Array<Rid> { GetRid() };
        foreach (Rid r in View.SectionBodyRids) _ownRids.Add(r);
        return _ownRids;
    }

    private Godot.Collections.Array<Rid> _ownRids;

    /// <summary>
    /// The vehicle or structure a physics collider belongs to: the body itself, or the vehicle that owns a moving part's
    /// section body. Null for anything else.
    /// </summary>
    public static RigidBody3D HostOf(GodotObject collider) => collider switch
    {
        RigidBody3D rb when rb is IGridHost => rb,
        Node n when n.HasMeta("vehicle") && n.GetMeta("vehicle").AsGodotObject() is RigidBody3D v && IsInstanceValid(v) => v,
        _ => null,
    };
}
