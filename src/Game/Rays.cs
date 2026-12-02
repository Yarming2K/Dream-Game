using System.Collections.Generic;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Physics ray queries, read and let go of at once. Godot answers each ray with a Dictionary, which C# otherwise frees
/// later on the garbage collector's finalizer thread: a profile of the big battle drill in the cloud (December) had a
/// sixth of all the time sampled spent there, freeing dictionaries and their values, and the owner's PC trace showed
/// those finalizers in the hitches. Every ray goes through here, so they're freed straight away, the keys are made
/// once, and each is counted by who asked (the speed runs list the busiest).
/// </summary>
public static class Rays
{
    public struct Hit
    {
        public Vector3 Position, Normal;

        /// <summary>What it hit (only read when asked for: an object costs more to bring across than a vector).</summary>
        public GodotObject Collider;
    }

    private static readonly Variant KeyPosition = "position", KeyNormal = "normal", KeyCollider = "collider";

    /// <summary>How many rays each asker cast since the counts were last taken.</summary>
    private static readonly Dictionary<string, int> Counts = new();

    /// <summary>Casts a ray; true and what it hit if it hit anything.</summary>
    public static bool Cast(PhysicsDirectSpaceState3D space, PhysicsRayQueryParameters3D query, string who, out Hit hit, bool collider = false)
    {
        Counts[who] = Counts.GetValueOrDefault(who) + 1;
        hit = default;
        using Godot.Collections.Dictionary d = space.IntersectRay(query);
        if (d.Count == 0) return false;
        hit.Position = d[KeyPosition].AsVector3();
        hit.Normal = d[KeyNormal].AsVector3();
        if (collider)
        {
            using Variant c = d[KeyCollider];
            hit.Collider = c.AsGodotObject();
        }

        return true;
    }

    /// <summary>The counts since last time (most first), and starts again.</summary>
    public static List<(string Who, int Count)> TakeCounts()
    {
        var list = new List<(string, int)>();
        foreach ((string who, int n) in Counts) list.Add((who, n));
        list.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        Counts.Clear();
        return list;
    }
}
