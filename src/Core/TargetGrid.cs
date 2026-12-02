using System;
using System.Collections.Generic;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>
/// Where every machine is, by side, filed in a flat grid of squares: the shared picture the crews, pilots and spotters
/// pick their targets from. The game fills it a few times a second (each machine's place read once), and each crew
/// then asks it for the enemies within its reach, nearest first, instead of asking the engine where every machine is
/// (which made the AI's cost grow with the square of the battle's size: 4 ms a frame with 100 machines, 17 with 200).
/// </summary>
public sealed class TargetGrid<T>
{
    public readonly struct Entry
    {
        public readonly T Item;
        public readonly int Faction;
        public readonly Vector3 Pos;

        /// <summary>Flying (off the ground): the flak's and fighters' business.</summary>
        public readonly bool Air;

        public Entry(T item, int faction, Vector3 pos, bool air)
        {
            Item = item;
            Faction = faction;
            Pos = pos;
            Air = air;
        }
    }

    private readonly float _cell;
    private readonly List<Entry> _all = new();
    private readonly Dictionary<(int, int), List<int>> _cells = new();

    public TargetGrid(float cellM = 250f) => _cell = cellM;

    public int Count => _all.Count;
    public IReadOnlyList<Entry> All => _all;

    public void Clear()
    {
        _all.Clear();
        foreach (List<int> l in _cells.Values) l.Clear();
    }

    private (int, int) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / _cell), (int)MathF.Floor(p.Z / _cell));

    public void Add(T item, int faction, Vector3 pos, bool air)
    {
        (int, int) c = CellOf(pos);
        if (!_cells.TryGetValue(c, out List<int> list)) _cells[c] = list = new List<int>();
        list.Add(_all.Count);
        _all.Add(new Entry(item, faction, pos, air));
    }

    /// <summary>
    /// Everything not on <paramref name="faction"/>'s side within <paramref name="radius"/> of <paramref name="from"/>
    /// (measured in 3D, so aircraft overhead count by their real distance), nearest first, into <paramref name="result"/>.
    /// </summary>
    public void EnemiesNear(Vector3 from, float radius, int faction, List<(float Dist, Entry Entry)> result)
    {
        result.Clear();
        if (_all.Count == 0 || radius <= 0) return;
        (int cx, int cz) = CellOf(from);
        int reach = (int)MathF.Ceiling(radius / _cell);
        float r2 = radius * radius;
        // Few squares to look at: each one; a reach wider than the battle: everything at once.
        if ((2 * reach + 1) * (2 * reach + 1) > _cells.Count * 2)
        {
            for (int i = 0; i < _all.Count; i++) Consider(i);
        }
        else
        {
            for (int x = cx - reach; x <= cx + reach; x++)
            for (int z = cz - reach; z <= cz + reach; z++)
                if (_cells.TryGetValue((x, z), out List<int> list))
                    foreach (int i in list)
                        Consider(i);
        }

        result.Sort((a, b) => a.Dist.CompareTo(b.Dist));

        void Consider(int i)
        {
            Entry e = _all[i];
            if (e.Faction == faction) return;
            float d2 = Vector3.DistanceSquared(e.Pos, from);
            if (d2 <= r2) result.Add((MathF.Sqrt(d2), e));
        }
    }
}
