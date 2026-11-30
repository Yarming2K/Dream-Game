# Dream Game: design doc

Working title. This is the scope we agreed on before writing any code. It changes as we playtest.

## Pitch

A military-industrial sandbox. You design everything yourself, from a cannon's breech to a refinery to a capital ship. Then you fight a war over a randomly generated star system: on foot, from the driver's seat, and from orbit.

## Why this game exists

It's built to fix what went wrong in the games that came closest:

| Game | What went wrong | What we do instead |
|---|---|---|
| From the Depths | Too many menus, unclear blocks, clumsy controls and camera | A builder with one screen, live stats and warnings, and a comfortable camera |
| Stormworks | The learning curve: you had to watch tutorials to get started | Deep systems that run automatically by default, opening missions that teach by doing, and example designs |
| Space Engineers 1 | Nothing pulled you along | A conquest campaign with factions that push back and territory worth taking |

## Pillars

These three have to feel great, or the game fails:

1. **Building.** Fast, clear and powerful. Everything is custom.
2. **Destruction.** Every block can break. Armor shatters, and pieces fall away with physics.
3. **The war.** The campaign feels alive: fronts move, and your factories and supply lines matter.

## Decisions

| Area | Decision |
|---|---|
| Platform | Downloadable PC game in Godot 4 (C#). Target hardware: a gaming PC |
| World | A newly generated star system each campaign. Ground and space are separate battlefields, joined by a system map |
| Fronts | On a planet you fight on land, at sea (ships and submarines) and in the air (planes, helicopters, VTOL and drones, airships). All of them are built in the same builder from the same blocks |
| Machine size | From scout cars up to colossal machines 300 m and longer: land battleships, carriers, mobile fortresses |
| Player | A soldier-engineer on foot with full shooter combat. No hunger, thirst or oxygen meters; only health |
| Building | Block by block, plus reusable parts you've designed (like a turret you drop onto any hull). Everything is custom: guns are built from components, and factory machines are built from blocks |
| Damage | Every block has health and armor. Pieces that lose their connection break off as physics debris |
| Physics | Realistic but forgiving: mass, balance and recoil matter, and getting unstuck or flipped back over is easy |
| Vehicle systems | Fuel, power, ammo feed, heat, crew and oxygen. Automatic by default, hands-on if you want |
| Automation | Ready-made orders (guard, patrol, escort, attack), plus an optional visual logic editor |
| Industry | Machines you design, 15–25+ resources, prototypes welded by hand, then mass production in an assembly bay |
| Logistics | A supply network: depots linked by roads and rail that you build. Supplies flow along it automatically, and routes can be seen and attacked |
| Terrain | Fully deformable: craters, trenches, tunnels, mining |
| Campaign | Conquest against 1–5 rival factions (chosen at setup), each with a hostility meter. Losses are setbacks; you're only out when your last base falls |
| Research | Research labs, salvaged enemy wrecks and captured sites |
| Space | You command capital ships. Holding orbit gives you orbital strikes, landings, scouting and supply between planets |
| Battle size | Massive: 100+ vehicles per side, at full detail near players and simplified far away |
| Multiplayer | Solo first. Then a 2–4 player co-op campaign and a PvP mode. Friends can take crew seats, and AI fills the empty ones |
| Teaching | Opening missions teach by doing, example designs you can open up, and live stats and warnings in the builder |
| Look and tone | Realistic-ish. Heavy and grounded, with over-the-top weapons |
| Sharing | Blueprint files now, Steam Workshop later |
| Goal | Steam eventually. A game for you and your friends is also a fine outcome |

## Systems

### Builder
- One screen, in the Tactical Glass look (see "The look"): the parts on a glass panel leaning in from the left, the design's numbers on one leaning in from the right, so the vehicle in the middle stays big. A curved rail across the top holds undo, redo, save, **Open** (a new design, the examples, your saved designs and parts, saving the copied part, the blueprints folder), the paint job, the design's name, the overlay, help, TEST DRIVE and WORLD. A curved rail along the bottom holds the tools: the mouse buttons as reminders, then box, copy, mirror, armor view, shape, turn and focus, each with its key. Nothing is buried deeper than the Open menu.
- Camera: right-drag orbits, middle-drag pans, the wheel zooms.
- A ghost preview shows where the next block will go: green if it fits, red if it doesn't.
- Mirror mode builds both sides at once.
- The stats panel updates live: mass, center of mass, power-to-weight, top speed, and armor on each side. It also shows each gun's caliber, muzzle velocity, penetration and reload.
- Warnings say exactly what's wrong and why, such as "Gun has no ammo connected" or "Top-heavy: will tip on steep slopes".
- Blueprints are versioned JSON files, so friends can share them as files.
- **Box tools** (B cycles them): drag out a box to fill it with the selected block, build just its shell (walls, floor and roof, so a hull goes up in one go), or clear everything inside it. The mouse wheel makes the box taller while dragging. Big blocks tile the box. Mirror mode applies.
- The build area is 320 m across and 80 m high, big enough for a 300 m battleship.
- **Designs should look like machines, not stacks of cubes.**
  - Plain armor, frames and gas cells merge into continuous surfaces: a wall of blocks reads as one plate. Only outside edges are chamfered, corners and creases are shaded darker, paint is weathered in soft blotches, worn lighter along the edges, and each block's panel is tinted very slightly so plating still shows.
  - Everything else is a detailed model: tracks with links and road wheels, treaded tires with bolted hubs, engines with cooling fins and exhausts, breeches with recoil cylinders, racks of shells, twisted propeller and screw blades, turbines, stacked lead ingots.
  - The dashboard groups guns that are built the same ("406 mm × 12"), so a big battery stays readable.
- **Shapes.** Armor (light, heavy, composite), airframe and glazing come in ten shapes, picked with V or from the part card: cube, slope, shallow slope (a low half and a high half, two blocks for one long slope half as steep), outer corner, inner corner, rounded edge, half block, plate (a quarter cell thick: skirts, shields, fins) and octagon (pipes, funnels, round hulls). A shaped block weighs and holds as much as the steel it has, keeps its plate's thickness, and counts as thicker when hit at an angle: a shallow two-block glacis reads as about twice its plate head-on. Shaped plating merges into the hull surface like the cubes, so a slope and the plates around it are one surface. Every shape is defined once (convex pieces cut by planes, `src/Core/Shapes.cs`) and shells, colliders, meshes and the hull surface all use that one definition.
- **Shapes** (K, or SHAPE on the bottom rail; asked for by the owner as the second step of the builder pass). Drag a box in empty space and it becomes a **shape**: a body, nose, strake or hull you keep changing instead of a heap of blocks. It's filled with the picked plating (or the last one used), its edges rounded, and hollow round whatever is inside. While it's open its box is drawn with a **handle on each face**: drag one to stretch it that way and it's remade at once. The panel sets round or bevel, which edges (every edge, along its length, top, top and upright, upright, front, back), how far the rounding reaches down and in and how far it stretches along the length, **hollow** (a skin one block thick) or solid, a **flat row** left uncarved the whole length so wings and strakes attached along it meet a flat side, **both sides** (built again, mirrored, for a shape off to one side), and what it's made of. Click a shape's block with K to open it again. **Bake** turns it into plain blocks; Delete takes it away; Enter keeps the changes as one undo step, Esc puts them back. Parts placed inside a shape stay where they are and the skin wraps round them; blocks a shape made carry its id, so remaking it never touches anything else, and the carve tool leaves them to their shape. Shapes are saved in the blueprint. (`src/Core/Shaping.cs`, tested; `src/Game/BuilderShapes.cs`.)
- **Parts that fit** (asked for by the owner as the third step of the builder pass). Every block next to another is joined, but thin and shaped parts can leave air between them on screen, so the joining pieces drawn round each part (like a wheel's axle) now close those gaps. A **wing or fin root** gets a curved fillet each side where it meets a flat side (a body's flat row, a fuselage top under a fin); where the side curves away at the panel's height, a stub of panel runs on in to meet the curve; where a panel runs into another lying across its end (a fin standing on a tailplane, a tailplane meeting twin fins), a stub carries it across, with smaller fillets. A fillet stops where a swept or rounded tip gets too narrow for it. Anything lying against a wing panel's face (a missile, a bomb rack, a pod) hangs from it on a **pylon**, and a **wheel** under a panel, or under a nacelle rounded away underneath, hangs from a blister fixed to the body (it doesn't spin or spring with the wheel, and stays when the gear folds away). A **canopy** on a fuselage rounded under its edges gets a **sill** of the fuselage's skin, slice by slice down to the curve, its sides leaning in, sloping down where the body falls away ahead or behind; deeper than 30 cm the glass is hanging out over a steep curve and is left as built. And the builder **warns about parts that only just touch**: it works out how much of each face two neighbours both reach as drawn (counting those stubs, pylons and mounts), finds the design's main body, and outlines in yellow anything joined to it only by slivers (a lamp over a slope, a chimney standing on roof tiles, a part on a corner carved away), with a line in the panel saying how many. They're still held on; it's about looks. Every example design passes (the village chimneys now rise through their roofs, and a few fittings moved onto flat faces). (`src/Core/Fit.cs` and `src/Core/Joints.cs`, tested.)
- **Carve tool** (K too: a box dragged round plating that's already there carves it, as before; also the sixth box mode). Asked for by the owner: the blocks felt "limiting and bland". Drag out a box round part of a design (a turret, a hull, a nose, a bow) and its plating is cut to the box's edges, **any size**: a panel picks **Round** (quarter circles, or quarter ellipses when the two reaches differ, and a dome where three rounded edges meet) or **Bevel** (one flat slope from face to face, at any angle), **which edges** (every open edge, top and upright, top, upright, front, back, sides), how far the cut reaches **down** and **in** (1 to 16 cells), and a **front/back stretch** (×1 to ×4) for long glacis plates and pointed bows. The design shows the result as you change them; Enter (or clicking back into the design) keeps it as one undo step, Esc puts it back. Mirror mode carves the mirror image too. Carving again adds to what's there (a rounded turret can then have its cheeks bevelled). Only plain plating is cut (armor, airframe, glazing, concrete, brick...); everything else in the box is left alone. A building tip learned on the examples: a curve only reads as one shape where one carve spans it. Carve a fuselage as a few big boxes (the whole body, then small extra carves for its ends), not as many thin ones, or it comes out as a bundle of rounded tubes; and keep the row a wing or strake attaches to uncarved, so it meets a flat side.
  - How it works (`src/Core/Carving.cs`, tested): every cell the box's cuts pass through becomes a **carved block**: its plating cut by the slopes, cylinders and ellipsoids of the box's edges and corners, worked out in that cell. The same cut across many cells meets up exactly cell to cell (a test checks every shared face), so a 3 m ball is 216 cells that read as one sphere. A carved block's id is its plating's id, a tilde and its cuts (`armor_heavy~ryZ1100`), made when it's first needed, so blueprints keep them and they never fill the catalog. It weighs and holds what steel it has left, keeps its plate's thickness, and shells strike it at its real angle, so a carved glacis counts as thicker just as a sloped block does. Curved faces are many small facets shaded as one smooth surface; faces buried between two carved cells aren't drawn.
- **Structural steel** (Structure): rolled steel for open structures. Press V for its members: a **lattice girder** (four chords, a frame at one end, a diagonal on each side, so a row of them is a truss), an **I-beam**, a **tube strut**, a **diagonal brace** and a **cross brace** (both diagonals: the middle of an X), or the solid block. Members run front to back; turn them to stand them up. They're light (a lattice girder is about a sixth of the solid block), and shells only hit the steel, not the gaps. Masts, cranes, gantries, bridges, towers, airship frames. The Outpost's guard towers now stand on X-braced steel legs.
- **Plating relief.** Plating shows what it's made of, drawn into the surface by its shader (the same height function in the game and in the previews): **steel armor** is welded plate, with weld beads along its seams and bolt heads beside some of them, and where it's carved into curves it's **cast steel**, no seams, shallow pitting all over; **airframes** are riveted skin, panel lines with rows of flush rivets; **stealth skin** is smooth, its panel lines faint. The relief fades out with distance so it never shimmers. Each block's panel tint is now very slight: the welds show the plating better, and a strong tint turned smooth carved surfaces into a patchwork.
- **Paint jobs.** A design can wear a paint job, picked on the builder's top rail and saved with the blueprint: factory colors, olive, woodland, desert, arctic, urban digital, tiger stripes, naval grey, dazzle, night and sky. Plating is painted point by point in the pattern, with seams between plates every meter and grime streaks down the sides; smaller parts take the pattern's color where they are; steel, rubber, glass and lamps stay as they are. Ships get ship rules on top of any paint job: red anti-fouling below the waterline, a black stripe along it and grey decks. A ship with no paint job wears naval grey. The pattern math lives in the core (`Liveries.ColorAt`) and the shader copies it exactly, so far models and previews match.
- **Glazing and cockpits.** Glazing is framed glass: a pane per cell, with frame bars along the edges, in every armor shape. The pilot seat is an open cockpit (a tub, a seat, a stick, lit instruments) made to sit under a canopy of glazing. Glazing is light (16 kg a block) and stops splinters, not shells.
- **Details** (their own category) are for looks only: hatch, periscope, headlight, stowage box, spare track links, antenna, railing, ladder, smoke launchers, exhaust, searchlight, vent grille, grab handles, stowage rack. Each sits on the bottom of its cell (or against the back), so turn it to put it on any face. They weigh a few kilos and have no collider.
- **Joints.** Parts show how they're attached, worked out from their neighbors: an axle from every wheel to whatever it hangs from, and a collar where every gun barrel leaves its breech. (`src/Core/Joints.cs`.)
- **Copy and paste.** Ctrl+C (or the box tool's Copy mode) and drag out a box: everything in it goes on the clipboard. Then click to paste it anywhere; R, T and G turn it, H flips it left to right, Esc or a right click stops. Mirror mode pastes both sides. Open, "Save the copied part" keeps the clipboard as a part file; Open, Parts brings it back to paste into any design.
- **Armor view** (O, or the ARMOR button): every block colored by its armor thickness, from grey (under 10 mm) through blue, green, yellow and orange to red (200 mm and up), with a legend. Parts that aren't armor go dark.
- **Flight view** (L, or the FLIGHT button; asked for by the owner as the first step of a builder pass: "something's off for design"). Shows why a plane flies, or doesn't, where it happens. Every face that meets the air head on or leaves it behind is colored by the drag it makes (green streamlined, yellow rounded, orange sloped, red flat), as the armor view colors thickness; everything else goes grey. Markers, drawn over the design: the **weight** (pink, an arrow down from the center of mass), the **lift** (blue, an arrow up from the center of lift), the **thrust line** (orange, through where the engines push), and the **wheels** where they touch, with the line the main wheels pivot on. The panel says what they mean: how far the lift sits behind the weight (steady, or twitchy, or too stiff to raise the nose), whether the thrust runs through the weight or pushes the nose down, when the nose comes up on the main wheels (or how nose-up it sits on a tail wheel), its lift-off speed and runway, and where the drag is, biggest share first. (`TakeoffFigures` and `DragFaces` in `src/Core/VehicleAnalysis.cs`, tested.)
  - **The take-off check behind it.** On a nose wheel the elevators must lift the nose on the main wheels: they turn it up with the airspeed (plus the flight controls' own push), against the weight ahead of the main wheels and any engines pushing from above the center of mass; the wings help once the nose leg stretches out, if they lift ahead of the main wheels. On a tail wheel it sits nose up and flies off at that angle once the wings lift its weight there. The runway is worked out speed by speed from the real push, drag and rolling. The first Kittiwakes, which ran down the runway in the flight checks and never got up, now get a warning saying why and what to change; the examples' runs agree with the flight checks to within about a third.

### Tutorials
Asked for by the owner: "someone playing for the first time would have no idea how to make things work." Two kinds, both in the Tactical Glass look. The rules are in `src/Core/Tutorial.cs` (tested); the cards in `src/Game/Tutorial.cs`.
- **The welcome**: the very first game opens on a card offering the boot camp (the land course), other courses, or "Not now". Help (top rail), Boot camp opens the course picker any time; finished courses get a tick.
- **The boot camp**: four courses, one per front, five to ten minutes each. A card at the top of the screen shows the step, what to do, the keys and a row of progress marks, with buttons to have the part picked for you (the first one still missing, turned the way its spot wants it), skip a step or leave. Each step is checked against what the player has actually done, so nothing has to be clicked through, and the card flashes green as each one is done. Glowing boxes in the builder show where each part fits, the first one named. Every course ends back in the builder with a card saying what to try next.
  - **Land** starts from the **boot camp car**, a scout car's rolling chassis (wheels, floor, light armor, a turret ring) with no driver, engine, fuel or gun: look round; fit a driver seat, a small engine and a fuel tank; build a gun (a 37 mm breech on the turret ring, four barrels, an AP rack against the ring); take it out. On the range: drive 50 m, knock down a pop-up target, switch shells (Q), open the vehicle's options (O), get out (E).
  - **Sea** starts from the Corsair with her propellers, rudders and torpedo tubes taken off (her helm and engines are sealed inside the hull, so they stay): fit the propellers under the stern, the rudders behind them, the torpedo tubes in front of their racks; take her out. At sea: ring the telegraph up and make 150 m, turn her through 120°, fire a torpedo (F).
  - **Air** starts from the Kestrel without its engine, propeller, fuel tanks, pilot seat or canopy roof (the roof is off so the seat can go in): fit them; take it to the airstrip. In the air: take off and climb above 40 m, turn through 180°, try the instructor (U), drop a bomb (B), land and stop.
  - **Structures** starts from a bare foundation slab, 11 by 11: raise a concrete wall with the box tool; build the gun on a turret ring; a gunner seat behind the breech; put it on the range (it starts with you at the gun). There: hit a target, get out and look round, walk back to the seat and take it again (E).
  - The Sea and Air courses are the example designs with parts taken out at the spots they came from, so a test checks that fitting the highlighted parts gives back a design that sails or flies; the Land car and the Structures slab are checked the same way (it drives; its gun fires and has a gunner).
- **First-time tips**: a short card the first time you reach each screen or way of getting about: the builder, walking about, driving, the helm, flying, the map, the vehicle's options and the world. One at a time, the rest waiting; Enter or "Got it" closes one, "No more tips" turns them off. None during the boot camp (it explains things its own way). What's been seen is kept in `user://tutorial.json`.

### In-vehicle instruments (the overlay)
Asked for by the owner with a video of instruments attached beside the vehicle rather than fixed to the screen's edges. Each cockpit comes with an **overlay style**, and a design can pick another (the builder's top rail or a cockpit's part card); it's saved in the blueprint as `overlay`. The style rules and the instrument math (heading, radar plot, fuel minutes, damage map) are in `src/Core/Overlay.cs`, tested; the drawing is in `src/Game/HudRing.cs` and `src/Game/HudGlass.cs`.
- **Ring** *(built, the default; picked by the owner from the layout mockups as "B2 Bare")*: nothing boxed in, all drawn straight onto the view with a soft dark edge so it reads over sky and ground. A ring round the aim point: speed on its left (a scale that slides under a fixed caret, the number beside it, Mach for planes), height on its right (aircraft; climb and height above ground under it), depth (submarines), the telegraph's six positions (ships) or the engine's output (land vehicles), and heading across the top (where you're looking; on land and at sea a small amber hull mark shows which way the hull faces, which matters for armor). Thin arcs just inside it: throttle, telegraph or engine power on the left (amber in the afterburner's range), fuel on the right (amber under a quarter, red under a tenth, with minutes left). Weapons in one line under it (gun groups with rounds, the reload as a thin line under the first, the loaded ammunition, missiles as dots, bombs, flares, smoke), and under that, dimmer, only the systems that aren't in their usual state (gear down in the air, bay open, lights, blade down, hold fire). Contacts sit just outside the ring in the direction they are (red enemies, cyan friends; triangles fly, squares don't); a missile chasing you lights up the ring on its side in pulsing red. The damage map (the vehicle from above) shows beside the ring for a few seconds after each hit and stays while anything's burning. The most urgent warnings sit above the heading, no box; a locked target gets red brackets with its name, range and closing speed. Ready for first person later: the ring stays where it is, and the detail pages move onto screens on the dash (the B1 Visor mockup).
- **Glass** *(built, can be picked)*: smoked-glass panels that blur what's behind them, with cut corners, corner brackets and faint scan lines, in two columns beside the vehicle and joined to it by a leader line. Six panels: motion (speed, height or depth or engine order, climb or height above ground, heading tape), weapons (gun groups, missiles, bombs, the selected ammunition, LOCKED · IN RANGE), systems (gear, vectoring, bay doors, lights, smoke, flares, blade, crew orders, each with its key), engine (throttle or telegraph, fuel, afterburner, minutes left, charge), damage (a top-down map of the hull, columns going amber then red as blocks are lost, plus crew and fire) and radar (a 120° arc ahead, out to what the crew can see, 1-12 km; red enemies, cyan friends; triangles fly, squares don't). Warnings run in a strip along the top; a locked target gets red brackets and a card with its range and closing speed. Cyan is normal, amber is a caution, red is danger.
- **Classic** *(built)*: the original text panels.
- **Fighter HUD**, **Gauges** and **Tactical** *(designed, not built)*: a green head-up display for bubble and tandem canopies, round dials for framed canopies, and a map-like tactical view for everything else. A cockpit that comes with one shows the Ring until it's built. The stealth canopy comes with the Ring.
- **Vehicle options** (O): the same glass, on the other side of the vehicle, with the mouse free. Crew orders (fire at will, follow my aim, return fire only, hold fire), systems (lights, smoke, blade, live fire), the loaded ammunition and the overlay style. Things the vehicle doesn't have are left out. O or Esc closes it.

### Fleet command
Command the units you aren't driving yourself, from a command ship, a command vehicle, or a ground post.
- **The command console** (Control) is screens and radios. From a vehicle with a working one, or standing at a command post (one stands by the depot), M opens the **tactical map**. The Corsair, the Zephyr airship and the Colossus carry one.
- **The tactical map** is a view of the battle that keeps running while it's open. It's drawn as a **holo table** (picked by the owner from the mockups as "B1 Visor"): the map tilted away from you in a dark room, your units and the enemies you can see standing up off it on stalks with their icon, name, health and what they're doing on top (aircraft on taller stalks, by their height), so a crowded map stays easy to read and click. Click a stalk to pick that unit, right click one to attack or escort it. TABLE on the top rail lays the map flat again (seen from above, with the old icons). The picked units and their reports are on glass leaning in from the left, Deploy (or Go to, in the world) on glass leaning in from the right, and the orders on a curved rail along the bottom.
- What it shows: Your units are blue (yours gold); an enemy shows only while one of your units can see it: tanks see about 1 km, ships 2.5 km, aircraft 3 km, more with a **search radar** (Control) aboard, and hills block the view. One you've lost sight of stays faded where it was last seen, for a minute. Each unit has a health bar and a line showing what it's doing.
- **Picking units**: click one, drag a box round several, Shift adds. Ctrl+1-9 saves the pick as a group, 1-9 picks it again (Shift+number also centers on it).
- **Orders** come from a right click: on an enemy, **attack** it (they close in and keep every gun on it); on one of yours, **escort** it; on open ground or sea, **move** there in the chosen formation (line abreast, wedge, column or box; F cycles). Shift+right click **patrols** back and forth. H **holds**. Ships only go to water, land units only to land; aircraft circle over wherever they're sent.
- **Rules of engagement**: fire at will, return fire (only at what's shooting at them, or what they were told to attack), or hold fire.
- **Command range**: orders reach 4 km from the console. Units further out keep their last orders. If the console is destroyed, the map closes and everyone carries on with what they were last told.
- **Jump in** (J) takes over the first unit picked: you move into its driver's seat. When you leave, it goes back to its orders.
- **Deploy** calls in more units from the map: any example or your own saved design, on your side or the enemy's, placed where you click.
- **Seeing what's going on:**
  - Every unit you command has a **callsign** ("Warden 2", numbered per design as they arrive) and says what it's doing in plain words: "moving · 320 m to go", "closing on enemy Bulwark · 1.2 km", "attacking enemy Warden", "firing at enemy Jackal", "in position", "escorting Corsair 1", "can't get through", "knocked out", plus "under fire".
  - On the map each unit carries a status icon (moving, in position, closing in, firing, escorting, patrolling, stuck, knocked out), an orange ring while it fires and a pulsing red ring while it's being fired on. Orders show as lines with arrowheads to a marker where it's going (amber when it's stuck) or brackets round its target. Giving an order pulses where you gave it, and the confirmation names the units and how far they have to go.
  - **Unit reports** (in the map's left panel, under the picked units; in the message feed, marked ◂, while the map is shut): in position, no target left, lost the unit it was escorting, under fire (once per spell), damaged (below 60%) and badly damaged (below 30%), knocked out, knocked out an enemy, can't get through (no closer to where it's going for about 10 seconds, not counting stops to shoot) and moving again. Reports of the same kind that come in together are rolled into one line ("Warden 1, Warden 2 and 3 more in position").
  - With nothing picked, the map's panel sums up all your units: how many are moving, in position, firing, closing in, waiting, stuck or under fire.
  - In the 3D view, units you've given orders to carry a label over their marker with their callsign, status icon and what they're doing (out to 900 m). Markers and labels stay the same small size on screen however far off the unit is (the diamond about 3% of the screen's height, each line of text about 2%).
  - On the map each unit is drawn at its real size from above (a ship's outline, a building's footprint), but never smaller than an icon you can click.
- What's next for command: zones and objectives to fight over, enemy commanders that give their own orders, and supply.

### The island's ground and growth
- **Ground.** One shader paints the island from layers each point of the ground carries:
  - **Grass:** green and dry patches, a speckle of blades, the odd bare spot.
  - **Dirt:** pebbly, on the firing lane and higher up.
  - **Rock:** with strata and cracks on the slopes.
  - **Sand:** at the shore, with a dark wet band where the sea reaches it, then the seabed.
  - **Churned earth:** dark soil with clods wherever shells landed or someone dug.

  All of it comes from noise in world space, so nothing tiles or needs image files.
- **Trees, bushes and rocks.**
  - **Where they grow:** woods in clumps (pines higher up, broadleaf lower down), bushes round their edges and scattered in the open, rocks and boulders on the slopes. Nothing on the beach, the firing lane, the airstrip, the helipad or the building pads. The placement is in the rules code and seeded, so every player's island is the same.
  - **Models:** made in Blender (`tools/blender/env_library.py`, to `models/env.glb`): trunks with bark ridges, leaves on cards that the shader cuts into clusters and sways in the wind, rocks with lichen.
  - **Drawing:** in batches per kind per 64 m patch; bushes stop being drawn at 260 m, small rocks at 420 m, trees at 1.1 km.
  - **Getting knocked down:** trunks and rocks are solid. A vehicle hitting a tree hard enough (mass × speed over about 18 tonne·m/s for a full-size tree: a tank at walking pace, not a light car) knocks it flat the way it was going. Bushes go flat under anything that drives over them. Blasts throw trees down away from them, and a tree whose ground is blown away falls over.

- **The village** south-east of the lane, on ground levelled for it, joined to the lane by a dirt road that becomes its main street:
  - two brick houses (one with timber gables), a brick cottage and a timber cottage, facing each other across the street;
  - a timber barn at the north end;
  - a brick chapel with a square tower by the crossroads;
  - low brick garden walls along the street.

  They're built from three new structure blocks:
  - **Brick:** stops bullets, not shells; blast knocks it down.
  - **Timber:** light, weak.
  - **Roof tiles:** for the slopes.

  Each comes in every shape. The paint shader draws them without textures (brick courses with mortar, each brick its own tone; boards with grain and seams; rounded tiles in rows) and weathers them with grime and mud, not chipped paint. The buildings have doors, windows, upper floors, gable roofs and chimneys, and fall apart like anything else built from blocks. Trees keep off the village and the roads.
- **Ruts.** Wheels and tracks wear the grass under them down to dirt, and on to mud, wherever they drive within sight (600 m of the camera). Tracks wear more than tyres, and heavy machines more than light ones. One tank pass leaves a faint trail; a busy route becomes a dirt track. Wear only changes how the ground looks, so it just redraws its patch, without reshaping the ground or waking vehicles. It's in the rules code with the craters.
- **Dust and mud.** Moving wheels and tracks throw up a low cloud of dust on dry ground, and clods of mud when it's raining or the ground's rutted, from the back of each side, close to the camera.
- **The sea.** Fine ripples (two layers of a normal map drifting different ways) over the rolling swell; surf rolling in over the shallows in foam bands; whitecaps on the crests when the weather makes it rough.
- **Time of day and weather** (F6, F7 on the range; blended over a few seconds).
  - **Sky:** a sky of its own, with a gradient, a glow round the sun, clouds that drift and are lit from the sun's side, stars at night, and the far sea in haze below the horizon.
  - **Times:** morning (low warm sun from the east), noon, evening (low orange sun in the west) and night (a dim blue moon, stars, dark haze; headlights and lamps matter).
  - **Weather:**
    - **Clear.**
    - **Overcast:** grey sky, weak sun, more haze, more wind and swell.
    - **Rain:** streaks falling round the camera. The ground, paint and leaves get wet over about twenty seconds (darker and shinier) and dry over a minute. Strong wind in the trees and a rough sea.
    - **Fog:** thick haze, still air, a flat sea.
  - **Shared settings:** wetness, wind and sea state are shared shader settings that the ground, paint, trees and sea all read. Benchmark runs take `--time=` and `--weather=`.

### The look: Tactical Glass
Picked by the owner from mockups (three styles, then six colorways of the one picked, then four layouts). One look for every screen: smoked dark glass that blurs what's behind it, thin cyan lines, the top-right and bottom-left corners cut off, cyan corner brackets, and Chakra Petch capitals for labels and numbers. Cyan is normal, amber a caution, red danger. The theme (`src/Game/Ui.cs`) carries it to every menu.
- **While you fight**: the Ring overlay (B2 "Bare"): no panels at all, see "In-vehicle instruments".
- **While you build and command**: B1 "Visor": panels that lean in toward you like the sides of a curved desk (`TiltedPanel`: the panel is laid out flat off screen at the screen's full resolution, then drawn in perspective over a blurred copy of the view, with clicks mapped back through the same perspective), and rails bowed like the top and bottom of a visor (`CurvedRail`). The map is a tilted table.
- First person (later): the ring stays round the aim point; the detail pages (systems, fuel and engines) move onto screens on the dash.

### Style rules
What every part should follow, so a design reads as one machine however odd it is:
1. **Flat faces, chamfered edges.** Curves only where something is cast, turns, holds pressure or meets fast air: cast turrets and hulls (carved round), wheels, barrels, tanks, rotors, round hulls, fuselages, nose cones and radomes. Welded plate stays flat and shows its welds; cast steel is curved and rough.
2. **Glass is flat panes in frames,** except a modern fighter's one-piece bubble canopy (see Era looks).
3. **Detail everywhere, at about the same density.** Plating gets panel seams and grime; parts get bolts, rims, hinges and handles; nothing large is featureless.
4. **Parts show how they attach:** axles, collars, mounts, shafts.
5. **Muted, real-world colors** for structure; bright colors only for lamps, markings and paint jobs.
6. **People-sized cues** (hatches, ladders, railings, handles) so the scale reads.
7. **Gritty realism** (chosen from a three-way look-test: gritty, clean and stylised, modern military). Machines look used:
   - **Chipped paint:** it wears through on the chamfered edges first, down to red-brown primer and then bare steel, with a scatter of chips elsewhere.
   - **Grime** in the creases, uneven and patchy.
   - **Rust** streaking down the sides from edges and fittings.
   - **Sun-bleached** tops.
   - **Mud** caked low down and splashed higher.

   **Part library (Blender).** Detailed meshes for the most visible parts are made by a Blender script (`tools/blender/parts_library.py`, run with `blender -b -P tools/blender/parts_library.py -- models/parts.glb`) and exported to `models/parts.glb`: so far:
   - **Running gear:** tyres with chevron tread, pressed-steel rims, hubs with wheel nuts, road wheels with lightening holes, cast track shoes with grousers and pins (also used for spare tracks).
   - **Guns:** double-baffle muzzle brakes; breech blocks with a breech ring, recoil cylinders, trunnions and an operating lever.
   - **Fittings:** cast round hatches with a hinge, handle and bolted ring; periscope heads with a rain hood; headlight buckets; stowage bins with lids and bands; flared smoke-grenade cups; exhaust silencers.
   - **Aircraft:** whole twisted propeller blades; helicopter rotor blades with a root cuff and tip cap; jet engine casings with bands and stringers, and petal nozzles; a smooth pointed ogive for nose cones and radomes.

   A library mesh can replace several simple pieces at once (a blade's two halves, a hatch and its hinge), fitted to a box of its own. Block models still describe every part as a simple shape, and can tag it with a library mesh's name. When the library's there, the detailed mesh is drawn in its place, fitted to the shape's size, and detail the mesh already has is left out; without it, the simple shapes are drawn. Godot makes each mesh's detail levels when it imports the file. Far models always use the simple shapes. The meshes mark their bevels for the weathering. A test checks that every name a block asks for is in the library.

   Bare metal (barrels, tracks) only rusts and gets dirty; rubber and concrete only get dirty. How worn and how muddy is set per machine: tanks are the muddiest, aircraft barely muddy, ships never (anti-fouling below the waterline), buildings a little dusty. It's all one shader on top of the paint job: the meshes mark their chamfers, and the wear is cut from a seamless noise texture, so it costs no extra draw calls or files.

### Guns (built from components)
A gun is a **breech** with **barrel** segments in a line in front of it. Parts attached around the breech change how it performs:

| Part | Effect |
|---|---|
| Breech (37 / 76 / 120 mm) | Sets the caliber, which sets shell mass, base damage and base reload |
| Barrel segment | More muzzle velocity and penetration, with diminishing returns. Heavier, and slower to turn |
| Muzzle brake | Less recoil |
| Propellant charge | More velocity and recoil (up to 2 count) |
| Loader | Faster reload (up to 3 count) |
| Ammo rack (AP / HE) | Holds shells. It has to connect to the breech, directly or through feed blocks. If it's destroyed while loaded, it explodes |
| Ammo feed | Carries ammo between racks and the breech |

Guns inside a turret group traverse (turn left and right); every gun elevates.

### Modern and future weapons
The newer weapons are built the same way as guns: a breech with its own kind of barrel in a line in front of it. Ordinary barrels only fit ordinary breeches, so the builder says so if you mix them up.

| Weapon | Breech + "barrel" | How it works |
|---|---|---|
| **Railgun** | Railgun Breech + Rail Segments | A 40 mm slug at about 7.5 km/s with eight rails (made much faster on the owner's ask): dead straight, there almost as you fire, and harder-hitting than a 120 mm gun. The slug is light, so the kick is no worse than before. Slugs come from AP racks. Every shot takes 20 MJ of electricity. |
| **Laser** | Laser Emitter + Focusing Lenses | A continuous beam while it fires, burning the first thing it touches (thirty burns a second, the beam following the turret as it moves). No drop, no lead, no ammo. Armor slows the burn but never stops it (heavy plate takes several seconds). Full strength out to about 1.3 km with two lenses, fading beyond. Takes 5 MW while it fires. |
| **CIWS** | 20 mm Gatling + barrels | Bursts of five rounds, fifty a second, from HE racks. |
| **Rocket artillery** | Rocket Launcher + Launch Tubes | Each tube pack adds two rockets to a salvo, rippled off five a second. Unguided, high explosive, reaching several kilometers. Rockets come from HE racks. |

**Point defense.** The CIWS and the laser are point-defense weapons: their gunners shoot at missiles and bombs coming at their own vehicle before anything else, with no settling-in time (radar aims them). A missile or bomb takes a few hits to knock down, more for big ones. Point defense only follows the player's aim when the player sits in its own mount.

**Vertical launch cells.** A VLS cell is a deck cell with a missile inside, fired straight up through its hatch (which must stand upright and be clear). The **strike missile** is a cruise missile: it climbs out, cruises at a height that clears the ground, and dives onto the spot under the crosshair when it was fired, up to about 12 km away, with a warhead the size of a bomb load. Fired at a vehicle, it keeps tracking it. The **air-defense missile** locks on to the enemy aircraft nearest the crosshair (out to 6 km) and runs it down. AI crews fire air-defense missiles at aircraft and strike missiles at targets from 400 m out. Supply points reload the cells. A loaded cell that's hit takes its warhead with it.

### Power
Energy weapons run on electricity. **Generators** (1.5 MW, burning fuel while they charge) and the **Fusion Reactor** (3×3×3, 40 MW, no fuel) make it; **Capacitor Banks** store it (12 MJ each), and each generator or reactor holds about a second of its own output too. Railguns and lasers take each shot's charge from the store; if it isn't there, they wait ("CHARGING" on the HUD). The builder shows what's made, what's stored, and whether the energy weapons can fire flat out on it. Losing a generator or capacitor to damage loses what it made or held. A destroyed reactor goes up in an enormous blast.

### Big booms
Blasts of 7 m and up (reactors, strike missiles, magazines) get the full treatment: a blinding flash, a fireball that swells and rises, a column of smoke climbing into a cap, a shock ring and a ring of dust racing out along the ground, burning debris, and a wide scorched crater that lasts. The shock wave shoves every body within two and a half times the blast radius, hurt or not, and the camera shakes with it.

### Jets
Jets push on their own at any speed. Opening the throttle all the way lights the **afterburners**: 60% more thrust for three and a half times the fuel, a long bright flame and a note on the HUD. Every jet shows its exhaust, and how it looks follows the throttle: at cruise only a faint glow and a shimmer of hot air behind the nozzle; at full power a short pale blue-white cone; on afterburner a long yellow-orange plume with bright shock diamonds pulsing in its core, coming in over half a second rather than all at once. The flame is soft (it fades at its edges and toward its tip and flickers), and the heat haze bends whatever is behind it. The **Falcon** is the example jet fighter: swept wings with strakes along the nose, two jets in the tail, wing-root cannon and radar missiles.

**Faster by design, not by stacking.** Going faster should come from building better, not from bolting on more engines.

1. **Jets built from parts** *(built)*. A **Jet Core** with its arrow pointing the way it pushes; in front of it (the arrow side) **compressor stages**, then a **fan** if wanted, then an **intake**; behind it **turbine stages**, then **afterburner sections** if wanted, then a **nozzle**. Every part faces the same way as the core. The rules (`src/Core/JetDesign.cs`, tested):

   | Part | What it does |
   |---|---|
   | Jet Core (220 kg) | 10 kN on its own. Needs an intake and a nozzle to run at all. |
   | Compressor Stage (60 kg) | +60% of the core's push for the first, each one after 80% of the one before; better fuel use too (up to 45% less per kN). |
   | Turbine Stage (70 kg) | Drives the compressors: one per two compressor stages, one more for a fan. Too few and the push falls toward 40%; each spare costs 4%. |
   | Jet Fan (160 kg) | A turbofan: 45% more push standing still for 30% less fuel, fading to 65% by about 940 km/h. |
   | Jet Intake (40 kg) / Ramp Intake (100 kg) | Both gain up to 25% from ram air. A plain intake chokes past about 1,050 km/h (the push falls away); a ramp intake gains another 35% up to Mach 2. |
   | Afterburner Section (120 kg) | Lit when the throttle's all the way open: +55% push for the first, +33% for a second, at 3.5 and 5 times the fuel. |
   | Jet Nozzle (40 kg) / Variable Nozzle (100 kg) | A fixed nozzle gets only half the afterburner's extra push and loses up to 40% past about 1,150 km/h. A variable nozzle's petals open for the afterburner and work at any speed. |

   A plain four-stage jet (intake, four compressors, core, two turbines, nozzle) pushes 28 kN for 680 kg: half again the push per tonne of the ready-made Jet Engine, for less fuel per kN. The builder shows each built jet's push, afterburner, fuel and how much it keeps at 1,000 and 2,000 km/h, and says what's wrong with an incomplete one. An intake needs open air in front of it: a block in the cell right in front leaves it 30% of its push, and the builder says so. Shooting parts off a built jet weakens it (it runs on what's left from the core out); losing the intake or nozzle stops it. The flame comes out of the nozzle, whose petals open on afterburner. The ready-made Jet Engine block keeps its figures. The **Lancer** is the example: the Falcon's airframe on two built jets breathing through cheek intakes beside the cockpit with ramp intakes, an afterburner and variable nozzles (76 kN against the Falcon's 51).
2. **Streamlining** *(built)*. A body's drag counts each column of cells along its length by the shape it meets the air with, and the shape it leaves it with: a flat face in full, a slope half, a shallow slope or an outer corner 40%, a rounded edge 55%, an octagon 70% (the front counts 60%, the tail 40%). Some parts count by what they are: a nose cone 15%, a radome 10%, a bubble canopy 30%, a missile's pointed seeker 30%, a jet intake 35% (the air runs into it) and a nozzle 50% (the exhaust fills its back). The builder shows how streamlined a plane is: the Falcon's rounded nose and pointed missiles make it 17% and take it from 810 to 864 km/h. Top speed is where thrust meets drag, and drag grows with the square of speed, so a clean shape is worth a lot of extra thrust. For aircraft now; ships and fast ground vehicles later.
3. **Engine heat and emergency power** *(built, jets)*. N gives every jet **emergency power**: 15% more push and fuel. Jets heat toward where their throttle settles them (`EngineHeat` in `src/Core/JetDesign.cs`, tested): flat out normally they stay at about 55% of their limit; on emergency power they pass it in about half a minute at full throttle, then lose power (down to half), then past 130% damage their own core, which can catch fire. Easing off cools them in about 15 seconds. An engine with too few turbines runs hotter all the time. The HUD shows the hottest engine's heat once it's worth watching. AI pilots never use emergency power. Piston engines on ground vehicles and ships could get the same later.

Later, with research and industry: better turbine alloys that run hotter (more thrust per stage), and ramjets that do nothing standing still but push hard at high speed.

### Fronts and weapons: each its own advantage
No one design should win everything: you bring a mix and use it well. Every front has something only it can do and something that beats it; every weapon has a job it does best, a counter and a cost.

| Front | Only it can... | Beaten by |
|---|---|---|
| **Land** | Take and hold ground, villages and supply points; the cheapest armor per tonne; hide in hills, forests and dug-in positions. | Slow, stopped by water and cliffs; thin roofs, so bombs, mortars and top-attack missiles. |
| **Sea** | The biggest guns and thickest armor, staying out longest, carrying supplies across water, shelling the coast. | Torpedoes and submarines (flooding), bombers and missiles; big targets that can't go inland. |
| **Air** | Go anywhere fast, see furthest (it spots for everyone else), hit roofs and decks from above. | Fragile and short of fuel (must land to rearm); flak, radar missiles; can't hold ground. |
| **Space** *(later)* | Watch and strike from orbit. | Very costly and slow to resupply. |

| Weapon | Best at | Poor at / beaten by |
|---|---|---|
| 37 mm | Quick reload and traverse: light vehicles, infantry | Heavy armor |
| 76 mm | All-rounder | Nothing in particular |
| 120 mm | Heavy armor at range | Slow reload, heavy, slow to turn |
| 203 / 406 mm naval | Huge damage and range, shore bombardment | Small fast targets; only ships and forts carry them |
| 40 mm autocannon, 128 mm flak | Aircraft | Armor |
| Mortars | Over hills, onto roofs; with spotters, beyond their own sight | Moving targets |
| Rocket artillery | Saturating an area | A single moving tank; long reload |
| Optical / top-attack missiles | Precision at range; top attack lands on the roof | Smoke, point defense, limited stock |
| Radar missiles | Aircraft, fire and forget | Flares and chaff, point defense |
| Torpedoes | Sinking big ships cheaply | Slow, can be dodged |
| Bombs | Huge damage from above | Flying over the flak to drop them |
| Railgun | Flat, fast, best long-range penetration; inert slugs can't cook off | Needs a lot of power |
| Laser | Instant, no ammo; best point defense and anti-aircraft | Slow on heavy plate; fog, rain and smoke |
| CIWS | Missiles and bombs | Very short range |

What makes those advantages real *(built)*:
- **Roofs are thin** on the examples (the Warden: 75 mm in front, 16 mm on top), so attack from above pays. The **Top-Attack Seeker** flies to the crosshair like the optical one but climbs (up to 150 m above the target) and dives onto the roof from 120 m out. AI crews use it on armor 250 m to 2.5 km away.
- **Sight and spotting.** Each unit sees as far as its kind allows (tanks 1 km, ships 2.5 km, aircraft 3 km, radar much further). Night cuts sight to 40%, fog by up to 65%, rain by 35%; radar ignores all of them. AI gunners only shoot at what's within their sight, though aircraft stand out against the sky further off. Whatever any unit sees, its whole side knows for a few seconds, and mortars and rocket artillery fire at those spotted enemies beyond their own sight, four times less tightly. Planes, radar and forward scouts are the artillery's eyes.
- **Countermeasures.** Smoke between an optical or top-attack missile and its target blinds it, and stops a laser beam. The **Flare & Chaff Launcher** fires by itself when a radar missile closes within 900 m, one salvo per missile, with about a two-in-three chance of breaking the lock; one salvo per launcher, reloaded at supply points. The Falcon and the Lancer carry one each. Point defense (CIWS, lasers) shoots missiles and bombs down.
- **Weather against sensors.** Fog and rain shorten a laser's full-strength range (fog to 40%, rain to 70%); the dark doesn't. Radar works in any weather, so a front's strength shifts with the conditions.

Still to come with the campaign: what each front does in it (only land units capture; ships carry heavy guns and supplies along coasts; aircraft scout and strike but must come home) and supply (missiles are scarce, aircraft need airstrips or carriers, ships need ports).

### Damage
- **AP rounds** trace through the block grid. Each block's armor is scaled by the impact angle (`thickness / cos(angle)`). If penetration is greater, the block takes damage and the shell keeps going with the remaining penetration. At steep angles, shells ricochet.
- **HE rounds** explode on impact. Damage falls off with distance, and armor reduces it.
- When blocks are destroyed, the grid checks what's still connected. Pieces cut off from the main body become separate physics debris.
- Losing key blocks has effects: no driver means the vehicle is disabled, no engine means no power, and a destroyed ammo rack can cook off.

### Crew
- Three seat types: **Driver** (drives), **Gunner** (aims and fires the guns in its turret, or hull guns from the hull) and **Commander** (high-zoom periscope; AI gunners lock on faster and steadier with a commander aboard).
- Each gun is fired by a gunner in the same turret, otherwise the nearest gunner anywhere, otherwise the driver. A design with only a driver seat still works: the driver aims everything.
- Every seat starts with an AI crew member. The player takes over a seat (1/2/3 switch seats). With the player aboard, the AI gunner **follows the player's aim** by default; **weapons free** (G) lets it pick its own targets.
- AI gunners pick the nearest visible enemy (vehicles first, people if much closer), lead moving targets, start a little off and settle in, and choose AP for vehicles, HE for people.
- A destroyed seat takes its crew member with it. If it's the player's seat, the player dies.

### On foot
- **First person.** It gives a proper shooter feel without needing an animated character model yet.
- Weapons: **battle rifle** (automatic, lethal to people, sparks off armor) and **AT rocket** (slow, drops, about 280 mm shaped charge that blows up inside). Both use the same shells and damage rules as vehicle guns. Customizable infantry weapons come later, built from parts like vehicle guns are.
- **Welding torch:** repairs damaged blocks and rebuilds destroyed ones exactly as designed (shown as blue outlines while the torch is out). A block can only be rebuilt where it attaches to something, so you rebuild from the inside out. Rebuilt ammo racks start empty.
- **Supply points** rearm and refuel parked vehicles, and heal and restock people. This is the seed of the logistics network.

### Interiors
- **Walking on moving vehicles.** Standing on a vehicle, the player moves in its frame: the deck carries them as it moves, rolls and turns (and turns them with it), and their walking is relative to the deck. Stepping or jumping off, they keep its speed.
- **Crew stations.** On foot, E next to a seat takes that exact seat (walk to the gun you want to man). Getting up inside a big vehicle puts you on the floor beside the seat, if there's room.
- **Interior parts** (Interior tab): **Doors** (2×4, slide open for anyone walking up, shut behind them, watertight when shut), **Stairs** (a walkable flight up one cell), **Ladders** (push toward one to climb, back to go down, Space to let go), **Lamps** (the 18 nearest the camera light up). **Glazing** panes are now see-through.
- Rooms need about 4 cells (2 m) of headroom and doorways 2 cells wide to walk through. The **command post** by the depot is now a walk-in building with all of these.
- **Fire.** Fuel, engines, generators, ammunition, propellant, missile motors and electronics can catch fire when hit and not destroyed. A fire burns its block down, spreads to flammable neighbors, and burns out after about 30 s (18 s with crew aboard fighting it). Water inside the hull puts it out, and so does the welding torch played on it. A block that burns away goes up as if it were shot: fuel bursts and ammunition cooks off. The HUD warns while anything's burning.
- **Flooding you can see.** Each flooding compartment shows its water surface, rising as it fills.
- **Hidden machinery.** Blocks walled in on every side by solid plate aren't drawn (they reappear as soon as a neighbor is shot away).
- **Every fitting works** (nothing is just for looks):
  - **Periscopes** spot 15% further each (up to two). **Antennas** carry a console's orders 1 km further each (up to three).
  - **Toolboxes and stowage racks** let the crew patch damaged blocks once nothing has hit the vehicle for 8 s (3 HP/s each, up to three). **Spare track links** let them refit a lost track or wheel every 20 s (10 s with two sets). Neither rebuilds anything else: that's still the welder's job.
  - **Vents** make fires burn out 15% sooner each (up to three).
  - **Smoke launchers** (Z) throw a screen 22 m ahead that nobody can see through for 40 s; AI crews fire theirs when they've been hit hard. Reloaded at supply points.
  - **Headlights** light the way and the **searchlight** follows the aim (H toggles both). **Exhausts** smoke under load.
  - **Hatches** are ways in and out: E at a hatch takes the seat nearest it, and you get out through it. **Grab handles** climb like ladders. **Railings** stop people walking off an edge.
- **The Trident** is walkable inside: in at the door in the back of the bridge block, up the ladder to the bridge (the wheel, console and commander's seat are at the front window, under the raked windscreen).

### Buildings
- **A design with a Foundation on its bottom row is a building.** It needs no driver, engine or wheels, stays exactly where it's put (anchored, nothing shoves it), and otherwise works like any vehicle: crew, guns, power, fire, fittings, interiors, the tactical map (it takes attack and rules-of-engagement orders, ignores move orders). Its guns need a Gunner Seat. Pieces shot loose from the ground fall away. **Concrete** (Structure, with all the shapes) is the heavy, cheap, blast-resistant wall material.
- **Interior items that work** (on buildings and vehicles alike):
  - **Bunk:** E to rest. You're healed, and when you fall you come back at your bunk instead of the depot, while it stands.
  - **First Aid Station:** heals anyone standing near it (15 HP/s).
  - **Weapon Locker:** restocks your rifle and rockets.
  - **Workbench:** a repair bay. Your vehicles parked within 14 m are patched up and have shot-away blocks rebuilt, one every 3 s. On a truck, a repair truck.
  - **Supply Crates:** a supply point. Your vehicles parked within 14 m are rearmed and refuelled, and people restock. On a truck, a supply truck. They burn and blow up if hit.
- **Why build a fort: heavy weapons and a steady mount.**
  - Every gun on a building spreads 40% less.
  - **Heavy weapons** fire at full rate from a building. A land vehicle can carry one but can only fire it stopped with two or more **Stabilizers** braced against the ground (they swing down when it stops), and any vehicle reloads it at half the rate and spreads it twice as much. Ships count as braced (still half rate); aircraft can't fire them at all.
  - The heavy weapons: the **420 mm Siege Mortar** (3×3×3, high-arc only, a 13 m blast, kilometers of range, from HE magazines), the **Heavy Railgun** (3×3×3, 120 mm slugs at about 10 km/s through 700 mm of armor, 150 MJ a shot), and the **Laser Battery** (3×3×2, point defense and anything else out to three or four kilometers, 25 MW while firing).
  - **The two big building weapons are for the sky and for lobbing:**
    - **128 mm Heavy Flak** (anti-aircraft only): it fires nothing but flak, and its crew never shoot it at the ground; with no aircraft up they keep it raised, watching the sky. Its crews pick out aircraft 7 km away; with eight Heavy Barrels its shells leave at about 820 m/s, burst within 6–7 m of an aircraft (bigger planes set them off further out) and fill 14 m of sky. 88° elevation, a shot every 3.5 s, fed from the new **Flak Magazine** (2×2×2, 192 heavy flak shells). Vehicles can approach a flak site safely: only its light guns fight them.
    - **160 mm Heavy Mortar** (one cell, two Heavy Barrels): lobs a 40 kg bomb at 45–85°, out to about 5–6 km, every 6 s, with a 6 m blast. Its crew picks the charge: full charge for far targets, fewer bags for close ones (down to a sixth), so the bomb still comes down steeply at about 70° instead of sailing over. Crews look out to 4.5 km. (The siege mortar picks its charge the same way.)
- **Fortification kit** (drawn from real bunkers, flak towers, coastal casemates and modern forward bases):
  - **Materials:** concrete shows the marks of the timber boards it was poured against (plank seams, a line at each pour, tie holes); **Earth** grows grass over its tops and gentle slopes and shows bare soil down steep sides, for banks against bunker walls (it soaks up blast: HE does half damage); **Corrugated Steel** for huts, sheds and guard-tower roofs. All with shapes.
  - **Field kit:** **Sandbags** (three courses of bags, stops bullets and splinters), the **Barrier Basket** (2×3×2, an earth-filled mesh basket, the walls of a modern base), **Barbed Wire Coil**, the **Camouflage Net** (5×1×5, no collision, takes the paint job), the **Armored Cupola** (3×2×3, a steel dome with vision slits, counts as two periscopes), **Steel Post** (tower legs, masts, net poles) and **Chain-Link Fence**.
  - **Paint:** natural materials and field stores (concrete, brick, timber, tiles, earth, sandbags, baskets, wire, posts, fences) never take a paint job; it goes on the guns, steelwork, nets and corrugated sheet.
  - **No medieval battlements on modern forts:** parapets are solid walls with a sloped top, notched where a gun's barrel or racks reach them.
- **Examples:** the **Pillbox** (dug into an earth bank, a 37 mm firing through a splayed slit, chamfered roof, an armored cupola, a sandbagged trench to the door, wire in front; bunk, locker, first aid), the **Flak Nest** (a 40 mm in an eight-sided sandbag pit in an earth bank, radar and searchlight on the sandbags, wire all round), and the **Outpost** (a modern forward base: barrier-basket walls round a compound with a gate between two sandbagged guard towers, wire outside, camouflage nets over the supply crates, a radio mast and floodlight; in the concrete command building bunks, locker, first aid and a workbench, and stairs to an AA gun behind sandbags on the roof), and two fortresses for the heavy weapons:
  - **Siege Fortress**: a two-storey concrete bastion 12 m square, half buried in an earth glacis, with a solid sloped parapet round its terrace and two armored cupolas, a sandbagged way in and wire all round. The 420 mm mortar stands on the chamfered top roof behind a parapet, fed by a hoist (an ammo feed column) from the magazine hall on the ground floor. A flak gun on each terrace corner. Crew quarters, lockers, first aid and a workbench on the ground floor; stairs up to the command room with the console and windows all round; a ladder from the terrace to the mortar.
  - **Coastal Citadel**: a 17 m sea fort. Two heavy railguns in armored turret houses (they turn with the guns), behind a sloped parapet notched for their barrels, face the sea; behind them a 16 m tower with a ladder inside carries the laser battery on a railed platform. A close-in gatling on each corner and twelve missile cells in the deck. Below decks: two fusion reactors, a gallery of twelve capacitors, the command bunker, quarters, a workbench and supply crates, and stairs up to the deck.

  - **Flak Tower**: a three-storey bare concrete keep, 12.5 m square and 10 m high, built to close the sky, with a solid sloped parapet round the roof. A twin 128 mm heavy flak turret on each corner of the roof, on its own raised platform, with side shields and a flak magazine; each is fed by a hoist (a feed column through the roof) from another magazine on the top floor. A gallery on the front and back of the top floor, carried out on sloped corbels, has two 40 mm flak guns each behind a solid parapet. Inside: shelters with bunks, lockers and first aid on the ground floor; supply crates, a workbench and a locker on the first; the command room with the console and windows all round on the top; stairs between the floors and a ladder onto the roof; radar, searchlights and an antenna between the turrets.
  - **Mortar Battery**: four 160 mm mortars on concrete plinths in a sandbagged pit, each in its own bay between sandbag revetments, with ready racks beside it and an earth bank outside. An ammunition line under the floor runs from every mortar back to the magazine bunker (four HE magazines). The bunker and the crew dugout either side of it (bunks, lockers, first aid, a workbench, supply crates and the fire-direction console) are buried under a grassy mound, entered from the pit, with a periscope, radar and antenna poking out of it. A way into the pit on each side, wire across the front.

  The **Juggernaut** is the vehicle answer: a tracked siege mortar carrier with four stabilizers. On the range, your outpost stands east of the depot with the siege fortress behind it; east of the lane, on ground levelled out of the hills, stand the flak tower, the mortar battery and the coastal citadel above the beach. An enemy pillbox and flak nest wait down range.

### Ground you can change
The first step of terrain and industry: the island's ground is no longer fixed.
- **Craters.** Any blast near the ground (not flak) digs one: a bowl with half its earth heaped in a rim round it; the rest is thrown far. Size follows the blast and how high above the ground it went off: a 76 mm shell scoops a hollow about 3 m across and 40 cm deep, a 160 mm mortar bomb a pit 9 m across and 1.5 m deep, a bomb one 10 m across and 2 m deep, the 420 mm siege mortar a hole 20 m across and 4 m deep. Nothing digs more than 8 m below the ground as it was (bedrock).
- **Earth slumps.** It can't stand steeper than about 48°: after every change, any steeper step slides until it can. Earth is never made or lost by digging, piling or slumping (craters throw half theirs away).
- **What it changes.** Shells, wheels, tracks and gunners' sight lines all use the changed ground at once: a tank in a crater or behind a berm is hull-down, one driving into a crater drops in, a parked vehicle wakes and settles when the ground goes from under it. Anything dug below sea level fills with water. Freshly turned earth is drawn as dark raw soil, on the tactical map too.
- **Buildings hold their ground.** The ground under buildings and range structures is locked: craters stop at their walls.
- **The shovel** (4, on foot): left click digs where you look, up to 3.6 m away, and the earth goes on your shovel (2 m³); dig on with it full and it's thrown ahead of the hole as a parapet. Right click piles what you carry where you look. About 0.5 m³ a second: a foxhole in about ten seconds, a pit for a tank in a minute or two.
- **The dozer blade** (Mobility, 3×2×1): mounted across the front with its bottom row level with the tracks or wheels. K (driver) lowers it: driving forward, it cuts 25 cm below the tracks and heaps the earth just ahead, where the blade cuts it again as it comes on, so a heap builds in front and is pushed along. Every pass goes deeper as the vehicle drives down into its cut: ramps, trenches, firing pits. Raised, it rides 30 cm above the tracks and only shifts earth that's higher than that. Pushing earth drags: 12 kN for every m³ a second it moves, up to 0.4 g, so a big heap slows you to a crawl. The blade takes everything above its edge in the strip it sweeps, the heap it is pushing too, so the heap goes on ahead whole, and what spills off its ends makes berms along the cut. It doesn't collide with the ground (it cuts it), but shells hit it like 35 mm of armor. The builder warns if a blade is too high to reach the ground.
- **The Mole** (example): an armoured dozer, a tracked hull with three blades 4.5 m across (wider than its tracks, so it can drive down into its own cut), a 37 mm turret, toolboxes, spare links and a searchlight. One waits by the command post.
- **How it's drawn.** The island is 8 × 8 tiles of 64 m, each its own mesh and height map: a change redoes only the tiles it touches, their collision at once and their meshes a few a frame.
- Next: resources in the ground, then machines that mine them.

### Mobility
- Wheels and track segments both use raycast suspension. Wheels steer; tracks skid-steer.
- Engine power and vehicle mass set acceleration and top speed.
- Fuel tanks feed the engines. An engine with no fuel connected gets a warning.
- The builder works out what a design is from its parts: wheels or tracks make it a **land vehicle**, ship propellers make it a **ship**, and ballast valves make it a **submarine**.

### Sea
- **Ships float on sealed air.** Armor and machinery only float by their own steel, so what keeps a ship up is the empty space its watertight hull encloses. The builder finds every sealed space (a **compartment**) by flooding the grid from outside. Frames, feeds, propellers and all the machinery inside let water past; armor, the turret ring, ballast valves and torpedo tubes don't.
- The builder shows the **waterline**, draft and freeboard, how many compartments the hull has, and whether it stays up with any one of them flooded.
- **Flooding:** a destroyed hull block below the waterline is a hole. Water comes in faster through more and deeper holes, and never rises higher than the sea outside. The ship settles, trims and lists as compartments fill. If enough of them flood, it sinks. **Bilge pumps** clear water, but can't beat an open hole: weld it shut first. Engines stop when the water inside reaches them.
- **Ship propellers** push along their arrow, but only under water. **Rudders** steer, and work better with speed and propeller wash; turned on their side they're **dive planes**. Ships keep the speed set on an **engine telegraph** (full astern to full ahead), so the player can leave the wheel and man a gun.
- **Submarines:** a compartment touching a **ballast valve** is a ballast tank. The player orders a depth and the boat floods and blows its own tanks and works the planes to hold it. A design that can't dive with its tanks full, or can't surface with them blown, gets a warning.
- **Torpedoes** (fired from tubes and fed from torpedo racks, from any seat) drop in, settle just under the surface, turn onto the bearing the player aimed at, and run straight. They go off against a hull or passing just under the keel, and blow holes below the waterline. Shells that hit the sea splash; HE goes off on the surface; AP shells dive a few dozen meters, slowing fast.
- **Ships look like ships** (drawn from real warships: modern destroyers, battleships, submarines and patrol craft):
  - **Hull shapes:** example hulls have a flat bottom with chamfered bilges, a sharp V bow (long half-slope pieces stood on edge, closing in one cell for every two), a transom stern, and a raised forecastle where it suits; the submarine's hull is rounded and tapers to a blunt bow and a tail cone round the shaft.
  - **Fittings** (Sea): **Funnel** (3×6×5, raked, louvres and a dark cap), **Lattice Mast** (3×12×3, platforms, yardarm, antennas, navigation lights), **Pole Mast**, **Ship's Boat** (a rigid inflatable in its cradle under a davit), **Life Raft Canisters**, **Anchor**, **Bollards** and the **Anchor Windlass**. The **Array Radar Face** (5×5×1, eight-sided, flush on a superstructure wall) works as a search radar.
  - **Big armor blocks join the hull surface:** hull plates and belt armor are drawn as part of the seamless hull, so a battleship's paint job runs continuously over it with grey decks, a black boot-top along the waterline and anti-fouling red below, like any hull.
  - **Examples:** the **Corsair** (20 m patrol boat: V bow, wheelhouse with a raked windscreen and a mast, life rafts, bollards, anchors), the **Trident** (now a 64 m missile corvette: raised forecastle with the railgun and launch cells, a bridge block with four array faces, a lattice mast with a turning radar, two funnels, boats, the laser aft and a clear stern deck; 54 km/h), the **Barracuda** (17.5 m coastal submarine with a rounded hull, tall fin with diving planes and a cross of tail planes) and the **Colossus** (bridge windows, rounded funnel, two lattice masts, boats, life rafts and bollards).
- Land vehicles that drive into deep water mostly sink (their blocks hold up about a third of their weight) and stall once the engine is under. People swim.

### Air
- The builder works out what an aircraft is from its parts: wings and propellers or jets make a **plane**, a rotor makes a **helicopter**, lift fans or upward jets make a **VTOL or drone**, and enough gas cells make an **airship**.
- **Every wing panel and control surface lifts and drags where it sits**, depending on its angle to the airflow, and stalls past about 17°. A swept edge (a panel cut corner to corner) has half a panel's area. A plane's stability comes from its shape: wings that lift just behind the center of mass are stable, too far behind is nose-heavy, and ahead of it flips. The builder shows stall speed and top speed, and warns about each of these, about missing control surfaces, about landing gear the plane would tip off, and about a takeoff run longer than 600 m (worked out from the stall speed and the push, so a heavy jet with strong engines isn't warned for needing 190 km/h).
- **Control surfaces map themselves** from where they are: at the wingtips they roll (ailerons), on the tailplane (or canards ahead of the wing) they pitch (elevators), standing up on the fin they turn (rudders). How hard a plane can turn depends on their size, how far out they sit, and the airspeed.
- **Tailless aircraft fly on elevons.** When elevators far from the center of mass would give less than half the pitch that all the flat control surfaces could (a delta or flying wing with no tailplane or canards), the trailing-edge surfaces behind the center of mass become elevons: they pitch by how far back they are and roll by how far out, each at 70% of the dedicated role. With no rudder at all they also split open as drag rudders, turning the plane with 35% of their aileron force.
- **Thrust vectoring.** A swivelling nozzle (20°) adds its jet's push × sin 20° × its distance behind the center of mass to the pitch authority (and to yaw for the round one), independent of airspeed, so a vectoring jet turns hard and climbs steeply even when slow. The builder counts it at take-off speed in the "can lift its nose" figure.
- **Stealth.** An aircraft's signature is the share of the usual range at which it's spotted and at which radar missiles lock on: 1 − 0.67 × (share of its body's outside that is radar-absorbent skin) + 0.06 for every missile or bomb rack with a face in the air, between 0.33 and 1. Within 800 m anything is seen. Wing panels, wheels, small fittings and the stores themselves don't count toward the skin. Only aircraft have a signature.
- **Air runs nose to tail across every wing piece** lying flat or standing upright, whichever way round the piece itself is turned (cut-edge pieces often lie with their own axes sideways). Before this, some fin edges on the existing designs made no lift in the game.
- **Propellers come in two sizes:** the 2.6 m Air Propeller and the 3.4 m four-blade, whose bigger disc pushes about 40% harder from standstill on the same power.
- **Forgiving pilot assists:**
  - Planes fly toward where the mouse points. The assist banks into turns, only as steeply as the wings can hold the weight, levels the wings on target, and won't pull into a stall. W / S set the throttle, and A / D roll by hand.
  - Helicopters and drones move at the speed you ask for, stop and hover when you let go, hold their height, and turn to face where you look.
  - Airships hold the height you order by venting and topping up gas, and use the telegraph like ships.
- **Engines share their power** between everything they turn: air propellers (strong when slow, fading with speed), rotors and lift fans (momentum theory). **Jets** push on their own, at any speed, and only need fuel. **Gas cells** lift 20 kg each. That's far more than real gas at this size, so airships stay buildable.
- **Drones** are flown by remote from a **Drone Core**: the player stays standing where they are (and can be shot), and losing the drone costs no one.
- **Weapons:**
  - **Bombs** (250 kg) hang in bomb racks and fall with the plane's speed; a bombsight diamond shows where they'll land.
  - **Missiles are built from parts** lined up on a rail: rocket motors (push and burn time), warheads (blast), fins (how hard it turns) and a seeker on the nose (optical flies to the crosshair; radar locks on to the enemy aircraft nearest it and chases it). The parts leave the vehicle when fired, and supply points build new ones.
  - The **40 mm autocannon** fires three rounds a second and elevates to 85°. **Flak** shells burst near aircraft, or at the range the gun is aimed at, in a puff of black smoke. Q cycles AP, HE and Flak.
- The test range has an **airstrip** cut through the western hills and a **helipad**, both of which rearm aircraft. A target plane flies circuits round the island, a helicopter hovers over the eastern hills, and an airship floats off the north-east coast.

### Machines of scale
- **Big blocks** fill a box of cells and count as one block: one health pool, placed, mirrored, destroyed and welded back whole. They let a 300 m hull be built from hundreds of pieces instead of hundreds of thousands. The set so far:
  - Hull plate (4×1×4), heavy armor block (2×2×2) and belt armor (4×4×2, 340 mm).
  - Marine turbine (2×2×3, 6 MW), fuel bunker, heavy track, and the great screw and great rudder for big ships.
  - 203 mm and 406 mm breeches with heavy barrels, AP and HE shell magazines.
  - Ballast block (11 t of lead) and gas envelope (lifts 1.3 t).
- **Collision on big machines is kept cheap.** Solid cells merge into as few physics boxes as possible, in groups, so a hit only rebuilds its own group. Machines that move collide with their slopes, wedges and corners as whole cells (they ride on wheel rays, tracks or water, so slopes only matter in bumps and crashes): a tank is 18 shapes instead of 56. Buildings keep exact slopes so their ramps drive smoothly. On a section 32 cells (16 m) across or more the groups are twice as big: the Colossus went from about 3,200 collision shapes to under 1,300. Its turrets' colliders catch up with the guns a few times a second rather than every physics step, because every collider that moves makes the physics engine rebuild the whole ship's shape.
- **Wheels and floating, cheaply.** A wheel's suspension ray tests the island's height grid directly unless another machine, a ramp or a house is near enough under it to matter; that's decided wheel by wheel, so a column of tanks side by side still takes the cheap test. Floating works on bricks of hull: a boat of more than a few hundred cells uses 1 m bricks (a patrol boat went from 2,270 bricks to 339) and the biggest ships bigger ones, about 2,500 at most.
- A big block turns with the rotate keys like any other. The ghost shows its whole box, and it only fits if every cell in the box is free.
- **The Colossus** is the example: a 300 m battleship of 51,000 t, with a watertight bulkhead every 20 m, twelve turbines on four great screws, a bridge tower, and two twin 406 mm turrets. It's too long for the buoy ring, so ships over 80 m start (and resupply) at a **fleet anchorage** further out to sea.
- Big ships steer the same way small ones do, but the rudder pushes through the water's resistance to turning, so a 300 m ship still comes round in a few minutes.
- **Big machines bristle with weapons.** The Colossus carries twelve 406 mm guns in four triple turrets (the inner two raised on barbettes to fire over the outer ones), twenty-four 203 mm guns in twelve twin turrets down her sides, forty-eight 40 mm flak guns in twenty-four mounts, eight torpedo tubes at the waterline and eight radar missiles. Her bow tapers to a point, and her bridge is stepped. The Zephyr airship carries a flak turret on top of its envelope, four guided missiles and eight bombs.
- **Rules that make a lot of guns workable:**
  - Every turret has its own gunner. With gunners following the player's aim, one click fires every gun that has come round onto the target. Guns still turning hold fire.
  - A gun never fires into its own ship: if the hull, a turret or the superstructure is in its line of fire, it holds fire (the HUD says how many guns bear).
  - Anti-aircraft guns keep their own watch. While enemy aircraft are up, guns with flak engage them (out to 2.5 km) and the rest stay on ships and vehicles.
  - F fires torpedoes on anything with tubes; X fires missiles.
  - The HUD shows one line per kind of gun. A broadside's sound, muzzle effects and camera kick are capped so it stays readable.

### Big battles (performance)
The goal is hundreds of vehicles and thousands of shells in the air at once, on an ordinary gaming PC. What makes that possible:
- **Shells are plain data.** Each shell is a few numbers in a list, not a node. Every tracer in the world is drawn in two batches (streaks and trails, and the glowing heads), refilled each physics step. Far away, tracers are drawn slightly thicker than they really are so they stay visible.
- **Shells don't ask the physics engine where they are.** Calling into the engine from C# costs several microseconds, and a battle would make tens of thousands of calls a second. Instead:
  - The ground is the island's height grid, tested exactly in C# (`HeightField`).
  - Vehicles, structures and wrecks are filed in a flat grid of 48 m squares every step (`SphereGrid`), so a shell only looks at what's near its path. Those are then tested block by block, as before.
  - The engine is only asked near people and pop-up targets, or near solid scenery that isn't the ground (ramps, crates).
- **Wheels** on open ground test the height grid too; near other vehicles or scenery they use the engine as before.
- **Parking.** An AI ground vehicle that has sat still with its brakes on for a moment (and is well away from the camera) is frozen in place. It costs the physics engine nothing until it's hit by a blast, damaged, given an order, or the camera comes close.
- **Gunners think less often far away.** Within 500 m of the camera they aim and decide every physics step; out to 1.5 km every other step; beyond that every fourth (in bigger steps, so they turn just as fast). Target picking only looks at vehicles in reach (through the grid), nearest first, and stops after a few line-of-sight checks. Gunners spread their target checks out so a hundred vehicles don't all look round on the same step. Big naval guns (150 mm and up) look for targets out to 3 km.
- **Shared looks.** Vehicles built from the same design share their meshes. A vehicle gets meshes of its own only for parts of it that get damaged.
- **Far models.** Each hull, turret and gun also has a one-piece low-detail model: plating as flat panels, other parts in simple shapes, in their own colors. Past a distance that grows with the vehicle's size (about 160 m for a tank; things over 8 m across switch sooner for their size, about 300 m for a fort), the detailed batches switch off and the far model shows instead, so a distant tank costs about 3 draw calls instead of dozens. Looking through a zoomed sight stretches that distance, so what you're zoomed in on keeps its detail. Far models are rebuilt after damage, at most every few seconds and only while they're being looked at.
- **Far models by the chunk.** A section more than 16 m long (a big ship's hull, a long wall) gets a far model for each 8 m chunk instead of one for the whole, and each chunk switches at about 280 m on its own. The far end of a 300 m battleship is drawn simply while the end you're on stays detailed, and damage only redoes the far model of the chunk it hit (the whole hull used to be redone, a stall on the biggest ships).
- **Detail by size.** Small parts (under 14 cm: bolts, rails, handles) and small fittings (hatches, periscopes, ladders, stairs, seats, loaders, feeds, crates) are drawn out to 90 m; interior items (bunks, lockers, first aid, workbenches, lamps, consoles) out to 45 m. Neither casts a shadow, and neither is in the far models. In the Flak Tower that leaves about a third of its batches casting shadows, and past 90 m drawing a third of them.
- **Cheaper sun shadows.** The sun's shadows use two splits instead of four, out to 200 m: everything that casts a shadow is drawn once per split.
- **Effect budgets.** Every effect asks how much detail it's worth where it is: the full effect close up, a flash and a little smoke further out, only the sound beyond that. A crowded scene shrinks those distances. Only 24 flashes of light can be lit at once, and only near the camera. Effects reuse their meshes, materials and curves instead of making new ones each time.
- **Measuring.** F3 shows frame rate, draw calls, counts (vehicles, far models, parked, shells, tracer pieces, effects, lights) and how many milliseconds go to shells, explosions, driving, AI gunners, ships, aircraft, effects and mesh rebuilds. F8 on the range starts a **battle drill**: about 100 vehicles in two armies (tanks across the firing lane, patrol boats at sea, planes and helicopters overhead). F8 again starts the big drill, about 200 with a battleship on each side, and once more clears it.
- **Benchmark** (headless, the core parts only): 200 tanks and 3,000 shells in flight take about 3.4 ms a step to check against the vehicles (7.2 ms testing every vehicle for every shell, plus 600,000 engine calls a step that the old way also made to read vehicle positions) and 4 ms against the ground in hilly country. 1,400 wheel rays on open ground take 0.45 ms.
- **The driving camera** starts at a distance that suits the machine (about 13 m for a tank, about 200 m for a 300 m battleship). The wheel brings it in as close as you like, but it always stays outside the machine's own box, whichever way you look (close beside a long ship, past its stern from behind). Over water it never dips under the waves: looking up lifts the point it circles instead. A machine's size for this, for the map and for hit checks counts how far its turrets can actually swing, not their distance from the middle twice over (that made a battleship's size about 425 m instead of 153).
- **Haze** is thickest at sea level and thins as the camera climbs (at 300 m it's about a third), so from the air the island stays clear below you while the horizon stays soft. Below the horizon the sky is the far sea in haze, and the sea reaches 12 km, so there's no grey band at the edge of the world from up high.
- **Baked chunks.** All the parts in a 16-cell chunk that share a material and a detail tier are copied into one mesh, already in place: one draw call per material (and one per shadow split) instead of one per kind of part. Normals turn with the parts, and the chip marks come along. Machines of the same design share the baked meshes. Hits redo only the chunk they land in.
- **Water only where there's water.** A vehicle works out buoyancy, drag and flooding only when the lowest corner of its box is within half a metre of the sea. Every tank on the island used to do the full per-brick sums every physics step; on the owner's PC that was most of the battle drill's frame.
- **No catching-up spiral.** When a frame takes too long, the physics runs at most 3 steps to catch up (it was 8). Below about 20 FPS the battle slows down a little instead of every frame doing eight steps' work and the frame rate collapsing (the drill sat at exactly 7.5 FPS, 60 ÷ 8).
- **Optimized C# in every build.** The project asks for optimized code even in the Debug build the editor runs, so the JIT optimizes the game's hot loops.
- **Benchmark runs.** Started from the command line (`godot --path . --maximized -- --bench=deck --seconds=45`), the game skips the builder, sets up a scene on the range and plays it by itself: **idle** (the Warden at the depot), **deck** (the Colossus at the anchorage, live fire from 5 s), **jet** (the Falcon takes off and circles at about 400 m), **drill** and **bigdrill**. Each second it writes the frame rate, the renderer's counts and the milliseconds per frame in each part of the game to `bench.csv`, takes screenshots (start, middle, end, and the slowest moments), writes `summary.txt` and quits. `--out=<folder>` says where (otherwise the game's user folder, under `bench`); `--fullres` draws every pixel.
- **Big screens.** The HUD was laid out for about 1080 lines; on a taller screen it's scaled up to match (1.75× at 4K). The 3D world is drawn at about 1150 lines and sharpened up to the screen (FSR 1). A 4K window has about four times the pixels to light, fog and shade, and on most cards that costs more frame rate than the extra sharpness is worth. F4 switches to drawing every pixel and back; F3 says which is on.
- **Not yet:** simplified far-off battles with no physics at all, and running the shell checks on several CPU cores. Both are planned once fleet command makes battles bigger than the island.

## Campaign plan (decided with the owner)

| Question | Decision |
|---|---|
| First campaign | **One planet.** Space and other planets come later and plug into the same campaign. |
| World | **One seamless map** you can drive, sail and fly across, about **20 × 20 km**: an archipelago with open sea between the islands, so land, sea and air all matter. Full detail around the player; units far away still move and fight, simplified on the same Core rules, and switch back to full detail as you come near. |
| Enemy | **One rival faction** fielding ready-made designs (like the examples, with variations), getting stronger as it researches. More rivals, and an AI that designs its own machines, come later. |
| Tech | **Hybrid:** eras as tiers (WW2, Cold War, modern, future), with branches inside each (armor, air, naval, artillery, energy weapons). Enough research in an era opens the next; which branches is your choice. Salvaged enemy wrecks and captured sites jump you ahead in that branch. |
| Victory | **Take their last base.** Losses are setbacks; a side is out when its last base falls. |
| Resources | **About 8:** steel, aluminium, copper, rubber, fuel, explosives, electronics, and a rare one (uranium and rare earths) for reactors, railguns and lasers. A design costs the resources its blocks are made of, so designing well is also designing cheaply; the builder shows the price live. |
| Supply | **Hybrid:** real convoys (trucks, cargo ships, transport planes) you can see, escort and ambush near you; far away the same flow is worked out along the routes on the map. Cut a route by taking or destroying its depots and bridges. |
| Bases | **Capture sites, build around them:** each island has sites worth taking (ports, airfields, mines, towns); once you hold one you can build your own structures around it. Plus **field equipment** for the front: a **forward depot** (a supply truck unfolds into one: rearm, refuel and repair near the front, fed by convoys), a **field airstrip** (steel matting) and a **field radar / spotter post**, and **binoculars** for the soldier to call things in on what they mark (see below). |
| Production | **Design, prototype, produce.** Design anything in the builder; its price and build time show live. The first of a new design is built at a **workshop** (by its crew, or faster if you weld it yourself) for extra cost, so you can test it and fix it; once it has a working prototype it can be **mass-produced**. **Specialised sites:** vehicle bays build land machines, hangars at airfields build aircraft, shipyards on the coast build ships (a giant dry dock for colossal ones), so ports and airfields are worth fighting for. Build time grows with weight and complexity. **Refits:** change a design and bring units in to upgrade, paying only the difference. Factories are **ready-made buildings** in set sizes to start with; factories built from blocks come later. The rival uses the same system. |
| Call-ins | Through **binoculars** you mark a spot and call in: an **artillery strike** (your mortars, rocket artillery and ship guns in range), an **air strike** (ready aircraft at your airfields fly out to it), a **recon flight** (reveals the area for a while) or a **supply drop** (ammo, fuel or a field depot crate). |
| Your role | **Soldier and commander:** you fight on foot or in any vehicle, and command too (orders on the tactical map, call-ins, what the factories build). AI commanders run the rest of your side's units while you're busy. |
| Start | **A foothold island:** a port, a workshop, a few basic WW2-era designs and some resources. The rival holds the far side of the archipelago. |
| Length | **About 10 to 20 hours**, from WW2 kit to modern jets and missiles, with a speed setting to make it shorter or longer. |

**Build order** (each step playable on its own):
1. **The world:** a seeded 20 × 20 km archipelago (6 to 10 islands, sea between them, roads), with sites on it (ports, airfields, mines, oil wells, towns), streamed in tiles around the player; units far away moving and fighting on the simplified rules. *First pass built: the geology (see "The world: geology"). Next: roads, then sites, then units far away.*
2. **Economy rules in Core:** the 8 resources, what each block costs, what sites produce, stockpiles, supply routes (convoys near you, worked out along routes far away). Tested.
3. **Production:** the workshop for prototypes, vehicle bays, hangars and shipyards with queues, refits, and the price and build time in the builder.
4. **The rival:** one AI faction with designs for each era and a strategy (expand, defend, attack, raid supply lines).
5. **Tech:** eras with branches, research labs, salvage and captured sites.
6. **Field equipment and call-ins:** the forward depot, field airstrip, radar post, and binoculars.
7. **The campaign itself:** start, capturing sites, victory, saving and loading, the speed setting, and opening missions that teach by doing.


### The world: geology (step 1, first pass)
Asked for by the owner: "for a first round we create geologic things like mountains, valleys and canyons". Reached from the builder's **WORLD** button: you drive your design there instead of on the range, starting at the start site.
- **The archipelago** (`src/Core/World.cs`, `WorldGen.cs`, tested): ten islands on a 20 × 20 km sea, made from a seed (seed 1 for now; the same seed always makes the same world), each a bent ellipse with a peninsula, roughened coasts and a shelf falling away to deep water 190 m down. Coasts are beaches or cliffs by stretches. Placed by role: yours in the south-west, the rival's in the north-east, the mountains between.
  - **Alpine** (the big one in the middle): a range of granite peaks to about 1,050 m with snow above about 840 m. **Glacial valleys** with U-shaped walls run down from the ridge; some are **fjords**, the sea reaching a kilometer or more inland between walls hundreds of meters high. Two valleys meet at a **pass** (about 340 m) low and gentle enough to drive over.
  - **Canyonlands**: a sandstone plateau about 300 m high. A **main canyon** about 200 m deep winds across it in meanders to the sea, with three **side canyons** and three **slot canyons** (2 to 5 m wide, up to 35 m deep, twisting, dropping into a bigger canyon by a steep pour-off). The rock lies in **layers** 32 m thick, each a cliff over a ledge, at the same heights everywhere, so canyon walls, the plateau's stepped edge, **mesas** and **buttes** all show the same bands. Walls wander, with alcoves and side ravines.
  - **Volcanic**: a basalt cone about 750 m high with a **crater** about 180 m deep, a smaller cone on its flank, old lava flows, and a **breach**: a gorge from the crater floor out through the rim and round the flank to the sea, the way to drive in.
  - **Highlands**: moorland hills to about 300 m worn into branching river valleys.
  - **Foothold** (yours) and **Stronghold** (the rival's): rolling downs to 150-200 m with long beaches and a few river valleys; the rival's has a central massif.
  - **Islets**: three cliff-girt rocks with **sea stacks** round them, and a low sandy cay.
- **How it's made**: the islands' shapes and the valleys are worked out at any point; then rain wears the land (`Erosion.cs`: a few hundred thousand drops run downhill over a 20 m grid, cutting gullies and leaving fans; the wear fades out toward the sea so coasts keep their cliffs and beaches); then the canyons are cut sharp; then fine roughness. So the ground can be sampled at 1 m near you and coarsely far off and the two agree. Generating takes 2-3 s, in the background while you're in the builder.
- **Names**: every island, range, peak, pass, valley, fjord, canyon, slot, mesa, butte, volcano, crater and stack has a made-up name (syllables, `PlaceNames.cs`), shown on the map.
- **The start site**: a stretch of your island's coast levelled for the supply pad, a 600 m airstrip, the helipad and the command post, behind a curved beach, with a round dredged harbour off it (24 m deep at the ship spawn and sea depot, 40 m at the anchorage).
- **What covers the ground** (`WorldMap.Cover`): rock on anything steeper than about 30°, bare rock high in the mountains and on the plateau's slickrock, snow above the snow line where it isn't too steep, sand on beaches, gravel on canyon and valley floors; grey granite, layered red sandstone or black basalt by island; grass dry and gold on the plateau, browner on the moors. The ground shader draws all of it, the sandstone in bands by height.
- **Trees** (`Vegetation.ScatterWorld`): woods where the cover allows them (thick on the alpine slopes up to the tree line at about 640 m, pines higher and broadleaf lower; lighter on the home islands; sparse on the moors and volcano; scrub in canyon country), bushes round them, rocks and boulders on rocky slopes. Grown in 128 m patches round you out to 1.1 km.
- **In the game** (`src/Game/WorldGround.cs`): near you, a 2 km square of ground at 1 m, the same grid the island uses, so shells, wheels, sight lines, craters, the shovel and the dozer all work as on the island. When you've gone 320 m from its middle a new square is put together in the background and swapped in; ground you dug or blasted is kept and put back when you return. Beyond the square, the ground is asked of the whole world's 20 m grid. Drawn in four levels of detail out to the horizon (1 m within about 440 m, then 4 m, 16 m and 64 m), each chunk built on another thread, with skirts hiding the joins. Collision only near vehicles, structures and you. The haze is thinner than on the range so mountains show 10 km off.
- **Ground that was never dug holds its shape**: earth only slumps where it's been turned over or piled, so a crater beside a cliff no longer brings the cliff down.
- **The map** (M, anywhere in the world): the whole archipelago in shaded relief with every place name, and a **Go to** list: pick a place and you, and whatever you're driving, go straight there (ground vehicles to the nearest gentle dry ground, ships to deep water, aircraft arriving 260 m up and flying).
- **Not yet**: rivers and lakes (valleys and canyons are dry for now; their floors are gravel), roads, sites, the rival, and units far away. Craters out beyond the 2 km square aren't dug (shells still hit the ground there).

## Technical approach

- **Engine:** Godot 4.7 with C# and Jolt physics.
- **The core rules don't depend on Godot.** Block definitions, blueprints, vehicle stats, gun stats, penetration, explosions and connectivity live in `src/Core` as plain C#. They're unit tested with xUnit, and they're what will make multiplayer and simplified far-off battles possible.
- **Multiplayer-ready from day one.** Game logic runs as if a server is in charge, even in solo play, so co-op can arrive early instead of being bolted on.
- **Scale:** a block is 0.5 m. Vehicles stay one physics body until pieces break off. To keep colossal machines cheap:
  - Blocks are drawn in chunks of 16×16×16 cells, one batch per part and material, and only a chunk that changed is redrawn. Blocks that move (turrets, propellers, rotors, control surfaces) keep their own nodes.
  - Collision uses big boxes merged from the solid blocks, rebuilt only in the chunk that changed.
  - Buoyancy is worked out per "brick" of cells (sized so even a 300 m ship has a few thousand of them), instead of per block.
  - Flooding finds which compartments a hole opens to by joining destroyed hull blocks, instead of re-flooding the whole grid.
  - The builder analyzes big designs in the background, so placing blocks on a huge design stays smooth.
- **Looks come from the core.** Each block's model is described in `src/Core/BlockModels.cs` as a list of simple shapes (boxes, cylinders, rings, tapered slabs), and hull surfaces are built by `src/Core/HullMesher.cs`. The game turns both into meshes, and so do the preview pictures, so what's drawn outside the engine matches the game's models exactly.
- **Damping:** vehicles replace Godot's default damping (which pulls in proportion to mass) instead of adding to it. Ships and aircraft model their own drag and get almost none; land vehicles keep the amount they've always had.
- **Water** is a flat surface for physics (the waves are only drawn). Every block and every compartment cell under it pushes up on the hull where it is, so trim, list and capsizing come out of the shape. Water drag on each piece gives a ship its keel and its roll damping. Submarine depth keeping and rudder steering have gentle assists, and a standalone simulation checks the example ships float level, right themselves, turn and dive before each change ships.
- **Flight** uses the same approach: every panel's lift and drag is applied where it is, and the assists are rate controllers on each axis, capped by what the control surfaces can do at the current airspeed. A standalone flight simulation checks the examples take off within the airstrip, hold level flight, turn, recover from a zoom climb, and (for helicopters, drones and airships) hover and hold height.
- **Level of detail:** full block simulation near players, with gunners thinking less often, simpler far models and lighter effects further out (see *Big battles*). Far-off battles beyond the map will use the core stat math with no physics.

### Era looks
Things should look their era as well as act it. The first pass, for the modern era, was drawn from real air-defence systems (truck-mounted box launchers, flat phased-array radars, rotating search radars) and real fighters (long radar noses, bubble canopies, straight swept edges, twin fins, folding gear, low-vis grey):
- **Swept wing edge:** a wing panel cut corner to corner, so wings, tailplanes and fins get straight 45° edges instead of staircases. Half a panel's lift. Mirrored building turns it the right way round.
- **Nose Cone** (one cell) and **Nose Radome** (3×3×4, a radar under a 2 m pointed nose with a probe): smooth ogives from the part library. Air slides off: a nose cone's face counts 0.15 of a flat one, a radome's 0.1. The radome works as a Search Radar.
- **Bubble Canopy** (3×2×6): a one-piece blown canopy over the pilot seat, streamlined.
- **Landing Gear** and **Landing Gear: steering**: a wheel on an oleo leg that folds up into the aircraft above 8 m and comes back down for landing. Folded away it adds no drag.
- **Variable Nozzle: full size**: a metre across, like a real fighter engine's. Same figures as the Variable Nozzle, its petals reach past its cell.
- **SAM Box Launcher** (3×5×7): six air-defence missiles in canisters, in a box raised 30° toward its front. Each missile leaves from its own canister's mouth, top row first, and covers show on the loaded ones. It needs clear air in front of the mouths. Reloads one missile at a time at supply points.
- **Phased-Array Radar** (5×5×3, a fixed face 2.3 m across tilted back) and **Rotating Array Radar** (3×3×3, a flat antenna sweeping round every 2.5 s). Both work as a Search Radar. The old Search Radar's antenna now turns too.
- **Heavy Wheel** and **Heavy Wheel: steering** (1×3×3): 1.4 m off-road tyres for big wheeled carriers.
- **Paint jobs:** Low-vis grey (two soft greys, the modern fighter scheme), Stealth grey, Desert tan, Forest digital and Desert digital.

Examples at real scale, each compared with a photo of the real thing (Blender previews of the game's blocks, hull surfaces and paint patterns):
- **Starling** (air-superiority fighter): 16 m long, 12.5 m span, two built jets (five compressor stages, three turbines, two afterburner stages, full-size nozzles) fed by long intake ducts, all-moving tailplanes, twin fins, radome, bubble canopy, folding gear, four radar missiles; it pushes a little more than its own weight on afterburner, goes just past the speed of sound (about 1,250 km/h) and lifts off in about 190 m.
- **Palisade launcher** (SAM truck): an 8×8 truck with a box launcher raised over the back and outriggers.
- **Palisade radar** (radar truck): the same truck with a phased-array radar over the tail, a rotating search radar on the operators' shelter, and a command console.

**Aircraft across the eras** (second pass), from the Second World War to the near future, each drawn from real aircraft of its time and compared with a photo of one:
- **Kit:**
  - Wings: Round Tip (a quarter circle, π/4 of a panel); Long Edge and Long Edge Tip (¾ and ¼ of a panel, one cell across for every two along: 27° sweeps and tapers along a wing, 63° delta edges along the body, back or forward).
  - Propeller era: Air Propeller four-blade (3.4 m, broad blades, pointed spinner, yellow tips), Radial Engine (3×3×2, 1,500 kW, two rows of cylinders in a round cowling with cooling gills), Framed Canopy (3×2×5, armored windscreen, sliding bubble), tail wheel, Exhaust Stacks.
  - Jet age and after: Vectoring Nozzle (full size, 20° up, down and sideways), Flat Vectoring Nozzle (pitch only, stealthy, sawtooth flaps), Stealth Skin (with all the shapes), Weapons Bay Door (opens while a missile beside it launches), Formation Light strips.
  - Paint: countershading (two colors on top and down the sides, a pale third on every surface facing down: Olive drab over grey, Green and earth over sky, Grey mottle over blue, Jungle over white), Natural metal (bare polished aluminium, which wears like metal, not paint), Prototype (white and pale grey with black slashes).
- **Cockpits** (asked for with a sample picture of a long, low, tinted canopy on the Halcyon). Every canopy's glass is now one smooth shell from the part library (`canopy_bubble`, `canopy_dart`, `canopy_tandem`, lofted from cross-sections in `parts_library.py`), with the old simple shapes kept as the fallback, and a glare shield and head-up display inside:
  - **Bubble Canopy** (3×2×6), redesigned: one blown shell instead of two overlapping eggs.
  - **Stealth Canopy** (3×2×6), new: a long, low dart of gold-smoked glass (a new tinted glass paint) with no frame over the pilot. It counts as stealth skin (the Nightjar's signature drops from 0.39 to 0.34).
  - **Tandem Canopy** (3×2×8), new: one long bubble over a pilot and a weapons officer, a hoop between them.
  - **Framed Canopy** (3×2×5): its bubble is now the same smooth shell.
  - **Framed Canopy: high back** (3×2×4), new: flat framed panes leaning in to a narrow roof and a solid metal back for the spine to run on from (early-war fighters, many Cold War jets).
  - On the examples: Starling bubble, Nightjar and Halcyon stealth, Seraph tandem (now a two-seater), Shrike and Swallow framed, Tern high back.
- **Helpers for building aircraft** (in `ExampleAircraft.cs`): a planform layout from a root chord and two strings of edge steps, and a fuselage lofted from per-row cross-sections whose skin is rounded (or faceted, for stealth) wherever it meets the air.
- **Examples** (all fly the standalone flight checks: take-off, climb, 90° and 180° turns, stall recovery after pointing straight up, dive and pull-out):
  - **Shrike** (WWII fighter, after the P-51): 10 m, 11.5 m span. Long cowling with exhaust stacks, a 40 mm cannon firing through the nose, framed bubble canopy, belly scoop, tapered wings with round tips, dorsal fillet, a tail wheel it sits back on. 1,600 kW, about 410 km/h. Natural metal.
  - **Kittiwake** (WWII medium bomber, after the B-25): 17 m, 21.5 m span, 13.7 t. The example built with the carve tool: a fuselage carved round along its length, a glass nose carved into a dome for the bomb aimer, a rounded glass greenhouse over the pilot, a tail cone tapering and rising to twin fins, radials in round nacelles that taper behind the wing, and a glazed dorsal turret with a 40 mm gun. Four 250 kg bombs and the fuel sit at the center of mass, so dropping them barely changes the trim; deep elevators lift the nose wheel at take-off speed. Two radials, 3,000 kW, about 350 km/h, lifts off in about 700 m. Olive drab.
  - **Swallow** (early jet, after the F-86): 11.5 m. Nose intake with the duct under the cockpit, one built jet with no afterburner, wings and tail swept about 34°, all-moving tailplane, two cannon beside the intake. About 800 km/h. Natural metal.
  - **Tern** (Cold War delta, after the F-106 and Mirage): 13 m. Radome, side intakes with half-cone shock bodies, a 63° delta with elevons and no tailplane, tall fin, two radar missiles, afterburning jet with a ramp intake. About 1,030 km/h. Jungle over white.
  - **Shearwater** (multirole fighter, after the F-16 and Gripen): 14.5 m, 10.5 m span, 7.3 t. The fighter built with the carve tool: a body five cells across whose shoulders and spine are one carve (rounded two cells each way, the broad blended back of a modern fighter), domed at the corners and sloping down to the nozzle; strakes with a lens section from the cockpit to the wing, running into its 45° leading edge; a chin intake with a rounded lip; a radar nose and a bubble canopy. Its wing lift sits close over its center of mass, as on the real fighters that made that their trademark, so it pitches eagerly. One built jet as big as they come (eight compressors, four afterburners) takes it to about 1,270 km/h, just past the speed of sound; a radar missile on each wingtip and a 40 mm cannon in the left shoulder. Low-vis grey.
  - **Nightjar** (stealth fighter, after the F-22): 17 m. Faceted stealth skin, flat chined nose, diamond wing, all-moving tailplanes, two radar missiles in a belly bay behind doors, flat vectoring nozzles. Seen from 39% of the usual range. Low-vis grey.
  - **Halcyon** (experimental, after the X-29 and Su-47): 16.5 m. Forward-swept wings, all-moving canards, a laser in the nose with a generator and capacitors behind the cockpit, two missiles in a bay, round vectoring nozzles, formation lights. Prototype paint.
  - **Seraph** (tailless experimental, after the X-36): 15 m, 15.5 m span. No fins at all, a lambda wing with elevons all along its trailing edge, vectoring nozzles for yaw, stealth skin and a bay. Stealth grey.
- **On the futuristic designs:** the owner asked for the look of the experimental aircraft in Ace Combat 7. We don't copy another game's aircraft, so the futuristic pair are original designs built from what those aircraft draw on: the real forward-swept and tailless research aircraft, canards, vectoring nozzles, internal bays, a laser, and glowing light strips.

What still separates them from the real ones (for later passes): our fuselages are slab-sided and slimmer, where real jets are deep and blended with curved surfaces; landing gear legs are short; real launchers and radars carry far more mechanical detail (trusses, cables, generators, ladders); and parts can't lean at angles in between (canted fins). After the aircraft pass: fuselages are still a cell or two fatter than the real ones (a P-51 is under a metre wide; ours are 1.5 m with rounded edges), there's no aircraft machine gun (the WWII fighter carries the 40 mm cannon), and wings have no dihedral.

## Roadmap

### What's next, in order
1. **Graphics pass 1: models, effects and environment** *(in progress)*. Done: weathering on everything, the Blender part library, trees, bushes and rocks you can knock down, time of day and weather, ground and roads, the village, a livelier sea, tyre ruts, the new jet exhaust, and the frame-rate fixes from the first PC benchmarks. The PC check is done and its fixes are in, and so is the frame-rate work on big machines (fewer collision shapes, cheaper floating and wheel tests): the battleship close up went from 27-43 to 83 FPS and the deck battle from 38 to 57. Still open: the battle drills (100 and 200 machines) hold at 20 FPS; the next step there is to measure how much of each physics step is the physics engine itself.
2. **Game mechanics**: jets built from parts, streamlining, engine tuning and heat (see Jets).
3. **Campaign planning** *(done: see "Campaign plan")*.
3a. **Sandbox: era looks, first pass** *(done: see "Era looks")*. Parts and paint so modern machines look modern, real-scale examples, and a comparison with photos of the real ones. Then the same for buildings *(done: see "Buildings")*: the fortification kit, all seven example buildings rebuilt from real fortifications, and village gables that follow the roof line. Then ships *(done)*, then aircraft from the Second World War to the near future *(done: see "Era looks")*.
3e. **Built so far in this pass**: direct flight (the mouse is the stick, A / D the rudder, the camera rides behind the plane, C to look round, U back to the instructor), vapor cones near Mach 1 and in hard pulls, lead markers on enemy aircraft, rounds no longer hitting the plane that fired them, railguns three times as fast, steady laser beams, AI pilots that make attack runs (lead pursuit with guns and radar missiles against aircraft; diving passes with guns, rockets, missiles and bombs against ground targets, pulling out and coming round; pulling up over terrain), units and buildings that say why and hold when told to attack something they can't hit, a faster tactical map (it uses the game's own spotting instead of its own sight lines), and the new look: the Ring HUD as every vehicle's default, the builder with leaning glass panels and curved top and bottom rails, the tactical map as a tilted holo table with units on stalks, every menu in Tactical Glass cyan, and the tutorials (a welcome, boot camp courses for land, sea, air and structures, and first-time tips on each screen).
3g. **Builder pass: designing, not just placing** *(asked for by the owner: "something's off for design"; mockups approved)*. The builder places cubes well, but designing is about shape and balance. In order: (1) the **flight view** *(built: see "Builder")*; (2) **editable shapes** *(built: see "Shapes")*: a body, strake, nose or hull is a shape you keep changing (drag its handles to stretch it, drag the arcs at its ends to round its edges), hollow by default, the parts inside left where they are, until you bake it to blocks; (3) **parts that fit** *(built: see "Parts that fit")*: a canopy's sill following the fuselage, smooth joints where wings and fins meet (and pylons and wheel mounts under wings), and a warning when a part barely touches anything. Next for it, if wanted: small fittings (lamps, smoke launchers, exhaust stacks) that settle onto a sloped or carved face instead of only being warned about.
3f. **Frame and body structure** *(built; asked for by the owner: the blocks felt limiting and bland)*: the carve tool (rounded and bevelled edges, domes and long slopes of any size, cut from a box), structural steel members (lattice girders, I-beams, tubes, braces), plating relief (welds, bolts, rivets, cast steel), smooth shading on curves. The Warden now has a cast turret, the Vanguard a welded faceted one, the Bulwark sloped casemate sides, and the Outpost steel guard towers; the Kittiwake bomber is carved from end to end (round fuselage, glass dome nose, tapered tail and nacelles), and the Shearwater fighter has a blended body (shoulders and spine in one carve, lens strakes running into the wing). See "Builder". Next for it: carving ships' hulls (the examples still use the stepped station-by-station hull), concave fillets where a turret meets its hull, and showing the carve in the builder's ghost before you let go of the box.
3d. **Pass: UI, controls and early systems** (asked for by the owner after the world's first pass), in this order:
   - *Mechanics first* (no style decision needed): railguns much faster and lasers as a continuous beam; rounds fired at speed never hitting the shooter; lead markers on targets; flight you control directly (with the mouse-aim kept as an option) and vapor cones near the speed of sound; smarter AI (units and buildings that act sensibly on an attack order, AI pilots that fly with skill); the tactical map's lag.
   - *Then one style for everything* *(picked and built: Tactical Glass, the B2 Ring HUD with the B1 Visor builder and map; see "The look")*: the vehicle HUD (out of the way, ready for a first-person view later), the builder (clearer, less scrambled) and the strategy map share one look. Then tutorials in that style *(built: the welcome, the boot camp and first-time tips; see "Tutorials")*.
   - *Kept in mind, not this pass*: missiles as things you build, store, load and arm yourself (big for air-to-air).
   - *Next*: an optimization pass (a steady 60 FPS in the big battles, with at least two big structures or vehicles), then the next major pass: destruction (planes crashing, things exploding and throwing pieces, tougher vehicles), bug hunting, and a review of the blocks and systems.
3c. **Campaign step 1, the world: geology** *(first pass built: see "The world: geology")*.
3b. **Detour: in-vehicle instruments and options** *(Ring, Glass and the options panel built; Fighter HUD, Gauges and Tactical later; see "In-vehicle instruments")*.
4. **Campaign building**: industry and the planet war (milestones 4 and 5 below).
5. **If we're in a good spot**: multiplayer (co-op first) and easier creation, somewhere between campaign planning and graphics pass 2.
6. **Graphics pass 2: explosions, satisfying destruction and UI**, when the campaign starts to need more UI.

### Milestones

Each milestone is playable on its own.

1. **Builder + test range** *(built; polish pass done after the first playtest)*
   - Block-by-block builder: about 25 blocks, mirror mode, live stats and warnings, save and load.
   - Guns built from components; turrets.
   - Drive with real mass and recoil.
   - Block-by-block damage and break-off debris.
   - A test range with target structures, range markers and hit feedback (penetration vs. armor).
   - Example designs.
2. **On foot + crew** *(built; being playtested)*
   - First-person on foot: move, sprint, jump, rifle, AT rocket, welding torch.
   - Gunner and commander seats; get in and out and switch seats; AI crew that follows your aim or fights on its own.
   - Field repair and rebuild by hand; supply pad; pop-up targets; live fire (the range's parked vehicles shoot back).
   - Not yet: the first co-op test. Controls already go through plain data (`VehicleControls`), so remote players can plug into the same path. That's next, along with enemy soldiers on foot.
3. **Sea, air and machines of scale** *(built; being playtested)*
   - **Sea** *(built)*: ships and submarines, buoyancy from sealed compartments, flooding and bilge pumps, propellers, rudders, dive planes, ballast and depth keeping, torpedoes, the engine telegraph, swimming. The test range is now an island with open sea off the east coast, an enemy patrol boat and a surfaced submarine.
   - **Air** *(built)*: wing panels and self-mapping control surfaces, air propellers, aero engines, jets, rotors, lift fans and gas cells; planes (mouse aim), helicopters, VTOL and drones (flown by remote), airships; bombs with a bombsight, guided missiles built from parts (optical or radar), a 40 mm autocannon with air-burst flak; an airstrip, a helipad, and enemy aircraft on the range.
   - **Scale** *(built)*: colossal machines, 300 m and up. Big multi-cell blocks, chunked drawing and merged collision, bricked buoyancy, a 320 m build area, box fill / hollow / clear tools, background analysis, the Colossus battleship and the fleet anchorage.
   - **Looks and firepower** *(built)*: merged hull surfaces with chamfers, shading and weathering; detailed block models; the Colossus armed with 84 guns, torpedoes and missiles; firing arcs, the anti-aircraft watch and a grouped weapons HUD.
   - **Fleet command** *(built)*: the command console and search radar, the command post, the tactical map with fog of war, picking and groups, move / attack / escort / patrol / hold orders in formation, rules of engagement, command range, jumping into units, and deploying more.
   - **Looks and building** *(built)*: the shape kit, paint jobs with ship rules, glazing and the pilot seat, detail parts, joints, copy and paste with saved parts, the armor view, and the examples rebuilt with them.
   - **Big battles** *(built)*: shells as data, two-batch tracers, ground and vehicle checks in C#, parking, far models, shared meshes, effect budgets, the F3 performance readout and the F8 battle drill.
   - **Buildings** *(built)*: foundations and concrete, stationary crewed units, bunks, first aid, weapon lockers, workbenches (repair bays), supply crates (forward supply points), the pillbox, flak nest and outpost.
   - **Interiors** *(built)*: walking on moving decks, taking the seat you walk up to, doors, stairs, ladders, lamps, see-through glass, fire that spreads and can be put out, visible flooding, hidden enclosed machinery, the walk-in command post.
   - **Modern and future** *(built)*: jets with afterburners and the Falcon; power (generators, the fusion reactor, capacitors); railguns, lasers, the CIWS and point defense; vertical launch cells with strike and air-defense missiles; rocket artillery; big blasts with shock waves; the Vanguard, Hailstorm and Trident examples.
   - Not yet: giant aircraft and land battleships. They can be built from the same blocks, but their wings and tracks are still worked out panel by panel, so a giant one costs more to fly than it needs to.
4. **Terrain + industry:** deformable terrain, mining, machines you design, conveyors, power, assembly bays that print blueprints.
   - **Ground you can change** *(built)*: craters from blasts, slumping earth, the shovel, the dozer blade and the Mole, locked ground under buildings, flooding below sea level, tiled ground updates.
   - Next: resources in the ground (surveying, seams), mining machines, moving materials, factories, assembly bays.
5. **Planet war:** a generated planet, a rival faction that designs its own vehicles, territory, the supply network, research, salvage, captured sites, simplified far-off battles.
6. **Space:** the system map, capital ships, orbital strikes, landings, scouting, supply between planets.
7. **Co-op campaign, PvP, configurable factions, Steam (GodotSteam, Workshop).**

## Risks

- **Scope.** This is a multi-year vision. We protect the pillars and cut everything else first.
- **Art.** Blocks, terrain and lighting can look good. Characters and animation start from free art packs and get replaced later.
- **Networking.** Keeping block damage in sync between players is the hardest technical problem. Game logic runs as if a server is in charge, and the rules are deterministic.
- **Colossal machines.** A 300 m machine is 600 cells long and could hold hundreds of thousands of blocks. Big blocks, chunked drawing, merged colliders and bricked buoyancy keep the Colossus cheap. Still to prove on a real PC: frame rate with several of them in a fight, the cost of heavy shell fire breaking pieces off a giant hull, and a full broadside plus forty-eight flak guns firing at once.
- **Testing.** Claude builds in a cloud container with no screen. Automated tests cover the core rules, and in-game feel needs playtesting on a real PC.
