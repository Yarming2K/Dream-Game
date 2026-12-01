using System;
using System.Collections.Generic;

namespace DreamGame.Core;

/// <summary>What a contact is to you, from what your side knows (see "Contact markers" in docs/DESIGN.md).</summary>
public enum Relation
{
    /// <summary>One of yours working with you: escorting you, or in your group.</summary>
    YourGroup,
    Friendly,

    /// <summary>On your side but another group's (groups come with the fleet screen).</summary>
    OtherGroup,

    /// <summary>Something's there; that's all you know.</summary>
    Unknown,

    /// <summary>Known to be hostile once, then lost from sight: likely the same, not confirmed.</summary>
    PossibleHostile,

    /// <summary>It fired on your side, or someone saw what it is up close.</summary>
    Hostile,
}

/// <summary>
/// What one side knows about the machines it has met: which have shown themselves hostile (fired on it), which it has
/// seen close enough to tell what they are, and when it last saw them. Friend or foe never comes from radar alone. A
/// hostile lost from sight for a while comes back as only a possible hostile until something confirms it again.
/// Built so scanners, logs and datalinks (the technical parts pass) can add to it. Keyed by any id the game uses.
/// </summary>
public sealed class ContactBook
{
    private sealed class Entry
    {
        public bool Hostile, Identified, Doubt;
        public double LastSeen = double.NegativeInfinity;
    }

    /// <summary>Out of sight this long, a hostile is only a possible hostile when it turns up again.</summary>
    public const double LostS = 30.0;

    private readonly Dictionary<ulong, Entry> _known = new();

    private Entry Of(ulong id)
    {
        if (!_known.TryGetValue(id, out Entry e)) _known[id] = e = new Entry();
        return e;
    }

    /// <summary>It fired on this side: hostile for certain (what it is stays unknown unless it's been seen close).</summary>
    public void HostileAct(ulong id, double now)
    {
        Entry e = Of(id);
        e.Hostile = true;
        e.Doubt = false;
        e.LastSeen = now;
    }

    /// <summary>Seen close enough to tell what it is (and, not being one of ours, that it's hostile).</summary>
    public void Identified(ulong id, double now)
    {
        Entry e = Of(id);
        e.Hostile = true;
        e.Identified = true;
        e.Doubt = false;
        e.LastSeen = now;
    }

    /// <summary>In sight (or on radar) now. Back after a long while out of sight, a known hostile is only a possible one.</summary>
    public void Seen(ulong id, double now)
    {
        Entry e = Of(id);
        if (e.Hostile && now - e.LastSeen > LostS) e.Doubt = true;
        e.LastSeen = now;
    }

    /// <summary>What a contact that isn't one of yours is to you.</summary>
    public Relation RelationOf(ulong id) =>
        !_known.TryGetValue(id, out Entry e) || !e.Hostile ? Relation.Unknown : e.Doubt ? Relation.PossibleHostile : Relation.Hostile;

    /// <summary>Whether this side knows what it is (it's been seen up close, and hasn't been lost since).</summary>
    public bool KnowsType(ulong id) => _known.TryGetValue(id, out Entry e) && e.Identified && !e.Doubt;

    public void Clear() => _known.Clear();
}

/// <summary>The numbers behind the contact markers.</summary>
public static class Contacts
{
    /// <summary>How long a radar takes to lock on to a target held in its cone.</summary>
    public const float RadarLockS = 1.5f;

    /// <summary>Within this range a unit's own tag says what it's doing; further out, only its name and range.</summary>
    public const float DetailM = 6000f;

    /// <summary>
    /// How close you have to be to tell what something is (and that it's not one of yours), by eye or through optics:
    /// a fighter (about 15 m) at about 2 km, a tank (7 m) at about 600 m, a 100 m ship at 3 km, a building by its size.
    /// </summary>
    public static float IdentifyRangeM(float sizeM, bool air, bool naval, bool building)
    {
        if (air) return Math.Clamp(sizeM * 130f, 600f, 4000f);
        if (naval) return Math.Clamp(sizeM * 30f, 800f, 6000f);
        if (building) return Math.Clamp(sizeM * 60f, 300f, 2500f);
        return Math.Clamp(sizeM * 90f, 250f, 1500f);
    }

    /// <summary>A range as a tag shows it: metres up close, kilometres with one decimal under 10 km, whole kilometres beyond.</summary>
    public static string Range(float m) => m < 1000f ? $"{m:0} m" : m < 10000f ? $"{m / 1000f:0.0} km" : $"{m / 1000f:0} km";
}
