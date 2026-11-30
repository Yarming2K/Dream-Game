using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using DreamGame.Game.Audio;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The flight view (L): shows why a design flies, or doesn't, where it happens. Every face that meets the air is
/// colored by its drag, as the armor view colors thickness; markers show the weight at the center of mass, the lift
/// at the center of lift, the engines' thrust line, and where the wheels touch with the line the nose pivots on at
/// take-off; and the panel says what they mean (steady or twitchy, when the nose comes up, where the drag is).
/// </summary>
public partial class Builder
{
    private Button _flightButton;
    private PanelContainer _flightLegend;
    private Node3D _flightMarks;

    private static readonly Color WeightColor = new(1f, 0.25f, 0.6f), LiftColor = new(0.3f, 0.85f, 1f), ThrustColor = new(1f, 0.6f, 0.15f),
        WheelColor = new(0.9f, 0.95f, 1f);

    private void SetFlightView(bool on)
    {
        if (on && _batch.ArmorView) SetArmorView(false);
        _batch.DragView = on;
        _flightButton?.SetPressedNoSignal(on);
        if (_flightLegend != null) _flightLegend.Visible = on;
        if (_analysis != null)
        {
            UpdateFlightMarks(_analysis);
            RebuildDashboard(_analysis);
        }

        bool plane = _analysis?.Mode == MobilityMode.Plane;
        Toast(!on ? "Flight view off."
            : plane ? "Flight view: faces colored by their drag; weight (pink), lift (blue), thrust (orange) and wheels marked. L turns it off."
            : "Flight view: this design isn't a plane yet (it needs wing panels and something to push it). Faces are colored by drag.");
        Sfx.Play2D(this, SoundId.Tick, -6f, on ? 1.1f : 0.9f);
    }

    private PanelContainer BuildFlightLegend()
    {
        var panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        HBoxContainer row = Ui.Row(8);
        panel.AddChild(row);
        row.AddChild(Ui.Caption("Drag"));
        foreach ((float k, string label) in new[] { (0.1f, "streamlined"), (0.45f, "rounded"), (0.7f, "sloped"), (1f, "flat") })
        {
            row.AddChild(new ColorRect { Color = BatchedBlocks.DragColor(k), CustomMinimumSize = new Vector2(18, 14), MouseFilter = Control.MouseFilterEnum.Ignore });
            row.AddChild(Ui.Small(label));
        }

        row.AddChild(Ui.Caption("  Marks"));
        foreach ((Color c, string label) in new[] { (WeightColor, "weight"), (LiftColor, "lift"), (ThrustColor, "thrust"), (WheelColor, "wheels") })
        {
            row.AddChild(new ColorRect { Color = c, CustomMinimumSize = new Vector2(14, 14), MouseFilter = Control.MouseFilterEnum.Ignore });
            row.AddChild(Ui.Small(label));
        }

        return panel;
    }

    // ---------- Markers ----------

    private static StandardMaterial3D MarkMaterial(Color c) => new()
    {
        AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, RenderPriority = 10,
    };

    private void Mark(Mesh mesh, Color c, Transform3D at) => Mark(_flightMarks, mesh, c, at);

    /// <summary>A marker mesh drawn over everything (no depth test), unlit, into <paramref name="into"/>.</summary>
    private static void Mark(Node3D into, Mesh mesh, Color c, Transform3D at)
    {
        into.AddChild(new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = MarkMaterial(c), Transform = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    private static Basis Along(Vector3 dir)
    {
        // A cylinder's axis is its local Y: turn it to point along dir.
        dir = dir.Normalized();
        Vector3 side = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : dir.Cross(Vector3.Up).Normalized();
        return new Basis(side, dir, side.Cross(dir).Normalized()).Orthonormalized();  // (x × y = z: right-handed, so faces point out)
    }

    private void Rod(Vector3 a, Vector3 b, float r, Color c) => Rod(_flightMarks, a, b, r, c);

    private static void Rod(Node3D into, Vector3 a, Vector3 b, float r, Color c)
    {
        float len = a.DistanceTo(b);
        if (len < 1e-3f) return;
        Mark(into, new CylinderMesh { TopRadius = r, BottomRadius = r, Height = len, RadialSegments = 10, Rings = 1 }, c, new Transform3D(Along(b - a), (a + b) / 2));
    }

    private void Arrow(Vector3 from, Vector3 to, float r, Color c)
    {
        Vector3 d = (to - from).Normalized();
        float head = Mathf.Min(0.4f, from.DistanceTo(to) * 0.4f);
        Rod(from, to - d * head, r, c);
        Mark(new CylinderMesh { TopRadius = 0, BottomRadius = r * 3.2f, Height = head, RadialSegments = 14, Rings = 1 }, c, new Transform3D(Along(d), to - d * head / 2));
    }

    private void Dashed(Vector3 a, Vector3 b, float r, Color c)
    {
        float len = a.DistanceTo(b);
        Vector3 d = (b - a) / len;
        for (float t = 0; t < len; t += 0.55f) Rod(a + d * t, a + d * Mathf.Min(t + 0.35f, len), r, c);
    }

    /// <summary>The flight view's markers for the design as analyzed: shown only while the view is on and it's a plane.</summary>
    private void UpdateFlightMarks(VehicleAnalysis a)
    {
        foreach (Node n in _flightMarks.GetChildren())
        {
            _flightMarks.RemoveChild(n);
            n.QueueFree();
        }

        _flightMarks.Visible = _batch.DragView && a.Mode == MobilityMode.Plane;
        if (!_flightMarks.Visible) return;
        AirStats s = a.Air;
        float cs = Conv.CS;
        Vector3 com = a.CenterOfMass.G(), lift = s.LiftCenter.G();
        // The weight pulling down at the center of mass (the pink dot is already there), and the lift pushing up.
        Arrow(com, com + Vector3.Down * 1.6f, 0.04f, WeightColor);
        Mark(new SphereMesh { Radius = 0.14f, Height = 0.28f }, LiftColor, new Transform3D(Basis.Identity, lift));
        Arrow(lift, lift + Vector3.Up * 2.2f, 0.04f, LiftColor);
        // The thrust line: along the engines' push, through where they push from.
        if (s.ThrustDir.LengthSquared() > 0.5f)
        {
            Vector3 p = s.ThrustPoint.G(), d = s.ThrustDir.G();
            Dashed(p - d * 3.0f, p + d * 7.5f, 0.012f, ThrustColor);
            Arrow(p - d * 3.0f, p - d * 0.45f, 0.05f, ThrustColor);
        }

        // Where the wheels touch, and the line the main wheels pivot on as the nose comes up.
        var mains = new List<Vector3>();
        foreach (WheelInfo w in a.Wheels)
        {
            var at = new Vector3(w.Cell.X * cs, w.Cell.Y * cs - w.RadiusM, w.Cell.Z * cs);
            Mark(new TorusMesh { InnerRadius = 0.17f, OuterRadius = 0.23f, Rings = 24, RingSegments = 8 }, WheelColor, new Transform3D(Basis.Identity, at));
            if (w.Kind != BlockKind.SteerWheel) mains.Add(at);
        }

        if (mains.Count >= 2)
        {
            Vector3 l = mains.OrderBy(m => m.X).First(), r = mains.OrderBy(m => m.X).Last();
            Vector3 d = (r - l).Normalized();
            Rod(l - d * 0.6f, r + d * 0.6f, 0.015f, WheelColor);
        }
    }

    // ---------- The panel ----------

    /// <summary>What the flight view's markers mean, in words, and where the drag is: for the dashboard, while it's on.</summary>
    private void FlightViewSection(VehicleAnalysis a)
    {
        AirStats s = a.Air;
        _dash.AddChild(Ui.Section("Flight view"));
        VBoxContainer col = Ui.Column(5);
        _dash.AddChild(col);
        void Line(Color mark, string bold, string rest, Color? tone = null)
        {
            HBoxContainer row = Ui.Row(6);
            row.AddChild(new ColorRect { Color = mark, CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore });
            Label text = Ui.Wrapped($"{bold} {rest}", 14, tone);
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(text);
            col.AddChild(row);
        }

        // Balance: lift a little behind the weight is steady; ahead, it pitches up; far behind, the tail can't lift the nose.
        float margin = s.LiftCenter.Z - a.CenterOfMass.Z;
        if (margin < -0.25f) Line(LiftColor, $"Lift {-margin:0.0} m ahead of the weight.", "It will pitch up and flip: move the wings back.", Ui.Bad);
        else if (s.HasPitch && s.MaxPitchDeg < 9f) Line(LiftColor, $"Lift {margin:0.0} m behind the weight.", $"Too steady: the tail can only raise the nose {s.MaxPitchDeg:0}°. Move the wings forward or add elevators.", Ui.Warn);
        else Line(LiftColor, $"Lift {margin:0.0} m behind the weight.", $"Steady, and the tail can raise the nose {s.MaxPitchDeg:0}°.");

        if (s.ThrustDir.LengthSquared() > 0.5f)
        {
            float arm = s.ThrustPoint.Y - a.CenterOfMass.Y;
            if (Mathf.Abs(arm) < 0.25f) Line(ThrustColor, "Thrust through the weight.", "No pitch up or down when you open the throttle.");
            else if (arm > 0) Line(ThrustColor, $"Thrust {arm:0.0} m above the weight.", "Opening the throttle pushes the nose down (and holds it down at take-off).", arm > 0.6f ? Ui.Warn : null);
            else Line(ThrustColor, $"Thrust {-arm:0.0} m below the weight.", "Opening the throttle lifts the nose.");
        }

        switch (s.Gear)
        {
            case GearLayout.NoseWheel:
            {
                float behind = (float)a.Wheels.Where(w => w.Kind != BlockKind.SteerWheel).Average(w => w.Cell.Z) * Conv.CS - a.CenterOfMass.Z;
                bool late = s.LiftOffSpeedMs > s.StallSpeedMs * 1.1f;
                Line(WheelColor, $"Main wheels {behind:0.0} m behind the weight.",
                    float.IsInfinity(s.NoseUpSpeedMs) ? "The elevators can't lift the nose off at any speed: move them closer behind it."
                    : late ? $"The nose only comes up at {s.NoseUpSpeedMs * 3.6f:0} km/h, later than it could fly ({s.StallSpeedMs * 3.6f:0})."
                    : $"The nose comes up on them at about {s.NoseUpSpeedMs * 3.6f:0} km/h.", late ? Ui.Warn : null);
                break;
            }
            case GearLayout.TailWheel:
                Line(WheelColor, $"Sits {s.SitAngleDeg:0.0}° nose up on its tail wheel.",
                    s.LiftOffSpeedMs > s.StallSpeedMs * 1.1f ? $"Too level: the wings only lift it off at {s.LiftOffSpeedMs * 3.6f:0} km/h." : "It flies off at that angle.",
                    s.LiftOffSpeedMs > s.StallSpeedMs * 1.1f ? Ui.Warn : null);
                break;
            default:
                Line(WheelColor, "No steering wheel at the nose or tail.", "Add one so it can sit and steer on the ground.", Ui.Warn);
                break;
        }

        HFlowContainer chips = ChipFlow();
        chips.AddChild(Ui.Chip("Lifts off", float.IsInfinity(s.LiftOffSpeedMs) ? "never" : $"{s.LiftOffSpeedMs * 3.6f:0} km/h"));
        chips.AddChild(Ui.Chip("Runway", float.IsInfinity(s.TakeoffRunM) ? "never" : $"{s.TakeoffRunM:0} m",
            float.IsInfinity(s.TakeoffRunM) ? Ui.Bad : s.TakeoffRunM > Aero.LongTakeoffRunM ? Ui.Warn : Ui.Good));
        chips.AddChild(Ui.Chip("Drag", $"{a.DragArea:0.00} m²"));
        col.AddChild(chips);

        // Where the drag is: the biggest shares, each bar in the color its faces show.
        col.AddChild(Ui.Caption("Where the drag is"));
        foreach (DragSource d in a.DragSources.Take(6))
        {
            HBoxContainer row = Ui.Row(8);
            string what = d.Faces == 1 ? (d.Front ? "front" : "back") : d.Front ? "fronts" : "backs";
            Label name = Ui.Small($"{d.Label} {what}{(d.Factor > 0.95f ? " (flat)" : "")}");
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.ClipText = true;
            row.AddChild(name);
            var bar = new Control { CustomMinimumSize = new Vector2(70, 8), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
            bar.AddChild(new ColorRect { Color = new Color(Ui.Accent, 0.15f), Size = new Vector2(70, 8), MouseFilter = Control.MouseFilterEnum.Ignore });
            bar.AddChild(new ColorRect { Color = BatchedBlocks.DragColor(d.Factor), Size = new Vector2(70 * Mathf.Clamp(d.Share / Mathf.Max(a.DragSources[0].Share, 0.01f), 0.04f, 1f), 8), MouseFilter = Control.MouseFilterEnum.Ignore });
            row.AddChild(bar);
            row.AddChild(Ui.Small($"{d.Share * 100f:0}%"));
            col.AddChild(row);
        }
    }
}
