# Dream Game: a full check on a Windows PC, in one go.
#
#   powershell -ExecutionPolicy Bypass -File tools\pc_check.ps1 [-Godot <path to the console exe>] [-Quick | -Perf]
#
# Run from the repository folder. Builds the game, imports its assets, runs the benchmark scenes one after
# another (each in its own game window, each with a time limit), and writes everything to check\report.md:
# the summaries, the averages from each run's CSV, every error line the game printed, and where the screenshots
# are (copied into check\shots). -Quick runs just the look, idle and movers scenes.
param(
    [string]$Godot = "",
    [switch]$Quick,
    # Just the scenes that measure speed (idle, the battleship deck and both battle drills), for the optimization pass.
    [switch]$Perf
)

$ErrorActionPreference = "Continue"
$repo = (Get-Location).Path
if (-not (Test-Path "$repo\project.godot")) { Write-Error "Run this from the dream-game folder."; exit 1 }
if ($Godot -eq "") {
    $found = Get-ChildItem -Path (Split-Path $repo -Parent) -Recurse -Depth 2 -Filter "Godot_v4.7*_console.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $Godot = $found.FullName } else { Write-Error "Couldn't find the Godot console exe next to the repo; pass -Godot."; exit 1 }
}

$check = "$repo\check"
Remove-Item -Recurse -Force $check -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$check\runs", "$check\shots", "$check\logs" | Out-Null
$report = New-Object System.Collections.Generic.List[string]
$report.Add("# Dream Game check, $(Get-Date -Format 'yyyy-MM-dd HH:mm')")
$commit = & git rev-parse --short HEAD 2>$null
$report.Add("Commit $commit, Godot $Godot")

# Build and import.
$build = & dotnet build DreamGame.csproj 2>&1 | Out-String
$buildErrors = ($build -split "`n") | Where-Object { $_ -match " error | warning " } | Select-Object -Unique
$report.Add("`n## Build`n" + $(if ($buildErrors) { ($buildErrors -join "`n") } else { "OK, no errors or warnings." }))
$import = & $Godot --path . --headless --import 2>&1 | Out-String
$import | Set-Content "$check\logs\import.txt"
$importErrors = ($import -split "`n") | Where-Object { $_ -match "ERROR|SHADER|Exception|error" } | Select-Object -Unique
$report.Add("`n## Import`n" + $(if ($importErrors) { ($importErrors | Select-Object -First 40) -join "`n" } else { "OK." }))

$runs = @(
    @("look-warden", "look", 30, "--design=Warden"),
    @("look-colossus", "look", 30, "--design=Colossus"),
    @("look-falcon", "look", 30, "--design=Falcon"),
    @("idle", "idle", 40, ""),
    @("jet", "jet", 40, ""),
    @("village", "village", 40, ""),
    @("evening", "village", 30, "--time=evening"),
    @("night", "look", 30, "--design=Warden --time=night"),
    @("rain", "look", 30, "--design=Warden --weather=rain"),
    @("fog", "idle", 30, "--weather=fog"),
    @("deck", "deck", 50, ""),
    @("drill", "drill", 60, ""),
    @("bigdrill", "bigdrill", 60, ""),
    @("movers", "movers", 50, ""),
    @("look-mule", "look", 30, "--design=Mule")
)
if ($Quick) { $runs = $runs | Where-Object { $_[1] -in @("look", "idle", "movers") } }
if ($Perf) {
    $runs = $runs | Where-Object { $_[0] -in @("idle", "deck", "drill", "bigdrill") }
    # The big drill again with each comparison switch: each puts back an old way (to see what the change saved) or
    # tries a new one (to see what it would save). Shorter runs: the big drill runs at a fraction of real time.
    $runs += ,@("bigdrill-short", "bigdrill", 40, "")
    $runs += ,@("bigdrill-old-parking", "bigdrill", 40, "--old-parking")
    $runs += ,@("bigdrill-old-targeting", "bigdrill", 40, "--old-targeting")
    $runs += ,@("bigdrill-30hz", "bigdrill", 40, "--physics-hz=30")
    $runs += ,@("drill-30hz", "drill", 40, "--physics-hz=30")
    # Being tried: AI tanks far from the camera glide along the ground instead of being simulated (the reduced tier).
    $runs += ,@("bigdrill-reduced", "bigdrill", 40, "--reduced-tier")
    $runs += ,@("drill-reduced", "drill", 40, "--reduced-tier")
    # Forty tanks always on the move along the airstrip, near the camera and far: without and with the reduced tier
    # (the second run's summary also checks what the gliding tanks did).
    $runs += ,@("glide", "glide", 40, "")
    $runs += ,@("glide-reduced", "glide", 40, "--reduced-tier")
    # How the cost grows with the battle's size: the same mix at 50, 100, 150 and 200 machines.
    foreach ($n in 50, 100, 150, 200) { $runs += ,@("scale-$n", "drill", 40, "--units=$n") }
    # Being tried: .NET's garbage collector in its server mode (it collects on several threads at once). Godot starts
    # .NET with its own settings when run like this, so it's switched on for these runs alone, through the environment.
    $runs += ,@("bigdrill-server-gc", "bigdrill", 40, "", "DOTNET_gcServer=1 DOTNET_GCHeapCount=4 DOTNET_GCNoAffinitize=1")
    $runs += ,@("drill-server-gc", "drill", 40, "", "DOTNET_gcServer=1 DOTNET_GCHeapCount=4 DOTNET_GCNoAffinitize=1")
    # (The moving parts' bodies moved to hang from the vehicle's body: their check, too.)
    $runs += ,@("movers", "movers", 50, "")
}

$report.Add("`n## Runs")
foreach ($r in $runs) {
    $name, $scene, $secs, $extra, $envs = $r
    $out = "$check\runs\$name"
    New-Item -ItemType Directory -Force $out | Out-Null
    $gargs = @("--path", ".", "--maximized", "--", "--bench=$scene", "--seconds=$secs", "--out=$out") + ($extra -split " " | Where-Object { $_ -ne "" })
    $log = "$check\logs\$name.txt"
    # (Environment settings for this run alone: the game started now inherits them, then they're taken away again.)
    $set = @(); if ($envs) { $set = $envs -split " " | Where-Object { $_ -ne "" } }
    foreach ($e in $set) { $k, $v = $e -split "=", 2; Set-Item -Path "Env:$k" -Value $v }
    $p = Start-Process -FilePath $Godot -ArgumentList $gargs -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru -NoNewWindow
    foreach ($e in $set) { $k = ($e -split "=", 2)[0]; Remove-Item -Path "Env:$k" -ErrorAction SilentlyContinue }
    # Below 20 FPS the game's clock slows down, so a run's seconds take longer in real time: the drills get much
    # longer to finish (the big drill ran at about a fifth of real time on the owner's PC).
    $limit = if ($scene -like "*drill") { $secs * 8 + 120 } else { $secs + 120 }
    if (-not $p.WaitForExit($limit * 1000)) {
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        $report.Add("`n### ${name}: HUNG (stopped after $limit s)")
    }
    $text = (Get-Content $log -ErrorAction SilentlyContinue) + (Get-Content "$log.err" -ErrorAction SilentlyContinue)
    $errors = $text | Where-Object { $_ -match "ERROR|SHADER|Exception|error:" } | Group-Object | ForEach-Object { "$($_.Count)x $($_.Name)" }
    $folder = Get-ChildItem $out -Directory | Select-Object -First 1
    $report.Add("`n### $name ($scene $secs s $extra $envs)")
    if ($folder -and (Test-Path "$($folder.FullName)\summary.txt")) {
        # (The game writes UTF-8; Windows PowerShell reads it as something else unless told.)
        $report.Add((Get-Content -Encoding UTF8 "$($folder.FullName)\summary.txt") -join "`n")
        # (Column names must differ in more than capitals: PowerShell reads "upkeep_ms" and "Upkeep_ms" as one name and
        # refuses the whole file, which is why the bec605d report had no averages.)
        $csv = $null
        try { $csv = Import-Csv -Encoding UTF8 "$($folder.FullName)\bench.csv" -ErrorAction Stop }
        catch { $report.Add("Averages: couldn't read bench.csv ($($_.Exception.Message))") }
        if ($csv) {
            # Where a frame's time goes (the game's frame clock), then what was on screen.
            $cols = "frame_ms", "physics_steps", "engine_ms", "physics_code_ms", "queued_ms", "frame_code_ms", "frame_queued_ms", "frame_upkeep_ms", "draw_cpu_ms", "render_ms", "draw_gpu_ms", "between_ms", "other_ms", "gc_ms", "draw_calls", "objects", "nodes", "shells", "vehicles"
            $avg = foreach ($c in $cols) { "$c " + [math]::Round(($csv | Measure-Object -Property $c -Average).Average, 2) }
            $report.Add("Averages: " + ($avg -join ", ") + "; worst frame_ms " + [math]::Round(($csv | Measure-Object -Property frame_ms -Maximum).Maximum, 1))
        }
        New-Item -ItemType Directory -Force "$check\shots\$name" | Out-Null
        Copy-Item "$($folder.FullName)\*.png" "$check\shots\$name\" -ErrorAction SilentlyContinue
    } else {
        $report.Add("No summary written (it crashed, hung, or quit early).")
    }
    if ($errors) { $report.Add("Errors:`n" + (($errors | Select-Object -First 30) -join "`n")) }
}

$report | Set-Content -Encoding utf8 "$check\report.md"
Write-Host "Done: $check\report.md, screenshots in $check\shots"
