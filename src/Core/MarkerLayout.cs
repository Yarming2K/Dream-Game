using System;
using System.Collections.Generic;

namespace DreamGame.Core;

/// <summary>
/// Where the contact markers go on screen when it's crowded (see "Contact markers" in docs/DESIGN.md; agreed with the
/// owner from the declutter mockup). Every box carries some information:
/// <list type="bullet">
/// <item>Far off (boxes at their smallest), units of the same colour (and the same kind: air apart from ground) whose
/// boxes and tags would touch share one box round them all, tagged with how many and the nearest one's range. Close
/// up, everything keeps its own box. Never shared: your target, your group, units under orders, anything under fire,
/// stations. Aim at a shared box and it spreads out into its own boxes.</item>
/// <item>A box with no room left for its tag (where colours overlap, mostly far off on the horizon) joins the box it
/// touches at about the same range whatever the colour: a mixed box, tagged with a count for each colour in it.</item>
/// <item>Full labels (name, range, what it's doing) for the most important first (your target, your group, units under
/// orders, under fire), then the nearest, up to a limit. Each tries the right of its box, then the left, above and
/// below, and never covers a box, another label, or the spot under another box kept for that box's tag.</item>
/// <item>Every other box gets a one-line tag, under it where there's room, else beside or above it, or a row further;
/// a wide shared box with no room round it takes its tag inside. Text never
/// overlaps other text or a box, except, when there's no other room, that the important ones' text may cover other
/// boxes and any other tag may go over boxes well further off (as if behind it); a tag with nowhere at all to go
/// is left out (counted, so it can be watched).</item>
/// </list>
/// Plain screen pixels in, places out: the game measures the text and draws.
/// </summary>
public static class MarkerLayout
{
    /// <summary>A screen rectangle (x, y is the top left).</summary>
    public readonly record struct Rect(float X, float Y, float W, float H)
    {
        public bool Overlaps(Rect o) => X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;
        public Rect Grow(float d) => new(X - d, Y - d, W + 2 * d, H + 2 * d);
        public bool Contains(float px, float py) => px >= X && px <= X + W && py >= Y && py <= Y + H;
        public bool Inside(float width, float height) => X >= 0 && Y >= 0 && X + W <= width && Y + H <= height;
    }

    /// <summary>One contact on screen.</summary>
    public sealed class Mark
    {
        /// <summary>The box's middle and half its size, in pixels.</summary>
        public float X, Y, R;

        /// <summary>Only marks of the same colour (what they are to you) share a box.</summary>
        public int Colour;

        /// <summary>Aircraft share only with aircraft, ground and sea with ground and sea.</summary>
        public bool Air;

        /// <summary>Never shares a box: your target, your group, under orders, under fire, a station.</summary>
        public bool Keep;

        /// <summary>Gets its full label before the nearest do.</summary>
        public bool Important;

        public float Dist;

        /// <summary>The full label's size, and the one-line tag's.</summary>
        public float FullW, FullH, TagW, TagH;
    }

    public sealed class Settings
    {
        /// <summary>How many full labels at most.</summary>
        public int MaxFull = 12;

        /// <summary>Space between a box and its text, and around text (pixels).</summary>
        public float Gap = 6f;

        /// <summary>A tag under a ground box sits below the line under it.</summary>
        public float UnderGap = 9f;

        /// <summary>Aiming within this of a shared box spreads it out.</summary>
        public float AimReach = 14f;

        /// <summary>The size a shared box's tag needs ("×12 · 1.9 km", or a count for each colour in it), from the game; else its nearest member's tag.</summary>
        public Func<IReadOnlyList<Mark>, Placed, (float W, float H)> SharedTag;

        public bool Share = true;

        /// <summary>
        /// Only boxes this small or smaller share (the game: the smallest size boxes are drawn at, i.e. far off). Close
        /// up, everything keeps its own box.
        /// </summary>
        public float ShareR = float.MaxValue;

        /// <summary>A shared box grows no wider or taller than this (pixels): a long line of contacts becomes several.</summary>
        public float MaxShareW = float.MaxValue, MaxShareH = float.MaxValue;

        /// <summary>A box with no room for its tag joins one of another colour only if their ranges are within this factor.</summary>
        public float MixRange = 2f;

        /// <summary>A tag with no room clear of every box may go over boxes this many times further off than its nearest.</summary>
        public float BehindRange = 1.5f;
    }

    /// <summary>One box to draw, and its text.</summary>
    public sealed class Placed
    {
        /// <summary>Which marks it stands for (indexes into the list given), nearest first.</summary>
        public readonly List<int> Members = new();

        /// <summary>The box's middle and half its width and height.</summary>
        public float X, Y, RX, RY;

        /// <summary>A shared box spread out because you're aiming at it (each member is then its own box).</summary>
        public bool Spread;

        public bool Full, HasTag;

        /// <summary>The tag went inside its (shared, wide) box, there being no room round it.</summary>
        public bool TagInside;

        /// <summary>Where its text goes (top left), and the room it was given, when it has any.</summary>
        public float TextX, TextY, TextW, TextH;

        /// <summary>Which bunch it came from (spread boxes share their bunch's).</summary>
        internal int Group;

        public bool Shared => Members.Count > 1;
        public Rect Box => new(X - RX, Y - RY, RX * 2f, RY * 2f);
    }

    /// <summary>Boxes and their text for the marks given (in any order), on a screen this size, aiming at (aimX, aimY).</summary>
    public static List<Placed> Lay(IReadOnlyList<Mark> marks, float width, float height, float aimX, float aimY, Settings s, out int tagsLeftOut)
    {
        var order = new List<int>(marks.Count);
        for (int i = 0; i < marks.Count; i++) order.Add(i);
        order.Sort((a, b) => marks[a].Dist.CompareTo(marks[b].Dist));

        // Sharing: nearest first, each joins the first bunch of its colour and kind it would touch, box and tag.
        var groups = new List<List<int>>();
        var feet = new List<List<Rect>>();
        foreach (int i in order)
        {
            Mark m = marks[i];
            Rect foot = Footprint(m, s);
            int join = -1;
            if (CanShare(m, s))
                for (int g = 0; g < groups.Count && join < 0; g++)
                {
                    Mark first = marks[groups[g][0]];
                    if (!CanShare(first, s) || first.Colour != m.Colour || first.Air != m.Air || !FitsWith(marks, groups[g], m, s)) continue;
                    foreach (Rect f in feet[g])
                        if (f.Overlaps(foot))
                        {
                            join = g;
                            break;
                        }
                }

            if (join < 0)
            {
                groups.Add(new List<int> { i });
                feet.Add(new List<Rect> { foot });
            }
            else
            {
                groups[join].Add(i);
                feet[join].Add(foot);
            }
        }

        // Then the text. Where a box's tag has nowhere to go (mostly where friends and enemies far off overlap on the
        // horizon), that box joins the box it touches whatever the colour, and it's all laid out again.
        List<Placed> placed = null;
        tagsLeftOut = 0;
        for (int round = 0; round < 6; round++)
        {
            placed = Place(marks, groups, width, height, aimX, aimY, s, out tagsLeftOut);
            if (tagsLeftOut == 0 || !s.Share || !MergeLeftOut(marks, groups, placed, s)) break;
        }

        return placed;
    }

    private static List<Placed> Place(IReadOnlyList<Mark> marks, List<List<int>> groups, float width, float height, float aimX, float aimY, Settings s,
        out int tagsLeftOut)
    {
        var placed = new List<Placed>();
        for (int g = 0; g < groups.Count; g++)
        {
            if (groups[g].Count == 0) continue;
            Placed p = BoxAround(marks, groups[g]);
            p.Group = g;
            // Aimed at, a shared box spreads out into its members' own boxes.
            if (p.Shared && p.Box.Grow(s.AimReach).Contains(aimX, aimY))
                foreach (int i in groups[g])
                {
                    Placed one = BoxAround(marks, new List<int> { i });
                    one.Spread = true;
                    one.Group = g;
                    placed.Add(one);
                }
            else placed.Add(p);
        }

        // Boxes are never covered; each box's own tag spot (under it) is kept for it while full labels go in.
        var boxes = new List<Rect>(placed.Count);
        var kept = new Rect[placed.Count];
        foreach (Placed p in placed) boxes.Add(p.Box);
        for (int k = 0; k < placed.Count; k++)
        {
            (float w, float h) = TagSize(marks, placed[k], s);
            kept[k] = TagSpots(marks, placed[k], w, h, s)[0];
        }

        var text = new List<Rect>();
        var rank = new List<int>(placed.Count);
        for (int k = 0; k < placed.Count; k++) rank.Add(k);
        rank.Sort((a, b) =>
        {
            int ia = Important(marks, placed[a]) ? 0 : 1, ib = Important(marks, placed[b]) ? 0 : 1;
            return ia != ib ? ia.CompareTo(ib) : marks[placed[a].Members[0]].Dist.CompareTo(marks[placed[b].Members[0]].Dist);
        });

        int full = 0;
        foreach (int k in rank)
        {
            if (full >= s.MaxFull) break;
            Placed p = placed[k];
            if (p.Shared) continue;
            Mark m = marks[p.Members[0]];
            if (m.FullW <= 0 || m.FullH <= 0) continue;
            // The important ones, if there's no room clear of every box, may cover other boxes (never other text).
            for (int pass = 0; pass < (m.Important ? 2 : 1) && !p.Full; pass++)
                foreach (Rect spot in FullSpots(p, m.FullW, m.FullH, s))
                {
                    Rect pad = spot.Grow(2f);
                    if (!spot.Inside(width, height) || pass == 0 && (Hits(pad, boxes) || HitsKept(pad, kept, k)) || Hits(pad, text) || pad.Overlaps(p.Box)) continue;
                    p.Full = true;
                    p.TextX = spot.X;
                    p.TextY = spot.Y;
                    p.TextW = spot.W;
                    p.TextH = spot.H;
                    text.Add(spot);
                    full++;
                    break;
                }
        }

        // Puts a box's tag in the first of the spots that's on screen, clear of other text, and passes the test.
        bool Try(Placed p, Rect[] spots, Func<Rect, bool> ok, bool inside = false)
        {
            foreach (Rect spot in spots)
            {
                if (!spot.Inside(width, height) || Hits(spot.Grow(1f), text) || !ok(spot)) continue;
                p.HasTag = true;
                p.TagInside = inside;
                p.TextX = spot.X;
                p.TextY = spot.Y;
                p.TextW = spot.W;
                p.TextH = spot.H;
                text.Add(spot);
                return true;
            }

            return false;
        }

        tagsLeftOut = 0;
        foreach (int k in rank)
        {
            Placed p = placed[k];
            if (p.Full) continue;
            (float w, float h) = TagSize(marks, p, s);
            if (w <= 0 || h <= 0) continue;
            // With no room clear of every box: a shared box wide enough takes its tag inside, low down; then the
            // important ones may cover other boxes, and any other may cover boxes well further off than it (as if they
            // were behind). Never other text.
            bool important = Important(marks, p);
            float dist = marks[p.Members[0]].Dist * s.BehindRange;
            if (!Try(p, TagSpots(marks, p, w, h, s), spot => !Hits(spot.Grow(1f), boxes) && !spot.Grow(1f).Overlaps(p.Box))
                && !(p.Shared && w <= p.RX * 2f - 8f && h <= p.RY * 2f - 2f &&
                     Try(p, new[] { new Rect(p.X - w * 0.5f, p.Y + p.RY - h - 1f, w, h) }, _ => true, inside: true)))
                Try(p, TagSpots(marks, p, w, h, s), spot => !spot.Grow(1f).Overlaps(p.Box) && (important || !HitsNearer(spot.Grow(1f), placed, marks, dist)));

            if (!p.HasTag) tagsLeftOut++;
        }

        return placed;
    }

    /// <summary>
    /// Each box left without a tag (and free to share) joins the nearest box it touches, of any colour. False when
    /// none could.
    /// </summary>
    private static bool MergeLeftOut(IReadOnlyList<Mark> marks, List<List<int>> groups, List<Placed> placed, Settings s)
    {
        bool any = false;
        foreach (Placed p in placed)
        {
            if (p.Full || p.HasTag || p.Spread || groups[p.Group].Count == 0 || IsKept(marks, groups[p.Group], s)) continue;
            Placed self = BoxAround(marks, groups[p.Group]);
            Rect foot = GroupFootprint(marks, self, s);
            int best = -1;
            float bestD = float.MaxValue;
            float near = marks[groups[p.Group][0]].Dist;
            for (int g = 0; g < groups.Count; g++)
            {
                if (g == p.Group || groups[g].Count == 0 || IsKept(marks, groups[g], s)) continue;
                if (marks[groups[g][0]].Air != marks[groups[p.Group][0]].Air) continue;
                float otherNear = marks[groups[g][0]].Dist;
                if (Math.Max(near, otherNear) > s.MixRange * Math.Max(1f, Math.Min(near, otherNear))) continue;
                Placed other = BoxAround(marks, groups[g]);
                if (!GroupFootprint(marks, other, s).Overlaps(foot)) continue;
                if (Math.Max(other.X + other.RX, self.X + self.RX) - Math.Min(other.X - other.RX, self.X - self.RX) > s.MaxShareW ||
                    Math.Max(other.Y + other.RY, self.Y + self.RY) - Math.Min(other.Y - other.RY, self.Y - self.RY) > s.MaxShareH) continue;
                float d = (other.X - self.X) * (other.X - self.X) + (other.Y - self.Y) * (other.Y - self.Y);
                if (d < bestD)
                {
                    bestD = d;
                    best = g;
                }
            }

            if (best < 0) continue;
            groups[best].AddRange(groups[p.Group]);
            groups[best].Sort((a, b) => marks[a].Dist.CompareTo(marks[b].Dist));
            groups[p.Group].Clear();
            any = true;
        }

        return any;
    }

    /// <summary>Whether a bunch would stay within the largest shared box with one more in it.</summary>
    private static bool FitsWith(IReadOnlyList<Mark> marks, List<int> group, Mark m, Settings s)
    {
        float x0 = m.X - m.R, x1 = m.X + m.R, y0 = m.Y - m.R, y1 = m.Y + m.R;
        foreach (int i in group)
        {
            Mark o = marks[i];
            x0 = Math.Min(x0, o.X - o.R);
            x1 = Math.Max(x1, o.X + o.R);
            y0 = Math.Min(y0, o.Y - o.R);
            y1 = Math.Max(y1, o.Y + o.R);
        }

        return x1 - x0 <= s.MaxShareW && y1 - y0 <= s.MaxShareH;
    }

    /// <summary>A box that can't take others in (one that never shares).</summary>
    private static bool IsKept(IReadOnlyList<Mark> marks, List<int> group, Settings s) => group.Count == 1 && !CanShare(marks[group[0]], s);

    private static bool CanShare(Mark m, Settings s) => s.Share && !m.Keep && m.R <= s.ShareR;

    /// <summary>A box with its tag under it, for telling whether it touches another.</summary>
    private static Rect GroupFootprint(IReadOnlyList<Mark> marks, Placed p, Settings s)
    {
        (float w, float h) = TagSize(marks, p, s);
        float half = Math.Max(p.RX, w * 0.5f);
        return new Rect(p.X - half, p.Y - p.RY, half * 2f, p.RY * 2f + s.UnderGap + h).Grow(s.Gap * 0.5f);
    }

    /// <summary>The colours in a shared box, most first (ties: by the order of the colours), with how many of each.</summary>
    public static List<(int Colour, int Count)> Colours(IReadOnlyList<Mark> marks, Placed p)
    {
        var counts = new List<(int Colour, int Count)>();
        foreach (int i in p.Members)
        {
            int c = marks[i].Colour, at = counts.FindIndex(x => x.Colour == c);
            if (at < 0) counts.Add((c, 1));
            else counts[at] = (c, counts[at].Count + 1);
        }

        counts.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : a.Colour.CompareTo(b.Colour));
        return counts;
    }

    /// <summary>What a mark takes up with its tag under it, for telling whether two would touch.</summary>
    private static Rect Footprint(Mark m, Settings s)
    {
        float half = Math.Max(m.R, m.TagW * 0.5f);
        return new Rect(m.X - half, m.Y - m.R, half * 2f, m.R * 2f + s.UnderGap + m.TagH).Grow(s.Gap * 0.5f);
    }

    private static Placed BoxAround(IReadOnlyList<Mark> marks, List<int> members)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (int i in members)
        {
            Mark m = marks[i];
            x0 = Math.Min(x0, m.X - m.R);
            y0 = Math.Min(y0, m.Y - m.R);
            x1 = Math.Max(x1, m.X + m.R);
            y1 = Math.Max(y1, m.Y + m.R);
        }

        var p = new Placed { X = (x0 + x1) * 0.5f, Y = (y0 + y1) * 0.5f, RX = (x1 - x0) * 0.5f, RY = (y1 - y0) * 0.5f };
        p.Members.AddRange(members);
        return p;
    }

    private static bool Important(IReadOnlyList<Mark> marks, Placed p) => !p.Shared && marks[p.Members[0]].Important;

    private static (float w, float h) TagSize(IReadOnlyList<Mark> marks, Placed p, Settings s)
    {
        Mark m = marks[p.Members[0]];
        return p.Shared && s.SharedTag != null ? s.SharedTag(marks, p) : (m.TagW, m.TagH);
    }

    /// <summary>Where a box's one-line tag can go: under it first (below a ground box's line), then right, left, above.</summary>
    private static Rect[] TagSpots(IReadOnlyList<Mark> marks, Placed p, float w, float h, Settings s)
    {
        float under = marks[p.Members[0]].Air && !p.Shared ? s.Gap : s.UnderGap, below = p.Y + p.RY + under, above = p.Y - p.RY - s.Gap - h;
        return new[]
        {
            new Rect(p.X - w * 0.5f, below, w, h),
            new Rect(p.X + p.RX + s.Gap, p.Y - h * 0.5f, w, h),
            new Rect(p.X - p.RX - s.Gap - w, p.Y - h * 0.5f, w, h),
            new Rect(p.X - w * 0.5f, above, w, h),
            // Crowded: a row further down or up, or off to one side underneath.
            new Rect(p.X - w * 0.5f, below + h + 2f, w, h),
            new Rect(p.X - w * 0.5f, above - h - 2f, w, h),
            new Rect(p.X + p.RX * 0.5f, below, w, h),
            new Rect(p.X - p.RX * 0.5f - w, below, w, h),
        };
    }

    /// <summary>Where a full label can go: right of the box (from its top), left, above, below.</summary>
    private static Rect[] FullSpots(Placed p, float w, float h, Settings s) => new[]
    {
        new Rect(p.X + p.RX + s.Gap, p.Y - p.RY, w, h),
        new Rect(p.X - p.RX - s.Gap - w, p.Y - p.RY, w, h),
        new Rect(p.X - w * 0.5f, p.Y - p.RY - s.Gap - h, w, h),
        new Rect(p.X - w * 0.5f, p.Y + p.RY + s.UnderGap, w, h),
    };

    private static bool Hits(Rect r, List<Rect> rects)
    {
        foreach (Rect o in rects)
            if (r.Overlaps(o))
                return true;
        return false;
    }

    /// <summary>Whether a rectangle covers a box as near as, or nearer than, a range.</summary>
    private static bool HitsNearer(Rect r, List<Placed> placed, IReadOnlyList<Mark> marks, float dist)
    {
        foreach (Placed p in placed)
            if (marks[p.Members[0]].Dist <= dist && r.Overlaps(p.Box))
                return true;
        return false;
    }

    private static bool HitsKept(Rect r, Rect[] kept, int own)
    {
        for (int k = 0; k < kept.Length; k++)
            if (k != own && r.Overlaps(kept[k]))
                return true;
        return false;
    }
}
