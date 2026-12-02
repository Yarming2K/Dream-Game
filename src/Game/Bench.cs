using System;
using System.Linq;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// Settings for a scripted benchmark run, read from the command line after <c>--</c>:
/// <code>godot --path . --maximized -- --bench=deck --seconds=45 --out=C:\somewhere --fullres</code>
/// The game skips the builder, sets up the scene on the test range, plays it by itself, writes what each second
/// cost to a CSV with a summary and screenshots, and quits. Scenes:
/// <list type="bullet">
/// <item>idle: the Warden at the depot, nothing happening (the baseline).</item>
/// <item>deck: the Colossus at the anchorage with the camera circling it; live fire from 5 s.</item>
/// <item>jet: the Falcon takes off, climbs to about 400 m and circles over the sea.</item>
/// <item>drill / bigdrill: the battle drill (about 100 / 200 vehicles), watched from the depot.</item>
/// <item>look: the camera circles one machine close up (--design=Warden by default) and takes screenshots all
/// round, for checking how things look.</item>
/// <item>village: the Warden at the village crossroads, the camera circling wide to take in the houses.</item>
/// <item>movers: the Mule works each moving part in turn (see <c>TestRange.BenchDrive</c>), drives in circles with its crane raised and turned, then
/// lowers its tailgate standing still; movers.txt says whether each part got where it should, how far the moving
/// sections' bodies strayed from where they're drawn, and whether the lowered tailgate lifted the truck.</item>
/// <item>glide: forty AI tanks lap a racetrack along the airstrip, near the camera at one end and far at the other
/// (see TestRangeGlide): with --reduced-tier, the check of distant tanks gliding.</item>
/// </list>
/// </summary>
public static class Bench
{
    public static string Scene;
    public static float Seconds = 40f;
    public static string Out;
    public static bool FullRes;
    public static string DesignName;
    public static string Time, Weather;

    /// <summary>The comparison switches given (see Parse), for the summary; and a physics rate to try instead of 60.</summary>
    public static string Variant = "";
    public static int PhysicsHz;

    /// <summary>
    /// How many machines a battle drill brings (--units=N, 20 to 400), in the same mix at every size (about seven in ten
    /// tanks and trucks, one in ten boats, one in ten aircraft, a few helicopters, and a battleship each side from 150 up),
    /// for seeing how the cost grows with the size of the battle. 0: the drill's usual sizes.
    /// </summary>
    public static int Units;

    /// <summary>Open the F3 readout from the start (--f3), so it's in the screenshots (and with --reduced-tier, the gliding tanks' diamonds).</summary>
    public static bool ShowPerf;

    public static bool Active => Scene != null;

    public static readonly string[] Scenes = { "idle", "deck", "jet", "drill", "bigdrill", "look", "village", "movers", "glide" };

    public static void Parse(string[] args)
    {
        foreach (string a in args)
        {
            string[] kv = a.TrimStart('-').Split('=', 2);
            string key = kv[0].ToLowerInvariant(), value = kv.Length > 1 ? kv[1] : "";
            switch (key)
            {
                case "bench":
                    Scene = Scenes.Contains(value.ToLowerInvariant()) ? value.ToLowerInvariant() : "idle";
                    break;
                case "seconds" when float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s):
                    Seconds = Math.Clamp(s, 5f, 600f);
                    break;
                case "out":
                    Out = value;
                    break;
                case "fullres":
                    FullRes = true;
                    break;
                case "f3":
                    ShowPerf = true;
                    break;
                case "design":
                    DesignName = value;
                    break;
                case "units" when int.TryParse(value, out int u) && u is >= 20 and <= 400:
                    Units = u;
                    Variant += $" units={u}";
                    break;
                case "time":
                    Time = value;
                    break;
                case "weather":
                    Weather = value;
                    break;
                // Switches for comparing speed-ups (each puts back the old way, or tries a new one):
                case "ai-every-step":
                    VehicleBody.AiEveryStep = true;
                    Variant += " ai-every-step";
                    break;
                case "colliders-now":
                    GridView.CollidersNow = true;
                    Variant += " colliders-now";
                    break;
                case "visuals-every-step":
                    GridView.VisualsPerFrame = false;
                    Variant += " visuals-every-step";
                    break;
                case "old-targeting":
                    TargetBook.Off = true;
                    Variant += " old-targeting";
                    break;
                case "rebuild-now":
                    GridView.RebuildNow = true;
                    Variant += " rebuild-now";
                    break;
                case "old-parking":
                    VehicleBody.OldParking = true;
                    Variant += " old-parking";
                    break;
                case "reduced-tier":
                    VehicleBody.ReducedTier = true;
                    Variant += " reduced-tier";
                    break;
                case "physics-hz" when int.TryParse(value, out int hz) && hz is >= 20 and <= 120:
                    PhysicsHz = hz;
                    Variant += $" physics-hz={hz}";
                    break;
            }
        }
    }

    /// <summary>The design the scene starts in.</summary>
    public static Blueprint Design()
    {
        string name = DesignName ?? Scene switch { "deck" => "Colossus", "jet" => "Falcon", "movers" => "Mule", _ => "Warden" };
        return ExampleDesigns.All.First(b => b.Name.StartsWith(name, StringComparison.Ordinal));
    }

    /// <summary>Where results go: the folder given, or a "bench" folder in the game's user data.</summary>
    public static string Folder()
    {
        string dir = string.IsNullOrEmpty(Out) ? ProjectSettings.GlobalizePath("user://bench") : Out;
        string variant = Variant.Trim().Replace(' ', '+').Replace('=', '-');
        dir = System.IO.Path.Combine(dir, $"{Scene}{(DesignName != null ? "-" + DesignName : "")}{(variant != "" ? "-" + variant : "")}-{DateTime.Now:yyyyMMdd-HHmmss}");
        System.IO.Directory.CreateDirectory(dir);
        return dir;
    }
}
