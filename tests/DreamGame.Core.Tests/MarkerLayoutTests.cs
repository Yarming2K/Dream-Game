using System;
using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>Contact markers in a crowd: shared boxes, labels where they matter, a tag on every box, nothing overlapping.</summary>
public class MarkerLayoutTests
{
    private const float W = 1600, H = 900;

    private static MarkerLayout.Mark M(float x, float y, int colour = 0, float dist = 1000f, bool keep = false, bool important = false, bool air = false) =>
        new() { X = x, Y = y, R = 12f, Colour = colour, Dist = dist, Keep = keep, Important = important, Air = air, FullW = 90f, FullH = 36f, TagW = 50f, TagH = 14f };

    private static List<MarkerLayout.Placed> Lay(List<MarkerLayout.Mark> marks, out int leftOut, float aimX = -999, float aimY = -999, MarkerLayout.Settings s = null) =>
        MarkerLayout.Lay(marks, W, H, aimX, aimY, s ?? new MarkerLayout.Settings(), out leftOut);

    [Fact]
    public void Bunched_units_of_one_colour_share_a_box_that_holds_them_all()
    {
        var marks = new List<MarkerLayout.Mark> { M(500, 400, dist: 1900), M(520, 402, dist: 1800), M(540, 398, dist: 2000) };
        List<MarkerLayout.Placed> placed = Lay(marks, out _);
        MarkerLayout.Placed box = Assert.Single(placed);
        Assert.Equal(new[] { 1, 0, 2 }, box.Members);
        foreach (MarkerLayout.Mark m in marks)
        {
            Assert.True(box.X - box.RX <= m.X - m.R + 0.01f && box.X + box.RX >= m.X + m.R - 0.01f);
            Assert.True(box.Y - box.RY <= m.Y - m.R + 0.01f && box.Y + box.RY >= m.Y + m.R - 0.01f);
        }

        Assert.True(box.HasTag);
    }

    [Fact]
    public void Different_colours_and_air_against_ground_never_share()
    {
        var marks = new List<MarkerLayout.Mark> { M(500, 400, colour: 0), M(515, 400, colour: 1), M(530, 400, colour: 0, air: true) };
        Assert.Equal(3, Lay(marks, out _).Count);
    }

    [Fact]
    public void Your_target_your_group_and_units_under_orders_keep_their_own_boxes()
    {
        var marks = new List<MarkerLayout.Mark> { M(500, 400), M(515, 400, keep: true), M(530, 400) };
        List<MarkerLayout.Placed> placed = Lay(marks, out _);
        Assert.Contains(placed, p => p.Members.SequenceEqual(new[] { 1 }));
        Assert.DoesNotContain(placed, p => p.Shared && p.Members.Contains(1));
    }

    [Fact]
    public void Aiming_at_a_shared_box_spreads_it_out()
    {
        var marks = new List<MarkerLayout.Mark> { M(500, 400), M(520, 400), M(540, 400) };
        List<MarkerLayout.Placed> placed = Lay(marks, out _, aimX: 520, aimY: 400);
        Assert.Equal(3, placed.Count);
        Assert.All(placed, p => Assert.True(p.Spread && !p.Shared));
    }

    [Fact]
    public void Full_labels_go_to_the_important_first_then_the_nearest_up_to_the_limit()
    {
        var marks = new List<MarkerLayout.Mark>();
        // Spread wide apart so each has room: one important far off, and twenty plain ones nearer.
        marks.Add(M(1400, 820, dist: 5000, important: true, keep: true));
        for (int i = 0; i < 20; i++) marks.Add(M(100 + i % 5 * 280, 80 + i / 5 * 180, dist: 100 + i * 10));
        List<MarkerLayout.Placed> placed = Lay(marks, out _, s: new MarkerLayout.Settings { MaxFull = 5 });
        Assert.True(placed.Single(p => p.Members.Contains(0)).Full);
        List<int> labelled = placed.Where(p => p.Full).SelectMany(p => p.Members).OrderBy(i => i).ToList();
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, labelled);
    }

    [Fact]
    public void Every_box_has_its_tag_when_there_is_room()
    {
        var marks = new List<MarkerLayout.Mark>();
        for (int i = 0; i < 30; i++) marks.Add(M(80 + i % 6 * 250, 80 + i / 6 * 170, colour: i % 3, dist: 200 + i * 37));
        List<MarkerLayout.Placed> placed = Lay(marks, out int leftOut);
        Assert.Equal(0, leftOut);
        Assert.All(placed, p => Assert.True(p.Full || p.HasTag));
    }

    [Fact]
    public void In_a_big_crowd_no_text_covers_a_box_or_other_text_and_hardly_any_tag_is_left_out()
    {
        var r = new Random(7);
        var marks = new List<MarkerLayout.Mark>();
        // The far enemy line near the horizon, your side's tanks in front, aircraft overhead: 200 in all.
        for (int i = 0; i < 92; i++) marks.Add(M(60 + (float)r.NextDouble() * 1480, 378 + (float)r.NextDouble() * 6, colour: r.NextDouble() < 0.7 ? 5 : 3, dist: 1900 + (float)r.NextDouble() * 1300));
        for (int i = 0; i < 80; i++)
        {
            float d = 140 + (float)r.NextDouble() * 1300;
            marks.Add(M(80 + (float)r.NextDouble() * 1440, 372 + 16000 / d, colour: 1, dist: d, keep: i < 7, important: i < 7));
        }

        for (int i = 0; i < 28; i++) marks.Add(M(120 + (float)r.NextDouble() * 1360, 90 + (float)r.NextDouble() * 200, colour: r.NextDouble() < 0.5 ? 1 : 5, dist: 700 + (float)r.NextDouble() * 2600, air: true));

        List<MarkerLayout.Placed> placed = Lay(marks, out int leftOut, aimX: W / 2, aimY: H / 2, s: new MarkerLayout.Settings { MaxShareW = 180, MaxShareH = 90 });
        Assert.All(placed, p => Assert.True(p.RX * 2 <= 180.01f && p.RY * 2 <= 90.01f || !p.Shared));
        Assert.True(placed.Count < marks.Count / 2, $"{placed.Count} boxes for {marks.Count} contacts");
        Assert.True(leftOut <= placed.Count / 20, $"{leftOut} of {placed.Count} tags left out");
        Assert.All(placed.Where(p => !p.Shared && marks[p.Members[0]].Important), p => Assert.True(p.Full || p.HasTag));
        Assert.True(placed.Count(p => p.Full) <= 12);

        var texts = new List<MarkerLayout.Rect>();
        var important = new List<bool>();
        var owners = new List<MarkerLayout.Placed>();
        foreach (MarkerLayout.Placed p in placed.Where(p => p.Full || p.HasTag))
        {
            MarkerLayout.Mark m = marks[p.Members[0]];
            important.Add(!p.Shared && m.Important);
            owners.Add(p);
            texts.Add(new MarkerLayout.Rect(p.TextX, p.TextY, p.TextW, p.TextH));
        }

        for (int a = 0; a < texts.Count; a++)
        {
            Assert.True(texts[a].Inside(W, H));
            for (int b = a + 1; b < texts.Count; b++) Assert.False(texts[a].Overlaps(texts[b]), $"text {a} overlaps text {b}");
            // (Your own units' text may cover others' boxes when there's no other room; a single box's tag may go over
            // boxes well further off; nothing covers its own box.)
            if (!important[a] && !owners[a].TagInside)
                foreach (MarkerLayout.Placed p in placed.Where(p => marks[p.Members[0]].Dist <= marks[owners[a].Members[0]].Dist * 1.5f))
                    Assert.False(texts[a].Overlaps(p.Box), $"text {a} covers a box");
            Assert.True(owners[a].TagInside || !texts[a].Overlaps(owners[a].Box));
        }
    }

    [Fact]
    public void Close_up_everything_keeps_its_own_box_and_its_tag_may_go_over_boxes_further_off()
    {
        var s = new MarkerLayout.Settings { ShareR = 13f, MaxFull = 0 };
        var near = M(500, 470, dist: 150);
        near.R = 45f;
        var marks = new List<MarkerLayout.Mark> { near, M(520, 470, dist: 160), M(495, 529, dist: 2400) };
        marks[1].R = 40f;
        List<MarkerLayout.Placed> placed = Lay(marks, out int leftOut, s: s);
        Assert.Equal(3, placed.Count);
        Assert.Equal(0, leftOut);
        // The near one's tag may sit on the far box, never on the other near one.
        foreach (MarkerLayout.Placed p in placed.Where(p => p.HasTag && marks[p.Members[0]].Dist < 1000))
        {
            var tag = new MarkerLayout.Rect(p.TextX, p.TextY, p.TextW, p.TextH);
            foreach (MarkerLayout.Placed q in placed.Where(q => q != p && marks[q.Members[0]].Dist < 1000)) Assert.False(tag.Overlaps(q.Box));
        }
    }
}
