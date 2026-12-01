using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The example designs, analyzed once in the background, for the zone panels' "What fits" lists (the builder's zone
/// tool and the ground planner).
/// </summary>
public static class ZoneGuests
{
    private static Task<List<(string Name, VehicleAnalysis A)>> _all;

    public static void Start()
    {
        _all ??= Task.Run(() => ExampleDesigns.All
            .Where(b => !b.Name.StartsWith("Colossus"))
            .Select(b => (b.Name.Split(" (")[0], VehicleAnalysis.Analyze(b))).ToList());
    }

    /// <summary>Adds the examples a zone takes to a panel, best first: green fits, amber fits lighter, red doesn't (and why).</summary>
    public static void AddFits(VBoxContainer into, ZoneInfo info, Action whenReady, int max = 8)
    {
        Start();
        if (!_all.IsCompleted)
        {
            into.AddChild(Ui.Small("Checking the example designs..."));
            _all.ContinueWith(_ => whenReady());
            return;
        }

        var rows = _all.Result.Where(g => Zones.Accepts(info.Kind, g.A.Mode))
            .Select(g => (g.Name, Fit: Zones.Fit(g.A, info)))
            .OrderByDescending(r => r.Fit.Fits).ThenByDescending(r => r.Fit.Capacity).Take(max).ToList();
        if (rows.Count == 0) return;
        into.AddChild(Ui.Section("What fits"));
        foreach ((string name, ZoneFit fit) in rows)
        {
            HBoxContainer row = Ui.Row(8);
            Label n = Ui.Value(name, fit.Fits ? (fit.LightenKg > 1f ? Ui.Warn : Ui.Good) : Ui.Bad);
            n.CustomMinimumSize = new Vector2(96, 0);
            row.AddChild(n);
            Label why = Ui.Wrapped(fit.Fits && fit.LightenKg > 1f ? fit.Summary + " " + fit.Reasons.Last() : fit.Summary, 13);
            why.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(why);
            into.AddChild(row);
        }
    }
}
