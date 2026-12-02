using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>What the contact markers are drawn from each frame.</summary>
public sealed class MarkerFeed
{
    /// <summary>The vehicle you're in (null on foot).</summary>
    public VehicleBody Me;
    public int Faction;
    public Camera3D Camera;

    /// <summary>What your radar is locking on to, how far along (0 to 1), and whether it's locked.</summary>
    public VehicleBody LockTarget;
    public float LockProgress;
    public bool Locked;
}

/// <summary>Each side's <see cref="ContactBook"/>: what it knows about the machines it's met.</summary>
public static class ContactBooks
{
    private static readonly Dictionary<int, ContactBook> Books = new();

    public static double Now => Time.GetTicksMsec() / 1000.0;

    public static ContactBook For(int faction)
    {
        if (!Books.TryGetValue(faction, out ContactBook b)) Books[faction] = b = new ContactBook();
        return b;
    }

    /// <summary>Something fired on a side's machine: that side knows it's hostile.</summary>
    public static void HostileAct(int victimFaction, VehicleBody shooter)
    {
        if (shooter != null && GodotObject.IsInstanceValid(shooter)) For(victimFaction).HostileAct(shooter.GetInstanceId(), Now);
    }

    public static void Clear() => Books.Clear();
}

/// <summary>
/// The contact markers (see "Contact markers" in docs/DESIGN.md), a layer over the view under the HUD: a box with a
/// gap in the middle of each side round every contact you know of, coloured by what it is to you, with only what you
/// know beside it. Your units under orders say what they're doing, with a line to where they're going and a red ring
/// while they're under fire; your units and stations out of view get a chevron at the screen's edge. A radar lock
/// closes in on its target as four turning chevrons, then holds as a solid box.
/// </summary>
public partial class HudMarkers : Control
{
    private static readonly Color YourGroup = new(0.43f, 1f, 0.66f), Other = new(0.72f, 0.61f, 1f), Unknown = new(0.91f, 0.93f, 0.94f),
        Hostile = new(1f, 0.37f, 0.32f);

    private sealed class Mark
    {
        public VehicleBody V;
        public Relation Rel;
        public Vector2 At;
        public float R, Dist;
        public bool OnScreen, Air, Station, UnderFire, Ordered;
        public string[] Lines;
        public Vector2? Dest;
        public Vector2 EdgeDir;
    }

    private readonly List<Mark> _marks = new();
    private readonly List<Vector3> _friends = new();
    private MarkerFeed _f;
    private float _s = 1f, _t, _learnT;
    private const int MaxBoxes = 150, MaxLabels = 40;

    public HudMarkers()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public static Color ColorOf(Relation r) => r switch
    {
        Relation.YourGroup => YourGroup,
        Relation.Friendly => GlassStyle.Cyan,
        Relation.OtherGroup => Other,
        Relation.PossibleHostile => GlassStyle.Amber,
        Relation.Hostile => Hostile,
        _ => Unknown,
    };

    public void Refresh(MarkerFeed f, float dt)
    {
        _f = f;
        _t += dt;
        _marks.Clear();
        Camera3D cam = f.Camera;
        if (cam == null || !IsInstanceValid(cam))
        {
            QueueRedraw();
            return;
        }

        Vector2 view = GetViewportRect().Size;
        _s = Mathf.Clamp(view.Y / 1080f, 0.6f, 2f);
        float focal = view.Y * 0.5f / Mathf.Tan(Mathf.DegToRad(cam.Fov) * 0.5f);
        Vector3 eye = cam.GlobalPosition;
        Basis toCam = cam.GlobalTransform.Basis.Inverse();
        ContactBook book = ContactBooks.For(f.Faction);
        double now = ContactBooks.Now;
        bool learn = (_learnT += dt) >= 0.25f;
        if (learn)
        {
            _learnT = 0;
            _friends.Clear();
            _friends.Add(eye);
            foreach (IGridHost h in GridRegistry.Hosts)
                if (h is VehicleBody o && IsInstanceValid(o) && o.Faction == f.Faction && o.Model.Blocks.Count > 0 && !o.KnockedOut)
                    _friends.Add(o.GlobalPosition);
        }

        Rect2 screen = new Rect2(Vector2.Zero, view).Grow(-12f * _s);
        foreach (IGridHost h in GridRegistry.Hosts)
        {
            if (h is not VehicleBody o || !IsInstanceValid(o) || o == f.Me || o.Model.Blocks.Count == 0 || o.KnockedOut) continue;
            bool friend = o.Faction == f.Faction;
            Vector3 p = o.GlobalTransform * o.CenterOfMass;
            float dist = eye.DistanceTo(p);
            bool air = o.IsAir && !o.OnGround, station = o.Analysis.IsBuilding;
            ulong id = o.GetInstanceId();
            Relation rel;
            if (friend)
            {
                if (dist > 20000f) continue;
                rel = f.Me != null && o.Order == OrderKind.Escort && o.OrderTarget == f.Me ? Relation.YourGroup : Relation.Friendly;
            }
            else
            {
                if (!Spotting.IsSpotted(f.Faction, o)) continue;
                if (learn)
                {
                    book.Seen(id, now);
                    float idRange = Contacts.IdentifyRangeM(o.Radius * 2f, air, o.IsNaval, station);
                    if (_friends.Any(q => q.DistanceTo(p) <= idRange)) book.Identified(id, now);
                }

                rel = book.RelationOf(id);
            }

            var m = new Mark
            {
                V = o, Rel = rel, Dist = dist, Air = air, Station = station, UnderFire = friend && o.UnderFire,
                Ordered = friend && o.Order != OrderKind.None,
            };
            bool behind = cam.IsPositionBehind(p);
            m.At = behind ? Vector2.Zero : cam.UnprojectPosition(p);
            m.OnScreen = !behind && screen.HasPoint(m.At);
            // A box only for what you can actually see from where you're looking: not behind a hill or in smoke (the
            // owner's call). Checked four times a second for each contact.
            if (m.OnScreen && !InSight(id, eye, p, learn)) continue;
            m.R = Mathf.Clamp(o.Radius * focal / Mathf.Max(dist, 1f), 12f * _s, 70f * _s);
            if (!m.OnScreen)
            {
                // Out of view: only your own units and stations get a chevron at the edge.
                if (!(friend && (m.Ordered || station || rel == Relation.YourGroup))) continue;
                Vector3 local = toCam * (p - eye);
                var d = new Vector2(local.X, -local.Y);
                m.EdgeDir = d.LengthSquared() > 1e-6f ? d.Normalized() : Vector2.Down;
            }

            if (friend && o.Order is OrderKind.Move or OrderKind.Patrol && !cam.IsPositionBehind(o.OrderPoint))
                m.Dest = cam.UnprojectPosition(o.OrderPoint);
            m.Lines = Tag(o, rel, dist, book.KnowsType(id), friend);
            _marks.Add(m);
        }

        // Nearest first, so the closest get their labels when it's crowded.
        _marks.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        QueueRedraw();
    }

    private readonly Dictionary<ulong, bool> _sight = new();

    /// <summary>
    /// Whether a contact can be seen from the camera: no hill (the island's height grid) or smoke screen in the way,
    /// to a point a little above its middle (so a hull just showing over a crest counts). Kept between checks.
    /// </summary>
    private bool InSight(ulong id, Vector3 eye, Vector3 at, bool check)
    {
        if (!check && _sight.TryGetValue(id, out bool known)) return known;
        if (check && _sight.Count > 600) _sight.Clear();
        Vector3 to = at + Vector3.Up * 1.5f;
        bool clear = !WorldQuery.ThroughSmoke(eye, to) && !WorldQuery.GroundRay(null, eye, to, out _, out _);
        _sight[id] = clear;
        return clear;
    }

    /// <summary>What you know about it, line by line.</summary>
    private static string[] Tag(VehicleBody o, Relation rel, float dist, bool knowsType, bool friend)
    {
        string range = Contacts.Range(dist);
        if (friend)
        {
            var lines = new List<string> { o.Callsign.ToUpperInvariant(), range };
            if (o.Faction == 0 && o.Order != OrderKind.None && dist < Contacts.DetailM) lines.Add($"{o.StatusGlyph} {o.ActivityText}");
            return lines.ToArray();
        }

        return rel switch
        {
            Relation.Hostile => new[] { knowsType ? o.ShortName.ToUpperInvariant() : "HOSTILE", o.IsAir && !o.OnGround ? $"{range} · {o.LinearVelocity.Length() * 3.6f:0} km/h" : range },
            Relation.PossibleHostile => new[] { "POSSIBLE HOSTILE", range },
            _ => new[] { range },
        };
    }

    // ---------------------------------------------------------------- drawing

    public override void _Draw()
    {
        if (_f == null) return;
        // (Drawing happens after the frame's code, so it's timed here, as part of the HUD.)
        long started = Perf.Now;
        DrawMarks();
        Perf.Add(Perf.Hud, started);
    }

    private void DrawMarks()
    {
        foreach (List<Vector2> l in _boxSegs.Values) l.Clear();
        int boxes = 0, labels = 0;
        foreach (Mark m in _marks)
        {
            Color c = ColorOf(m.Rel);
            if (!m.OnScreen)
            {
                Edge(m, c);
                continue;
            }

            if (++boxes > MaxBoxes) continue;
            if (m.Dest.HasValue) OrderLine(m.At, m.Dest.Value, m.R, c);
            Box(m.At, m.R, c, 2f * _s);
            if (m.Station) DrawPolyline(new[] { m.At + new Vector2(-m.R * 0.5f, -m.R - 5f * _s), m.At + new Vector2(0, -m.R - 13f * _s), m.At + new Vector2(m.R * 0.5f, -m.R - 5f * _s) }, c, 2f * _s, true);
            else if (!m.Air) DrawLine(m.At + new Vector2(-m.R * 0.55f, m.R + 6f * _s), m.At + new Vector2(m.R * 0.55f, m.R + 6f * _s), c, 2f * _s, true);
            if (m.Rel == Relation.Unknown) DrawRect(new Rect2(m.At - new Vector2(2, 2) * _s, new Vector2(4, 4) * _s), new Color(c, 0.7f));
            if (m.Rel == Relation.PossibleHostile) Text(m.At + new Vector2(0, -m.R - 10f * _s), "?", 16, c, HorizontalAlignment.Center);
            if (m.UnderFire) DrawArc(m.At, m.R * 1.55f, 0, Mathf.Tau, 40, new Color(Hostile, 0.5f + 0.5f * Mathf.Sin(_t * 6f)), 2f * _s, true);
            bool label = labels < MaxLabels || m.Rel == Relation.YourGroup || m.Ordered;
            if (!label) continue;
            labels++;
            for (int i = 0; i < m.Lines.Length; i++)
                Text(m.At + new Vector2(m.R + 9f * _s, -m.R + 4f * _s + i * 17f * _s), m.Lines[i], i == 0 ? 13 : 12, c, HorizontalAlignment.Left);
        }

        // Every box's corners in one draw call per colour (four smoothed lines per box, each a new array, was most of
        // the markers' cost with a hundred and fifty on screen).
        foreach ((Color col, List<Vector2> segs) in _boxSegs)
            if (segs.Count > 0)
                DrawMultiline(segs.ToArray(), col, 2f * _s, true);
        LockOn();
    }

    private readonly Dictionary<Color, List<Vector2>> _boxSegs = new();

    /// <summary>A box with a gap in the middle of each side (gathered, and drawn with the others of its colour).</summary>
    private void Box(Vector2 c, float r, Color col, float w, float gap = 0.36f)
    {
        if (!_boxSegs.TryGetValue(col, out List<Vector2> segs)) _boxSegs[col] = segs = new List<Vector2>();
        float l = r * (1f - gap);
        for (int k = 0; k < 4; k++)
        {
            float sx = k is 1 or 2 ? 1f : -1f, sy = k >= 2 ? 1f : -1f;
            Vector2 corner = c + new Vector2(sx * r, sy * r);
            segs.Add(c + new Vector2(sx * r, sy * (r - l)));
            segs.Add(corner);
            segs.Add(corner);
            segs.Add(c + new Vector2(sx * (r - l), sy * r));
        }
    }

    private void Text(Vector2 at, string text, int size, Color c, HorizontalAlignment align)
    {
        Font font = GlassStyle.Label;
        int px = Mathf.RoundToInt(size * _s);
        float width = align == HorizontalAlignment.Center ? 400f * _s : -1f;
        Vector2 pos = align == HorizontalAlignment.Center ? at - new Vector2(width * 0.5f, 0) : at;
        DrawStringOutline(font, pos, text, align, width, px, Mathf.Max(2, Mathf.RoundToInt(4 * _s)), new Color(0, 0, 0, 0.6f));
        DrawString(font, pos, text, align, width, px, c);
    }

    /// <summary>Where a unit under your orders is going: a dashed line with an arrowhead, to a ring on the spot.</summary>
    private void OrderLine(Vector2 from, Vector2 to, float r, Color c)
    {
        Vector2 d = to - from;
        float len = d.Length();
        if (len < r + 20f * _s) return;
        Vector2 u = d / len;
        Color lc = new(c, 0.6f);
        Vector2 a = from + u * (r + 6f * _s), b = to - u * 12f * _s;
        DrawDashedLine(a, b, lc, 1.8f * _s, 8f * _s, true, true);
        Vector2 n = new(-u.Y, u.X);
        DrawColoredPolygon(new[] { b + u * 10f * _s, b - u * 2f * _s + n * 5f * _s, b - u * 2f * _s - n * 5f * _s }, lc);
        var ring = new Vector2[25];
        for (int i = 0; i < ring.Length; i++)
        {
            float t = i * Mathf.Tau / (ring.Length - 1);
            ring[i] = to + new Vector2(Mathf.Cos(t) * 15f, Mathf.Sin(t) * 6f) * _s;
        }

        DrawPolyline(ring, lc, 1.6f * _s, true);
    }

    /// <summary>One of yours out of view: a chevron at the screen's edge pointing its way, with its name and range.</summary>
    private void Edge(Mark m, Color c)
    {
        Vector2 view = Size, mid = view * 0.5f, d = m.EdgeDir;
        float k = Mathf.Min((mid.X - 36f * _s) / Mathf.Max(Mathf.Abs(d.X), 1e-4f), (mid.Y - 36f * _s) / Mathf.Max(Mathf.Abs(d.Y), 1e-4f));
        Vector2 p = mid + d * k, n = new(-d.Y, d.X);
        DrawColoredPolygon(new[] { p + d * 13f * _s, p - d * 8f * _s + n * 9f * _s, p - d * 3f * _s, p - d * 8f * _s - n * 9f * _s }, new Color(c, 0.9f));
        Vector2 at = p - d * 26f * _s;
        HorizontalAlignment align = d.X > 0.3f ? HorizontalAlignment.Right : d.X < -0.3f ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Vector2 shift = align == HorizontalAlignment.Right ? new Vector2(-400f * _s, 0) : Vector2.Zero;
        for (int i = 0; i < 2 && i < m.Lines.Length; i++)
        {
            Vector2 line = at + shift + new Vector2(0, i * 16f * _s - 6f * _s);
            if (align == HorizontalAlignment.Right) Text(line, m.Lines[i], 12, c, HorizontalAlignment.Left);
            else Text(at + new Vector2(0, i * 16f * _s - 6f * _s), m.Lines[i], 12, c, align);
        }
    }

    /// <summary>Locking on: four chevrons close in and turn; locked, the box closes into a solid square with a diamond.</summary>
    private void LockOn()
    {
        VehicleBody t = _f.LockTarget;
        if (t == null || !IsInstanceValid(t) || _f.Camera == null) return;
        Vector3 p = t.GlobalTransform * t.CenterOfMass;
        if (_f.Camera.IsPositionBehind(p)) return;
        Vector2 at = _f.Camera.UnprojectPosition(p);
        Mark m = _marks.FirstOrDefault(x => x.V == t);
        float r = (m?.R ?? 24f * _s) + 8f * _s;
        if (!_f.Locked)
        {
            float pr = Mathf.Clamp(_f.LockProgress, 0f, 1f), reach = r + 90f * _s * (1f - pr), turn = (1f - pr) * Mathf.Pi * 0.75f;
            for (int i = 0; i < 4; i++)
            {
                float a = turn + i * Mathf.Pi / 2f;
                var dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                Vector2 tip = at + dir * reach, side = new(-dir.Y, dir.X);
                DrawPolyline(new[] { tip + dir * 9f * _s + side * 9f * _s, tip, tip + dir * 9f * _s - side * 9f * _s }, Hostile, 2.4f * _s, true);
            }

            DrawArc(at, r + 14f * _s, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * pr, 48, new Color(Hostile, 0.5f), 3f * _s, true);
            if (Mathf.PosMod(_t, 0.36f) < 0.18f) Text(at + new Vector2(0, r + 18f * _s), "LOCKING", 13, Hostile, HorizontalAlignment.Center);
            return;
        }

        DrawRect(new Rect2(at - new Vector2(r, r), new Vector2(r, r) * 2f), Hostile, false, 2.6f * _s);
        float q = r * 0.45f;
        DrawPolyline(new[] { at + new Vector2(0, -q), at + new Vector2(q, 0), at + new Vector2(0, q), at + new Vector2(-q, 0), at + new Vector2(0, -q) }, Hostile, 2f * _s, true);
        Text(at + new Vector2(0, r + 8f * _s), "LOCK", 13, Hostile, HorizontalAlignment.Center);
    }
}
