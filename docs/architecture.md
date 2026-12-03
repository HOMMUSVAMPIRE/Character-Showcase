# Architecture
How the project fits together: what happens in one physics step, which code may know about which, and where each kind of thing lives. The rules for changing it are in AGENTS.md; this page is the map. Terms used here are in the [Glossary](glossary.md).

*See also:* [Troubleshooting](troubleshooting.md), [Unity Basics](unity-basics.md).

## The parts
The package is one folder, `Assets/MeridianMotion` (its code in Runtime/ and Editor/, its assets in Content/, its tests in Tests/); the showcase, which doesn't ship, is `Assets/Showcase`.
- **The character** (Assets/MeridianMotion/Runtime/Characters: Character/, Motor/, Body/):
  - `MMotionCharacter` drives it, and `CharacterSpawner` spawns it, and NPCs.
  - `MMotionMotor` moves it, resolving collision itself, with sweeps of its body rather than the physics solver.
  - Its body is a `CharacterBody`: a shape, not a collider (`PrimitiveBody`, shaped as one of Unity's primitive colliders is), held standing, low or lying.
  - The character has no collider: what meets it meets its model's hitboxes (`CharacterHitboxes`).
- **Input** (Assets/MeridianMotion/Runtime/Characters/Input, and its InputSources/): each physics step the character is given one input frame (`CharacterInputFrame`) by its input source: the player's device for the local player (`PlayerInputReader`, latching it into one frame a step with `InputLatch`), a script or an NPC's route for others. An `CharacterInputRecorder` records the frames, to be replayed (`InputRecording`). See [Input](movement.md#input) and [NPCs and input sources](spawning.md#npcs-and-input-sources).
- **The movement** (Assets/MeridianMotion/Runtime/Characters/MovementModes): a movement mode (`StandardMovementMode`, a ScriptableObject asset) made of movement components (walking and running, falling and air handling, and each ability), which the `MMotionMotor` runs every physics step. See [Movement](movement.md).
- **Animation, IK and models** (Assets/MeridianMotion/Runtime/Characters/Animation, IK, Models): `MMotionAnimator` turns what the movement did into an animation state for the model; `CharacterModelSlot` gets the model from a model source; IK components keep hands and feet on things. See [Character Model and Animations](animation.md).
- **Effects** (Assets/MeridianMotion/Runtime/Characters/Effects): `WaterEffects` plays splashes and ripples from the movement's events and state, as prefabs anyone can replace (see [Climbing and Traversal](traversal.md#splashes-and-ripples)).
- **The camera** (Assets/MeridianMotion/Runtime/Cameras): `MMotionCameraRig`, which follows any Transform. See [Camera System](camera.md).
- **The level elements** (Assets/MeridianMotion/Runtime/LevelElements, an assembly of their own): what the character traverses and the levels are equipped with (water and its underwater view, climbable and painted surfaces, ladders, ropes, ziplines, bounce pads, conveyor belts, moving platforms, pushables, the course timer and timing gates, the level clock, stable IDs). Their editor assembly (Editor/) holds the climbable paint tool and `LevelFixtureSetup`, which turns a level's named fixtures into level elements. See [Climbing and Traversal](traversal.md) and [Test Levels](showcase/levels.md).
- **The level builders** (Assets/Showcase/Editor/Levels): editor tools that generate the showcase's graybox levels from pieces, recorded as level specs, and attach the level elements as they build. See [Test Levels](showcase/levels.md) and [Level Specs](showcase/level-specs.md).
- **The pipeline and the level checks** (Assets/Showcase/Editor/Pipeline, Assets/Showcase/Editor/LevelChecks): the mannequin's, the fox's and the flora's generators, which run Blender (and only that: the fox is then prepared as any generic-rig character, by the shipped `GenericRigModelImporter`), and the movement envelope the level specs are checked against. Each is an editor assembly of its own, so the character can ship without them (AGENTS.md, The package line).

## One physics step
Movement runs in `FixedUpdate`; what's only seen (smoothing the model's turn, animation) runs in `Update`, from the last finished step.

```mermaid
flowchart TD
    A["MMotionCharacter.StepMovement (FixedUpdate)"] --> B["MMotionMotor.Step<br/>(the step's input frame, from the character's input source)"]
    B --> C["Ground carry and grounded check<br/>(MMotionMotor.Ground.cs)"]
    C --> C2["InputState: presses and holds from the frame;<br/>the look from the frame (MovementStep.look)"]
    C2 --> D["Movement mode: Run"]
    subgraph Mode["StandardMovementMode, its components in list order"]
        D --> D1["AdvanceTimers"]
        D1 --> D2["BeforeAbilities (gravity)"]
        D2 --> D3{"TakeOver: does an<br/>ability take the character?"}
        D3 -- no --> D4["BeforeLocomotion (crouching)"]
        D4 --> D5["Locomotion (friction, walking, air steering)"]
        D5 --> D6["AfterLocomotion (dashing, then jumping)"]
        D3 -- yes --> D7
        D6 --> D7["Posture (body lowered while kept low)"]
        D7 --> D8["FinishStep (fall speed limit)"]
    end
    D8 --> E["CheckMovementValid: body sweeps against the world,<br/>probes put the feet on the ground<br/>(MMotionMotor.Collision.cs, .Hover.cs, CharacterBody)"]
    E --> F["AfterMovementResolved (things moved with the character)"]
    F --> G["CompleteMovement: moves the Rigidbody"]
    G --> H["Events raised (MovementEvents)"]
    H --> H2["FinishStep: the step's data kept as the last step's"]
    H2 -. "next Update" .-> I["MMotionAnimator: builds CharacterAnimationState,<br/>passes it and the events to the model's translator"]
```

What each part hands on:
- The mode fills in a `MovementStep` for the step: where the character means to go, how fast, which way it faces, and its `CharacterState` flags (grounded, jumping, wall running, ...).
- `CheckMovementValid` resolves that against the world, removing blocked momentum and recording which sides were blocked: the body (its parts lifted a step above the feet, hovering over steps) meets walls and ceilings, and probes under the feet put them on the ground (see [Collision](movement.md#collision)). What it did is recorded too (`MovementStep.resolution`), for seeing why the character moved as it did.
- The step's events (`MovementEvents`: jumped, landed, a ledge grabbed, ...) come from its flags changing between steps.
- Animation never reaches into the movement: it reads the last step's `MovementStep` and the events, and its translator sets the model's Animator.

## What may know about what
The runtime assemblies, each knowing only what's below it, and nothing the arrows don't show:

```mermaid
flowchart TB
    Bridge["MeridianMotion.CharacterUI<br/>(the bridge: replays in the pause menu, the HUD's prompt, ability bar and minimap)"]
    Characters["MeridianMotion.Characters<br/>(character, movement, animation, models)"]
    UI["MeridianMotion.UI<br/>(windows, dialogs, the HUD widgets)"]
    Cameras["MeridianMotion.Cameras<br/>(the camera rig)"]
    Levels["MeridianMotion.Levels<br/>(ropes, water, platforms, ...)"]
    Queries["MeridianMotion.PhysicsQueries<br/>(growing query buffers)"]
    Bridge --> Characters
    Bridge --> UI
    Characters --> Levels
    Levels --> Queries
    Characters --> Queries
    Cameras --> Queries
    UI ~~~ Cameras
```

On top of these, each editor assembly sits beside what it edits (`MeridianMotion.EditorTools` the character's, `.Levels.EditorTools` the level elements', `.UI.EditorTools` the UI's), and the tests beside what they test. The showcase's own assemblies (the level builders, the grass, the ivy, the audio, the HUD, the Tutorial Ring, the model pipeline: none of them ships) sit on top of the package, and nothing in the package references them. Every assembly and exactly what it may reference is AGENTS.md's [assembly table](../AGENTS.md#the-project-at-a-glance), which the hygiene check holds them to (its `ALLOWED_REFERENCES`).

The character, the camera and the UI don't reference each other at all: where one needs another, a generic hook connects them in the scene (see the rules below), and the bridge (`MeridianMotion.CharacterUI`) is the one place the character and the UI meet. The query buffers are their own assembly so the character and the camera can share them (see [why](decisions.md#physics-query-buffers-are-their-own-assembly-and-grow-november-2026)). The showcase's grass, ivy and audio core reference nothing of the project's: the level builders add them, and Set Up Scene or bridges of their own connect them to the game.

The rules this follows are AGENTS.md's [Architectural rules](../AGENTS.md#architectural-rules-do-not-break-these), which say each in full:
- **The UI knows nothing about the character, the level or the camera**: it raises generic UnityEvents, connected in the scene.
- **The camera knows nothing about the character**: it follows a plain Transform (see [Camera System](camera.md#connecting-it-to-something)).
- **The levels know nothing about the character or the camera**: the character finds the level elements; each build attaches them to its fixtures (`LevelFixtureSetup`), and Set Up Scene connects the character side.
- **Movement and animation are separate**: movement never touches Animators, models or IK.
- **Models come from a model source** (`CharacterModelSource`).
- **The movement components know each other only through their mode** (see [Adding a Movement Ability](adding-an-ability.md)).

## State and assets
- **Movement modes are shared assets.** Every character using a mode uses the same asset, so nothing about one character is kept on it: what each character is doing (its jumps left, a zipline it's riding) is kept on its `MMotionMotor`, in a state class for each ability.
- **The body moves; the hitboxes meet the world.** The movement's body is a shape it sweeps itself (`CharacterBody`), not a collider; the character has no collider of its own. What comes at it (a thrown ball, a trigger) meets its model's hitboxes (`CharacterHitboxes`, on the CharacterHitbox layer), which no movement or IK query meets. See [Collision](movement.md#collision) and [Hitboxes](animation.md#hitboxes).
- **Read the physics pose, not the Transform.** The character's Rigidbody is interpolated (and moving platforms interpolate themselves), so a Transform shows a pose between steps. Movement reads `Rigidbody.position` and `rotation`.
- **Moving ground moves first.** Each physics step a moving platform sets its new pose at once (where the level's clock, `LevelClock`, has it), before the characters step (`TickedPlatform.MoveOrder`), so a character rides it and queries it where it will be after the step ([why](decisions.md#moving-ground-moves-first-its-pose-set-at-once-november-2026)).
- **Movement has its own clock**, in whole steps: `MMotionMotor.InputTick` counts the steps taken, and is what the input frames are tagged with; `StepIndex` is the step under way (inside a step, one more than `InputTick`), and is what timing goes by (`SecondsSince`; `StepTime` is it in seconds), exact however long a character runs ([why](decisions.md#movement-keeps-time-in-ticks-november-2026)). A copy of the character can be stepped faster than real time: that's how its capabilities are measured (`MovementSimulation`), by running the real movement code.
- **Movement is deterministic on one build.** The same state, input frames and world give bit-identical steps: ties between equally good choices go by where things are (`StableOrder`), the level's moving parts go by the level's clock (`MeridianMotion.Levels.LevelClock`), and PhysX's Enhanced Determinism is on. A character's state can be saved and put back between steps (`MMotionMotor.SaveState`, with the level's saved parts: `WorldStateSnapshot`, `SavedLevelPart`), or written to bytes and read into a character on another machine in the same level (`StateSerializer`, naming the level's objects by `MeridianMotion.Levels.StableId`). Across machines a server corrects its clients ([why](decisions.md#deterministic-on-one-build-corrected-across-machines-november-2026)).
- **Generated assets are regenerated, not edited.** The mannequin, its Animator Controller, the model prefabs, the level scenes (with their level elements), the level specs and the movement envelope are all made by editor tools (the table in AGENTS.md, Generated assets).

## Where things live
Two folders: Assets/MeridianMotion, the package (what ships: its code in Runtime/ and Editor/, its assets in Content/, its tests in Tests/), and Assets/Showcase, what doesn't (the levels and their tools, the fox, the sample models, the grass, ivy, audio, HUD and the Tutorial Ring); with Tools/ beside them (the hygiene check, the test runner, the levelspec tool, the Blender scripts). Where each part is, folder by folder, is AGENTS.md's [folder table](../AGENTS.md#the-project-at-a-glance).

Why it's built this way is in [Design Decisions](decisions.md).
