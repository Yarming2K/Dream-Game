using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;
using Num = System.Numerics;

namespace DreamGame.Game;

/// <summary>
/// The ground planner (P), on the range and in the world: mark a zone on the ground and the thing itself appears
/// (see <see cref="GroundZones"/>). A camera looks down over where you are; drag along the ground from one end of
/// the zone to the other (its length and heading), the mouse wheel zooms (Shift: makes it wider or narrower), R
/// turns it 15°, WASD or a right drag moves the view. The panel picks the kind and the surface and shows the earth to
/// move, what's wrong and which designs fit. Enter builds it: the ground is levelled and the surface, paint, lights
/// and buildings (a hangar, a motor pool's workshop, supply points, a quay) appear. P or Esc closes it.
/// </summary>
public partial class TestRange
{
    private bool _planOpen;
    private Camera3D _planCam, _planPrevCam;
    private Num.Vector2 _planLook;
    private float _planHeight = 320f;
    private GroundZone _planZone;
    private GroundPlan _plan;
    private Node3D _planPreview, _sites;
    private bool _planDragging, _planPanning;
    private Num.Vector2 _planFrom;
    private PanelContainer _planPanel;
    private VBoxContainer _planBody;
    private readonly Dictionary<ZoneKind, Button> _planKinds = new();
    private readonly Dictionary<GroundSurface, Button> _planSurfaces = new();
    private const float SeaLevel = 0f;

    private bool Planning => _planOpen;

    private void TogglePlanner()
    {
        if (_planOpen) ClosePlanner();
        else OpenPlanner();
    }

    private void OpenPlanner()
    {
        if (Terrain.Earth == null) return;
        _planOpen = true;
        _planPrevCam = GetViewport().GetCamera3D();
        Vector3 me = Mounted ? _mount.GlobalPosition : _me.GlobalPosition;
        _planLook = new Num.Vector2(me.X, me.Z);
        _planCam ??= new Camera3D { Fov = 55f, Far = 9000f, Name = "PlannerCamera" };
        if (_planCam.GetParent() == null) AddChild(_planCam);
        _planCam.MakeCurrent();
        _planPreview ??= new Node3D { Name = "PlanPreview" };
        if (_planPreview.GetParent() == null) AddChild(_planPreview);
        _sites ??= new Node3D { Name = "Sites" };
        if (_sites.GetParent() == null) AddChild(_sites);
        if (_planPanel == null) BuildPlanPanel();
        _planPanel.Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _planZone ??= NewPlanZone(ZoneKind.Runway, _planLook);
        _planZone.Center = _planLook;
        ZoneGuests.Start();
        Replan();
        Sfx.Play2D(this, SoundId.Tick, -6f, 1.1f);
    }

    private void ClosePlanner()
    {
        _planOpen = false;
        _planDragging = _planPanning = false;
        if (_planPanel != null) _planPanel.Visible = false;
        ClearNode(_planPreview);
        if (IsInstanceValid(_planPrevCam)) _planPrevCam.MakeCurrent();
        Input.MouseMode = Input.MouseModeEnum.Captured;
        Sfx.Play2D(this, SoundId.Tick, -6f, 0.9f);
    }

    private static GroundZone NewPlanZone(ZoneKind kind, Num.Vector2 at)
    {
        (float l, float w) = GroundZones.DefaultSize(kind);
        return new GroundZone { Kind = kind, Center = at, LengthM = l, WidthM = w, Surface = GroundZones.DefaultSurface(kind) };
    }

    private static void ClearNode(Node n)
    {
        if (n == null) return;
        foreach (Node c in n.GetChildren())
        {
            n.RemoveChild(c);
            c.QueueFree();
        }
    }

    private float GroundAt(float x, float z) => Terrain.Earth.Field.HeightAt(x, z);

    /// <summary>Where the mouse points on the ground, if anywhere.</summary>
    private bool PlanGroundPoint(Vector2 mouse, out Num.Vector2 at)
    {
        at = default;
        Vector3 o = _planCam.ProjectRayOrigin(mouse), d = _planCam.ProjectRayNormal(mouse);
        if (Terrain.Earth.Field.Raycast(o.N(), (o + d * 12000f).N(), out float dist, out _))
        {
            Vector3 p = o + d * dist;
            at = new Num.Vector2(p.X, p.Z);
            return true;
        }

        // Over the sea: where the ray meets the water.
        if (d.Y >= -1e-3f) return false;
        Vector3 w = o + d * ((SeaLevel - o.Y) / d.Y);
        at = new Num.Vector2(w.X, w.Z);
        return true;
    }

    private void PlanProcess(float dt)
    {
        if (!_planOpen) return;
        Vector2 move = Input.GetVector("steer_left", "steer_right", "move_forward", "move_back");
        _planLook += new Num.Vector2(move.X, move.Y) * _planHeight * 0.9f * dt;
        float ground = GroundAt(_planLook.X, _planLook.Y);
        var look = new Vector3(_planLook.X, MathF.Max(ground, SeaLevel), _planLook.Y);
        _planCam.Position = look + new Vector3(0, _planHeight, _planHeight * 0.42f);
        _planCam.LookAt(look, Vector3.Up);
    }

    /// <summary>Input while the planner is open. True if it took the event.</summary>
    private bool PlanInput(InputEvent e)
    {
        if (!_planOpen) return false;
        switch (e)
        {
            case InputEventKey { Pressed: true } k:
                switch (k.PhysicalKeycode)
                {
                    case Key.P or Key.Escape:
                        ClosePlanner();
                        break;
                    case Key.Enter or Key.KpEnter:
                        BuildPlan();
                        break;
                    case Key.R:
                        _planZone.HeadingDeg = ((_planZone.HeadingDeg + (k.ShiftPressed ? -15f : 15f)) % 360f + 360f) % 360f;
                        Replan();
                        break;
                }

                return true;
            case InputEventMouseButton mb:
                if (GetViewport().GuiGetHoveredControl() != null) return false;
                if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && mb.Pressed)
                {
                    float f = mb.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1.13f;
                    if (mb.ShiftPressed)
                    {
                        _planZone.WidthM *= f;
                        Replan();
                    }
                    else _planHeight = Math.Clamp(_planHeight * f, 40f, 2500f);
                }
                else if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed && PlanGroundPoint(mb.Position, out Num.Vector2 at))
                    {
                        _planDragging = true;
                        _planFrom = at;
                        _planZone.Center = at;
                        Replan();
                    }
                    else if (!mb.Pressed) _planDragging = false;
                }
                else if (mb.ButtonIndex == MouseButton.Right) _planPanning = mb.Pressed;

                return true;
            case InputEventMouseMotion mm:
                if (_planPanning)
                {
                    float scale = _planHeight * 0.0016f;
                    _planLook -= new Num.Vector2(mm.Relative.X, mm.Relative.Y) * scale;
                }
                else if (_planDragging && PlanGroundPoint(mm.Position, out Num.Vector2 to))
                {
                    // From one end to the other: its length and heading (a square zone keeps its width in step).
                    Num.Vector2 d = to - _planFrom;
                    if (d.Length() > 4f)
                    {
                        _planZone.Center = (_planFrom + to) * 0.5f;
                        _planZone.LengthM = d.Length();
                        _planZone.HeadingDeg = (MathF.Atan2(d.X, -d.Y) * 180f / MathF.PI + 360f) % 360f;
                        if (_planZone.Kind == ZoneKind.Helipad) _planZone.WidthM = _planZone.LengthM;
                        Replan();
                    }
                }

                return true;
        }

        return false;
    }

    private void Replan()
    {
        _plan = GroundZones.Plan(_planZone, GroundAt, SeaLevel, _planZone.LengthM > 800f ? 4f : 2f);
        ClearNode(_planPreview);
        DrawSite(_plan, _planPreview, preview: true);
        RefreshPlanPanel();
    }

    private void BuildPlan()
    {
        if (_plan == null) return;
        if (!_plan.Ok)
        {
            Sfx.Play2D(this, SoundId.Error, -6f);
            return;
        }

        GroundPlan plan = _plan;
        (float cut, float fill) = Terrain.Earth.Level(plan);
        var site = new Node3D { Name = $"Site {Zones.KindName(plan.Zone.Kind)}" };
        _sites.AddChild(site);
        DrawSite(plan, site, preview: false);
        foreach (GroundStructure s in plan.Structures)
        {
            Num.Vector2 at = plan.Zone.ToWorld(s.Along, s.Across);
            float yaw = -(plan.Zone.HeadingDeg + 90f * s.Quarter);
            VehicleBody b = AddDummy(s.Design, new Vector3(at.X, plan.TargetAt(at), at.Y), yaw);
            b.Faction = 0;
        }

        Sfx.Play2D(this, SoundId.PlaceHeavy, -2f, 0.8f);
        AddFeed($"[color={Ui.Hex(Ui.Good)}]{Zones.KindName(plan.Zone.Kind).ToUpperInvariant()} BUILT  ·  {cut:N0} m³ dug, {fill:N0} m³ filled[/color]", true);
        // Ready for the next one beside it.
        _planZone = _planZone.Clone();
        _planZone.Center += _planZone.Right * (_planZone.WidthM + 30f);
        Replan();
    }

    // ---------- Drawing a zone on the ground ----------

    private static Color MarkColorOf(MarkColor c) => c == MarkColor.Yellow ? new Color(1f, 0.8f, 0.2f) : new Color(0.94f, 0.94f, 0.9f);

    private static Color LightColorOf(LightColor c) => c switch
    {
        LightColor.Green => new Color(0.3f, 1f, 0.45f),
        LightColor.Red => new Color(1f, 0.25f, 0.2f),
        LightColor.Blue => new Color(0.35f, 0.55f, 1f),
        _ => new Color(1f, 0.95f, 0.8f),
    };

    private static Color SurfaceColor(GroundSurface s) => s switch
    {
        GroundSurface.Gravel => new Color(0.47f, 0.44f, 0.4f),
        GroundSurface.SteelMatting => new Color(0.33f, 0.35f, 0.31f),
        _ => new Color(0.52f, 0.52f, 0.5f),
    };

    /// <summary>
    /// A zone's surface, paint and lights, laid on its finished ground; while planning, see-through, with its outline
    /// and the buildings' footprints, green if it can be built and red if not.
    /// </summary>
    private void DrawSite(GroundPlan plan, Node3D into, bool preview)
    {
        GroundZone z = plan.Zone;
        float yaw = -z.HeadingDeg * MathF.PI / 180f;
        float pitch = MathF.Atan(plan.Grade);
        float alpha = preview ? 0.55f : 1f;
        Vector3 At(float along, float across, float lift)
        {
            Num.Vector2 p = z.ToWorld(along, across);
            return new Vector3(p.X, plan.TargetAt(p) + lift, p.Y);
        }

        StandardMaterial3D Mat(Color c, bool glow = false) => new()
        {
            AlbedoColor = new Color(c, alpha), Roughness = 0.9f,
            Transparency = preview ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
            ShadingMode = glow || preview ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            EmissionEnabled = glow, Emission = c, EmissionEnergyMultiplier = 2f,
        };

        Basis Flat(float turn = 0) => new Basis(Vector3.Up, yaw + turn) * new Basis(Vector3.Right, pitch);
        var shadows = GeometryInstance3D.ShadowCastingSetting.Off;

        // The surface (grass strips and berths have none of their own).
        if (z.Surface != GroundSurface.Grass && z.Kind != ZoneKind.Berth)
            into.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(z.WidthM, 0.1f, z.LengthM) }, CastShadow = shadows,
                MaterialOverride = Mat(SurfaceColor(z.Surface)), Transform = new Transform3D(Flat(), At(0, 0, 0.03f)),
            });

        foreach (GroundMark m in plan.Marks)
        {
            Color c = MarkColorOf(m.Color);
            Vector3 p = At(m.Along, m.Across, 0.1f);
            switch (m.Shape)
            {
                case MarkShape.Rect:
                    into.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(m.Width, 0.02f, m.Length) }, CastShadow = shadows,
                        MaterialOverride = Mat(c), Transform = new Transform3D(Flat(), p),
                    });
                    break;
                case MarkShape.Ring:
                    into.AddChild(new MeshInstance3D
                    {
                        Mesh = new TorusMesh { InnerRadius = m.Length - m.Width * 0.5f, OuterRadius = m.Length + m.Width * 0.5f, Rings = 48, RingSegments = 4 },
                        Scale = new Vector3(1, 0.04f, 1), MaterialOverride = Mat(c), CastShadow = shadows, Position = p,
                    });
                    break;
                case MarkShape.Text:
                    // Lying flat, reading toward the zone's front.
                    into.AddChild(new Label3D
                    {
                        Text = m.Text, FontSize = 96, PixelSize = m.Length / 80f, Font = Ui.BodyBoldFont, Modulate = new Color(c, alpha),
                        OutlineSize = 0, Shaded = !preview, DoubleSided = false,
                        Transform = new Transform3D(new Basis(Vector3.Up, yaw + m.Turn * MathF.PI / 180f) * new Basis(Vector3.Right, -MathF.PI / 2), p + Vector3.Up * 0.02f),
                    });
                    break;
            }
        }

        foreach (GroundLight l in plan.Lights)
            into.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.22f, Height = 0.3f, RadialSegments = 8, Rings = 4 }, CastShadow = shadows,
                MaterialOverride = Mat(LightColorOf(l.Color), glow: true), Position = At(l.Along, l.Across, 0.2f),
            });

        if (!preview) return;

        // The outline, and the footprints of the buildings that come with it.
        Color edge = plan.Ok ? new Color(0.45f, 1f, 0.6f) : new Color(1f, 0.4f, 0.35f);
        float hl = z.LengthM * 0.5f, hw = z.WidthM * 0.5f;
        Vector3[] k = { At(-hl, -hw, 0.4f), At(hl, -hw, 0.4f), At(hl, hw, 0.4f), At(-hl, hw, 0.4f) };
        for (int i = 0; i < 4; i++) PlanRod(into, k[i], k[(i + 1) % 4], MathF.Max(0.15f, _planHeight * 0.0012f), edge);
        // Its front: an arrow down the middle toward the way it points.
        PlanRod(into, At(-hl * 0.5f, 0, 0.5f), At(hl * 0.55f, 0, 0.5f), MathF.Max(0.2f, _planHeight * 0.0016f), edge);
        foreach (GroundStructure s in plan.Structures)
        {
            VehicleAnalysis a = VehicleAnalysis.Analyze(s.Design);
            float bw = (a.Max.X - a.Min.X + 1) * Conv.CS, bl = (a.Max.Z - a.Min.Z + 1) * Conv.CS, bh = (a.Max.Y - a.Min.Y + 1) * Conv.CS;
            bool turned = s.Quarter % 2 == 1;
            into.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(turned ? bl : bw, bh, turned ? bw : bl) }, CastShadow = shadows,
                MaterialOverride = Tint(Mat(new Color(0.75f, 0.85f, 1f)), 0.25f),
                Transform = new Transform3D(new Basis(Vector3.Up, yaw), At(s.Along, s.Across, bh * 0.5f)),
            });
        }
    }

    private static StandardMaterial3D Tint(StandardMaterial3D m, float a)
    {
        m.AlbedoColor = new Color(m.AlbedoColor, a);
        m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        return m;
    }

    private static void PlanRod(Node3D into, Vector3 a, Vector3 b, float r, Color c)
    {
        float len = a.DistanceTo(b);
        if (len < 1e-3f) return;
        Vector3 dir = (b - a) / len;
        Vector3 side = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : dir.Cross(Vector3.Up).Normalized();
        var basis = new Basis(side, dir, side.Cross(dir).Normalized()).Orthonormalized();
        into.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = len, RadialSegments = 8, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, RenderPriority = 5 },
            Transform = new Transform3D(basis, (a + b) * 0.5f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    // ---------- The panel ----------

    private void BuildPlanPanel()
    {
        Control root = Ui.Root(this, 3);
        _planPanel = Ui.Card();
        _planPanel.CustomMinimumSize = new Vector2(620, 0);
        root.AddChild(_planPanel);
        _planPanel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
        _planPanel.GrowHorizontal = Control.GrowDirection.Both;
        _planPanel.GrowVertical = Control.GrowDirection.Begin;
        _planPanel.OffsetBottom = -24;
        VBoxContainer col = Ui.Column(6);
        _planPanel.AddChild(col);
        HBoxContainer head = Ui.Row(8);
        head.AddChild(Ui.Caption("Plan a zone on the ground"));
        head.AddChild(Ui.Spacer());
        head.AddChild(Ui.Button("BUILD · ENTER", BuildPlan, "Level the ground and build it", "Pill"));
        head.AddChild(Ui.Button("CLOSE · P", ClosePlanner, "Back to the game", "GhostButton"));
        col.AddChild(head);

        HBoxContainer kinds = Ui.Row(5);
        foreach (ZoneKind kind in Zones.OnGround)
        {
            ZoneKind kk = kind;
            Button b = Ui.Button(Zones.KindName(kind).ToUpperInvariant(), () =>
            {
                Num.Vector2 at = _planZone.Center;
                float heading = _planZone.HeadingDeg;
                _planZone = NewPlanZone(kk, at);
                _planZone.HeadingDeg = heading;
                Replan();
            }, Zones.KindHelp(kind), "Pill");
            b.ToggleMode = true;
            _planKinds[kind] = b;
            kinds.AddChild(b);
        }

        col.AddChild(kinds);
        HBoxContainer surfaces = Ui.Row(5);
        surfaces.AddChild(Ui.Small("Surface"));
        foreach (GroundSurface s in Enum.GetValues<GroundSurface>())
        {
            GroundSurface ss = s;
            Button b = Ui.Button(GroundZones.SurfaceName(s).ToUpperInvariant(), () =>
            {
                _planZone.Surface = ss;
                Replan();
            }, $"Holds {GroundZones.Rating(s):0} t a vehicle", "Pill");
            b.ToggleMode = true;
            _planSurfaces[s] = b;
            surfaces.AddChild(b);
        }

        col.AddChild(surfaces);
        col.AddChild(Ui.Wrapped("Drag along the ground from one end to the other. Wheel zooms (Shift+wheel: wider or narrower) · R turns it 15° · WASD or right drag moves the view.", 13, Ui.Dim));
        _planBody = Ui.Column(4);
        col.AddChild(_planBody);
    }

    private void RefreshPlanPanel()
    {
        if (_planPanel == null || _plan == null) return;
        foreach ((ZoneKind k, Button b) in _planKinds) b.SetPressedNoSignal(k == _planZone.Kind);
        foreach ((GroundSurface s, Button b) in _planSurfaces) b.SetPressedNoSignal(s == _planZone.Surface);
        foreach (Node n in _planBody.GetChildren()) n.QueueFree();
        GroundZone z = _plan.Zone;
        string size = z.Kind == ZoneKind.Helipad ? $"{z.LengthM:0} m across" : $"{z.LengthM:0} × {z.WidthM:0} m, heading {z.HeadingDeg:000}°";
        _planBody.AddChild(Ui.Value($"{Zones.KindName(z.Kind)} · {size} · {GroundZones.SurfaceName(z.Surface)} (holds {GroundZones.Rating(z.Surface):0} t)",
            _plan.Ok ? Ui.Good : Ui.Bad));
        _planBody.AddChild(Ui.Small($"Earth to move: {_plan.CutM3:N0} m³ dug, {_plan.FillM3:N0} m³ filled · deepest cut {_plan.MaxCutM:0.#} m, highest fill {_plan.MaxFillM:0.#} m" +
                                    (z.Kind == ZoneKind.Runway ? $" · slope {_plan.Grade * 100f:0.#}%" : "") +
                                    (z.Kind == ZoneKind.Berth ? $" · water {MathF.Max(0, _plan.DepthM):0.#} m deep" : "")));
        foreach (string p in _plan.Problems) _planBody.AddChild(Ui.Wrapped("⚠ " + p, 13, Ui.Warn));
        ZoneGuests.AddFits(_planBody, _plan.Info, () => Callable.From(RefreshPlanPanel).CallDeferred(), 6);
    }
}
