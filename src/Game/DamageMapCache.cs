using System.Collections.Generic;
using DreamGame.Core;

namespace DreamGame.Game;

/// <summary>
/// A vehicle's damage map for the instruments, counted again only when a block is lost or put back (a battleship has
/// 150,000 cells: counting them every half second froze the game for a moment each time).
/// </summary>
public sealed class DamageMapCache
{
    private VehicleBody _of;
    private Instruments.DamageColumns _columns;
    private int _version = -1;

    public List<Instruments.DamageColumn> Map { get; private set; } = new();
    public int MinX, MaxX, MinZ, MaxZ, Alive;

    /// <summary>True on the first count for a vehicle (nothing to compare with yet).</summary>
    public bool NewVehicle { get; private set; }

    /// <summary>Counts again if a block came or went since last time; true if it did.</summary>
    public bool Refresh(VehicleBody v)
    {
        NewVehicle = v != _of;
        if (NewVehicle)
        {
            _of = v;
            _columns = new Instruments.DamageColumns(v.Analysis.Cells.Keys);
            _version = -1;
        }

        if (v.Model.Version == _version) return false;
        _version = v.Model.Version;
        Map = _columns.Map(AliveCells(v.Model));
        Alive = 0;
        if (Map.Count == 0) return true;
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        foreach (Instruments.DamageColumn c in Map)
        {
            if (c.X < MinX) MinX = c.X;
            if (c.X > MaxX) MaxX = c.X;
            if (c.Z < MinZ) MinZ = c.Z;
            if (c.Z > MaxZ) MaxZ = c.Z;
            Alive += c.Alive;
        }

        return true;
    }

    private static IEnumerable<Int3> AliveCells(GridModel m)
    {
        foreach (BlockInstance b in m.Instances)
            if (b.Alive)
                foreach (Int3 c in b.Cells)
                    yield return c;
    }
}
