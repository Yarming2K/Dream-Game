using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DreamGame.Core;

public sealed class BlueprintBlock
{
    [JsonPropertyName("id")] public string Id { get; set; }
    [JsonPropertyName("x")] public int X { get; set; }
    [JsonPropertyName("y")] public int Y { get; set; }
    [JsonPropertyName("z")] public int Z { get; set; }

    /// <summary>Orientation index, 0-23. See <see cref="Orientations"/>.</summary>
    [JsonPropertyName("o")] public int O { get; set; }

    /// <summary>The shape that made this block (see <see cref="BlueprintShape"/>), or 0 for a block placed on its own.</summary>
    [JsonPropertyName("s")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Shape { get; set; }

    [JsonIgnore] public Int3 Cell => new(X, Y, Z);

    public BlueprintBlock() { }

    public BlueprintBlock(string id, Int3 cell, int orientation = 0)
    {
        Id = id;
        X = cell.X;
        Y = cell.Y;
        Z = cell.Z;
        O = orientation;
    }
}

/// <summary>A saved design. Stored as JSON so it can be shared as a file.</summary>
public sealed class Blueprint
{
    public const int CurrentFormat = 1;

    /// <summary>Size of one grid cell in meters.</summary>
    public const float CellSize = 0.5f;

    [JsonPropertyName("format")] public int Format { get; set; } = CurrentFormat;
    [JsonPropertyName("name")] public string Name { get; set; } = "Untitled";
    [JsonPropertyName("blocks")] public List<BlueprintBlock> Blocks { get; set; } = new();

    /// <summary>The paint job's id (see <see cref="Liveries"/>), or null for the default (factory colors; naval grey on ships).</summary>
    [JsonPropertyName("paint")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Paint { get; set; }

    /// <summary>How the instruments are drawn while it's driven (see <see cref="Overlays"/>), or null to go with the cockpit.</summary>
    [JsonPropertyName("overlay")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Overlay { get; set; }

    /// <summary>Its shapes, still editable (see <see cref="Shaping"/>); their blocks are in <see cref="Blocks"/> too, carrying their ids.</summary>
    [JsonPropertyName("shapes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BlueprintShape> Shapes { get; set; }

    /// <summary>Areas other vehicles use: runways, parking, hangars, lifts, helipads, vehicle parks (see <see cref="Zones"/>).</summary>
    [JsonPropertyName("zones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BlueprintZone> Zones { get; set; }

    /// <summary>The player's name for what it's for ("Escort"), in place of the role worked out from its parts; null keeps that one (see <see cref="Classes"/>).</summary>
    [JsonPropertyName("role")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Role { get; set; }

    /// <summary>
    /// The keys this design puts its controls on, where they differ from the game's (action name to key names; see
    /// <see cref="DreamGame.Core.Controls"/>). Null: all the game's.
    /// </summary>
    [JsonPropertyName("controls")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, List<string>> Controls { get; set; }

    /// <summary>Keys every vehicle shares (the map's M, say) that this design uses for one of its own controls instead.</summary>
    [JsonPropertyName("takes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string> TakenKeys { get; set; }

    /// <summary>How each of its moving parts' keys work, where it isn't the first choice (control id to "Hold" or "TwoKeys").</summary>
    [JsonPropertyName("modes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string> ControlModes { get; set; }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>
    /// Reads a blueprint. Unknown block types and out-of-range orientations are dropped and listed in
    /// <paramref name="problems"/>, so files from newer versions still load.
    /// </summary>
    public static Blueprint FromJson(string json, List<string> problems = null)
    {
        Blueprint bp;
        try
        {
            bp = JsonSerializer.Deserialize<Blueprint>(json, Options);
        }
        catch (JsonException e)
        {
            throw new FormatException("That file isn't a valid blueprint: " + e.Message, e);
        }

        if (bp == null) throw new FormatException("That file is empty.");
        bp.Blocks ??= new List<BlueprintBlock>();
        if (bp.Format > CurrentFormat)
            problems?.Add($"Made with a newer version (format {bp.Format}); some parts may be missing.");

        var seen = new HashSet<Int3>();
        var kept = new List<BlueprintBlock>(bp.Blocks.Count);
        var unknown = new HashSet<string>();
        int overlaps = 0;
        foreach (BlueprintBlock b in bp.Blocks)
        {
            if (b == null) continue;
            if (!BlockCatalog.TryGet(b.Id, out BlockDef def))
            {
                unknown.Add(b.Id ?? "(none)");
                continue;
            }

            if (!Orientations.IsValid(b.O)) b.O = 0;
            Int3[] cells = Footprint.CellArray(def, b.Cell, b.O);
            bool clash = false;
            foreach (Int3 c in cells) clash |= seen.Contains(c);
            if (clash)
            {
                overlaps++;
                continue;
            }

            foreach (Int3 c in cells) seen.Add(c);
            kept.Add(b);
        }

        if (overlaps > 0) problems?.Add($"{overlaps} overlapping block(s) were skipped.");

        // Shapes: drop any that make no sense, and treat blocks of a shape that isn't there as plain blocks.
        if (bp.Shapes != null)
        {
            bp.Shapes.RemoveAll(sh => sh == null || sh.Id <= 0 || !BlockCatalog.TryGet(sh.Block ?? "", out BlockDef pd) || !Carver.CanCarve(pd));
            if (bp.Shapes.Count == 0) bp.Shapes = null;
        }

        var shapeIds = new HashSet<int>(bp.Shapes?.Select(sh => sh.Id) ?? Enumerable.Empty<int>());
        foreach (BlueprintBlock b in kept)
            if (b.Shape != 0 && !shapeIds.Contains(b.Shape)) b.Shape = 0;

        // Zones: keep the ones that are a real box of a kind we know.
        if (bp.Zones != null)
        {
            bp.Zones.RemoveAll(z => z == null || !Enum.IsDefined(z.Kind) || z.X1 < z.X0 || z.Y1 < z.Y0 || z.Z1 < z.Z0);
            foreach (BlueprintZone z in bp.Zones) z.Dir = ((z.Dir % 4) + 4) % 4;
            if (bp.Zones.Count == 0) bp.Zones = null;
        }

        if (string.IsNullOrWhiteSpace(bp.Role)) bp.Role = null;

        // Controls: drop empty names; keep actions we don't know yet (a later version's parts), they do no harm.
        if (bp.Controls != null)
        {
            foreach (string action in bp.Controls.Keys.ToList())
            {
                List<string> keys = bp.Controls[action];
                if (string.IsNullOrWhiteSpace(action) || keys == null) bp.Controls.Remove(action);
                else bp.Controls[action] = keys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct().ToList();
            }

            if (bp.Controls.Count == 0) bp.Controls = null;
        }

        bp.TakenKeys = bp.TakenKeys?.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct().ToList();
        if (bp.TakenKeys is { Count: 0 }) bp.TakenKeys = null;
        if (bp.ControlModes != null)
        {
            foreach (string id in bp.ControlModes.Keys.ToList())
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(bp.ControlModes[id])) bp.ControlModes.Remove(id);
            if (bp.ControlModes.Count == 0) bp.ControlModes = null;
        }

        foreach (string id in unknown) problems?.Add($"Unknown block type '{id}' was skipped.");
        bp.Blocks = kept;
        bp.Format = CurrentFormat;
        return bp;
    }

    /// <summary>Every cell the design fills, each pointing at the block that fills it (big blocks appear under all their cells).</summary>
    public Dictionary<Int3, BlueprintBlock> ToCellMap()
    {
        var map = new Dictionary<Int3, BlueprintBlock>();
        foreach (BlueprintBlock b in Blocks)
        {
            if (!BlockCatalog.TryGet(b.Id, out BlockDef def))
            {
                map.TryAdd(b.Cell, b);
                continue;
            }

            foreach (Int3 c in Footprint.Cells(def, b.Cell, b.O)) map.TryAdd(c, b);
        }

        return map;
    }

    /// <summary>Builds a blueprint from blocks (a cell map's values are fine: big blocks are only kept once).</summary>
    public static Blueprint FromCellMap(string name, IEnumerable<BlueprintBlock> blocks)
    {
        var bp = new Blueprint { Name = name };
        var anchors = new HashSet<Int3>();
        foreach (BlueprintBlock b in blocks)
            if (anchors.Add(b.Cell)) bp.Blocks.Add(new BlueprintBlock(b.Id, b.Cell, b.O) { Shape = b.Shape });
        // Stable order keeps saved files tidy and diffs small.
        bp.Blocks.Sort((a, c) =>
        {
            int r = a.Y.CompareTo(c.Y);
            if (r != 0) return r;
            r = a.Z.CompareTo(c.Z);
            return r != 0 ? r : a.X.CompareTo(c.X);
        });
        return bp;
    }

    public Blueprint Clone()
    {
        Blueprint c = FromCellMap(Name, Blocks);
        c.Paint = Paint;
        c.Overlay = Overlay;
        c.Shapes = Shapes?.Select(sh => sh.Clone()).ToList();
        c.Zones = Zones?.Select(z => z.Clone()).ToList();
        c.Role = Role;
        c.Controls = Controls?.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
        c.TakenKeys = TakenKeys?.ToList();
        c.ControlModes = ControlModes?.ToDictionary(kv => kv.Key, kv => kv.Value);
        return c;
    }
}
