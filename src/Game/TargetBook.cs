using System.Collections.Generic;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The shared picture of where every machine is (see <see cref="TargetGrid{T}"/>), refilled five times a second, each
/// machine's place read from the engine once. Crews picking targets, AI pilots, torpedo boats and the spotters ask it
/// for the enemies within reach, nearest first, instead of each asking the engine where every machine is.
/// </summary>
public static class TargetBook
{
    private static readonly TargetGrid<VehicleBody> Grid = new(250f);
    private static ulong _filledMs;
    private const ulong RefreshMs = 200;

    /// <summary>For comparing in benchmarks (--old-targeting): crews look round the world themselves, as before.</summary>
    public static bool Off;

    /// <summary>The enemies of <paramref name="faction"/> within <paramref name="radius"/>, nearest first (places up to a fifth of a second old).</summary>
    public static void EnemiesNear(int faction, Vector3 from, float radius, List<(float Dist, TargetGrid<VehicleBody>.Entry Entry)> result)
    {
        Fill();
        Grid.EnemiesNear(from.N(), radius, faction, result);
    }

    /// <summary>Forgets everything (leaving the range).</summary>
    public static void Clear()
    {
        Grid.Clear();
        _filledMs = 0;
    }

    private static void Fill()
    {
        ulong now = Time.GetTicksMsec();
        if (_filledMs != 0 && now - _filledMs < RefreshMs) return;
        _filledMs = now;
        Grid.Clear();
        foreach (IGridHost h in GridRegistry.Hosts)
        {
            if (h is not VehicleBody v || !GodotObject.IsInstanceValid(v) || !v.IsInsideTree() || v.Model.Blocks.Count == 0) continue;
            Grid.Add(v, v.Faction, (v.GlobalTransform * v.CenterOfMass).N(), v.IsAir && !v.OnGround);
        }
    }
}
