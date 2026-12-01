# Speed run on the owner's PC (instructions for Claude)

You're Claude on the owner's Windows PC, in the Dream Game project folder. The owner made **speed** the top
priority: big battles run at about 12 FPS (100 machines) and 4 to 5 FPS (200) on this PC, and the goal is a steady
60. The cloud Claude doing the work can't run the game, so your job is to **measure and report**, exactly as
`docs/LOCAL_TEST_RUN.md` describes for the general check (read its ground rules: report, don't fix; don't commit;
the Godot console exe path and the .NET notes there apply here too).

The game now has a **frame clock**: every benchmark summary says how many physics steps an average frame ran, the
physics engine's time, the game's physics code, the game's per-frame code, drawing (processor and graphics card)
and garbage collection, then the time in each of the game's own systems.

## 1. The speed check

From the project folder:

```
powershell -ExecutionPolicy Bypass -File tools\pc_check.ps1 -Perf
```

(add `-Godot "<path>"` as before). It runs idle, the battleship deck and both battle drills, about 15 minutes; the
drills run slower than real time, and the script waits for them.

## 2. A trace of the big drill (try it; skip it if it won't work)

This shows which functions in the game's C# code take the time. In a terminal or a `.bat` file, from the project
folder:

```
dotnet tool install --global dotnet-trace
start "" "<path to the Godot console exe>" --path . --maximized -- --bench=bigdrill --seconds=120 --out=check\trace
```

Wait about **60 seconds** (the armies deploy; the game is slow), then:

```
dotnet-trace ps
dotnet-trace collect --name Godot_v4.7.2-stable_mono_win64 --duration 00:00:00:30 -o check\trace\bigdrill.nettrace
dotnet-trace report check\trace\bigdrill.nettrace topN -n 60
dotnet-trace report check\trace\bigdrill.nettrace topN -n 60 --inclusive
```

(`dotnet-trace ps` lists the .NET processes: use the Godot one's name, or `-p <its id>` instead of `--name`.) Save
both reports' output to `check\trace\top_exclusive.txt` and `check\trace\top_inclusive.txt`. If the drill finishes
before the trace does, start it again with a longer `--seconds`.

## 3. The report

Write `check\SPEED_RESULTS_FOR_CLOUD_CLAUDE.md` with, for each of the four runs, **the whole summary block from
`check\report.md` copied verbatim** (FPS, "Average frame", "Average per frame in the game's systems", the slowest
second, the game's clock against real time, the averages line, errors), then the first 15 HITCH lines from each
drill's log, then the two trace reports verbatim (or why the trace didn't work). Add a line on how the battleships
looked in the big drill's screenshots (they now build their detailed look over a few seconds after appearing, so a
battleship close to the camera may look plain for a moment). No interpretation needed beyond that; the cloud Claude
will read the numbers.

Tell the owner it's done and that they should paste the file into the cloud Claude's chat.
