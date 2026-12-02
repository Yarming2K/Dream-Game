using System.Collections.Generic;
using static DreamGame.Game.VehicleBody;
using System.Linq;
using DreamGame.Core;
using Godot;

namespace DreamGame.Game;

/// <summary>
/// The glide check (--bench=glide): forty AI tanks of your side lap a racetrack along the airstrip, which passes about
/// 100 m from the camera at one end and runs out to 300 m at the other, so with the reduced tier on (--reduced-tier)
/// they keep going from full physics to gliding and back. Three big blasts go off beside gliding tanks. The summary
/// says what the gliding tanks did (see <see cref="NoteReduced"/>); run without the switch, the same scene measures
/// the speed of forty tanks always on the move, for comparing.
/// </summary>
public partial class TestRange
{
    private readonly Queue<(Vector3 pos, float yaw, bool south)> _glideQueue = new();
    private readonly List<(VehicleBody v, int leg)> _glide = new();
    private readonly HashSet<int> _glideBlastAt = new() { 14, 22, 30 };
    private readonly List<string> _glideBlasts = new();
    private float _glideCheckT;
    private int _glideMostOverlapping;
    private string _glideOverlapSeen;
    private readonly List<float> _glideSpeedReduced = new(), _glideSpeedFull = new(), _glideCruiseReduced = new(), _glideCruiseFull = new();
    private readonly Dictionary<string, int> _glideStill = new();

    /// <summary>The glide scene's own lines (with or without the reduced tier): how fast the tanks went.</summary>
    private void NoteGlide()
    {
        string Avg(List<float> l) => l.Count == 0 ? "–" : $"{l.Average():0} km/h (stopped {100f * l.Count(k => k < 1f) / l.Count:0}% of the time)";
        _benchNotes.Add($"Glide scene: the tanks' speed, sampled each second: on full physics {Avg(_glideSpeedFull)}, gliding {Avg(_glideSpeedReduced)}.");
        string Cruise(List<float> l) => l.Count == 0 ? "–" : $"{l.Average():0} km/h (top {l.Max():0}, {l.Count} samples)";
        _benchNotes.Add($"  On the straights (throttle 0.8, hardly steering): on full physics {Cruise(_glideCruiseFull)}, gliding {Cruise(_glideCruiseReduced)}.");
        if (_glideStill.Count > 0)
            _benchNotes.Add("  Gliding tanks standing still, why and where (seconds): " +
                            string.Join("; ", _glideStill.OrderByDescending(k => k.Value).Take(10).Select(k => $"{k.Key}: {k.Value}")));
    }

    private const float GlideLaneS = -12f, GlideLaneN = 7f, GlideEnd = 180f;

    /// <summary>The racetrack's corners, in order: down the west lane, across, up the east lane, across.</summary>
    private Vector3 GlideGoal(int leg) => (leg % 4) switch
    {
        0 => new Vector3(Terrain.StripX + GlideLaneS, 0, -GlideEnd),
        1 => new Vector3(Terrain.StripX + GlideLaneN, 0, -GlideEnd + 35f),
        2 => new Vector3(Terrain.StripX + GlideLaneN, 0, GlideEnd),
        _ => new Vector3(Terrain.StripX + GlideLaneS, 0, GlideEnd - 35f),
    };

    private void SetupGlide()
    {
        int n = Bench.Units > 0 ? Bench.Units : 40, perLane = (n + 1) / 2;
        float gap = 2f * GlideEnd / perLane;
        for (int i = 0; i < n; i++)
        {
            bool south = i % 2 == 0;
            float z = (south ? GlideEnd - 10f : -GlideEnd + 10f) + (south ? -1f : 1f) * (i / 2) * gap;
            _glideQueue.Enqueue((new Vector3(Terrain.StripX + (south ? GlideLaneS : GlideLaneN), 0, z), south ? 0f : 180f, south));
        }
    }

    private void GlideTick(float dt)
    {
        for (int k = 0; k < 3 && _glideQueue.Count > 0; k++)
        {
            System.Threading.Tasks.Task<VehicleAnalysis> ready = DrillAnalysis("Warden", 0);
            if (!ready.IsCompleted) break;
            (Vector3 pos, float yaw, bool south) = _glideQueue.Dequeue();
            VehicleBody v = SpawnUnit(DrillDesign("Warden", 0), 0, pos, yaw, ready.Result);
            int leg = south ? 0 : 2;
            v.AiDriving = true;
            v.MoveGoal = GlideGoal(leg);
            v.GoalRadius = 15f;
            v.StopToShoot = 0;
            _glide.Add((v, leg));
            _drill.Add(v);
        }

        // Round the track: on to the next corner on reaching one.
        for (int i = 0; i < _glide.Count; i++)
        {
            (VehicleBody v, int leg) = _glide[i];
            if (!IsInstanceValid(v)) continue;
            // (Measured here, not the driver's AtGoal: that's set each physics step, and frames can come between.)
            Vector3 to = v.MoveGoal - v.GlobalPosition;
            to.Y = 0;
            if (to.Length() > v.GoalRadius) continue;
            _glide[i] = (v, leg + 1);
            v.MoveGoal = GlideGoal(leg + 1);
        }

        // Once a second: gliding tanks overlapping each other (they should stop short instead).
        _glideCheckT += dt;
        if (_glideCheckT >= 1f)
        {
            _glideCheckT = 0;
            var gliding = _glide.Where(g => IsInstanceValid(g.v) && g.v.Reduced).Select(g => g.v).ToList();
            int overlapping = 0;
            for (int a = 0; a < gliding.Count; a++)
            for (int b = a + 1; b < gliding.Count; b++)
            {
                float d = gliding[a].GlobalPosition.DistanceTo(gliding[b].GlobalPosition), limit = 0.45f * (gliding[a].Radius + gliding[b].Radius);
                if (d >= limit) continue;
                overlapping++;
                _glideOverlapSeen = $"{d:0.0} m apart (closer than {limit:0.0}) at {gliding[a].GlobalPosition.Z:0}, {gliding[b].GlobalPosition.Z:0} m along the strip, " +
                                    $"going {gliding[a].Velocity.Length() * 3.6f:0} and {gliding[b].Velocity.Length() * 3.6f:0} km/h";
            }
            _glideMostOverlapping = Mathf.Max(_glideMostOverlapping, overlapping);
            // How fast the tanks go, gliding and on full physics (after the first seconds, once they're all moving).
            if (_benchT > 8f)
                foreach ((VehicleBody v, _) in _glide)
                    if (IsInstanceValid(v) && v.CanDrive && !_glideBlasted.Contains(v))
                    {
                        float kmh = v.Velocity.Length() * 3.6f;
                        if (v.Reduced) _glideSpeedReduced.Add(kmh);
                        else _glideSpeedFull.Add(kmh);
                        // Cruising: full throttle the AI gives on the straights, hardly steering.
                        if (v.Throttle > 0.79f && Mathf.Abs(v.Steer) < 0.15f && kmh > 1f) (v.Reduced ? _glideCruiseReduced : _glideCruiseFull).Add(kmh);
                        if (v.WhyStill() is string why)
                        {
                            string key = $"{why}, {(v.GlobalPosition.X < Terrain.StripX ? "west" : "east")} lane at {Mathf.Round(v.GlobalPosition.Z / 40f) * 40f:0} m";
                            _glideStill[key] = _glideStill.GetValueOrDefault(key) + 1;
                        }
                    }
        }

        // Big blasts beside gliding tanks (each a fresh one, whole): one that shoves it hard (over 1.5 m/s) should put it
        // back on full physics; a smaller one leaves it gliding. Either way it should lose blocks. Looked at again a
        // second later, once the physics has moved it.
        int second = (int)_benchT;
        if (_glideBlastAt.Remove(second) && Combat.Instance != null)
        {
            VehicleBody t = _glide.Select(g => g.v).Where(v => IsInstanceValid(v) && v.Reduced && !_glideBlasted.Contains(v) && v.Model.Blocks.Count >= _glideFull)
                .OrderByDescending(v => v.GlobalPosition.DistanceTo(WorldQuery.Viewer)).FirstOrDefault();
            if (t == null) _glideBlasts.Add($"  Blast at {second} s: no whole tank was gliding then.");
            else
            {
                _glideBlasted.Add(t);
                int blocks = t.Model.Blocks.Count;
                t.LastShoveDv = 0;
                Vector3 side = t.GlobalBasis.X.Normalized();
                // (Big enough to shove a tank, not to wreck it: the first check used 12000 and destroyed each outright.)
                Combat.Instance.Explode(t.GlobalPosition + side * 5f + Vector3.Up, 5f, 5000f, false, "Glide check blast");
                _glideAfter.Add((t, second, blocks, t.GlobalPosition.DistanceTo(WorldQuery.Viewer), t.LastShoveDv, 1f));
            }
        }

        for (int i = _glideAfter.Count - 1; i >= 0; i--)
        {
            (VehicleBody t, int at, int blocks, float dist, float shove, float wait) = _glideAfter[i];
            wait -= dt;
            if (wait > 0)
            {
                _glideAfter[i] = (t, at, blocks, dist, shove, wait);
                continue;
            }

            _glideAfter.RemoveAt(i);
            if (!IsInstanceValid(t))
            {
                _glideBlasts.Add($"  Blast at {at} s: the tank was destroyed outright.");
                continue;
            }

            bool hard = shove >= 1.5f, ok = hard ? !t.Reduced : t.Reduced;
            int lost = blocks - t.Model.Blocks.Count;
            _glideBlasts.Add($"  Blast at {at} s beside a gliding tank {dist:0} m away: shoved {shove:0.0} m/s, a second later " +
                             $"{(t.Reduced ? "still gliding" : "on full physics")} {(ok ? "OK" : "(CHECK)")} at {t.Velocity.Length() * 3.6f:0} km/h, " +
                             $"lost {lost} of {blocks} blocks {(lost > 0 ? "OK" : "(CHECK: no damage)")}");
            // The wreck is cleared off the track, so it doesn't hold up the laps that follow (a test's leftover, not a battle's).
            t.Vanish();
        }
    }

    private readonly HashSet<VehicleBody> _glideBlasted = new();
    private readonly List<(VehicleBody t, int at, int blocks, float dist, float shove, float wait)> _glideAfter = new();

    /// <summary>A Warden's blocks when whole (a blast picks a whole tank).</summary>
    private int _glideFull => (int)(DrillDesign("Warden", 0).Blocks.Count * 0.95f);

    /// <summary>What the gliding tanks did, for the summary of any run with the reduced tier on.</summary>
    private void NoteReduced()
    {
        _benchNotes.Add($"Distant tanks gliding (reduced tier, beyond {VehicleBody.ReduceBeyondM:0} m, back within {VehicleBody.RestoreWithinM:0} m):");
        _benchNotes.Add($"  {ReducedLog.Entered} times a tank went gliding; back to full physics: {ReducedLog.BackNear} as the camera came near, {ReducedLog.BackShove} shoved by a blast, " +
                        $"{ReducedLog.BackGround} at water or steep ground, {ReducedLog.BackHeld} held up five seconds by something that wouldn't move off, {ReducedLog.BackOther} for other reasons (someone took the wheel, F12 switched off).");
        _benchNotes.Add($"  Glided {ReducedLog.Metres / 1000.0:0.0} km in all. Ride heights {(ReducedLog.Entered > 0 ? $"{ReducedLog.RideMin:0.00} to {ReducedLog.RideMax:0.00} m" : "–")}" +
                        $"{(ReducedLog.Entered > 0 && (ReducedLog.RideMin < 0.2f || ReducedLog.RideMax > 5f) ? " (CHECK: odd)" : "")}. Longest held up by something in the way: {ReducedLog.LongestStuck:0.0} s" +
                        $"{(ReducedLog.LongestStuck > 10f ? " (CHECK: stuck?)" : "")}.");
        if (ReducedLog.BackNear > 0)
            _benchNotes.Add($"  In the second after going back to full physics near the camera: up or down at most {ReducedLog.SettleUpDown:0.00} m/s, rocking at most " +
                            $"{ReducedLog.SettleRock:0.00} rad/s, height off the ground within {ReducedLog.SettleHeight:0.00} m of where it glided " +
                            $"{(ReducedLog.SettleUpDown < 1f && ReducedLog.SettleRock < 0.5f && ReducedLog.SettleHeight < 0.3f ? "OK" : "(CHECK: a visible bounce or drop)")}.");
        if (Bench.Scene == "glide")
        {
            _benchNotes.Add($"  Gliding tanks overlapping each other (checked each second): at most {_glideMostOverlapping} pairs at once {(_glideMostOverlapping == 0 ? "OK" : $"(CHECK: last seen {_glideOverlapSeen})")}.");
            _benchNotes.AddRange(_glideBlasts);
        }
    }
}
