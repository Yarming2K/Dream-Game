# Speed run on the owner's PC (instructions for Claude)

You're Claude on the owner's Windows PC, in the Dream Game project folder. The owner made **speed** the top
priority: big battles ran at about 11 FPS (100 machines) and under 5 FPS (200) on this PC, and the goal is a steady
60. The cloud Claude doing the work can't run the game, so your job is to **measure and report**. The ground rules,
the Godot console exe and the .NET notes in `docs/LOCAL_TEST_RUN.md` apply here too (report, don't fix; don't
commit; don't touch anything outside the project's `check` folder). **This is a different run from
`LOCAL_TEST_RUN.md`: don't do the general check, do this one.**

## 1. The speed check

From the project folder (or from a `.bat` file you start from Explorer, as before):

```
powershell -ExecutionPolicy Bypass -File tools\pc_check.ps1 -Perf
```

(add `-Godot "<path>"`). It runs idle, the battleship deck, both battle drills, and then shorter (40 s) comparison
runs:

| Run | Switch | What it shows |
|---|---|---|
| bigdrill-short | (none) | The big drill as it is now, at the same length as the comparisons |
| bigdrill-old-parking | `--old-parking` | Stopped AI tanks freezing only beyond 120 m of the camera and woken by any blast (the old way): what the new parking rules save |
| bigdrill-old-targeting | `--old-targeting` | Every crew looking round the world itself again (the old way): what the shared target book saves |
| bigdrill-30hz | `--physics-hz=30` | Being tried: 30 physics steps a second instead of 60 |
| drill-30hz | `--physics-hz=30` | The same with 100 machines |
| bigdrill-reduced | `--reduced-tier` | Being tried: AI tanks more than 150 m from the camera glide along the ground instead of being full physics bodies (the reduced tier). Its "Counts" line says how many were reduced, and its summary what they did |
| drill-reduced | `--reduced-tier` | The same with 100 machines |
| glide, glide-reduced | (none), `--reduced-tier` | Forty tanks always on the move along the airstrip, without and with the reduced tier. Copy both runs' "Glide scene" lines and glide-reduced's "Distant tanks gliding" lines whole: any CHECK in them matters |
| scale-50, scale-100, scale-150, scale-200 | `--units=N` | The same mix of machines at four sizes: how the cost grows with the battle. Put these four in a table (FPS, the average frame's parts, and the game's systems) |
| bigdrill-server-gc, drill-server-gc | (environment) | Being tried: .NET's server garbage collector, switched on for these two runs only through environment variables (the script does it). Compare them with bigdrill-short and scale-100: FPS, the slowest second, the HITCH count, and the "Memory" and "Deploying the drill" lines |
| movers | (none) | The moving-parts check: its `movers.txt` lines must all say OK |

Each run's "Average frame" line now also splits out what used to be "other": the frame code's queued work and HUD
drawing, upkeep (timers, freeing nodes), the renderer's whole frame, and the time between frames. Copy it whole.
The drill runs' summaries also have a "Deploying the drill" line (how the machines' arrival went, frame by frame) and
every run a "Memory" line (the .NET heap, the garbage collector's mode, how many collections and how long they paused
the game).

All of it takes about 55 to 75 minutes (the drills run slower than real time; the script waits). The trace (step 2)
is wanted again: the cloud Claude reads it alongside the numbers.

## 2. A trace of the big drill (try it; skip it if it won't work)

This shows which functions in the game's C# code take the time. In a terminal or a `.bat` file, from the project
folder:

```
dotnet tool install --global dotnet-trace
start "" "<path to the Godot console exe>" --path . --maximized -- --bench=bigdrill --seconds=120 --out=check\trace
```

Wait about **60 seconds**, then:

```
dotnet-trace ps
dotnet-trace collect --name Godot_v4.7.2-stable_mono_win64 --duration 00:00:00:30 -o check\trace\bigdrill.nettrace
dotnet-trace report check\trace\bigdrill.nettrace topN -n 60
dotnet-trace report check\trace\bigdrill.nettrace topN -n 60 --inclusive
```

(`dotnet-trace ps` lists .NET processes: use the Godot one's name, or `-p <its id>`.) Save both reports to
`check\trace\top_exclusive.txt` and `check\trace\top_inclusive.txt`.

## 3. The report

Write `check\SPEED_RESULTS_FOR_CLOUD_CLAUDE.md` with:

1. For **every** run, its whole summary block from `check\report.md`, verbatim: the FPS line, "Average frame",
   "Average per frame in the game's systems", "Counts (average)", the slowest second, the game's clock against real
   time, the averages line and any errors, and (where they appear) the "AI gunners' time by design", "Slowest single
   think by design", "Physics ray queries", "Buoyancy and holes followed block by block", "Deploying the drill" and
   "Memory" lines. A CHECK in any of them matters most.
2. The first 15 HITCH lines from the `bigdrill` log, and every `[spawn]` and `[build]` line from it (they say what a
   slow arrival spent its time on).
3. The two trace reports verbatim (or why the trace didn't work).
4. A line on whether the battleships in the big drill's screenshots look right, if any are in view.

No interpretation needed beyond a short table of FPS per run; the cloud Claude will read the numbers. Then tell the
owner it's done and to paste the file into the cloud Claude's chat.
