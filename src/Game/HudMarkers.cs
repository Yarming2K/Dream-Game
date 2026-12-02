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

    /// <summary>Mark the machines running on the reduced tier (gliding), friend or foe, seen or not (F12 with F3 open).</summary>
    public bool ShowGliding;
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
/// while they're under fire; your units and stations out of view get a chevron at the screen's edge. In a crowd, far-off
/// bunches share a box and every box keeps a short tag (see <see cref="MarkerLayout"/>). A radar lock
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
        public bool OnScreen, Air, Station, UnderFire, Ordered, Important;
        public string[] Lines;

        /// <summary>The one-line tag every box gets when it has no full label.</summary>
        public string Short;
        public Vector2? Dest;
        public Vector2 EdgeDir;
    }

    private readonly List<Mark> _marks = new();
    private readonly List<Vector3> _friends = new();
    private MarkerFeed _f;
    private float _s = 1f, _t, _learnT;
    /// <summary>How many contacts on screen are laid out at most (the nearest), and how many get full labels.</summary>
    private const int MaxShown = 300, MaxFull = 12;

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
            _laid.Clear();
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
            m.Short = ShortTag(o, rel, dist, book.KnowsType(id), friend);
            m.Important = o == f.LockTarget || rel == Relation.YourGroup || m.Ordered || m.UnderFire;
            _marks.Add(m);
        }

        // Nearest first, so the closest get their labels when it's crowded.
        _marks.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        _gliding.Clear();
        if (f.ShowGliding)
            foreach (IGridHost h in GridRegistry.Hosts)
                if (h is VehicleBody o && IsInstanceValid(o) && o.Reduced)
                {
                    Vector3 top = o.GlobalTransform * o.CenterOfMass + Vector3.Up * (o.Radius * 0.6f + 1f);
                    if (cam.IsPositionBehind(top)) continue;
                    Vector2 at = cam.UnprojectPosition(top);
                    if (screen.HasPoint(at)) _gliding.Add(at);
                }

        LayOut(view);
        QueueRedraw();
    }

    // ---------------------------------------------------------------- laying out a crowd (MarkerLayout, in Core)

    private readonly List<Mark> _shown = new();

    /// <summary>Where the machines running reduced are on screen (only while they're being shown: F12 with F3).</summary>
    private readonly List<Vector2> _gliding = new();

    private static readonly Color Gliding = new(1f, 0.72f, 0.18f);
    private readonly List<MarkerLayout.Mark> _layPool = new(), _lay = new();
    private List<MarkerLayout.Placed> _laid = new();
    private readonly MarkerLayout.Settings _laySet = new() { MaxFull = MaxFull };
    private readonly Dictionary<int, float> _charW = new();
    private float _tagCharW;

    /// <summary>
    /// Shares boxes among bunched contacts and places every box's text without overlaps (see MarkerLayout): full labels
    /// for the important and the nearest, a one-line tag on every other box. Aiming (the middle of the screen) at a
    /// shared box spreads it out.
    /// </summary>
    private void LayOut(Vector2 view)
    {
        _shown.Clear();
        _lay.Clear();
        foreach (Mark m in _marks)
            if (m.OnScreen && _shown.Count < MaxShown)
                _shown.Add(m);
        while (_layPool.Count < _shown.Count) _layPool.Add(new MarkerLayout.Mark());
        float line = 17f * _s, cw13 = CharW(13), cw12 = CharW(12);
        _tagCharW = cw12;
        for (int i = 0; i < _shown.Count; i++)
        {
            Mark m = _shown[i];
            MarkerLayout.Mark l = _layPool[i];
            l.X = m.At.X;
            l.Y = m.At.Y;
            l.R = m.R;
            l.Colour = (int)m.Rel;
            l.Air = m.Air;
            l.Important = m.Important;
            l.Keep = m.Important || m.Station;
            l.Dist = m.Dist;
            int widest = 0;
            for (int k = 1; k < m.Lines.Length; k++) widest = Mathf.Max(widest, m.Lines[k].Length);
            l.FullW = Mathf.Max(m.Lines.Length > 0 ? m.Lines[0].Length * cw13 : 0, widest * cw12) + 4f * _s;
            l.FullH = m.Lines.Length * line;
            l.TagW = m.Short.Length * cw12 + 4f * _s;
            l.TagH = 15f * _s;
            _lay.Add(l);
        }

        _laySet.Gap = 6f * _s;
        _laySet.UnderGap = 9f * _s;
        _laySet.AimReach = 14f * _s;
        // Only boxes at (about) their smallest size share: far off. Close up, each keeps its own.
        _laySet.ShareR = 12f * _s * 1.35f;
        _laySet.MaxShareW = 180f * _s;
        _laySet.MaxShareH = 90f * _s;
        _laySet.SharedTag ??= (marks, p) => (SharedTag(p).Length * _tagCharW + 4f * _s, 15f * _s);
        _laid = MarkerLayout.Lay(_lay, view.X, view.Y, view.X * 0.5f, view.Y * 0.5f, _laySet, out _);
    }

    /// <summary>About how wide a character is at a text size (the HUD's spaced capitals), worked out once per size.</summary>
    private float CharW(int size)
    {
        int px = Mathf.RoundToInt(size * _s);
        if (_charW.TryGetValue(px, out float w)) return w;
        const string sample = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 ·";
        w = GlassStyle.Label.GetStringSize(sample, HorizontalAlignment.Left, -1, px).X / sample.Length * 1.06f;
        return _charW[px] = w;
    }

    /// <summary>A shared box's tag: how many of each colour in it, then the nearest one's range ("×7 · 1.9 km", "×4 ×3 · 2.1 km").</summary>
    private string SharedTag(MarkerLayout.Placed p)
    {
        List<(int Colour, int Count)> counts = MarkerLayout.Colours(_lay, p);
        var sb = new System.Text.StringBuilder();
        foreach ((int _, int n) in counts) sb.Append('×').Append(n).Append(' ');
        sb.Append("· ").Append(Contacts.Range(_shown[p.Members[0]].Dist));
        return sb.ToString();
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

    /// <summary>The one line every box gets: a friend's callsign; what a hostile is, if known, and how far; else how far.</summary>
    private static string ShortTag(VehicleBody o, Relation rel, float dist, bool knowsType, bool friend)
    {
        if (friend) return o.Callsign.ToUpperInvariant();
        string range = Contacts.Range(dist);
        return rel switch
        {
            Relation.Hostile when knowsType => $"{o.ShortName.ToUpperInvariant()} {range}",
            Relation.PossibleHostile => $"? {range}",
            _ => range,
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
        _edgeLabels.Clear();
        // Your units and stations out of view: chevrons at the screen's edge.
        foreach (Mark m in _marks)
            if (!m.OnScreen)
                Edge(m, ColorOf(m.Rel));

        foreach (MarkerLayout.Placed p in _laid)
        {
            Mark m = _shown[p.Members[0]];
            Color c = ColorOf(m.Rel);
            var at = new Vector2(p.X, p.Y);
            if (p.Shared)
            {
                // A bunch: one box round them all, its corners in each colour it holds, with how many of each.
                List<(int Colour, int Count)> counts = MarkerLayout.Colours(_lay, p);
                for (int k = 0; k < 4; k++) Corner(at, p.RX, p.RY, k, ColorOf((Relation)counts[k % counts.Count].Colour));
                Color main = ColorOf((Relation)counts[0].Colour);
                if (!m.Air) DrawLine(at + new Vector2(-p.RX * 0.55f, p.RY + 6f * _s), at + new Vector2(p.RX * 0.55f, p.RY + 6f * _s), main, 2f * _s, true);
                if (p.HasTag) SharedText(p, counts);
                continue;
            }

            if (m.Dest.HasValue) OrderLine(at, m.Dest.Value, m.R, c);
            for (int k = 0; k < 4; k++) Corner(at, m.R, m.R, k, c);
            if (m.Station) DrawPolyline(new[] { at + new Vector2(-m.R * 0.5f, -m.R - 5f * _s), at + new Vector2(0, -m.R - 13f * _s), at + new Vector2(m.R * 0.5f, -m.R - 5f * _s) }, c, 2f * _s, true);
            else if (!m.Air) DrawLine(at + new Vector2(-m.R * 0.55f, m.R + 6f * _s), at + new Vector2(m.R * 0.55f, m.R + 6f * _s), c, 2f * _s, true);
            if (m.Rel == Relation.Unknown) DrawRect(new Rect2(at - new Vector2(2, 2) * _s, new Vector2(4, 4) * _s), new Color(c, 0.7f));
            if (m.UnderFire) DrawArc(at, m.R * 1.55f, 0, Mathf.Tau, 40, new Color(Hostile, 0.5f + 0.5f * Mathf.Sin(_t * 6f)), 2f * _s, true);
            if (p.Full)
                for (int i = 0; i < m.Lines.Length; i++)
                    TextTop(new Vector2(p.TextX, p.TextY + i * 17f * _s), m.Lines[i], i == 0 ? 13 : 12, c);
            else if (p.HasTag) TextTop(new Vector2(p.TextX, p.TextY), m.Short, 12, new Color(c, 0.9f));
        }

        // Machines gliding on the reduced tier: an amber diamond over each.
        foreach (Vector2 g in _gliding)
        {
            float d = 6f * _s;
            DrawPolyline(new[] { g + new Vector2(0, -d), g + new Vector2(d, 0), g + new Vector2(0, d), g + new Vector2(-d, 0), g + new Vector2(0, -d) }, Gliding, 2f * _s, true);
        }

        // Every box's corners in one draw call per colour (four smoothed lines per box, each a new array, was most of
        // the markers' cost with a hundred and fifty on screen).
        foreach ((Color col, List<Vector2> segs) in _boxSegs)
            if (segs.Count > 0)
                DrawMultiline(segs.ToArray(), col, 2f * _s, true);
        LockOn();
    }

    /// <summary>A shared box's tag: each colour's count in its colour, then the nearest one's range.</summary>
    private void SharedText(MarkerLayout.Placed p, List<(int Colour, int Count)> counts)
    {
        Font font = GlassStyle.Label;
        int px = Mathf.RoundToInt(12 * _s);
        var at = new Vector2(p.TextX, p.TextY);
        foreach ((int colour, int n) in counts)
        {
            string part = $"×{n} ";
            TextTop(at, part, 12, ColorOf((Relation)colour));
            at.X += font.GetStringSize(part, HorizontalAlignment.Left, -1, px).X;
        }

        TextTop(at, "· " + Contacts.Range(_shown[p.Members[0]].Dist), 12, new Color(ColorOf((Relation)counts[0].Colour), 0.9f));
    }

    /// <summary>Text placed by its top left corner.</summary>
    private void TextTop(Vector2 topLeft, string text, int size, Color c)
    {
        int px = Mathf.RoundToInt(size * _s);
        Text(topLeft + new Vector2(0, GlassStyle.Label.GetAscent(px)), text, size, c, HorizontalAlignment.Left);
    }

    private readonly Dictionary<Color, List<Vector2>> _boxSegs = new();
    private readonly List<Rect2> _edgeLabels = new();

    /// <summary>
    /// One corner of a box with a gap in the middle of each side (k: 0 top left, 1 top right, 2 bottom right, 3 bottom
    /// left), gathered and drawn with the others of its colour.
    /// </summary>
    private void Corner(Vector2 c, float rx, float ry, int k, Color col, float gap = 0.36f)
    {
        if (!_boxSegs.TryGetValue(col, out List<Vector2> segs)) _boxSegs[col] = segs = new List<Vector2>();
        float lx = rx * (1f - gap), ly = ry * (1f - gap);
        float sx = k is 1 or 2 ? 1f : -1f, sy = k >= 2 ? 1f : -1f;
        Vector2 corner = c + new Vector2(sx * rx, sy * ry);
        segs.Add(c + new Vector2(sx * rx, sy * (ry - ly)));
        segs.Add(corner);
        segs.Add(corner);
        segs.Add(c + new Vector2(sx * (rx - lx), sy * ry));
    }

    private void Text(Vector2 at, string text, int size, Color c, HorizontalAlignment align)
    {
        Font font = GlassStyle.Label;
        int px = Mathf.RoundToInt(size * _s);
        // Centred text is centred on the point, right-aligned text ends at it.
        float width = align is HorizontalAlignment.Center or HorizontalAlignment.Right ? 400f * _s : -1f;
        Vector2 pos = align == HorizontalAlignment.Center ? at - new Vector2(width * 0.5f, 0) : align == HorizontalAlignment.Right ? at - new Vector2(width, 0) : at;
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
        // (On the right edge the name ends just short of the chevron. It used to start 400 px to its left, so on a wide
        // screen it floated a third of the way across, over whatever was there: seen in the first cloud screenshots.)
        // Two chevrons close together would put their names on top of each other: the later one slides along the edge
        // a line at a time, or goes without its name if there's no room (the chevron stays).
        int lines = Mathf.Min(2, m.Lines.Length);
        float w = 0, lh = 16f * _s;
        for (int i = 0; i < lines; i++) w = Mathf.Max(w, m.Lines[i].Length * CharW(12));
        Vector2 slide = Mathf.Abs(d.X) > 0.3f ? new Vector2(0, d.Y >= 0 ? -lh : lh) : new Vector2(d.X >= 0 ? -w - 8f * _s : w + 8f * _s, 0);
        for (int tries = 0; tries < 4; tries++)
        {
            Vector2 top = at + slide * tries + new Vector2(0, -6f * _s - 12f * _s);
            float left = align == HorizontalAlignment.Right ? top.X - w : align == HorizontalAlignment.Center ? top.X - w * 0.5f : top.X;
            var rect = new Rect2(left, top.Y, w, lh * lines + 2f * _s);
            if (_edgeLabels.Exists(r => r.Intersects(rect))) continue;
            _edgeLabels.Add(rect);
            for (int i = 0; i < lines; i++)
                Text(at + slide * tries + new Vector2(0, i * lh - 6f * _s), m.Lines[i], 12, c, align);
            return;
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
