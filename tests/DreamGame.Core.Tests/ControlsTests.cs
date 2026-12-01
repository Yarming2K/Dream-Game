using System.Collections.Generic;
using System.Linq;
using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// The CONTROLS screen's rules: which controls a design has (by how it moves and what it carries), the keys they're
/// on (the game's, or the design's own, saved in its blueprint), and the clashes the screen warns about.
/// </summary>
public class ControlsTests
{
    private static Blueprint Example(string name) => ExampleDesigns.All.Concat(ExampleDesigns.Buildings).First(b => b.Name.StartsWith(name));

    private static (Blueprint Bp, List<ControlDef> Controls) Of(string name)
    {
        Blueprint bp = Example(name).Clone();
        return (bp, Controls.For(VehicleAnalysis.Analyze(bp)));
    }

    private static HashSet<string> Ids(List<ControlDef> list) => list.Select(c => c.Id).ToHashSet();

    [Fact]
    public void Every_example_design_starts_with_no_clashes()
    {
        foreach (Blueprint b in ExampleDesigns.All.Concat(ExampleDesigns.Buildings))
        {
            List<ControlDef> list = Controls.For(VehicleAnalysis.Analyze(b));
            List<KeyUse> clashes = Controls.Clashes(b, list);
            Assert.True(clashes.Count == 0, $"{b.Name}: {string.Join(", ", clashes.Select(c => c.Key + " (" + string.Join("+", c.Controls.Select(x => x.Control.Name)) + ")"))}");
        }
    }

    [Fact]
    public void Each_kind_of_vehicle_gets_its_own_driving_controls()
    {
        var tank = Ids(Of("Warden").Controls);
        Assert.Contains("drive", tank);
        Assert.Contains("steer", tank);
        Assert.Contains("brake", tank);
        Assert.Contains("fire", tank);
        Assert.DoesNotContain("telegraph", tank);

        var ship = Ids(Of("Trident").Controls);
        Assert.Contains("telegraph", ship);
        Assert.Contains("rudder", ship);
        Assert.Contains("missile", ship);
        Assert.DoesNotContain("drive", ship);

        var sub = Ids(Of("Barracuda").Controls);
        Assert.Contains("depth", sub);
        Assert.Contains("torpedo", sub);

        var jet = Ids(Of("Shearwater").Controls);
        Assert.Contains("throttle", jet);
        Assert.Contains("flight_mode", jet);
        Assert.Contains("free_look", jet);
        Assert.Contains("emergency_power", jet);

        var heli = Ids(Of("Hornet").Controls);
        Assert.Contains("height", heli);
        Assert.DoesNotContain("free_look", heli);

        var bunker = Ids(Of("Pillbox").Controls);
        Assert.DoesNotContain("drive", bunker);
        Assert.DoesNotContain("gunner_mode", bunker);

        // Everything gets the camera.
        foreach (var set in new[] { tank, ship, sub, jet, heli, bunker }) Assert.Contains("camera", set);
    }

    [Fact]
    public void A_design_keeps_its_own_keys_through_saving_and_copying()
    {
        (Blueprint bp, _) = Of("Warden");
        Controls.SetKeys(bp, "lights", new[] { "J" });
        Controls.Take(bp, "M");
        Blueprint back = Blueprint.FromJson(bp.ToJson()).Clone();
        Assert.Equal(new[] { "J" }, Controls.KeysOf(back, "lights"));
        Assert.Contains("M", back.TakenKeys);
        Assert.Equal(new[] { "W", "Up" }, Controls.KeysOf(back, "move_forward"));
    }

    [Fact]
    public void Setting_the_games_keys_again_saves_nothing()
    {
        (Blueprint bp, _) = Of("Warden");
        Controls.SetKeys(bp, "lights", new[] { "J" });
        Controls.SetKeys(bp, "lights", new[] { "H" });
        Assert.Null(bp.Controls);
        Assert.DoesNotContain("controls", bp.ToJson());
    }

    [Fact]
    public void Two_controls_on_one_key_clash()
    {
        (Blueprint bp, List<ControlDef> list) = Of("Warden");
        Controls.SetKeys(bp, "gunner_mode", new[] { "W" });
        KeyUse w = Controls.Use(bp, list, "W");
        Assert.True(w.Clash);
        Assert.Equal(2, w.Controls.Count);
        Assert.Contains(Controls.Clashes(bp, list), u => u.Key == "W");
    }

    [Fact]
    public void A_key_every_vehicle_shares_clashes_until_the_design_takes_it()
    {
        (Blueprint bp, List<ControlDef> list) = Of("Warden");
        Controls.SetKeys(bp, "gunner_mode", new[] { "M" });
        Assert.True(Controls.Use(bp, list, "M").Clash);
        Assert.Equal("Tactical map", Controls.Use(bp, list, "M").GameWide);
        Controls.Take(bp, "M");
        Assert.False(Controls.Use(bp, list, "M").Clash);
        Assert.Empty(Controls.Clashes(bp, list));
    }

    [Fact]
    public void Free_look_and_descending_can_share_a_key_in_a_plane()
    {
        (Blueprint bp, List<ControlDef> list) = Of("Shearwater");
        KeyUse c = Controls.Use(bp, list, "C");
        Assert.Equal(2, c.Controls.Count);
        Assert.False(c.Clash);
    }

    [Fact]
    public void A_key_the_game_uses_for_parts_the_design_lacks_is_free_and_says_so()
    {
        (Blueprint bp, List<ControlDef> list) = Of("Warden");
        KeyUse f = Controls.Use(bp, list, "F");
        Assert.Empty(f.Controls);
        Assert.Equal("Torpedoes", f.ElsewhereFor);
        Assert.Contains("F", Controls.FreeKeys(bp, list));
        Assert.DoesNotContain("M", Controls.FreeKeys(bp, list));
    }

    [Fact]
    public void Keys_print_as_they_look_on_the_keyboard()
    {
        Assert.Equal("1", Controls.Label("Key1"));
        Assert.Equal("[", Controls.Label("Bracketleft"));
        Assert.Equal("LMB", Controls.Label("Mouse:Left"));
        Assert.Equal("W / ↑", Controls.LabelOf(null, "move_forward"));
    }
}
