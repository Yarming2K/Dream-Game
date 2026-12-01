# Proposals waiting for the owner's OK

Work that's been made and shown to the owner but isn't in the game yet. Each patch applies to the game's code with
`git apply docs/proposals/<name>.patch` once it's approved, and is deleted then.

- `moving-parts-models.patch`: the ten moving parts (Hinge, Heavy Hinge, Piston, Heavy Ram, Lift Rail, Turntable,
  Large Turntable, Winch, Pulley Head, Cargo Hook) in a new **Moving** category: their blocks, models, and how each
  moves (`src/Core/Motion.cs`). Shown to the owner as rendered clips first, as asked: "can you show me each model
  before adding to the game?"
