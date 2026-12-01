# Test run on the owner's PC (instructions for Claude)

You're Claude Code running on the owner's Windows PC, in the Dream Game project folder (the folder this file's
`docs` folder is in). The owner directs the game and playtests it; they don't write code. Another Claude, working
in the cloud, wrote the latest changes and can't run the game itself. Your job: **run the game's checks here, look
at what comes out, and write a report** the owner will paste back to the cloud Claude. The owner may be away while
you work, so keep going on your own and don't wait for answers.

Read `CLAUDE.md` first (it explains how the project is laid out). The game is Godot 4.7.2 (.NET build), C#, .NET 8.

## Ground rules

- **Report, don't fix.** Don't change the game's code to make a check pass. The point is to find out what really
  happens. The one exception: if the build or a benchmark run can't start at all because of something small in the
  test tooling (`tools/pc_check.ps1`, `src/Game/Bench.cs`, `src/Game/TestRangeBench.cs`), make the smallest fix that
  gets it running and say exactly what you changed in the report.
- Don't commit, push, or delete anything outside the `check` folder the script makes.
- If something hangs for more than a few minutes, stop it, note it, and carry on with the next step.

## What changed (so you know what you're checking)

1. **Moving parts** now work in the game: hinges, pistons, lift rails and turntables move whatever is built on
   them. Each moving piece has its own physics body (an `AnimatableBody3D` under the section's node, made in
   `src/Game/GridView.cs`) that has to follow the vehicle as it drives. The runtime is `src/Game/VehicleMovers.cs`.
   The example **Mule** (a crane truck) has a tailgate on a hinge, a crane on a turntable with a boom on a hinge,
   and a searchlight on a piston mast.
2. The range's F-keys moved: **time of day F9, weather F10, battle drill F11** (F6 to F8 are Godot's own run, pause
   and stop keys, and Godot caught F8 and stopped the game).
3. A new scripted benchmark scene, **movers**, plays the Mule's moving parts by itself and checks them
   (see the comment on `BenchDrive` in `src/Game/TestRangeBench.cs`).

## Steps

### 1. Tools

- `dotnet --version` should say 8 or newer. (The tests now run on a newer .NET when .NET 8 itself isn't installed;
  the first run needed `DOTNET_ROLL_FORWARD=Major` for that, which shouldn't be needed any more.)
- Find Godot's **console** exe (its name looks like `Godot_v4.7.2-stable_mono_win64_console.exe`). The check script
  looks for it next to this project's folder; if it isn't there, search the usual places (Downloads, Desktop,
  `C:\Program Files`, other drives' top folders) and pass its full path with `-Godot`.

### 2. Rules tests and build

From the project folder:

```
dotnet test tests/DreamGame.Core.Tests
dotnet build DreamGame.csproj
```

All tests should pass (486 at the time of writing) and the build should have no errors or warnings. Note the counts
and any failures.

### 3. The quick check

```
powershell -ExecutionPolicy Bypass -File tools\pc_check.ps1 -Quick
```

(add `-Godot "<path>"` if it can't find Godot). Game windows open and close by themselves; leave them alone.
It writes `check\report.md`, logs in `check\logs`, and screenshots in `check\shots\<run>`. It takes a few minutes.

Open `check\report.md`. Look at the **movers** run first. Its summary ends with lines from `movers.txt`, each ending
in **OK** or **CHECK**:

- Each moving part at the end of its travel: Hinge 1 (the tailgate) 90°, Turntable 1 at 120° (it turned 240°
  right), Hinge 2 (the boom) 90°, Piston 1 (the mast) 1 m.
- **Moving sections vs where they're drawn**: the most important line. It measures how far each moving piece's
  physics body is from where the piece is drawn while the truck drives. A fraction of a metre is fine; metres
  means the moving parts are being left behind (the bug the cloud Claude is most worried about).
- Top speed in the drive (the truck actually drove).
- Truck height change when the tailgate went down (the truck shouldn't rest on its own tailgate).

Then **look at the movers screenshots yourself** (`check\shots\movers`) and say what you see in each. The Mule starts
at the end of the airstrip, pointing down the runway (the first run started on the firing line and drove into the
armor test plates):

| Shot | Should show |
|---|---|
| shot_007s | The tailgate (a 3×2 plate standing behind the truck, on a hinge sitting on a stub) has swung back and lies level behind it, at about the height of the truck's bed |
| shot_010s | The crane turning: the boom (a thin beam lying flat over the truck) part way round |
| shot_012s | The boom has swung round to a new heading, still lying flat |
| shot_014s | The boom standing up |
| shot_017s | The searchlight raised about a metre on its mast, behind the cab |
| shot_024s, _030s, _034s | Driving down the runway, weaving gently, boom up, tailgate closed: **is everything still attached to the truck?** The speed shouldn't drop to 0 |
| shot_042s, _047s | Stopped, tailgate lowered again |

Look closely where the tailgate's hinge meets the stub under it: the first run saw a strip of ground between them
(the hinge was fixed by its side then); it should sit flat on the stub now.

Also look for anything odd: a part floating away from the truck, a gap or overlap where a moving piece meets its
hinge or turntable, pieces drawn in the wrong place, the truck tipped over or stuck.

The **look-mule** run (in the full check) circles the Mule at rest: check nothing is floating or misplaced.

### 4. The full check

If the quick check ran (even with CHECKs), run everything (about 25 minutes: the battle drills run slower than real
time, and the script now waits for them):

```
powershell -ExecutionPolicy Bypass -File tools\pc_check.ps1
```

It overwrites `check\` with all the runs: looks at three machines, idle, jet, village, time and weather, the
battleship deck, the battle drills (about 100 and 200 vehicles), movers and look-mule. For each, note the FPS line
and any errors. FPS is now measured against the real clock (it used to be stuck at a floor of 20 when the game ran
slower than that), and a run that falls behind real time says how far in its summary. Look at a couple of the **drill** and **bigdrill** screenshots and describe the boxes drawn round
units (the contact markers): are they readable, or a clutter of overlapping labels?

### 5. Errors

In `check\report.md` and `check\logs\*.txt`, list every distinct error line with its count. Pay most attention to
anything mentioning moving parts, `Mover`, `AnimatableBody`, collision exceptions, `GridView`, `VehicleMovers`,
`TestRangeBench`, `Bench`, or C# exceptions with a stack trace (copy the whole trace).

### 6. Write the report

Write `check\RESULTS_FOR_CLOUD_CLAUDE.md` with:

1. Where you ran it: Godot exe path, PC (graphics card and processor are in each run's summary), date.
2. Rules tests and build: counts, failures (names and messages).
3. Movers: the `movers.txt` lines verbatim, then what you saw in each screenshot.
4. Every run: one line each with its FPS summary, plus HUNG or "no summary" if it didn't finish.
5. Contact markers in the drills: what they look like.
6. Errors: distinct lines with counts, full stack traces for exceptions.
7. Anything you changed to get the runs going (should be nothing, or very little).
8. Your own short verdict: what looks broken, what looks fine, what you couldn't tell.

Then tell the owner it's done, where the report is, and suggest they paste it into the cloud Claude's chat with the
movers screenshots (and a drill screenshot) attached.

## Checks only the owner can do (list these at the end of your report as still to do)

These need someone at the keyboard, so leave them for the owner:

- On the range, get in the Mule: the message feed lists its parts and keys. 4 drops the tailgate (4 again raises
  it), 5 raises the searchlight, 6 stands the boom up, hold [ or ] to turn the crane. Drive off with the boom up:
  the crane must come along.
- Get out (E) and walk up onto the lowered tailgate; get back in and drive with it down.
- Swing the camera round behind the raised boom: it shouldn't bump in close.
- Run from the Godot editor and press **F11** (battle drill), F9 (time of day), F10 (weather): the game must not stop.
- In the builder, open CONTROLS on the Mule: four parts under Moving parts; switch the tailgate to hold, then two
  keys, and test drive each.
- Build a plate on a turntable, then make it also touch the hull: the builder should say the turntable can't move.
