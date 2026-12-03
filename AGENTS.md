# AGENTS.md

Instructions for AI agents (and people) changing this repository. Read this before editing anything. README.md and
docs/ describe what the project does; this file describes how to change it safely. docs/architecture.md is the map
of how it fits together, docs/decisions.md why, docs/glossary.md its terms, and docs/troubleshooting.md the usual
pitfalls.

## Open tasks

`ReferenceAssets/OpenTasks.md` lists the improvements chosen for this repo, in lettered categories (A, B, ...), each
with its creation date and a summary whose first sentence is its status: **COMPLETE.**, **IN-PROGRESS.** or **NOT
STARTED.** A category that isn't complete lists its tasks (C2, E10: letter and number), ordered by impact, each with
where, what's wrong, the fix and its effort. Check it before starting work, and when asked what's next. When a task is
done, strike it through and say what was done (or what's left of it); it stays until its whole category is complete.
Then the category's tasks and notes move to `ReferenceAssets/OpenTasksArchive.md`, and the category keeps only its header
and summary. IDs are fixed, never renumbered. (Tasks were numbered 1-85 before 2026-11-19: the archive maps them to
the letters, for the code comments that cite the old numbers.) Those two are the only files in `ReferenceAssets/` you
may edit. They're kept out of git, so they exist only on the machine that has them. If they're missing, say so; don't
recreate them from memory.

## The project at a glance

A Unity character controller showcase: movement and its abilities, a standalone camera rig, a generated humanoid
mannequin with animations and IK, a pipeline for other rigged humanoid models, and generated graybox test levels.

**Unity version:** `ProjectSettings/ProjectVersion.txt` is authoritative. Never change it, and never edit
`Packages/manifest.json` or `Packages/packages-lock.json` unless the task explicitly asks for a package change.

The project is two folders: **`Assets/MeridianMotion`**, the package (com.meridianmotion.charactercontroller: what ships, with its
`package.json`), and **`Assets/Showcase`**, what doesn't (the levels, the model pipeline, the fox and the sample models).
`Assets/ClimbablePaint` is the climbable paint tool's output (the showcase's masks), `Assets/Settings` the project's URP
settings, and `Assets/TextMesh Pro` Unity's; none of them ship.

| Folder | What's there |
| --- | --- |
| `Assets/MeridianMotion/Runtime/Characters/Character` | `MMotionCharacter`, `CharacterSpawner`, and what the movement and animation share: `CharacterState`, `MovementEvents`, `AbilityValues` |
| `Assets/MeridianMotion/Runtime/Characters/Motor` | `MMotionMotor` (partial, a file per area) and the types it works on: `MovementStep`, `StepResolution`, `MovementSizeScaling`, `MovementCapabilities`, `MovementSimulation` |
| `Assets/MeridianMotion/Runtime/Characters/Body` | The character's body: `CharacterBody`, `PrimitiveBody`, `BodyShape`, `BodyDefinition`, `BodyPosture` |
| `Assets/MeridianMotion/Runtime/Characters/Input` | `CharacterInputFrame`, `InputState`, `StepInputs`, `InputLatch`, `PlayerInputReader` (and `SprintToggle`), `ControlledBy`, recording (`InputRecording`, `CharacterInputRecorder`), `InputSources/` |
| `Assets/MeridianMotion/Runtime/Characters/Determinism` | Saving and restoring the movement: `ObjectGraphSnapshot`, `WorldStateSnapshot`, `StateSerializer`, `StableOrder` |
| `Assets/MeridianMotion/Runtime/Characters/MovementModes` | `MovementMode`, `AbilityMovementMode` and `MovementComponent`, `StandardMovementMode` (posture and the presses its components share; its capability measurements), `PressBuffer`, `MovementRules` (shared rules: jumps, wall jumps), `FreeSteering` (3D steering off the ground: underwater, and later flying), `MovementSettings` and `MovementTuningPreset` (saved tunings, applied by setting name), `InteractionOffer` (what the character could do with what's near it, for a prompt: `InteractionOffers`, from each component's `AddOffers`); `Components/` (every part of the movement, as a component) |
| `Assets/MeridianMotion/Runtime/Characters/Animation` | `MMotionAnimator`, `CharacterAnimationState`, the animation translators |
| `Assets/MeridianMotion/Runtime/Characters/IK` | `HumanoidIK`, the IK components on every model, and `HumanoidIKGoals` (IK goal helpers) |
| `Assets/MeridianMotion/Runtime/Characters/Models` | `CharacterModelSlot`, the model sources, `CharacterHitboxes` (the hitboxes on a model's bones), `BodyFitting` and `GenericRigSetup` (what a generic-rig character is made of, for Prepare Generic Rig Models) |
| `Assets/MeridianMotion/Runtime/Characters/Replays` | `Replay` (a recorded run and its file: keyframes of the character's and the level's state, and the input frames), `ReplayRecorder` (records the player's character's session, saves it, plays a replay back), `ReplayClock` (the level's clock offset to a replay's ticks) |
| `Assets/MeridianMotion/Runtime/Characters/Effects` | `WaterEffects` (splashes and ripples, played from the movement's events) and `IWaterEffect` |
| `Assets/MeridianMotion/Runtime/LevelElements` | The level elements, their own assembly: water (and `UnderwaterView`, the camera's fog under it), climbable and painted climbable surfaces, ladders, ropes, ziplines, bounce pads, conveyor belts, moving platforms, pushables, the course timer and timing gates, switches and the gates they open (`LevelSwitch`, `LevelSwitchEvents`, `SwitchedGate`), the level clock and stable IDs, `SavedLevelPart` (what saves an element's state with the level), `InteractionLabel` (what a level element's prompt says) and `LevelMap` (a level's picture from above, for a minimap) |
| `Assets/MeridianMotion/Runtime/Cameras` | The camera rig (its own assembly) |
| `Assets/MeridianMotion/Runtime/UI` | The UI framework (its own assembly, from ReferenceAssets/Implementation Guidance/UI_Framework_Blueprint.md): `UIManager` (the canvases, the open windows, the Back key), `RootUIPrefab` (every window's base), `UIWindowCatalog`, `UIClock`, `UIUtility`; `Dialogs/` (`UIMessageBox` and its prompt); `Windows/` (`PauseMenu`, and `PauseMenuOnBack`, which opens it on Back); `Lists/` (`DataDisplay`, `DataDisplayList` and the categorized list); `Tabs/` (`TabGroup`, `Tab`); `Menus/` (`UIRightClickMenu`); `Notifications/`; `Rules/` (`RulesService`, `UIRule`, the gated controls); `World/` (`FollowWorldTransformUIPrefab`); `Widgets/` (`LayoutRebuildHelper`, `ThemedButton`, `HUDWidget`: a HUD widget placed on the screen and shown or hidden by an event); `Theme/` (`UITheme`, the colours by `UIColorRole`, the corners, outlines, glow, fonts and icon overrides; `ThemedText`); `Shapes/` (`UIShapeGraphic` and the shapes it's the base of, meshes with no sprites: `ChamferedBox`, `SkewedBar`, `DiamondShape`, `RingShape`, `StripeFill`, `CornerBrackets`, `Divider`, `TrapezoidShape`); `Icons/` (`UIIcon`, the icons drawn in code: `UIIconLibrary`, by name, and `UIIconPainter`); `Controls/` (`ControlsList` and its rows, rebinding, `ControlSchemeTracker`, `SavedBindings`, `ControlOptions` and `ControlOptionToggle`: the game's on/off control options); `HUD/` (the HUD widgets: `InteractPrompt`, `UIRadialProgress`, `AbilityBar`, `AbilityTile`, `Reticle`, `WorldMarker`, `MinimapView` and `IMinimapSource`, `UICompass`, `DialoguePanel`) |
| `Assets/MeridianMotion/Runtime/CharacterUI` | The bridge between the character and the UI (its own assembly, which ships with the UI): `ReplayMenu` (the pause menu's Replays tab, for a scene's `ReplayRecorder`), `SprintModeOption` (the controls page's Sprint option: held or toggled), and the HUD's connections on their base `PlayerCharacterLink` (the player's character, once it spawns): `InteractionPrompts` (the interact prompt, from the character's `InteractionOffers`), `AbilityBarLink`, `MinimapLink` |
| `Assets/MeridianMotion/Runtime/PhysicsQueries` | The growing query buffers (its own assembly) |
| `Assets/MeridianMotion/Editor` | The editor tools: `Models/` (HumanoidModelImporter, GenericRigModelImporter and what they share, `ModelPreparation`; HitboxFitter, HitboxLayerSetup, the Character Doctor), `Animation/` (clip importers), `Scene/` (Set Up Scene, New Character), `Effects/` (the default water effects), `Movement/` (the movement mode's inspector, tuning presets, New Ability), `Settings/` (`MeridianMotionAssets`, finding the package's assets by GUID; `MeridianMotionSettings`, Project Settings > Meridian Motion); `LevelElements/` (the level elements' editor assembly: the climbable paint tool, and `LevelFixtureSetup`, which turns a level's named fixtures into level elements and holds the names); `UI/` (the UI's editor assembly: `UIAssets`, Create UI Assets and Rebuild UI Assets; `UIFonts`; `UIThemeFallback`; `UISceneSetup`, adding the UI to every scene Set Up Scene sets up; `Gallery/`, the UI gallery and its pictures) |
| `Assets/MeridianMotion/Content` | The assets that ship: `Prefabs/` (Character, Camera Rig, Input Manager, the water effects), `Movement/` (StandardMovementMode, Character Body), `Animation/` (the mannequin's controller, layouts and translator, the generic rig layout, and the Quaternius clip libraries it plays), `Models/Humanoid/Mannequin`, `Materials/` (the water shaders and effects, the unpainted climbable mask), `Input/` (the input actions), `UI/` (the UI Manager with its notifications, the dialogs, the pause menu, the context menu, the notification styles, the click blockers, the widgets, the window catalog, the theme, `HUD/` (the HUD widgets), and `Fonts/`: Chakra Petch, its licence and its TextMeshPro assets) |
| `Assets/MeridianMotion/Tests` | `EditMode/` and `PlayMode/` tests, each fixture in a folder (and namespace) for its area: `Movement/`, `InputAndDeterminism/`, `Abilities/`, `Traversal/`, `Animations/`, `Models/`, `Cameras/` (PlayMode only), `UI/`, `Spawning/` (EditMode has only the areas it has fixtures in; its `LevelElements/` holds the level elements' fixtures); `Shared/`; what fixtures share (the rig, `CharacterRigFixture`, `AnimationTestsBase`) at each mode's root |
| `Assets/Showcase/Editor` | `Levels/` (the level builders: `Graybox/`, the pieces and the build; `Specs/`, building from level specs, and the Level Editor), `Pipeline/` (`Mannequin/`: MannequinGenerator; `GenericRigs/`: FoxGenerator; `Flora/`: FloraGenerator, `FloraSeeds` and `FloraPictures`; `Blender/`: `BlenderRunner`, finding Blender and running the generators' scripts) and `LevelChecks/` (the movement envelope: `MovementEnvelopeWriter`, `MovementEnvelopeAutoWriter`; and `ShowcaseCharacterModel`, the showcase's character model, which it's measured with and Set Up Scene gives the showcase's scenes), each an assembly of its own |
| `Assets/Showcase/HUD`, `Assets/Showcase/Editor/HUD`, `Assets/Showcase/Tests/HUD` | The showcase's HUD on the UI framework (`ShowcaseHUD`: lap times, NPC name tags, a controls hint), what adds it to the showcase's scenes in Set Up Scene (`ShowcaseHUDSetup`) and makes its prefabs (`ShowcaseHUDAssets`), and its PlayMode tests, each an assembly of its own |
| `Assets/Showcase/TutorialRing`, `Assets/Showcase/Editor/TutorialRing`, `Assets/Showcase/Tests/TutorialRing` | The Tutorial Ring's game (`TutorialRingSetup`, `TutorialLessonTracker`, `TutorialPromptPresenter` and its Lesson Prompt window, `PlaytestSessionLog`, `TutorialRingDevKeys`; the lessons' ghosts: `LessonGhost`, `TutorialGhostRecorder`, `TutorialGhostPass`, `TutorialGhostCatalog`), its lessons (`Tutorial Lessons.asset`), what makes its assets (`TutorialRingAssets`) and adds it in Set Up Scene to its scene (`TutorialRingSceneSetup`), and its PlayMode tests (on the character's test rig, and in its scene), each an assembly of its own |
| `Assets/Showcase/Grass`, `Assets/Showcase/Editor/Grass`, `Assets/Showcase/Tests/Grass` | The levels' grass (`GrassField`: blades made on the GPU each frame from a mask the level builders lay over the lawns, `GrassBlades.compute`, `Grass.shader`, what they share in `GrassCommon.hlsl`; `GrassStyle`, how it looks, and `Styles/`; the lawns' `Lawn.shader` and `Lawn.mat`; `GrassWind`, the level's wind; `GrassBender`, `GrassBenders` and `GrassBending`, characters pushing it aside), its editor tools (`GrassAssets`, Create Grass Assets; `GrassStyleEditor`, Use in the Open Scenes; `GrassBenchmark`, Measure Grass: what the grass costs at fixed spots, with pictures; `GrassSceneSetup`, the benders in Set Up Scene), and its PlayMode tests and diagnostics (`Assets/Showcase/Tests/Grass`), each an assembly of its own |
| `Assets/Showcase/Ivy` | The walls' ivy and vines, placed on the GPU each frame as the grass is (`IvyField`, its masks grown by `IvyGrowth`; `IvyLeaves.compute`, `Ivy.shader`, `IvyFar.shader`, `IvyCommon.hlsl`; its style, `IvyStyle`, and `Styles/`), pictured and timed by Measure Ivy (`IvyPictures`, in `Assets/Showcase/Editor/Grass`, which holds it to `IvyBudget`). The `Ivy` and `Vines` pieces grow a face's ivy or vines as a level's built (`Graybox.WallFlora.cs`). Its tests: `IvyGrowthTests` (`Assets/Showcase/Tests/Levels`), `IvyFieldTests` (`Assets/Showcase/Tests/Grass`) |
| `Assets/Showcase/Audio`, `Assets/Showcase/CharacterAudio`, `Assets/Showcase/UIAudio`, `Assets/Showcase/Editor/Audio`, `Assets/Showcase/Tests/Audio` | The showcase's audio (docs/showcase/audio.md): its core, which knows nothing of Meridian Motion's (`AudioService`, playing `SoundRequest`s through a pool of voices, its buses, filters and saved volumes; `SoundEvent`, `AudioBus`, `SoundLibrary`; `MusicPlayer`, `MusicTrack`, `SceneMusic`; `SoundEmitter`), and what Create Audio Assets makes (`Buses/`, `Surfaces/`, `Sounds/`, `Music/`, the sets, the library, `Audio.prefab`); the character's and the level's sounds (`CharacterSounds`, `CharacterSoundSet`, footsteps, surfaces from `SurfaceTag`s, the grass and the materials, `CharacterAudioDirector`, `LevelSounds`); the UI's (`UISounds`, `UISoundRelay`, on the UI framework's generic hooks); its editor tools (`AudioAssets`, Create Audio Assets; the inspectors; `AudioSceneSetup`, Set Up Scene) and its PlayMode tests, each an assembly of its own |
| `Assets/Showcase/Flora` | The flora's shaders (`FloraLeaf.shader`, `FloraBark.shader`, and `FloraCommon.hlsl`: swaying in the grass's wind, leaves recoloured to the grass's palette). No code: the flora's generator is the pipeline's (`Assets/Showcase/Editor/Pipeline/Flora`), and the level pieces place its prefabs (`Graybox.Flora.cs`; ivy and vines on plain walls only, `Graybox.WallFlora.cs`) |
| `Assets/Showcase/Tests/Levels` | The level builders' and level checks' EditMode fixtures (an assembly of their own) |
| `Assets/Showcase` (the rest) | `Levels/` (the level specs and `LevelBuilderSettings.asset`), `Scenes/`, `Materials/` (the levels' and NoiseConcrete), `Models/` (`Generic/Fox`, the sample humanoids in `Humanoid/`, `Level/`), `Prefabs/Fox.prefab`, `Movement/Fox Movement.asset`, `Animation/CMU` (motion capture, which can't ship: its license forbids selling it as animation). It's the project's output folder (Project Settings > Meridian Motion), so what the tools make goes here: prepared models, and `Characters/` (made with New Character, each in a folder of its own: its prefab, a variant of Character.prefab, its movement copy, and its own model source with an animation set; not there until one is made) |
| `Tools` | `run_tests.py` (runs the Unity tests from the command line) and `Tests/` (its tests), `CI/` (hygiene check), `LevelSpec/` (levelspec tool), `Mannequin/`, `Fox/` and `Flora/` (Blender scripts), `Blender/` (what they share: `blender_common.py`, the FBX export and posing helpers), `Animation/` (Blender scripts for clip libraries: root motion, rest pose, and taking Quaternius's male mannequin out of its library), `Audio/` (`make_sfx.py`: the character's sound effects, synthesized in pure Python), `Playtest/` (`analyse_replays.py`: how playtest sessions went, from their replays and results files, docs/replays.md; and `tests/`) |

| Assembly | Folder | Namespace | May reference |
| --- | --- | --- | --- |
| `MeridianMotion.PhysicsQueries` | `Assets/MeridianMotion/Runtime/PhysicsQueries` | `MeridianMotion.PhysicsQueries` | nothing (the growing query buffers, `QueryBuffer`: shared by the character and the camera, so it knows neither) |
| `MeridianMotion.Levels` | `Assets/MeridianMotion/Runtime/LevelElements` | `MeridianMotion.Levels` | MeridianMotion.PhysicsQueries **only** (the level elements: used by the character and the level builders, so they know neither) |
| `MeridianMotion.Levels.EditorTools` | `Assets/MeridianMotion/Editor/LevelElements` | `MeridianMotion.Levels.EditorTools` | MeridianMotion.Levels **only** (the climbable paint tool, `LevelFixtureSetup`) |
| `MeridianMotion.Characters` | `Assets/MeridianMotion/Runtime/Characters` | `MeridianMotion.Characters` | Unity.InputSystem, MeridianMotion.PhysicsQueries, MeridianMotion.Levels |
| `MeridianMotion.Cameras` | `Assets/MeridianMotion/Runtime/Cameras` | `MeridianMotion.Cameras` | Unity.InputSystem, MeridianMotion.PhysicsQueries **only** |
| `MeridianMotion.UI` | `Assets/MeridianMotion/Runtime/UI` | `MeridianMotion.UI` | Unity.InputSystem, Unity.TextMeshPro, UnityEngine.UI **only** (nothing of Meridian Motion's) |
| `MeridianMotion.CharacterUI` | `Assets/MeridianMotion/Runtime/CharacterUI` | `MeridianMotion.CharacterUI` | MeridianMotion.Characters, MeridianMotion.UI **only** (the bridge: what connects the character to the UI, which know nothing of each other; it ships if the UI does) |
| `MeridianMotion.UI.EditorTools` | `Assets/MeridianMotion/Editor/UI` | `MeridianMotion.UI.EditorTools` | MeridianMotion.UI, MeridianMotion.CharacterUI, MeridianMotion.EditorTools, MeridianMotion.Characters, MeridianMotion.Cameras, Unity.InputSystem, Unity.TextMeshPro, UnityEngine.UI (making the UI's prefabs, and connecting it in Set Up Scene; nothing but the EditMode tests and the showcase HUD's editor tools references it) |
| `MeridianMotion.EditorTools` | `Assets/MeridianMotion/Editor` (except `LevelElements/` and `UI/`) | `MeridianMotion.EditorTools` | MeridianMotion.Characters, MeridianMotion.Cameras, MeridianMotion.Levels, MeridianMotion.Levels.EditorTools |
| `MeridianMotion.Showcase.Pipeline` | `Assets/Showcase/Editor/Pipeline` | `MeridianMotion.Showcase.Pipeline` | MeridianMotion.Characters, MeridianMotion.EditorTools (the generators and `BlenderRunner`; its internals through `InternalsVisibleTo`, in `Assets/MeridianMotion/Editor/AssemblyInfo.cs`) |
| `MeridianMotion.Showcase.LevelChecks` | `Assets/Showcase/Editor/LevelChecks` | `MeridianMotion.Showcase.LevelChecks` | MeridianMotion.Characters, MeridianMotion.EditorTools (the movement envelope and the showcase's character model; its internals as the pipeline does) |
| `MeridianMotion.Showcase.HUD` | `Assets/Showcase/HUD` | `MeridianMotion.Showcase.HUD` | MeridianMotion.UI, MeridianMotion.Levels, Unity.TextMeshPro **only** (nothing of the character's) |
| `MeridianMotion.Showcase.HUD.EditorTools` | `Assets/Showcase/Editor/HUD` | `MeridianMotion.Showcase.HUD.EditorTools` | MeridianMotion.Showcase.HUD, MeridianMotion.UI, MeridianMotion.UI.EditorTools (the theme, rebuilding in place), MeridianMotion.EditorTools, MeridianMotion.Characters, Unity.TextMeshPro, UnityEngine.UI |
| `MeridianMotion.Showcase.Tests.HUD` | `Assets/Showcase/Tests/HUD` | `MeridianMotion.Showcase.Tests.HUD` | MeridianMotion.Showcase.HUD, MeridianMotion.UI, MeridianMotion.Levels, MeridianMotion.Tests.Shared, UnityEngine.UI |
| `MeridianMotion.Showcase.TutorialRing` | `Assets/Showcase/TutorialRing` | `MeridianMotion.Showcase.TutorialRing` | MeridianMotion.Characters, MeridianMotion.Levels, MeridianMotion.UI, Unity.InputSystem, Unity.TextMeshPro |
| `MeridianMotion.Showcase.TutorialRing.EditorTools` | `Assets/Showcase/Editor/TutorialRing` | `MeridianMotion.Showcase.TutorialRing.EditorTools` | MeridianMotion.Showcase.TutorialRing, MeridianMotion.Characters, MeridianMotion.EditorTools, MeridianMotion.UI, MeridianMotion.UI.EditorTools, Unity.InputSystem, Unity.TextMeshPro, UnityEngine.UI, Unity.RenderPipelines.Core.Runtime, Unity.RenderPipelines.Universal.Runtime (the height shading's pass on the renderers) |
| `MeridianMotion.Showcase.Tests.TutorialRing` | `Assets/Showcase/Tests/TutorialRing` | `MeridianMotion.Showcase.Tests.TutorialRing` | MeridianMotion.Showcase.TutorialRing, MeridianMotion.Characters, MeridianMotion.Levels, MeridianMotion.UI, MeridianMotion.Tests.Shared, MeridianMotion.Tests.PlayMode (the rig), Unity.InputSystem, UnityEngine.UI |
| `MeridianMotion.Showcase.Levels` | `Assets/Showcase/Editor/Levels` | `MeridianMotion.Showcase.Levels` | Unity.RenderPipelines.Core.Runtime, Unity.RenderPipelines.Universal.Runtime, Unity.TextMeshPro, MeridianMotion.Levels, MeridianMotion.Levels.EditorTools, MeridianMotion.Showcase.Grass, MeridianMotion.Showcase.Ivy **only** |
| `MeridianMotion.Showcase.Grass` | `Assets/Showcase/Grass` | `MeridianMotion.Showcase.Grass` | nothing (the levels' grass: it knows nothing of the character, the level elements or the camera) |
| `MeridianMotion.Showcase.Ivy` | `Assets/Showcase/Ivy` | `MeridianMotion.Showcase.Ivy` | nothing (the walls' ivy, placed on the GPU: `IvyField`, `IvyGrowth`, `IvyStyle`. It reads the wind and the palette as the flora's shaders do, from globals) |
| `MeridianMotion.Showcase.Tests.Grass` | `Assets/Showcase/Tests/Grass` | `MeridianMotion.Showcase.Tests.Grass` | MeridianMotion.Showcase.Grass, MeridianMotion.Showcase.Ivy, MeridianMotion.Characters, MeridianMotion.Tests.Shared, Unity.RenderPipelines.Universal.Runtime (the grass's and the ivy's PlayMode tests and diagnostics; the character, to walk it through the grass) |
| `MeridianMotion.Showcase.Audio` | `Assets/Showcase/Audio` | `MeridianMotion.Showcase.Audio` | nothing (the audio core: knows nothing of the character, the level, the UI or the camera, so it could be a package of its own) |
| `MeridianMotion.Showcase.CharacterAudio` | `Assets/Showcase/CharacterAudio` | `MeridianMotion.Showcase.CharacterAudio` | MeridianMotion.Showcase.Audio, MeridianMotion.Characters, MeridianMotion.Levels, MeridianMotion.Showcase.Grass **only** (the character's and the level's sounds; the grass, for whether there's grass underfoot) |
| `MeridianMotion.Showcase.UIAudio` | `Assets/Showcase/UIAudio` | `MeridianMotion.Showcase.UIAudio` | MeridianMotion.Showcase.Audio, MeridianMotion.UI, UnityEngine.UI **only** (the UI's sounds) |
| `MeridianMotion.Showcase.Audio.EditorTools` | `Assets/Showcase/Editor/Audio` | `MeridianMotion.Showcase.Audio.EditorTools` | MeridianMotion.Showcase.Audio, MeridianMotion.Showcase.CharacterAudio, MeridianMotion.Showcase.UIAudio, MeridianMotion.UI, MeridianMotion.EditorTools, MeridianMotion.Characters (the audio's assets, its inspectors, and adding it in Set Up Scene) |
| `MeridianMotion.Showcase.Tests.Audio` | `Assets/Showcase/Tests/Audio` | `MeridianMotion.Showcase.Tests.Audio` | MeridianMotion.Showcase.Audio, MeridianMotion.Showcase.CharacterAudio, MeridianMotion.Showcase.UIAudio, MeridianMotion.UI, MeridianMotion.Showcase.Grass, MeridianMotion.Characters, MeridianMotion.Levels, MeridianMotion.Tests.Shared, MeridianMotion.Tests.PlayMode (the rig), UnityEngine.UI (the audio's PlayMode tests) |
| `MeridianMotion.Showcase.Tests.Audio.EditMode` | `Assets/Showcase/Tests/Audio/Editor` | `MeridianMotion.Showcase.Tests.Audio` | MeridianMotion.Showcase.Audio, MeridianMotion.Showcase.CharacterAudio, MeridianMotion.Showcase.UIAudio, MeridianMotion.Showcase.Audio.EditorTools, MeridianMotion.Characters, MeridianMotion.EditorTools, MeridianMotion.Tests.Shared (the audio's EditMode tests: what Create Audio Assets and Set Up Scene make) |
| `MeridianMotion.Showcase.Grass.EditorTools` | `Assets/Showcase/Editor/Grass` | `MeridianMotion.Showcase.Grass.EditorTools` | MeridianMotion.Showcase.Grass, MeridianMotion.Showcase.Ivy (the ivy's pictures and timing, `IvyPictures`), Unity.RenderPipelines.Universal.Runtime, MeridianMotion.EditorTools, MeridianMotion.Characters (the grass's assets, its style's inspector, the benchmark, and the grass benders in Set Up Scene) |
| `MeridianMotion.Tests.EditMode` | `Assets/MeridianMotion/Tests/EditMode` | `MeridianMotion.Tests.EditMode`, a fixture in `.EditMode.<Area>` (its folder) | MeridianMotion.Characters, MeridianMotion.EditorTools, MeridianMotion.Tests.Shared, MeridianMotion.PhysicsQueries, MeridianMotion.Levels, MeridianMotion.Levels.EditorTools, MeridianMotion.UI, MeridianMotion.UI.EditorTools, MeridianMotion.Cameras, Unity.InputSystem |
| `MeridianMotion.Showcase.Tests.Levels` | `Assets/Showcase/Tests/Levels` | `MeridianMotion.Showcase.Tests.Levels` | MeridianMotion.Characters, MeridianMotion.EditorTools, MeridianMotion.Tests.Shared, MeridianMotion.Showcase.Levels, MeridianMotion.Showcase.LevelChecks, MeridianMotion.Levels, MeridianMotion.Levels.EditorTools, MeridianMotion.Showcase.Ivy, Unity.RenderPipelines.Core.Runtime, Unity.RenderPipelines.Universal.Runtime (the post-processing profile's tests) (`LevelEditorTests`, `LevelSpecTests`, `MovementEnvelopeTests`, `GrayboxUV2Tests`, `LawnMaskTests`, `FloraPlacementTests`) |
| `MeridianMotion.Tests.PlayMode` | `Assets/MeridianMotion/Tests/PlayMode` | `MeridianMotion.Tests` (shared), a fixture in `.<Area>` (its folder) | MeridianMotion.Characters, MeridianMotion.Cameras, MeridianMotion.UI, MeridianMotion.CharacterUI, MeridianMotion.Tests.Shared, MeridianMotion.PhysicsQueries, MeridianMotion.Levels, UnityEngine.UI, Unity.TextMeshPro, Unity.InputSystem |
| `MeridianMotion.Tests.Shared` | `Assets/MeridianMotion/Tests/Shared` | `MeridianMotion.Tests` | MeridianMotion.Characters (what both test assemblies use: `TestTimingAttribute`, `TestArea`, `RunByName`, `RealTime`, `PackageContent`) |

**Names.** The package is Meridian Motion: every namespace and assembly starts `MeridianMotion.` (the showcase's own, which doesn't
ship, `MeridianMotion.Showcase.`); every component has `[AddComponentMenu("Meridian Motion/<Area>/...")]` and every asset type a
Create menu under "Meridian Motion/<Area>/"; the tools are under Tools > Meridian Motion (the showcase's under its Showcase
submenu). No namespace may be named as a Unity type it would hide inside `MeridianMotion` (`.Cameras`, not `.Camera`;
`.PhysicsQueries`, not `.Physics`; `.EditorTools`, not `.Editor`). Folders are named for their assemblies
(`Runtime/Cameras` holds `MeridianMotion.Cameras`, `Runtime/LevelElements` `MeridianMotion.Levels`). A component's class name must be one other packages are unlikely to use, since Add
Component's search shows bare class names (ReferenceAssets/OpenTasks.md, category E).

The test assemblies also reference Unity's test runner. The hygiene check holds every assembly to this table (its
`ALLOWED_REFERENCES`): a new assembly, or a new reference, goes in both (the check fails if the table and its list differ). A project's own abilities'
assemblies (New Ability's `Abilities` and `Abilities.Tests`, in the output folder's `Abilities/`) are exempt: they're the
project's, not the package's.

**The package line.** The character is meant to ship as an Asset Store package without the showcase's levels or its
Blender pipeline: what ships is `Assets/MeridianMotion`, and nothing else, so cutting the package is taking that folder. The
assemblies are split along that line:
- *Ships:* `MeridianMotion.Characters`, `MeridianMotion.PhysicsQueries`, `MeridianMotion.Levels` and its `.EditorTools`,
  `MeridianMotion.EditorTools`, and the test assemblies (`Tests.Shared`, `Tests.EditMode`, `Tests.PlayMode`).
  `MeridianMotion.Cameras` is undecided: it knows nothing of the character, so it can ship or be left out (and the PlayMode
  tests that reference it, `Cameras/`, with it). So is `MeridianMotion.UI` (and the bridge to it, `MeridianMotion.CharacterUI`, which goes with it), for the same reason: it knows nothing of the
  game, and only its own editor assembly (`MeridianMotion.UI.EditorTools`, which joins Set Up Scene through
  `CharacterSceneSetup.AfterSettingUp`), its content (`Content/UI`) and the tests' `UI/` folders reference it, so the package can be cut with or without it.
- *Doesn't ship* (`Assets/Showcase`): the level builders (`MeridianMotion.Showcase.Levels`), the grass
  (`MeridianMotion.Showcase.Grass` and its `.EditorTools`), the pipeline
  (`MeridianMotion.Showcase.Pipeline`), the level checks (`MeridianMotion.Showcase.LevelChecks`), the HUD
  (`MeridianMotion.Showcase.HUD` and its `.EditorTools`, and its tests, `.Tests.HUD`), the Tutorial Ring's game
  (`MeridianMotion.Showcase.TutorialRing`, its `.EditorTools` and its tests, `.Tests.TutorialRing`), their tests
  (`MeridianMotion.Showcase.Tests.Levels`), and their content; `Tools/`; and their docs, `docs/showcase/` (the levels, the Tutorial Ring, the level specs, adding level content).

So nothing that ships may reference what doesn't. Shipped code reaches the pipeline only through a hook the pipeline
registers with (`HumanoidModelPostprocessor.BeforePreparing`, which `MannequinRegeneration` uses); the mannequin's paths
are the character side's (`HumanoidModelImporter.MannequinModelPath`, `.MannequinPrefabPath`), which
`MannequinGenerator` reads; and the tuning presets' inspector finds the Character prefab by Set Up Scene's path
(`CharacterSceneSetup.CharacterPrefabPath`), not the level checks'. Shipped tools find the package's own assets by
their GUIDs (`MeridianMotionAssets`), never a path written in the code, and write what they make into the output folder
(`MeridianMotionSettings`), never into the package (which may be read-only, installed under `Packages/`). The shipped
tests that need the showcase's content (the fox, the levels' materials) skip without it (`CharacterTestRig.FoxPrefab`,
`NoFox`). What makes the animation ready ships: the Animator
layouts and their builder (`AnimatorControllerBuilder`), and the clips' preparation (`AnimationPreparation`, Prepare
Animations), which the generators call after their Blender step. So does setting up a generic-rig character from a model someone
already has: `GenericRigModelImporter` (Prepare Generic Rig Models), `GenericRigSetup` and its bone guessing, paw placement's set-up,
the hitbox bones, the generic-rig body fit (`BodyFitting.GenericRig`), the generic rig layout (`Assets/MeridianMotion/Content/Animation/Generic Rig
Layout.asset`) and making a generic-rig character's prefab (`NewCharacter.SaveVariant`): `FoxGenerator` writes the fox's setup and
calls them. The generators keep only their Blender step (and the data only their model knows: the fox's setup, written
where it's missing), and nothing that ships names Blender or the generators (the hygiene check, check 18).

## How to verify your work

1. **Fast check, no Unity needed (before every commit):** `python3 Tools/CI/check_project_hygiene.py`. It catches
   missing or orphaned `.meta` files, duplicate GUIDs, an assembly referencing what the table above doesn't allow it,
   the camera, the level elements or the level builders using character code, fields the tests read by name that no longer exist (or are
   read as another type), two movement settings sharing a name, a test fixture without `[TestTiming]` or a test area
   (`[Category(TestArea.…)]`), on it or on a class it derives from, a movement asset naming a component class that
   no longer exists (renamed without `[MovedFrom]`), two `CharacterState` or `MovementEvents` members sharing a bit
   (or a bit number without its value, or a package flag past the package's bits), a `...FromCommandLine` entry point the docs or tools name that the code doesn't declare, a link in the docs to a page or heading that isn't there (or a `docs/….md` path named in the code that isn't), an `"Assets/..."` path in shipped code (find the asset by its GUID, `MeridianMotionAssets`, or write into the output folder), and a path in `run_tests.py`'s `CHANGE_RULES` that isn't there or an assembly with no rule there. And it holds every movement component
   to docs/adding-an-ability.md: a `[Tooltip]` on each setting, settings of kinds presets copy (numbers, bools, enums,
   curves), `Traits` and `StateEvents` on a takeover, its states set, a PlayMode fixture naming it (on the ability test
   kit, `AbilityFixture<T>`), its inspector name in movement.md's
   component list and abilities.md or traversal.md, and its place in `DefaultComponents`; each failure names the fix
   and the guide's section, and the script's allow-lists say where a component legitimately differs.
2. **EditMode and PlayMode tests** need the Unity Editor. With Unity installed locally, close the editor and run
   `python3 Tools/run_tests.py --all` (or `--changed`, `--area`, `--filter`: see step 5). It finds the project's Unity
   (from `ProjectVersion.txt`, the Hub's folders, `UNITY_PATH` or `--unity`), refuses while the editor has the project
   open, runs both suites in batch mode and prints what failed, with the results and logs in `Logs/TestRuns/`
   (docs/running-tests.md, Running them). The raw commands it runs:
   ```
   <Unity> -batchmode -projectPath . -runTests -testPlatform EditMode -testResults EditModeResults.xml
   <Unity> -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults PlayModeResults.xml
   ```
   Without Unity, push a branch or open a pull request: the `Tests` GitHub Actions workflow runs the hygiene check and
   both suites, side by side (a job each; a new push cancels the run in progress, so batch pushes; Markdown-only and `docs/` changes don't
   trigger it). The Unity suites run only when something they read changed (`Assets/`, `Packages/`, `ProjectSettings/`,
   the movement envelope or level spec schema, or the workflow): a change to the Python tools alone runs the hygiene
   job, which also tests the levelspec tool, the test runner script and the playtest analysis tool (every Python test
   folder under `Tools`: the hygiene check fails on one it doesn't run) and syntax-checks every Python script.
3. **A refactor of the movement must leave `GoldenPathTests` passing:** it holds the character's movement, step by step,
   to recorded paths (docs/testing.md, Golden paths). Record them again (`MERIDIAN_MOTION_RECORD_GOLDEN_PATHS=1`)
   only when a change is meant to change the movement, and check the recorded paths' diff. A new component's settings are
   added to their tuning alone (`MERIDIAN_MOTION_ADD_GOLDEN_COMPONENTS=1`).
4. **A change to collision or the ground** (the body, the probes, `MMotionMotor.Collision`/`.Ground`/`.Hover`)
   must keep `GroundContactTests` passing: compare its step traces before and after (Logs/StepTraces, docs/testing.md).
5. **While iterating, run only the fixtures your change can affect** with `-testFilter` (a regex over test names,
   e.g. `"LedgeTests|AbilityAnimationTests"`, or a whole area with `-testCategory`: every fixture is in a `TestArea`, as the docs are), plus those of what depends on it: movement reaches the movement,
   ability and scale fixtures; animation, IK and models reach the `Animation` and `Models` categories; the camera
   reaches `Camera`. `-testCategory` takes the category names (`TestArea`'s: `Animation`, `Camera`, ...), not the
   folders' (`Animations/`, `Cameras/`), and the fixtures in `InputAndDeterminism/` are in the `Movement` category.
   The easy way: `python3 Tools/run_tests.py --changed` maps your git diff to areas by this rule and says which file led
   to which (its `CHANGE_RULES`: keep them in step with this rule; the hygiene check fails on a rule's path that's gone, or an
   assembly no rule covers); `--area Abilities`, `--filter "LedgeTests|VaultTests"`
   run what you name. Before committing, run both
   full suites and the hygiene check, and only commit on green.
6. The tests don't cover the levels' looks: after changing a builder, rebuild the level and look at it.
7. If you couldn't run the tests, say so plainly. Don't describe untested changes as working.

## Definition of done

- The hygiene check passes, the tests the change can affect pass, and, before a commit, both full suites pass (or
  you've said you couldn't run them).
- New behaviour has PlayMode tests, built on `CharacterTestRig` (character; fixtures derive from `CharacterRigFixture`, and every fixture has `[TestTiming]`, itself or through its base: the hygiene check makes sure) or the camera tests' plain-Transform
  setup (camera). Tests read expected values from the settings (`rig.MovementSetting<T>("fieldName")`) rather than
  hard-coding tuning, so retuning doesn't break them.
- The docs (README.md and docs/) are updated when behaviour, controls, settings or workflows change: they're how the
  project is presented. **The docs never quote a value that lives somewhere else** (a setting, a constant, a measured
  speed, a level dimension): they name where it lives (the setting's inspector name and the asset or component it's
  on), so retuning can't make them wrong. A value only code knows gets a name: a `const` for an implementation
  detail, a serialized field with a `[Tooltip]` for anything a designer would tune.
- No unrelated changes: no reformatting of untouched code, no drive-by renames, no package or version bumps.

## Architectural rules (do not break these)

These are the canonical rules; docs/architecture.md summarises them for readers and links here. Keep the two in step.

- **The camera knows nothing about the character.** Nothing in `Assets/MeridianMotion/Runtime/Cameras` may reference the
  `MeridianMotion.Characters` or `MeridianMotion.Levels` namespaces or assemblies; it follows a plain Transform. A camera feature
  that needs character information exposes a generic hook (an interface, an event, a settable value) connected from
  character code.
- **The UI knows nothing about the character, the level or the camera.** Nothing in `Assets/MeridianMotion/Runtime/UI` may
  reference Meridian Motion's other namespaces or assemblies (the hygiene check holds it). What the game needs of it, it
  says through generic hooks (`UIManager.OnCursorNeededChanged`, `OnGameInputBlockedChanged`, a window's events, a
  dialog's callbacks), connected in the scene to the camera's `CursorRequested` and `PlayerInputReader.Suppressed`, not in
  code. Its timers go by `UIClock` (unscaled, so the UI runs while the game is paused), and the movement never reads it.
- **Models come from a `CharacterModelSource`.** `CharacterModelSlot` asks its source for a model (`CreateModelAsync`)
  and gives it back (`ReleaseModel`); it never instantiates or destroys one itself. New ways of getting a model are new
  subclasses.
- **The level knows nothing about the character or the camera.** The level elements (`Assets/MeridianMotion/Runtime/LevelElements`, the
  `MeridianMotion.Levels` assembly) are the level's: the character uses them (its abilities find them, as with
  `MeridianMotion.Levels.SwingRope.All`), never the reverse. The builders in `Assets/Showcase/Editor/Levels` make geometry, lighting and named fixtures
  and markers, and each build attaches the level elements to its fixtures (`LevelFixtureSetup.SetUp`, a step of
  `LevelDefinition`'s build, before saving); their assembly references the level elements and nothing of the character's
  or the camera's. The fixture and marker names are `LevelFixtureSetup`'s constants, the one source both sides use
  (`Graybox`'s are aliases of them). The character side is connected by Set Up Scene (`CharacterSceneSetup`): the spawner, its
  spawn points, the camera, the input manager, and each course timer's racer (the spawner's On Character Spawned to
  `CourseTimer.SetRacer`). It runs `LevelFixtureSetup` too, which leaves what's set up as it is, for a scene built some
  other way.
- **Movement and animation are separate.** Movement produces `MovementStep` and raises `MovementEvents`; animation
  reads `CharacterAnimationState` and receives events through `MMotionAnimator`. Movement code never touches
  Animators, models or IK. Model-specific behaviour belongs in a `AnimationTranslator`.
- **Movement modes are ScriptableObjects made of components.** A `AbilityMovementMode` holds a list of
  `MovementComponent`s (`[SerializeReference]`), each an ability with its own settings, run in list order (higher
  takes over first). Every part of the movement is a component (walking is `WalkingAndRunning`; gravity, the fall
  speed limit, air steering and ground friction are `FallAndAirHandling`); `StandardMovementMode` keeps only the body's
  posture and the presses and speeds its components share. A component whose class name can't say its inspector name
  gets `[MovementComponentName]`. Adding an ability: see docs/adding-an-ability.md.
  - *Components talk through their mode,* never reaching into other abilities or listing them. A component asks its
    `Mode` for shared rules: gravity, air acceleration, the jump and crouch presses, `AbilityInProgress` (or
    `AbilityInProgressExcept<T>` for one that may take over from a T, `AbilityInProgressWith(AbilityTraits)` for one
    that cares what the ability under way does with the character: holds it up, holds on; each ability declares its
    `Traits`), `InterruptOthers`. One shaped by another's settings reads them with `SettingsOf<T>()` (the mode's, on or
    off, else T's defaults); one handing the character to another finds it with `Mode.Get<T>()` (turned-on only).
    Shared state rules (wall jumps) are in `MovementRules`.
  - *A step runs* `AdvanceTimers`, `BeforeAbilities` (gravity), `TakeOver`; then, if nothing took the character,
    `BeforeLocomotion` (crouching), `Locomotion` (ground friction before walking, which reads the momentum it leaves;
    air steering) and `AfterLocomotion` (dashing, then jumping); then posture (held as the first component's `Posture`
    asks: low, or lying) and `FinishStep` (the fall speed limit). Within each point, list order decides.
  - *State lives on the character.* Modes are shared assets, so per-character state lives on the `MMotionMotor`,
    declared beside its component (the state class and its property, on a part of the partial `MMotionMotor`, in
    the component's file).
- **Physics vs. render timing.** Movement runs in `FixedUpdate` (driven by `MMotionCharacter`); visual
  smoothing and animation run in `Update`. Don't move work between them.
- **The character is resized only through `MMotionCharacter.SetScale`,** which scales the model parent, never the
  root. `MMotionMotor.ApplyScale` resizes the body (collision reads the body's size, not transform scale);
  movement multiplies speeds by `SpeedScale` and distances by `HeightScale`; the animation state carries `scale`. New
  size-dependent values scale the same way.
- **Read the physics pose, not the transform.** The character's and platforms' Rigidbodies are interpolated, so a
  Transform holds a lagging render pose. Movement reads `Rigidbody.position` / `rotation` (see `MMotionMotor.GetPhysicsPose`).
  Moving platforms are kinematic Rigidbodies that move first each physics step (`TickedPlatform.MoveOrder`, before
  the characters' FixedUpdate), their pose set at once (a function of `LevelClock.Tick`) so the characters ride and
  query them where they'll be; they're drawn interpolated by themselves. Anything that steps a character in FixedUpdate must run after them.
- **Collision is resolved by `MMotionMotor` with sweeps of the character's body,** not the physics solver.
  Blocked momentum is removed; `MovementStep.collisions` / `previousCollisions` record blocked sides. Every query that
  depends on the body's shape (sweeping it, whether it fits, pushing it out of overlaps, its size) goes through
  `MMotionMotor.Body`, a `CharacterBody` (`PrimitiveBody`: shaped as a capsule, box or sphere, not a collider):
  don't reach for a collider. The character has none: what meets it meets its model's hitboxes (`CharacterHitboxes`, on
  the CharacterHitbox layer, triggers unless set to collide), which no movement or IK query may meet (keep the layer
  out of their masks). A body can be of several parts (a Body Definition's Extra Parts: the fox's back and head);
  its proportions are the union of its parts, so measure the character by them, never by one part. Abilities measure the character by the body's proportions (`StandingHeight`, `FrontExtent`,
  `BackExtent`, `SideExtent`), the one they mean, not by a collider dimension.
- **The body hovers over steps** (Hover Over Steps, on by default): its queries are of the body with its bottom a
  step's height above the feet, which probes keep on the ground (`MMotionMotor.Hover.cs`). So a body swept down
  onto something rests a step above where the feet go: an ability finding where the character will stand puts the feet
  there with `FeetOnGround`, and a sweep down to find a floor reaches `BodyLift` further.
- **Time-since-grounded values update every step, including in the air.** Coyote time, coyote gravity and air
  steering depend on it.
- **Long comments in the code explain past bugs.** Treat them as constraints: keep the behaviour a comment protects,
  or replace it with a test that does.

## Files to treat with care

**Hotspots.** A movement feature lands in its own component file (its state, declared there on a part of
`MMotionMotor`, and its state's events, its own `StateEvents`), and in `StandardMovementMode.DefaultComponents`. If several agents work at once, only one
should own each at a time.

**Serialized field names are part of the interface.** Renaming a serialized field (`[SerializeField]`, or public on a
MonoBehaviour/ScriptableObject) silently drops its saved value everywhere; if a rename is really needed, add
`[UnityEngine.Serialization.FormerlySerializedAs("oldName")]`, which can't follow a setting into another component:
moving one drops its saved value, so set it again on the asset (and in tuning presets, which name settings by
component and field). Tests also read the movement mode's and its components'
fields by name through reflection, so a rename compiles but fails at runtime: the hygiene check finds every name the
tests use and fails if one disappears. A movement component's class name is saved in the asset too
(`[SerializeReference]`): renaming or moving one needs `[UnityEngine.Scripting.APIUpdating.MovedFrom]`, or the asset
shows it as a missing component. `CharacterState` and `MovementEvents` are 256-bit flag structs (`Flags256`), not enums:
Unity silently drops enum fields wider than 32 bits, and saves these (`AnimatorParameterTranslator.EventTrigger`, drawn by
`EventTriggerDrawer`). Each flag is a bit number (`XBit`, a constant, for a `switch`) and its value; the package's are in
bits 0 to 127, a project's own from 128 (`Flags256.PackageBits`), declared in its `[MovementFlags]` classes and given
out by its ledger (`Character Flags.json`). A flag's bit is saved data: never renumber one.

**Unity asset files.**
- Every file and folder under `Assets/` needs a `.meta` with a unique GUID. Adding a file outside the editor, copy a
  neighbouring `.meta` of the same type with a fresh GUID (`python3 -c "import uuid; print(uuid.uuid4().hex)"`);
  never copy a GUID. Move or delete a file's `.meta` with it (`git mv` both, which keeps references working).
- Avoid hand-editing `.prefab`, `.unity` and `.asset` YAML. Prefer, in order: code that needs no asset change
  (defaults in field initializers, `GetComponent` fallbacks); an editor script run with `-executeMethod`; a minimal
  edit of a value you understand (a tuning number in `Assets/MeridianMotion/Content/Movement/StandardMovementMode.asset` is fine). If
  a task needs inspector wiring you can't do safely, describe the exact change for a person to make.
- The level scenes are generated (see Generated assets) and stored with Git LFS, as are the models and their textures: a
  scene's diff isn't readable, so rebuild a level and look at it rather than reviewing its YAML.

**Generated assets: regenerate, don't edit.** Edit the generator and regenerate. All but the climbable paint masks
(repainted from their surface's inspector only) have `-executeMethod` entry points (see docs/animation.md,
docs/showcase/levels.md, docs/showcase/level-specs.md, docs/spawning.md). If you can't run Blender or Unity, make the source
change and say regeneration is still needed.

| Generated | Generator |
| --- | --- |
| `Mannequin.fbx` (mesh, rig, clips), the model setup on `Assets/MeridianMotion/Content/Prefabs/Character.prefab` | `MannequinGenerator` (Generate Mannequin), running `Tools/Mannequin/*.py` in Blender, then Prepare Animations |
| Every Animator Controller (`Assets/MeridianMotion/Content/Animation/Mannequin.controller`, `Fox.controller`), and the libraries' clips' floor and swim offsets | `AnimationPreparation` (Prepare Animations), building each from its Animator Layout (`AnimatorControllerBuilder`). The layouts (`Mannequin Layout.asset`, `Fox Layout.asset`) are hand-edited sources |
| `Fox.fbx` (mesh, rig, clips), its clips' import settings, and `Assets/Showcase/Prefabs/Fox.prefab` | `FoxGenerator` (Generate Fox), running `Tools/Fox/*.py` in Blender, then preparing the fox as any generic-rig character (`GenericRigModelImporter`) and saving Fox.prefab (`NewCharacter.SaveVariant`). It makes `Fox Setup.asset`, `Fox Body.asset` and `Assets/Showcase/Movement/Fox Movement.asset` only where they're missing: those are hand-edited |
| A generic-rig character's `[name] Model.prefab`, `[name].asset` and its animation set's controller in `Assets/Showcase/Models/Generic/[name]`; where they're missing, its `[name] Setup.asset` (guessed), `[name] Animation Set.asset` (guessed), translator and `[name] Body.asset` (fitted), which are then hand-edited | `GenericRigModelImporter` (Prepare Generic Rig Models, which runs by itself when a generic-rig character's model, setup or set changes) |
| Every model's `[name] Model.prefab`, `[name].asset` and avatar/T-pose import settings in each `Models/Humanoid` folder (the package's, the mannequin's; the output folder's, the rest) | `HumanoidModelImporter` (Prepare Humanoid Models) |
| Every model prefab's hitboxes (`BoneHitbox (bone)` objects on its bones, and its `CharacterHitboxes`' list of them) | `HitboxFitter` (Fit Hitboxes), which Prepare Humanoid Models and Prepare Generic Rig Models also run on each model they save, keeping its settings |
| A level's map: `[scene]_Map.png` in its `Environment/` folder, and the `Level Map` object holding it (`LevelMap`) | `LevelMapBaker`, a step of every level build (before saving); Bake Level Map (`BakeFromCommandLine`) pictures a scene as it is |
| A scene's Meridian Motion Setup object (spawner, spawn points, input manager, camera) and its course timers' racer | `CharacterSceneSetup` (Set Up Scene), which also runs `LevelFixtureSetup`, for a scene whose fixtures aren't set up yet |
| The level scenes (`MeridianComplex`, `LevelPlayground`), their `Environment/` assets and baked data, and their level elements (attached to the fixtures, their course timers in a "Course Timers" group) | Built from their specs, `Assets/Showcase/Levels/MeridianComplex.level.json` and `LevelPlayground.level.json` (hand-edited: the Level Editor), by `LevelSpecTools` (Build Level from Spec), whose build runs `LevelFixtureSetup` before saving |
| The `MeridianBasin` scene, its `Environment/` assets and baked data, and its level elements (as the others' are) | Built from its spec, `Assets/Showcase/Levels/MeridianBasin.level.json` (which `Tools/LevelSpec/examples/meridian_basin.py` writes), by `LevelSpecTools` (Build Level from Spec) |
| The `TutorialRing` scene, its `Environment/` assets (but its post-processing profile, `TutorialRing_PostProcessing.asset`, made only where it's missing, then hand-tuned: its spec's `keepPostProcessing`) and baked data, and its level elements (as the others' are); its game (the "Tutorial Ring" object in its setup) and its spawner's Tuning Preset | Built from its spec, `Assets/Showcase/Levels/TutorialRing.level.json` (which `Tools/LevelSpec/examples/tutorial_ring.py` writes, sizing and lock-checking it from the envelope), by `LevelSpecTools` (Build Level from Spec); then Set Up Scene, whose `TutorialRingSceneSetup` adds its game |
| The Tutorial Ring's assets (`Assets/Showcase/TutorialRing/Tutorial Lessons.asset`, `Lesson Prompt.prefab`; `Assets/Showcase/Movement/Tutorial No Air Jumps.asset`) | `TutorialRingAssets` (Create Tutorial Ring Assets), only where they're missing: then hand-edited (`-rebuild` remakes the Lesson Prompt in place) |
| The lessons' ghosts: `Assets/Showcase/TutorialRing/Ghost.mat` (made where missing, then hand-tuned), `Tutorial Ghosts.asset` (listed again from `Ghosts/` on every run), and the passes in `Ghosts/[lesson].ghost.bytes` | `TutorialRingAssets` (Create Tutorial Ring Assets) for the material and the catalog; the passes are recorded: the roll's and wall run's by `TutorialRingSceneTests.RecordTheScriptedGhostPasses` (run by name after changing either lesson), any other by `TutorialRingDevKeys`' Restart Lesson and Save Ghost keys in the editor |
| `Tools/LevelSpec/level-spec.schema.json` | `LevelSpecTools` (Write Spec Schema, `WriteSchemaFromCommandLine`), from the pieces |
| Climbable paint masks (`Assets/ClimbablePaint`) | A `PaintedClimbableSurface`'s Repaint Masks |
| The UI's TextMeshPro fonts (`Assets/MeridianMotion/Content/UI/Fonts/Chakra Petch Bold SDF.asset`, `Chakra Petch Regular SDF.asset`) | `UIFonts` (Rebuild UI Fonts, `RebuildFromCommandLine`), from the font files beside them, rebuilt in place (keeping their GUIDs); Create UI Assets makes them where they're missing and sets them on the theme |
| The UI's prefabs (`Assets/MeridianMotion/Content/UI`: the UI Manager and its notifications, the dialogs, the pause menu, the context menu and its entries, the notification styles, the click blockers, the widgets, the controls page's rows, the HUD widgets, the choice dialog, the Replay Recorder, the window catalog, the theme) | `UIAssets` (Create UI Assets), only where they're missing: made once, then hand-edited (and found by their GUIDs). Rebuild UI Assets (`-rebuild`) remakes all but the UI Manager in place, keeping their GUIDs and roots and losing hand edits |
| The flora: its models and textures (`Assets/Showcase/Models/Flora`: Trees/, Bushes/, Textures/; no ivy or vines, which are the Ivy Field's), its materials (`Models/Flora/Materials`, made where missing, then hand-tuned: only their shader and textures are set again) and its prefabs (`Assets/Showcase/Prefabs/Flora`) | `FloraGenerator` (Generate Flora, `GenerateFromCommandLine`), running `Tools/Flora/generate_flora.py` in Blender (`-skipBlender` sets up the models that are there; `-kinds oak,bush` only those kinds), each variant from its seed in `Assets/Showcase/Models/Flora/Flora Seeds.asset` (made where missing, then hand-edited: its inspector regenerates a kind, and Picture Flora Variants, `FloraPictures`, shows them in Logs/FloraVariants). A level's plants pick among a kind's variants by its spec's `floraSeed` (`LevelDefinition.FloraSeed`) |
| The grass's styles (`Assets/Showcase/Grass/Styles/Lawn.asset`, `Wild Grass.asset`), the lawns' material (`Assets/Showcase/Grass/Lawn.mat`) and the ivy's style (`Assets/Showcase/Ivy/Styles/Ivy.asset`) | `GrassAssets` (Create Grass Assets, `CreateFromCommandLine`), only where they're missing: then hand-edited |
| The audio's assets (`Assets/Showcase/Audio`: the buses, the surfaces and the Surface Map, an empty Sound Event for every sound in `Sounds/`, the Music Tracks in `Music/`, the mannequin's, the fox's, the level's and the UI's sound sets, the Sound Library, `Audio.prefab`) | `AudioAssets` (Create Audio Assets, `CreateFromCommandLine`), only where they're missing, but for a movement event a character's sound set has no row for, or a level material the Surface Map hasn't, which it adds: then hand-edited (clips dropped into the Sound Events, the sets retuned). A Sound Event's id is given by the library (Find Every Sound Event, and by itself for a new one) and never changed |
| The character's sound clips (`Assets/Showcase/Audio/Clips`: footsteps and the ground moves per surface, the movement, traversal and water sounds, WAVs) | `Tools/Audio/make_sfx.py` (`python3 Tools/Audio/make_sfx.py --out Assets/Showcase/Audio/Clips`: makes what's missing, `-f` to remake, `--seed` for new variations; delete the `manifest.js` it writes, which is git-ignored), then Assign Generated Clips (`AudioAssets.AssignClipsFromCommandLine`), which puts them on the Sound Events that have no clips yet |
| `Tools/LevelSpec/envelope.json` (the movement checks' limits) | `MovementEnvelopeWriter` (Write Movement Envelope, and on saving the tuning in the editor: `MovementEnvelopeAutoWriter`), in the level checks (`Assets/Showcase/Editor/LevelChecks`), from the showcase character's capabilities (the Character prefab with the showcase's model's body, `ShowcaseCharacterModel`) |
| A model source's measured height, and its body (`[name] Body.asset`, unless its Refit On Prepare is off) | `HumanoidModelImporter` (Prepare Humanoid Models) |

The tools keep the IK settings on model prefabs and edits to `Assets/MeridianMotion/Content/Animation/Mannequin Animator Translator.asset`.
New Animator parameters, states and transitions belong in a layout (`Mannequin Layout.asset`, `Fox Layout.asset`: docs/animation.md, Animator layouts), with the reason in its note; new clips of the mannequin's own in the Blender scripts. The levels'
materials (`Assets/Showcase/Materials/Level/Level_[Surface].mat`, and their `(Moving)` variants for what moves, which a build makes where they're missing: `Graybox.ForMoving`), `NoiseConcrete.shadergraph`, `SwimmableWater.shader` and
`WaterEffect.shader` are hand-edited: nothing regenerates them, as is the Tutorial Ring's skybox (`Assets/Showcase/Materials/Sky/Sky_29.mat`, a Panoramic skybox over `Sky_29.png`; its spec's `sky`). So are the default water effects (`Assets/MeridianMotion/Content/Prefabs/Effects`,
`Assets/MeridianMotion/Content/Materials/Effects`), which Create Water Effects (`WaterEffectAssets`) makes only where they're missing.

## Recipes

**A new movement ability:** start it with New Ability (`NewAbilityWindow`, or `MakeFromCommandLine`). For the package
itself, choose Where: Package (`-target Package`; Project, the default, is a package user's: their own folder and
assembly, `StateOf`, `[MovementFlags]` and the ledger, docs/adding-an-ability.md, An ability of your project's own).
It makes a working ability with its state, flag, events, place in the order and the modes, kit tests and docs stubs, then follow
[docs/adding-an-ability.md](docs/adding-an-ability.md), the full checklist (the component and its hooks, its state, flag
and events, its place in the mode, animation, level fixtures, tests and docs). Keep the New Ability lines in
`CharacterState.cs` and `MovementEvents.cs`.

**A new character or model:** follow [docs/adding-a-character.md](docs/adding-a-character.md) (a new look for the
humanoid, a character of its own, which New Character makes, or a generic-rig character); check it with the Character Doctor
(`CharacterChecks`, `CharacterDoctorWindow.CheckFromCommandLine`); its failures are in docs/troubleshooting.md's New
characters (a generic-rig character's in its Generic rigs). A generic-rig character is prepared from its `GenericRigSetup` (docs/generic-rigs.md, A generic-rig character of
your own). Every character prefab in the project is spawned and walked by `EveryCharacterTests`.

**A new level mechanic, a new level piece, or a change to a builder:** follow
[docs/showcase/adding-level-content.md](docs/showcase/adding-level-content.md).

**Retuning the movement:** follow [docs/tuning.md](docs/tuning.md). In short: change the asset, not the code defaults;
saving it in the editor writes the movement envelope again (`MovementEnvelopeAutoWriter`), but a change made outside
the editor needs Write Movement Envelope run, or `MovementEnvelopeTests` fails. No tuning is fixed: tests that need one
set it on the rig. The walk and run speeds suit the locomotion clips (docs/animation.md): retune them together. The
swimming clips are floated at Swimming's Swim Depth, for the height of the body the Character prefab has with its model (its model's, when its host's Body Fit takes it): saving a change to either floats them again by itself in the editor (`AnimationPreparation`); outside it, run Prepare Animations (`AnimationPreparation.PrepareFromCommandLine`).

## Things that aren't obvious

- **Input** flows `InputSystem_Actions.inputactions` → `PlayerInputReader` (a singleton, read each render frame into an
  `InputLatch`) → one `CharacterInputFrame` per physics step (`FrameFor(tick)`) → `MMotionMotor.Step`.
  The frame is unmanaged and says only what's held, the move input and the look. The character works out presses and
  hold durations itself, counted in steps (`InputState`), and its components read them as `StepInputs` (`InputState.Current`),
  so the same frames give the same movement at any frame rate. Don't read time or the device in the movement. One-off
  presses go through a `PressBuffer`. A new button is:
  - a flag in `InputButtons` (a bit, saved in recorded frames: never renumber one);
  - a field on `StepInputs`, and its case in `StepInputs`' indexer;
  - a line in `CharacterButtons` (its flag and its input action's name), which the frame (`CharacterInputFrame.Holding`),
    the input state (`InputState`) and the reader (`PlayerInputReader`) all go through.

  `Attack` is read into the frame but used by nothing (`StepInputs` has no field for it). The player can rebind buttons (the pause menu's controls list, docs/ui.md): an override on the same input actions the reader reads, so the movement needs nothing for it, saved by the UI Manager's `SavedBindings`. Camera input is separate (`CameraInputReader`). An
  `CharacterInputRecorder` on a character records its frames, which can be saved and replayed (`InputRecording`).
- **The movement never reads a camera.** The move input is relative to the input frame's look
  (`CharacterInputFrame.lookYaw`/`lookPitch`, `MovementStep.look`), which `PlayerInputReader` fills from the main camera
  for the player.
- **What drives a character** is its input source (`ICharacterInputSource`; components derive from
  `CharacterInputSource`): `MMotionCharacter.InputSource`, the one on the character, else its owner's
  (`MMotionCharacter.ControlledBy`, a `ControlledBy`). The local player's reads the device (`PlayerInputSource`). An
  AI's stands idle without one. A remote one without one isn't stepped at all: something else places it. The sources
  are `ScriptedInputSource` (timed steps, or a recording) and `WaypointInputSource` (an AI walking a route, jumping gaps
  and what the capabilities say it can get up). `CharacterSpawner` hands only the local player's character to the
  camera, and spawns NPCs from its routes (`Npcs`, `SpawnNpc`). `MMotionCharacter.StepMovement` is one step, from
  the source: the game's FixedUpdate and the test rig both call it.
- **The body doesn't wait for the model.** With Body Fit on, `CharacterModelSlot` fits the body its source was prepared
  with (`BodyFor`) in `Start`, before the first step, and keeps it when the model arrives, so a character moves the same
  body with its model, before it, or without one (`LoadModelOnStart` off, as a server would run it).
- **Movement times things in ticks, by `MMotionMotor.StepIndex`,** its own clock in whole steps, never
  `Time.fixedTime`: keep the tick something happened at (`NeverTick` for never) and ask `SecondsSince(tick)`. The step's
  length is given (`Step(frame, stepLength)`), not read. So timing is exact however long a character
  runs (`SetClock` starts it anywhere), and a copy stepped faster than real time (`MovementSimulation`, which measures
  `Capabilities`), or restored and replayed, behaves the same. Don't read global time in movement code.
- **The movement is deterministic on one build:** the same state, frames and world give bit-identical steps
  (`DeterminismTests`).
  - Where two candidates are equally good (two hits as near, two ropes), choose by `StableOrder`, never by the order
    results came in or instance IDs.
  - A character's state can be saved and put back between steps (`MMotionMotor.SaveState`, `RestoreState`;
    `Summarize` gives the compact, unmanaged part), the level's saved parts with it (`WorldStateSnapshot`).
  - A level element's state is saved by the `SavedLevelPart` beside it: the element hands it a plain state class (`SavedLevelPart.Keep`/`Drop`), and nothing else
    on it is saved. Its tests are on `LevelPartFixture` (docs/adding-an-ability.md, State of its own).
  - It can also be written to bytes and read into a character of the same prefab in a level built the same way
    (`StateSerializer`: the level's objects named by `MeridianMotion.Levels.StableId`, the character's own by their paths from it,
    assets kept). A new field on a character's state is carried by both without changes, if it's a plain value or
    object; a reference to an asset or setting is left as the reader's.
  - PhysX's Enhanced Determinism is on (`ProjectSettings/DynamicsManager.asset`).
  - Replays are built on this (docs/replays.md): a scene's `ReplayRecorder` keeps the player's frames and a keyframe of
    `StateSerializer`'s state every couple of seconds, and plays them back through a `ScriptedInputSource`, snapping to each
    keyframe (so a replay from another build stays on its path). `MMotionCharacter.BeforeStep` is its per-step hook.
  - The level's mechanics that move a character go by `MeridianMotion.Levels.LevelClock` (a tick), not their own time since they were
    enabled.
- **Abilities query the world through the `MMotionMotor`** (`SweepBody`, `Raycast`, `OverlapSphere`,
  `ClosestPointOn`, `CanFitAt`, ...), which skip the character's own colliders and its `IgnoredCollisionRoot`.
  `SetPosture` holds the body standing, low or lying (a `BodyPosture`), keeping the feet in place.
- **Ropes, ziplines and water have no colliders:** abilities find them through `MeridianMotion.Levels.SwingRope.All` / `MeridianMotion.Levels.ZiplineCable.All`
  / `MeridianMotion.Levels.SwimmableWater.All` (the character stands on what's built under water). A
  rope swings itself when let go and is drawn interpolated between physics steps, so the hands IK'd onto it stay on it.
  Bounce pad and jump launch speeds are solved for the stepped physics (`LaunchSpeedFor`), so heights are exact.
- **Climbable surfaces** are `Level.ClimbableSurface` (a collider or its parent) or painted cells of a
  `PaintedClimbableSurface`, which also paints a mask into the mesh's UV2 that the NoiseConcrete shader blends a
  climbable look by. Ladders are climbed by the same ability, up and down their middle, animated by `LadderIK`.
- **Checkpoints, hazards, shortcut triggers and lesson zones** are `LevelVolume`s with no collider: after each of a
  character's steps (`MMotionCharacter.StepMovement`), its `LevelPresence` (`MMotionMotor.levelPresence`, part of its
  saved state) asks which hold its feet, and a hazard respawns it there and then (`MMotionMotor.Respawn`, which ends
  what it's doing, unlike `Teleport`). Shortcut gates' state is saved with the level (`SavedLevelPart`). See docs/traversal.md,
  Checkpoints and respawning; docs/decisions.md says why not triggers.
- **Spawn points** are spawn markers ("Spawn Point (…)") that `CharacterSceneSetup` turns into the spawner's spawn
  points. Their name is `LevelFixtureSetup.SpawnMarkerPrefix`, which `CharacterSceneSetup.SpawnMarkerPrefix` and
  `Graybox.SpawnMarkerPrefix` both are.
- **Test rig:** `CharacterTestRig` spawns the real Character prefab with `MMotionCharacter` disabled, steps it
  itself through the controller (`StepMovement`) with scripted inputs (its own input source; `rig.RunWithSource` for a
  source of the test's, an AI's say) at a sped-up time scale (same physics step), and moves it with its
  own copy of the movement mode: change settings with `rig.SetMovementSetting`, never on the asset. It owns the level's
  clock while it's in use (`LevelClock.TickSource`) and resets it on `Dispose`; a test without the rig that sets it
  must set it back to null. Add helpers there rather than repeating setup in tests.

## Code style

Match the existing code:
- XML doc comments (`/// <summary>`) on classes and non-trivial methods.
- `[Tooltip]` on every serialized field, written for a designer; fields grouped with `[Header]`.
- Comments explain *why*, especially non-obvious physics or timing decisions, in full sentences.
- No allocation in per-step code: reuse buffers (see `castHits`, `overlaps`). A physics query's buffer is a `RaycastHitBuffer` or
  `ColliderBuffer` (`MeridianMotion.PhysicsQueries`), never a bare array: Unity's results are unordered, so a full array can leave out the
  nearest hit; these grow (to `QueryBuffer.MaxSize`) and query again, reporting it in development builds.
- PascalCase types and methods, camelCase fields, the namespaces in the table above.
- Big classes are partial, a file per area of responsibility (`MMotionMotor.<Area>.cs`, `Graybox.<Kind>.cs`,
  `MannequinGenerator.<Part>.cs`): add to the file that fits, or start a new one, rather than growing one file.

## Git

- Work on a branch, based on `main`; don't commit to `main` directly. Keep commits focused, with messages that say what
  changed and why.
- Never commit `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Builds/` or test results (the `.gitignore` covers
  most of these).
- `ReferenceAssets/` (at the root, ignored by git) holds reference material for you: read from it, but don't commit,
  move or edit what's in it (except `OpenTasks.md` and `OpenTasksArchive.md`: see Open tasks).
