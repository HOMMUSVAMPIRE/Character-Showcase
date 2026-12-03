# Test Levels
The generated graybox levels, their mechanics, and how they are built. Level specs, the format the levels are recorded in, are in [level-specs.md](level-specs.md).

The exact dimensions of every layout are in its spec (Assets/Showcase/Levels), or for the [Meridian Basin](#the-meridian-basin) and the Tutorial Ring in the script that writes their spec, and for the Meridian Complex also in each area's notes (the *_Blockout_Notes.md files in Assets/Showcase/Scenes/MeridianComplex), which say how its diagram was read and what was chosen where it was ambiguous. This page describes the layouts in words.

## Test Level: The Meridian Complex
The Meridian Complex is a large graybox level for putting the character through its paces: terraces, stairs, ramps, bridges, towers, tunnels and measured test courses, in connected areas round a central hub. It's built from blockout diagrams (the MeridianComplex-*.png sheets in ReferenceAssets/Image References/Schematics/, which git ignores, so they're only on the machine that has them, not in a clone).

The character isn't placed in the scene: the level marks where it can start (spawn markers on the Concourse plaza), and Set Up Scene makes it spawn at one of them when you press Play (see [Spawning the Character](../spawning.md)).

| Area | Where | What it's for |
| --- | --- | --- |
| 01 Concourse | Centre | The hub: a plaza, a raised terrace ring, upper terraces above it, and bridges out to the areas around it |
| 02 Kinetic Gardens | North-west | Open-air traversal: a beginner route of stairs, ramps and short gaps, and an advanced one of longer gaps, a beam and a ledge chain |
| 03 Ascension Spire | North | Vertical traversal: a raised central core and a summit tower, the complex's highest point, climbed by a switchback stair |
| 04 Fabrication Hall | East | An industrial building: rooms on floors from below ground to above it, catwalks over them, crates and shelves |
| 05 Suspension Yard | South-east | Aerial: tower platforms at three heights, suspended bridges, and jump and dash gaps |
| 06 Service Network | Underground | Lit corridors and tunnels joining the gardens, the spire and the hall |
| 07 Calibration Annex | South-west | Measured tests: step heights either side of the step limit, slopes from gentle to far too steep, jump gaps graded from easy to beyond reach, tunnels with falling ceilings, a jump lane, wall-run and ledge-climb faces |

Every area can be reached on foot, by stairs and ramps that keep to the character's step height and slope limit; the pieces that need a jump, a climb or a crouch are marked as such. The mechanics, under Mechanics in each area, add routes of their own (see [Level mechanics](#level-mechanics) for how they're made):
- **Ascension Spire:** a ladder walk from the west platform up to the core, a tall ladder on a pier from the core to a walk round onto the balcony, a climbable panel up the summit tower's west face from the balcony to the summit, a zipline from the summit landing down to the east platform, and a wall-run face along the south terrace.
- **Fabrication Hall:** pushable crates (one pushed against the crate store's stack to climb to the north catwalk), a lift from the assembly wing up to a spur deck at the catwalks' height, a ladder from the workshop to the ring, a ladder from a catwalk up to a roofline platform on the walls' tops, and a crouch passage between the storage shelves.
- **Suspension Yard:** two chains of rope swings, each hung from a beam on masts: one between the north and north-east towers, one along the diagonal from the hub to the south-east tower.
- **Service Network:** a ladder up each ventilation shaft to a deck outside it at the top; the west one meets the Ascension Spire's skyway (over its guardrail), the east one starts a zipline down to the Fabrication Hall's approach.
- **Calibration Annex:** a ledge-climb test up the arrival platform's south face (a climbable panel, and lanes of shelves stepping up at graded heights, the highest out of reach on purpose), and two wall-run lanes beside the wall-run wall: one a wall run alone crosses and one it needs a jump or a dash off the wall to.

Mechanics the character doesn't have yet (sliding doors, shutters, ceiling climbing, crawl spaces, hidden routes, a higher route over the Suspension Yard) have markers named "(future)", under Future Mechanics.

### Building it
The whole scene is generated from its spec, Assets/Showcase/Levels/MeridianComplex.level.json (a part for each area): Build Level from Spec rebuilds it (also `-executeMethod MeridianMotion.Showcase.Levels.LevelSpecTools.BuildFromCommandLine -spec Assets/Showcase/Levels/MeridianComplex.level.json`), replacing it and its environment assets. Rebuilding replaces the scene, so change the spec (in the Level Editor: see [Level specs](level-specs.md)) rather than the scene.

From the menu it builds in the background, one area at a time, and bakes the lighting in the background too, with a window showing its progress (also under the editor's Background Tasks), so the editor keeps responding. The whole build takes a few seconds. The level's pieces aren't marked Contribute GI (it has no baked or realtime GI to use it), which used to make the bake pack lightmaps for every piece, taking minutes.

Until the environment is replaced, Cancel (or closing the window) leaves the level as it was. After that, closing the window lets the build finish on its own, and cancelling the bake saves the level without its baked environment lighting.

### Collision and pieces
Collision is all box colliders: the angled solids (octagonal platforms, terraces cut at 45°) are filled exactly by several boxes each, rather than with mesh colliders.

Each flight of stairs is one object: a single mesh of the whole flight (treads with an orange nosing along each front edge, risers, a stair-shaped face down each side, no hidden or overlapping faces) with a box collider for each step.

Guardrails are graphite posts (spaced by the generation settings' Post Spacing) under an orange top rail, with a mid rail and an orange fascia band along the edge they stand on, one mesh per run. Each run's collider is still one solid box the rail's full height, so nothing slips between the rails. Underground rooms have a graphite skirting along their walls (to see only: it has no collider).

### Architectural detail and structure
The pieces carry the architectural detail and structure of the style reference (MeridianComplexStyleReference.png, in ReferenceAssets/Image References/Concept Art):
- Long walls have concrete pilasters (spaced by Pilaster Spacing), and every opening a graphite frame with an orange lip (jambs, a header and a sill where the opening has wall above or below it).
- Platforms without guardrails have a graphite coping round their top edge, so their edges (and the ledges to catch) read from a distance.
- Free-standing and tower columns are chamfered, with an orange strip up each face.
- Walkways and bridges stand on steel I-beam columns, suspended bridges hang on a truss under each side, ramps rest on I-beam supports, and the Fabrication Hall's north catwalk stands on braced frames on the floors below it, with brackets where it goes through the walls.

All of the detail is to see only: columns keep the box collider of their footprint, and pilasters, frames, copings and brackets have none. Trusses and braced frames, which can be walked into, each have one box collider round the whole of them, so nothing slips between their members.

### Lighting and utilities
Lighting and utilities follow the style reference too. Underground, each room has a ceiling panel at each of its lights and each corridor a strip light down its ceiling, with a steel and an orange pipe run along every ceiling on hangers, and utility stations (a cabinet, a conduit and a vent) on the walls of the Service Network's rooms. The Fabrication Hall's rooms have utility stations too.

Every doorway with wall above it has a light over it; the Concourse plaza has bollards round its edge; the larger Suspension Yard towers each have a floodlight mast; and every bridge between areas has a cyan accent post at each corner, so the ways between areas read from a distance.

The fixtures in daylight glow (with the palette's two glowing materials, Light and Cyan) but cast no light unless you turn on Fixtures Cast Light in the generation settings, since in the midday sun they'd add real-time lights for little; with it off, they add none to the level's count. Bollards, floodlight masts and the stations' cabinets stand where they can be walked into and have box colliders; the rest is to see only.

### Markings and wayfinding
Markings and wayfinding finish it:
- hazard stripes (orange and graphite, raised slightly like thick paint: the markings' Thickness) along the edges you jump from at every marked gap;
- corner brackets and painted values (the step height, gap or slope each lane tests) round the Calibration Annex's test lanes and the playground's;
- a sign gantry over the start of every bridge between areas, naming where it goes;
- and each area's number and name ("01 Concourse" to "07 Calibration Annex") on a sign at its entrance.

The lettering is TextMeshPro; its essential resources are in Assets/TextMesh Pro. Sign panels and their posts have box colliders; markings and lettering are to see only.

### Polish
Polish after the concept art and the icons and decals sheet (MeridianComplexConceptArt.png and MeridianComplex_Icons&Decals.png, in ReferenceAssets/Image References/Concept Art too):
- orange banners with the Meridian mark ("///") on the Concourse's gate towers, the Ascension Spire's summit tower, the Suspension Yard's tall columns and beside the Fabrication Hall's entrance; orange bands up the summit tower;
- the Concourse plaza's tree on the dais, orange and white guide rings round it, orange lanes out to the broad stairs, and planters with trees;
- orange copings on the Kinetic Gardens' platforms;
- lawns with grass and the odd shrub along their edges over the gardens' open ground and every platform top there, and over the Suspension Yard's ground (each lawn keeps back from platform edges and leaves paving round anything standing on the floor, so stairs, columns and routes stay paved: the foliage's Lawn Margins);
- low-poly trees scattered over the gardens' and the Suspension Yard's open ground, only where nothing's within the foliage's Scatter Clearance, so they never crowd a route;
- an orange overhead crane over the Fabrication Hall's workshop, and a measuring ruler beside the Calibration Annex's jump lanes;
- a bracketed pad with cyan chevrons under each spawn point;
- and, under every marker for a mechanic to come, a cyan bracketed square with its name (LADDER, ROPE SWING, PUSHABLE CRATES).

Pads, marks, lawns and trees find the floor under them once the whole level's built (the build's "finishing touches" step). Trees, planters and the crane have box colliders; the rest is to see only. The trees are seeded (the foliage's Seed), so every build grows the same ones.

### Culling
Cameras skip what's out of view (each railing run, stair, lawn chunk and so on is its own object) and, with each level's baked occlusion culling data, what's hidden behind walls, terraces and the ground. Building a level bakes it after the lighting (a few seconds; Assets/Showcase/Scenes/[Level]/[Level]/OcclusionCullingData.asset), with only the solid pieces (blocks, solids, stairs, columns) as occluders.

The grass is drawn by its own culling, not by these: see Grass, below. The game camera needs Occlusion Culling ticked, as the demo's Main Camera has. To see the culling at work, open Window > Rendering > Occlusion Culling, select a camera, and use the Visualization tab.

### Grass
The lawns' grass isn't stored in the scene. Each Lawns piece adds a Grass Field (a "Grass" object in its Lawns group, `Assets/Showcase/Grass`) holding a mask of where its lawns are, one layer per floor: how much grass there is (thinning a little way in from the lawns' edges) and how near the edge it is. Before each camera renders, a compute shader places a blade on every cell of a fine grid over the mask's chunks in view, where the mask has grass, each nudged and sized by a hash of its cell, so it stays put as the camera moves. Blades grow in clumps (a pattern over the ground) that differ in length and tint and lean out from their middle, and grow longer at the lawns' edges, against walls and paving. The field draws them in two indirect draws: near the camera, curved blades with a segment for every so much of their length, drooping when they're long; beyond, a triangle each. Beyond the style's Thin From the blades thin out, as the square of the distance (so about as many to a patch of the screen), down to Thin To, the ones left widened to cover and shrinking into the ground before they go, so nothing pops; which go is set by a rank on each cell (cells of every 2nd, 4th and 8th row and column the last), so a far chunk only looks at the cells it could keep. They have no collider.

The lawns under the grass are cut across their cells' corners rather than round them in steps, with a bevelled edge down to the floor, and drawn with the Lawn shader (`Assets/Showcase/Grass/Lawn.mat`). Near the camera a lawn is the blades' root colour in their shade; toward the draw distance it turns to the colour of the grass as a whole, tinted by the same clumps, so where the blades stop, the lawn carries on as the same surface. The field sets the lawns' colours from its style.

How the grass looks, and how much there is, is its Grass Style (Create > Meridian Motion > Showcase > Grass Style, set on the field; without one, the field uses the style's defaults):
- the blades: Length (from a short lawn to tall wild grass), Width, Bend, Droop, Spacing and Edge Length;
- the clumps: Clump Size, Clump Length and Clump Lean;
- the colour: Root Colour, Tip Colour, Colour Variation, Clump Tint, Root Shade, Ground Shade and Translucency, and whether the blades cast shadows (Casts Shadows);
- the distances and detail: Draw Distance, Detail Distance, Thin From, Thin To, Segment Length and Segments;
- the quality: Spacing By Quality, how much further apart the blades are at each quality level (Project Settings > Quality).

What costs most is how many blades there are near the camera: Spacing (their number goes as one over its square) and Thin From, then Draw Distance; long blades also cover more of the screen. Measure Grass's `-styleSet name=value,...` measures with settings changed (on copies of the styles), and `-grassParts near|far|none` what each part costs.

The grass sways in the level's wind: a Grass Wind object (the builders add one beside the first lawns) gives its Direction, Strength, gusts (Gust Size, Gust Speed, Gust Strength: patches of stronger wind blowing across the lawns) and each blade's Flutter; how much a lawn's grass moves in it is its style's Sway (the wind pushes a blade's tip by some of its length, so long grass sways further). Characters push it aside as they go through it: Set Up Scene adds a Grass Benders object to the showcase's levels with grass and connects the spawner's On Character Spawned and On Npc Spawned to it, so each character spawned gets a Grass Bender. It pushes with its legs: its hitboxes (capsules on its model's bones, on the Grass Benders' Hitbox Layer) whose middles are in the lowest Leg Share of its height, its lower legs and feet, however many legs it has. The grass near each bows out from it, and partly along the way it's going (behind it, all the way it went, so a walk leaves a trail laid forward), while the leg's down among the blades (a lifted foot lets them go), and springs back soon after. A character without hitboxes (no model, or before its model's loaded) pushes with a circle at its feet, the Grass Benders' Radius wide. Only what's near the camera is pushed (`GrassBending`, a map round it). The movement reads neither: they're only seen. Anything can ask a field how much grass there is at a point (`GrassField.CoverAt`, or `CoverAtAny` over every field: the mask's density on the floor under it), which is how footsteps know they're on grass (the lawns have no collider): see [Audio](audio.md).

A field reads its style every frame, so a change shows at once, in the editor and in play mode. Two styles to start from are in `Assets/Showcase/Grass/Styles`: Lawn (short and dense; the builders give it to new lawns) and Wild Grass (long, looser and drooping). Tools > Meridian Motion > Showcase > Create Grass Assets makes them, and the lawn material, where they're missing. A style's inspector has a Use in the Open Scenes button, which gives it to every grass field in the open scenes (Undo puts the old ones back). A Lawns piece's density scales the grass's (1 is the style's full density).

Platforms without compute shaders draw no blades, only the lawn. Tools > Meridian Motion > Showcase > Measure Grass (also `-executeMethod MeridianMotion.Showcase.Grass.EditorTools.GrassBenchmark.MeasureFromCommandLine`, with `-scene [path]` for one level and `-style [path]` for every level's grass in that style) times each level's grass at fixed spots over its lawns, with and without it (and the CPU's part), saves a picture of each, and counts the pixels that aren't numbers or are brighter than bloom's threshold, in Logs/GrassBenchmark. For flashes as the camera moves, the PlayMode test `GrassFlashDiagnostic` (explicit: `python3 Tools/run_tests.py --platform PlayMode --filter GrassFlashDiagnostic`) plays MeridianComplex, walks the game camera across a lawn and reports one-frame flashes and pixels that aren't numbers, with what's under them. One such pixel is enough for bloom to spread it into a flash over the screen. `GrassMotionPictures` (explicit too) saves pictures of a lawn in the wind with the player's character walking through it (add `-stillAir` to Unity's command line for no wind). Both skip themselves in batch mode unless the test filter names them.

### Flora
The trees, bushes and ferns are leaf-card plants (textured cards of leaves on branches, with bark and normal maps), each a prefab with LODs that cross-fade into one another, down to a billboard of two crossed cards far off: Tools > Meridian Motion > Showcase > Generate Flora makes them in Blender (`Tools/Flora/generate_flora.py`, `FloraGenerator`), in `Assets/Showcase/Models/Flora` (models, textures and materials) and `Assets/Showcase/Prefabs/Flora` (prefabs). The pieces place them as prefab instances, not baked into the level's meshes: copies of a plant are drawn instanced, so they aren't static-batched.
- **Trees** (Tree, ScatterTrees, a planter's tree) keep the box collider on their trunk; their size comes from the foliage settings' Trunk Height and Canopy Radius, as the faceted trees' did.
- **Bushes and ferns:** bushes stand along the lawns' borders (the foliage's Border Shrub Chance), and bushes and the odd fern in planters (ferns would be lost in a lawn's long edge grass), sized by Shrub Radius (ferns lower: Fern Height). The grass is cleared from under a lawn's bushes, thinning back in toward their edge.
- **Ivy and vines** aren't prefabs (Generate Flora doesn't make any): they're grown over a wall's face as the level's built and drawn on the GPU, as the grass is (the level's Ivy Field, under its root; how they look is its Ivy Style's, `Assets/Showcase/Ivy/Styles/Ivy.asset`, its vines' under Vines). The Ivy piece's stems climb from the wall's foot (the foliage settings' Ivy Growth), the Vines piece's strands hang from its top (Vine Growth), their leaves thinning toward the tips. They go only where they can't be taken for a way up: the growth stops at a wall that's climbable or marked for a move (a climbable panel, a wall-run or wall-slide wall, a ladder) and where there's no wall, and goes behind what stands proud of the face (a pilaster) with no leaves on it. The Tutorial Ring has them on its inner walls' side facing the ring's middle, which is out of reach; the Level Playground on its building's east wall, outside.
- **How the ivy's drawn:** before each camera renders, the Ivy Field places a leaf on each cell of a fine grid over the faces' chunks in view, within the style's Draw Distance and turned toward the camera (the ivy behind a wall costs nothing), where the mask has growth, thinning out with distance from Thin From (as the grass does: nothing pops), near ones as an ivy leaf's outline and far ones as a diamond (Detail Distance). Its stems are drawn within Stem Distance. Beyond where the leaves stop, a layer over each face coloured by the mask carries the ivy on (it fades in over the style's Far Fade). It casts no shadows unless the style's Casts Shadows is on. Without compute shaders only the far layer and the stems are drawn.
- **Which plants:** the foliage settings' Trees, Shrubs and Planted Shrubs name kinds (`Tree_Oak`), and each kind's variants (`Tree_Oak_01`...) are picked from. A level's flora seed (its spec's `floraSeed`, see [Level Specs](level-specs.md)) picks which variant each plant is, whether it's mirrored, and its width (a little either side of its height's scale), without moving it, and reseeds the ivy's and vines' growth: change it to reshuffle a level's plants.
- **The variants** are generated from seeds, one per variant, in `Assets/Showcase/Models/Flora/Flora Seeds.asset`: give a slot another seed and press its kind's Regenerate button (or run Generate Flora; `-kinds oak,bush` on the command line), and that variant is made again in place, so the levels show it without a rebuild. Tools > Meridian Motion > Showcase > Picture Flora Variants (or the seeds' Picture the Variants) saves a picture of each kind's variants side by side, with their seeds, in Logs/FloraVariants.
- **The look:** the leaves' greens are recoloured to the level's grass (its Lawn style's Root Colour and Tip Colour), so trees, bushes and lawns read as one garden; flowers and bark keep their colours, and a level without grass keeps the leaves' own. The flora's materials (`Assets/Showcase/Models/Flora/Materials`, the Flora Leaf and Flora Bark shaders in `Assets/Showcase/Flora`) set how much (Palette Blend), how bright, and how lit through and in shadow (Translucency, Shadow Floor).
- **In the wind:** the plants sway in the level's Grass Wind, as much as its grass does (the Lawn style's Sway), each leaf card fluttering a little; and what walks through a bush brushes its leaves aside, from the grass's push map (a tree's crown, over the characters' heads, isn't).

Measure Grass's `-measure flora` (Measure Foliage) times the flora at the same spots, on and off, with its triangles in view by LOD, its shadow casters and its textures' memory; and pictures a planter, a bush at a lawn's edge and the ivy on a wall, close up. The flora's budget is 1.5 ms at the busiest spot in the Meridian Complex, at 1080p on the development Mac. Without the flora's prefabs (a project that hasn't generated them), the pieces build the old faceted trees and shrubs, with a warning; the ivy and vines don't need them, only the ivy's shaders.

Tools > Meridian Motion > Showcase > Measure Ivy (`IvyPictures`; also `-executeMethod MeridianMotion.Showcase.Grass.EditorTools.IvyPictures.PictureFromCommandLine`, with `-scene [path]` for another level than the Tutorial Ring, `-styleSet name=value,...` to try the style's settings, and `-baseline [scene]` to time the same spots in a level built with the old prefab ivy) pictures a level's ivy from spots set by its longest face (close up, across a lane, across the middle, beyond the leaves, along the wall) and its longest vine face, and times each spot without the ivy, with all of it, and with each part alone (the leaves, the stems, the far layer), with the leaves placed and the stem vertices drawn, in Logs/IvyPictures. Its report holds the ivy to its budget, `IvyPictures.IvyBudget`: the most it may add at the busiest spot in the Tutorial Ring, at 1080p on the development Mac.

### Generation settings
The numbers the shared pieces are made with are in one asset, Assets/Showcase/Levels/LevelBuilderSettings.asset (Tools > Meridian Motion > Showcase > Levels > Generation Settings selects it). Each section of its inspector covers a family of pieces:
- stair profile and nosings;
- deck thickness, bridge length, walkway columns and trusses;
- guardrail height, posts and rails;
- wall pilasters, opening frames and skirtings;
- platform copings;
- column chamfers and accent strips;
- I-beams, trusses, braced frames and brackets;
- light fixtures (ceiling panels, strip lights, door lights, bollards, floodlights, accent posts) and the underground lights;
- pipes, utility stations and vents;
- markings (hazard stripes, corner brackets, floor labels) and signs (gantries, area signs, lettering);
- dressing (banners, guide lines, spawn pads, future-mechanic marks, rulers, tower bands);
- foliage (tree and shrub sizes, which flora kinds trees and shrubs are, and how the ivy and vines grow (see Flora), planters, how far apart and how much room the scattered trees need, lawn cells and margins, and the seed; the grass on the lawns has a style of its own: see Grass);
- mechanics (edge bands, timing gates, low beams, ladders, ropes, ziplines, bounce pads, and the cells water's surface is drawn in);
- culling (whether to bake occlusion, and its smallest occluder, smallest hole and backface threshold);
- and the sun and haze.

Change a value and rebuild a level to see it (the Level Playground builds in a couple of seconds). It's made with its defaults the first time a level's built, if it's missing. Where the levels put things (their layouts, a stair's width) stays in each level's spec, and how the surfaces look in the materials themselves.

### Materials
The levels share a palette of materials, after the style reference's colours (graphite, concrete, steel grey and an orange accent), all made with the noise-built concrete Shader Graph (Assets/Showcase/Materials/NoiseConcrete.shadergraph: noise, no textures, with recessed panel seams, metallic and emission settings; its noise is laid out in world space, or in the object's own with Noise In Object Space on):
- Concrete (decks, floors, steps);
- Panel (walls and large masses, in panels with recessed seams, each panel a shade lighter or darker);
- Ground (darker, in larger paving slabs);
- Graphite (posts, rails, trims, machinery);
- Steel (columns, supports, catwalks, crates);
- Accent (orange: top rails, nosings, fascias);
- the glowing Light and Cyan, and White;
- Asphalt (dark, rough ground: the Tutorial Ring's hazard), Plate (matte blue-grey painted plate: walls marked for wall runs or slides), and Glass (see-through, made as URP Lit rather than with the concrete shader, as Water has its own: a box of it hides nothing in the occlusion bake and casts no shadow);
- Foliage (the trees' and shrubs' leaves), Soil (trunks and planters' soil) and Grass (lawns);
- and Water, made with its own shader instead (see [The water's look](#the-waters-look)).

The panel and slab sizes are each material's Panel Size. Each piece chooses its own surfaces; builders pick one for a box or solid where the default, concrete, isn't right (`Graybox.GrayboxMaterial`). The materials (Assets/Showcase/Materials/Level) are made the first time a level's built (from the looks in `LevelDefinition`) and then kept, so they can be tuned by hand; delete one to have the next build make it afresh. What moves (moving platforms, pushable crates, shortcut gates, switched gates and switches' handles) is given each surface's moving variant instead, `Level_[Surface] (Moving).mat` beside it: a material variant with Noise In Object Space on, so the noise moves with it rather than sliding over it as it goes, and otherwise following the material it's of (tune that one). Each is made the first time a build asks for it (`Graybox.ForMoving`).

### Environment
It's lit as a sunny midday for URP: a high sun with soft shadows, a procedural sky that lights the ambient and reflections, light haze, and a global post-processing volume (ACES tonemapping, light bloom, a little contrast). The sun and haze are the generation settings' Environment section. The PC render pipeline asset (Assets/Settings/PC_RPAsset.asset) has its shadow Max Distance raised well above URP's default, so the terraces' shadows reach across the hub.

## The Meridian Basin
The Meridian Basin (Assets/Showcase/Scenes/MeridianBasin) is a variant of the Meridian Complex sunk into a terraced octagonal pit: a park on the floor and terrace rings stepping up from it to the rim (each part of its spec is a level, L0 Central Park to L5 Operations Ring), with interiors set into the terraces, the Ascension Spire standing in the park with bridges out to the terraces, and the Service Lift as the one tunnel, a shortcut. It's compact and vertical: the walls between the terraces are too high to climb, and besides a stair up each, the ways up are platforming (jumps to ledges, double jumps, lifts, and halls and hatches with a way up inside). It's built from the same pieces, materials and lighting as the complex, after a reference sheet in ReferenceAssets/Image References/Concept Art (MeridianBasinRef.png).

Its spec, Assets/Showcase/Levels/MeridianBasin.level.json, is written by a Python script, Tools/LevelSpec/examples/meridian_basin.py, which works the layout out (eight faces on each ring, the climbs graded to the movement's limits); the script's notes describe it, and its dimensions are in the script. To change it, edit the script, run it (`python3 Tools/LevelSpec/examples/meridian_basin.py`), check the spec (`levelspec check`), and build the scene from the spec: Build Level from Spec… in Unity, then Set Up Scene, or `levelspec build Assets/Showcase/Levels/MeridianBasin.level.json --unity` with Unity closed, which does both (see [Level Specs](level-specs.md)). The scene is set up to play (its Meridian Motion Setup: the spawner at its spawn markers, the camera, its moving platforms, crates and timing gates) and is in the build's scenes, after the Level Playground.

## The Tutorial Ring
The Tutorial Ring (Assets/Showcase/Scenes/TutorialRing) is the showcase's tutorial and playtest level: a ring whose first arc teaches every move, one lesson each, and whose second is an agility course mixing them, sized from what the character can do and held to it by its script's lock check and its played route. It has a page of its own: [The Tutorial Ring](tutorial-ring.md).

## The Level Playground
The Level Playground (Assets/Showcase/Scenes/LevelPlayground) is a small test scene with one of each piece the complex is built from, made by the same builders' pieces in the same material and lighting:
- an octagonal dais and a turned column at the spawn point;
- a terrace cut at 45° up a ramp, with guardrails;
- a stair to a walkway on columns, two octagonal towers joined by a suspended walkway, a jump gap and a diagonal bridge out to a connection marker;
- a walled building with a doorway, a window, a crate and a shelf;
- an underground stairwell, passage, lit room and ventilation shaft;
- one of each of the Calibration Annex's tests (steps either side of the step limit, a ledge, a slope, a low tunnel, a narrow beam beside a wall-run wall);
- one of each mechanic (a lift, a ladder up to the lift's landing, a slide gate, a timed run and a crate to push; see [Level mechanics](#level-mechanics));
- in the far west, the mechanics in the air: a tower, up a ladder or a bounce pad, with a zipline from its top south down to the ground, and a rope on a gantry over a gap between two raised platforms, meant to be crossed on the rope (the levelspec tool's movement checks grade the gap against what the character can do: see [Level Specs](level-specs.md)), the near one with a climbable panel up its side;
- in the north-east, a pool sunk into the ground: water over a tiled basin, a beach sloping in at its west end to a shallow shelf, and a drop-off to a deep end to dive in, with an arch to swim through along its floor and a ladder up its east wall;
- and placeholders for mechanics to come.

Its source is its spec, Assets/Showcase/Levels/LevelPlayground.level.json. It builds in a couple of seconds (Build Level from Spec, or `-executeMethod MeridianMotion.Showcase.Levels.LevelSpecTools.BuildFromCommandLine -spec Assets/Showcase/Levels/LevelPlayground.level.json`), so changes to the level's pieces can be tried there before rebuilding the whole complex. Like the complex, rebuilding it removes its game setup: run Set Up Scene again afterwards.

## The showcase's character

The showcase's levels are played with the Character prefab wearing the showcase's own model, the MeridianComplexSuit (Assets/Showcase/Models/Humanoid/MeridianComplexSuit), not the package's mannequin: the prefab keeps the mannequin, since nothing that ships may name the showcase's content. The one place that names it is `ShowcaseCharacterModel` (Assets/Showcase/Editor/LevelChecks, by the model source's GUID). Set Up Scene gives it to the spawner of a scene in Assets/Showcase/Scenes when no model was chosen (a model chosen, in the window or with `-model`, still wins), and the movement envelope the levels are checked and sized against is measured with the body it gives the character (see [Level Specs](level-specs.md)), so the levels suit the character they're played with. Changing the model means changing it there, writing the envelope again, rerunning the spec scripts that size from it and rebuilding and setting up their scenes.

## The HUD
The showcase's levels have a HUD of their own on the UI framework (see [UI Framework](../ui.md)): each lap or run a course timer finishes shown as a notification, a new best as a banner across the middle (with the HUD's New Best Text), and each split as it's passed, with how far ahead of or behind the best run it is (its Split Title and Split Seconds); a marker over each course's start gate, and during a run over the gate it comes to next (`CourseTimer.NextGate`: its next split, then its finish), the other courses unmarked meanwhile (Mark Course Gates, Gate Marker Height); a minimap in a corner (its Minimap Prefab, Anchor and Offset), the level's own picture (its Level Map: `LevelMap`, which each level's build makes, a picture from above baked into the level's Environment folder by `LevelMapBaker`; **Tools > Meridian Motion > Showcase > Bake Level Map** pictures an open scene as it is), which the package's Minimap Link centres on the player; a compass along the top, turning with the main camera (its Compass Prefab, Anchor and Offset); a hint on the first spawn that the pause menu lists the controls (its Controls Hint Title, Message and Seconds); and a name tag over each NPC, showing its route's name (its NPC Label Prefab). It's `ShowcaseHUD` (Assets/Showcase/HUD, an assembly of its own knowing the UI and the level elements, nothing of the character's), which Set Up Scene adds only to the showcase's own scenes (those in Assets/Showcase), connecting the spawner's On Character Spawned and On Npc Spawned to it; a project's scenes get no HUD. Its prefabs (Showcase HUD, NPC Label) are made where missing by **Tools > Meridian Motion > Showcase > Create Showcase HUD**, then edited by hand. Rebuilding a level removes its setup, HUD included: set it up again.

## Level mechanics
The level's mechanics (its moving platforms, ropes, ladders, water...) are fixtures: geometry named for what it is, which `LevelFixtureSetup` turns into the level element it stands for as each level's built. Their names and settings, and how to add a new one, are in [Adding Level Content](../traversal.md#level-fixtures).

## Mechanics in the showcase levels
Each mechanic is a piece of the levels' builders (Graybox.Mechanics.cs), whose geometry is named as its fixture (see [Level fixtures](../traversal.md#level-fixtures)), and the Level Playground has one of each:
- **Ladders:** the Ladder piece builds one (orange rails, steel rungs) with its back against a wall, climbed onto the floor level with its top. The Level Playground has one up the side of the lift's landing, and one up its pool's east wall.
- **Ropes:** the Rope piece hangs one from a small graphite bracket, which hangs from something (a gantry's beam). The Level Playground has one on a gantry over a gap meant to be crossed on the rope.
- **Ziplines:** the Zipline piece builds a steel cable between two graphite posts. The Level Playground has one from the top of a tower down to the ground.
- **Bounce pads:** the BouncePad piece builds a steel base with a cyan springy top (its "Spring", which squashes on each launch), launching its height and keeping its `keep` share of the character's speed across it (LaunchPad's Momentum Kept; all of it if left out). The Level Playground has one up onto its zipline tower; the Tutorial Ring's Course 2 keeps less (see [The Tutorial Ring](#the-tutorial-ring)).
- **Climbable panels:** the climbable panel piece stands a steel panel with orange holds a little proud of a wall; only the panel is climbable, not the wall, so a climb stops at its edges. The Level Playground has one up the side of the near rope platform.
- **Water:** the Water piece draws the surface over a footprint (in the Water material, below), and what's under it (a pool's basin) is built as any other floor. The Level Playground's pool has a beach, a shallow shelf, a deep end and an arch to swim under along its floor.
- **Switches:** the Switch piece stands a steel plate a little off a wall, with a lever (an orange knob for a toggle, a white one for a switch used once) or a cyan button (a momentary one), its "Handle" thrown or pressed in while it's on; the SwitchedGate piece is a steel slab with cyan bands, filling a doorway until its switches open it. The Level Playground's switch yard, a walled pen south of the start, has one of each: a lever opening and shutting its door, a button holding its door open for a short dash through, two levers either side of a door that needs both (a crate before it, to push or not), and inside, a switch used once that opens a way out through the pen's west wall for good. Each is labelled with what it does.

### Climbable paint on the levels' materials
The levels' concrete shader (NoiseConcrete) shows painted climbable areas (see [Painting climbable areas](../traversal.md#painting-climbable-areas)): it has the Climbable Mask texture and a second set of its look's settings for climbable areas (Climbable Tint, Climbable Grain, Climbable Panels and the rest of them; by default an ochre, rougher concrete in finer panels), blended in where the mask is white. The level materials made with it are given ClimbableMask_None as their own mask when they're made, so unpainted objects show none.

The builders give their meshes the UV2 the paint needs (each face a chart of its own, packed into the square at one scale), and the levels' boxes use Graybox Cube (Assets/Showcase/Models/Level), Unity's cube with a UV2.

### The water's look
The levels' water is drawn with its own shader, Assets/MeridianMotion/Content/Materials/Water.shader (the Level_Water material, made the first time a level's built), whose whole look is built from noise in world space with no textures, as the other surfaces' is:
- layers of drifting noise make the ripples, which bend the surface's normal (Ripple Size, Ripple Speed, Ripple Strength) and lift and lower it a little (Wave Height);
- the sky reflects in it, more at a glancing look, and the sun glints off the ripples (Smoothness, Sky Reflection, Sun Glints);
- how much water is under each point (from the camera's depth texture) tints it from Shallow Colour to Deep Colour, from see-through to nearly opaque (Depth To Deep, Shallow Opacity, Deep Opacity);
- and foam rims what stands in the water, broken up by noise (Foam Colour, Foam Distance, Foam Breakup).

From under the surface it's a murky ceiling. The depth effects need the render pipeline asset's Depth Texture on (the PC asset has it); without it, the water all looks deep and has no foam. What a camera under the water sees is the UnderwaterView's (see [The view underwater](../traversal.md#the-view-underwater)).
