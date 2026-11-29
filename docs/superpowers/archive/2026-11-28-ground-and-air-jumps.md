# One Ground Jump, and Air Jumps Apart From It: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace Jumping's Max Jumps with a ground jump and a list of air jumps (each with its own heights), so leaving
the ground without jumping loses the ground jump after coyote time, and every jump off something counts as the ground jump.

**Architecture:** Approach A of the spec. The ground jump's availability is worked out each step, not stored: on the
ground, or within Coyote Time since leaving it with no jump since (`MMotionMotor.HasJumpedSinceGrounded`). A jump off a
wall, rope, zipline, pad or water is the ground jump by construction. `JumpState` keeps only `airJumpsUsed` (replacing
`remaining`), `lastJumpTick` and `startHeight`. The shared rules live in `MovementRules`.

**Tech Stack:** Unity (C#, NUnit EditMode and PlayMode tests on `CharacterTestRig`), Python (hygiene check, levelspec).

**Spec:** `docs/superpowers/archive/2026-11-28-ground-and-air-jumps-design.md`

## Global Constraints

- Follow AGENTS.md throughout (branch off `main` before the first commit; local commits only, never push).
- Settings: `groundJump` (a `JumpHeights`), `airJumps` (a `List<JumpHeights>`), `jumpInputBuffer`, `coyoteTime`. No `maxJumps`.
- `JumpHeights` fields: `minJumpHeight`, `maxJumpHeight` (floats, `[Min(0f)]`, each with a `[Tooltip]`).
- Coyote Time is for the ground jump only, after walking **or dashing** off an edge. Letting go of anything without
  jumping gives no coyote time.
- A Ground Jump Max Jump Height of 0 turns jumping off entirely, as Max Jump Height 0 does today.
- Every jump off something records the jump (`lastJumpTick`), including the same-wall kick that gives nothing back.
- Jumps off walls, ropes, ziplines, bounce pads and water keep their own launches. Air dashes are unchanged.
- Asset migration values: StandardMovementMode.asset: ground (0.5, 2), air [(0.5, 2)]. Fox Movement.asset: ground
  (0.75, 2), air []. Tutorial No Air Jumps.asset: ground (0.63, 1.81), air [], its `settings` list `- airJumps`.
- Hand-edit only those values in the assets' YAML. Don't hand-edit any other prefab, scene or asset.
- `locks.no_air_jumps` stays (the envelope is the default character's).
- Old replays and recordings can't be read into the new `JumpState`. The playtest `.mmreplay` files stay on disk but
  won't load. Say so in the final report.

## Review Focus

1. **Coyote time after a jump off a wall.** `StartWallJumpSteeringRecovery` resets `lastGroundedTick`. A one-jump
   character pressing Jump two steps after a wall-run jump must not get a ground jump. Test in Task 2
   (`OneJump_JumpAgainJustAfterAWallRunJump_DoesNothing`).
2. **A dash off an edge past coyote time, with one jump.** Dashing's jump-out-of-a-dash must not fire. Test in Task 2
   (`OneJump_DashOffAnEdge_JumpAfterCoyoteTime_KeepsDashing`).
3. **A preset's air jump list shared with a mode.** Editing the mode's list after applying a preset must not change the
   preset. Test in Task 1 (`APresetsLists_AreCopied_NotShared`).
4. **An air jump whose Max Jump Height is 0.** It ends the air jumps there: the press does nothing and isn't used. Test
   in Task 2 (`AnAirJumpOfZeroHeight_EndsTheAirJumps`).
5. **Landing while crouched or dashing.** Air jumps come back on any grounded step, not only when Jumping's
   AfterLocomotion runs. Test in Task 2 (`LandingInACrouch_GivesBackTheAirJumps`).

---

### Task 1: Tuning presets copy structs and lists of structs

**Files:**
- Modify: `Assets/MeridianMotion/Runtime/Characters/MovementModes/MovementSettings.cs` (`Same`, `Copy`)
- Modify: `Tools/CI/check_project_hygiene.py` (check 11, `check_component_settings`, and its docstring line 29)
- Modify: `Assets/MeridianMotion/Tests/EditMode/Movement/MovementTuningPresetTests.cs`

**Interfaces:**
- Produces: `MovementSettings.Same` and `Copy` handle (a) a value-type struct whose fields are all primitives or enums
  (compared by `Equals`, copied by value, as now), and (b) a `List<T>` of such a struct (compared element by element,
  copied as a new list). `MovementSettings.IsCopyableKind(Type) -> bool` (public static), which the preset test uses:
  a primitive, an enum, `AnimationCurve`, such a struct, or `List<>` of such a struct.

- [ ] **Step 1: Write the failing tests** in `MovementTuningPresetTests`:
  - `APresetsLists_AreCopied_NotShared`. A test-only component in the test file, `ListSettingsComponent : MovementComponent`,
    with `[SerializeField] List<JumpHeightsLike> items` (a private `[Serializable] struct JumpHeightsLike { public float a, b; }`).
    `MovementSettings.Copy(field, from, to)`; then `to`'s list is not the same object as `from`'s,
    `CollectionAssert.AreEqual`, and adding to `to`'s list leaves `from`'s count unchanged. `Same` is true after copying and false after
    changing one element's `a`.
  - `IsCopyableKind_AcceptsPrimitiveStructsAndListsOfThem`: true for `float`, an enum, `AnimationCurve`,
    `JumpHeightsLike`, `List<JumpHeightsLike>`. False for `Vector3[]`, `string`, `List<string>`, and a struct with a
    `string` field.
  - Change `ASettingsFields_AreTheFieldsUnitySaves_OfKindsAPresetCopies` so it uses `MovementSettings.IsCopyableKind`.
    It also compares only top-level JSON keys: a private `static string[] TopLevelKeys(string json)` that tracks
    `{}`/`[]` depth and string literals, taking keys at depth 1. Drop the curve-key exclusion regex, which only existed
    for nested keys.
  - In `ChangeEverything`, add cases for a struct (each float field +1.5 via reflection on a boxed copy) and an
    `IList` of structs (each element changed the same way, and one more element appended).
- [ ] **Step 2: Run them to see them fail.** Run `python3 Tools/run_tests.py --filter "MovementTuningPresetTests"`.
  Expected: the two new tests fail to compile or fail (`IsCopyableKind` missing; the list is shared).
- [ ] **Step 3: Implement** `IsCopyableKind`, the list branch of `Same` (`SequenceEqual` over boxed elements) and of
  `Copy` (`(IList)Activator.CreateInstance(field.FieldType)` filled with the elements). In the hygiene check, accept a
  field whose type is a struct declared `[Serializable]` in `Assets/MeridianMotion/Runtime` with only primitive or
  enum fields, or `List<…>` of one (a `copyable_structs()` helper beside `project_enums()`). Update the failure message
  and the docstring for check 11 to say so.
- [ ] **Step 4: Run tests and the hygiene check.** Run `python3 Tools/run_tests.py --filter "MovementTuningPresetTests"`
  and `python3 Tools/CI/check_project_hygiene.py`. Expected: all pass.
- [ ] **Step 5: Commit.** `git commit -m "Let tuning presets copy structs and lists of them"`

### Task 2: Ground and air jumps

One compile unit: removing `MaxJumps` breaks every caller at once, so the data, the rules, the callers, the assets, the
rig and the existing tests change together.

**Files:**
- Modify: `Assets/MeridianMotion/Runtime/Characters/MovementModes/Components/Jumping.cs` (settings, `JumpHeights`,
  `JumpState`, `Jump`, a new `AdvanceTimers`)
- Modify: `Assets/MeridianMotion/Runtime/Characters/MovementModes/MovementRules.cs:85-125,147-151`
- Modify callers: `Components/Dashing.cs:109`, `Components/BouncePads.cs:72-73`, `Components/WallRunning.cs:340`
  (`JumpOff`/`JumpOffWall` callers need no change: Swimming, RopeSwinging, Ziplines, WallClimbing, WallSliding, WallRunning)
- Modify assets (YAML, values in Global Constraints): `Assets/MeridianMotion/Content/Movement/StandardMovementMode.asset:242-244`,
  `Assets/Showcase/Movement/Fox Movement.asset:240-242`, `Assets/Showcase/Movement/Tutorial No Air Jumps.asset` (data and `settings`)
- Modify: `Assets/MeridianMotion/Tests/PlayMode/GoldenPaths/Tuning.json:69` (the Jumping settings string in the new layout:
  `"groundJump":{"minJumpHeight":0.5,"maxJumpHeight":2.0},"airJumps":[{"minJumpHeight":0.5,"maxJumpHeight":2.0}]`)
- Modify: `Assets/Showcase/Editor/TutorialRing/TutorialRingAssets.cs:174-185`, `Assets/Showcase/Editor/Pipeline/GenericRigs/FoxGenerator.cs:274-276`
- Modify the rig: `Assets/MeridianMotion/Tests/PlayMode/CharacterTestRig.cs:277`, `CharacterTestRig.Settings.cs`
- Modify the tests that name the old API (each line found by `grep -rnE "maxJumps|MaxJumps|jump\.remaining|minJumpHeight|maxJumpHeight" Assets/MeridianMotion/Tests Assets/Showcase/Tests`):
  SpawnerTests, RollTests, WallSlideTests, LedgeTests, VaultTests, WallRunTests, EdgeCaseTuningTests, MovementTests,
  FoxTests, RespawnTests, CollisionTests, JumpHeightTests, MovementEventTests, BouncePadTests, SwimTests,
  WallClimbTests, MovementTuningPresetTests (`maxJumps` → `airJumps`), TutorialRingSceneTests.
  (MovementCapabilitiesTests is Task 3's.)
- Create: `Assets/MeridianMotion/Tests/PlayMode/Movement/GroundAndAirJumpTests.cs` (+ `.meta`, fresh GUID; `[TestTiming]`
  via `CharacterRigFixture`, `[Category(TestArea.Movement)]`)

**Interfaces:**
- Produces, in `Jumping.cs`:
  - `[Serializable] public struct JumpHeights { public float minJumpHeight; public float maxJumpHeight; public JumpHeights(float min, float max); }`
  - `Jumping.GroundJump { get; set; } : JumpHeights`; `Jumping.AirJumps { get; set; } : List<JumpHeights>` (never null:
    the getter makes an empty list if needed). Initializers: `groundJump = new(0.63f, 1.81f)`, `airJumps = new()`. That
    means a new Jumping now jumps from the ground (with Max Jumps 0 it couldn't): Claude's call, noted in the docs.
  - `JumpState.airJumpsUsed : int` replaces `remaining`. `lastJumpTick`, `startHeight` and `press` stay.
  - `Jumping.AdvanceTimers` gives back the air jumps when `step.initialGrounded`.
  - `Jump` uses the ground jump if available, else `TryUseAirJump`. It raises `Jumped`/`AirJumped` as now, launches to that
    jump's `maxJumpHeight` and cuts to its `minJumpHeight` (keep the jump's heights for the cut: a
    `JumpState.current : JumpHeights`). The old coyote refill block goes away.
- Produces, in `MovementRules` (replacing `MaxJumps`, `GiveBackJumps`, `TryUseJump`):
  - `bool GroundJumpAvailable(MovementStep step, MMotionMotor motor)`: Jumping turned on (`mode.Get<Jumping>()`) with
    ground max > 0, and (`step.initialGrounded` or (`step.timeSinceGrounded <= CoyoteTime` and `!motor.HasJumpedSinceGrounded`)).
  - `void UseGroundJump(MMotionMotor motor)`: `lastJumpTick = StepIndex`.
  - `bool TryUseAirJump(MMotionMotor motor, out JumpHeights heights)`: false if Jumping is off, none are left, or the
    next one's max is 0. Otherwise increments `airJumpsUsed` and sets `lastJumpTick`.
  - `int AirJumpsLeft(MMotionMotor motor)`; `void GiveBackAirJumps(MMotionMotor motor)` (`airJumpsUsed = 0`).
    `GiveBackAirMoves` calls it.
  - `bool HasJumpLeft(MovementStep step, MMotionMotor motor)` = `GroundJumpAvailable || AirJumpsLeft > 0`, for Dashing.
  - `JumpOff(step, motor, velocity, jumpEvent, givesBackJumps)`: gives back the air jumps if `givesBackJumps`, then
    **always** `UseGroundJump`.
- Bounce pads: `GiveBackAirJumps` + `UseGroundJump`. WallRunning's capability guard: `{ GroundJump.maxJumpHeight: > 0f }`.
- Produces, on the rig: `void SetJumps(JumpHeights ground, params JumpHeights[] air)`, `void SetAirJumpCount(int count)`
  (each a copy of the ground jump's heights), `int AirJumpCount`, `int AirJumpsLeft`, `JumpHeights GroundJump`.
  `MaxJumps` goes away.

- [ ] **Step 1: Write the failing tests** in `GroundAndAirJumpTests`. Set jumps with `rig.SetJumps`/`SetAirJumpCount`
  and read heights from `rig.GroundJump` (no hard-coded tuning):
  - `OneJump_WalkOffAnEdge_JumpAfterCoyoteTime_DoesNothing`: no air jumps; walk off a ledge, press Jump
    `StepsFor(coyoteTime) + 3` steps after leaving the ground. No `Jumped` or `AirJumped` event, and the character keeps falling.
  - `OneJump_WalkOffAnEdge_JumpWithinCoyoteTime_Jumps`: as above, pressed 1 step after leaving. `Jumped` raised, not `AirJumped`.
  - `DoubleJump_WalkOffAnEdge_GetsExactlyOneAirJump`: one air jump; walk off, press 3 times past coyote time (spaced
    15 steps). Exactly one `AirJumped`, no `Jumped`.
  - `AirJumps_UseTheirOwnHeights_InOrder`: ground (0.5, 2), air [(0.4, 1.2), (0.3, 0.6)], all held. Rise from each jump's
    start (the y at its event's step) to its top is within 0.02 m of 2, 1.2 and 0.6 × `HeightScale`.
  - `AnAirJumpOfZeroHeight_EndsTheAirJumps`: air [(0.3, 0), (0.5, 2)]. A press in the air raises no `AirJumped`, and
    `AirJumpsLeft` is unchanged.
  - `OneJump_DashOffAnEdge_JumpAfterCoyoteTime_KeepsDashing`: dash off a ledge, press Jump past coyote time while still
    dashing. No `Jumped`, and the dash isn't cancelled (still `Dashing` the next step).
  - `OneJump_JumpAgainJustAfterAWallRunJump_DoesNothing`: on the wall-run setup WallRunTests uses (reuse its helper, or
    `rig.Wall`), jump off the run, then press Jump 2 steps later. No second jump event.
  - `LettingGoOfARope_WithoutJumping_LeavesOnlyTheAirJumps`: one air jump; catch a rope (RopeSwingTests' setup), let go
    with no Jump (turn RopeSwinging off, as the kit does), then press Jump twice. One `AirJumped`, no `Jumped`.
  - `JumpingOffARope_LeavesEveryAirJump`: one air jump; jump off the rope. `AirJumpsLeft == 1`, and
    `HasJumpedSinceGrounded` is true.
  - `SameWallKick_RecordsTheJump`: on WallSlideTests' two-wall setup, kick off the same wall twice
    (`givesBackJumps: false`). After the second kick `lastJumpTick == StepIndex` of that step.
  - `LandingInACrouch_GivesBackTheAirJumps`: one air jump; jump, air jump, land holding Crouch. `AirJumpsLeft == 1` on
    the first grounded step.
- [ ] **Step 2: Run them to see them fail.** Run `python3 Tools/run_tests.py --filter "GroundAndAirJumpTests"`.
  Expected: compile errors (`JumpHeights`, `SetJumps` missing).
- [ ] **Step 3: Implement** Jumping, `JumpState`, the rules and the callers as in Interfaces. Update XML docs and
  tooltips: Ground Jump ("The jump from the ground, or off a wall, rope, zipline, bounce pad or water…; a Max Jump Height
  of 0 turns jumping off"); Air Jumps ("The jumps in mid-air, in order, after the ground jump is used or lost; their
  number is the list's length"); Coyote Time ("…after walking or dashing off an edge; for the ground jump only").
- [ ] **Step 4: Migrate the assets, `Tuning.json`, `TutorialRingAssets.MakePreset` (Include `"airJumps"`, an empty
  list) and `FoxGenerator` (`Set<Jumping>(mode, "groundJump", new JumpHeights(0.5f, 1.4f))`,
  `Set<Jumping>(mode, "airJumps", new List<JumpHeights>())`).** The YAML under each Jumping's `data:`:
  ```yaml
        groundJump:
          minJumpHeight: 0.5
          maxJumpHeight: 2
        airJumps:
        - minJumpHeight: 0.5
          maxJumpHeight: 2
  ```
  (`airJumps: []` for an empty list), in place of the three old lines.
- [ ] **Step 5: Move the rig and the existing tests to the new API.** Assertions that meant "every jump back" become
  `rig.AirJumpsLeft == rig.AirJumpCount`. "Jumps back, less itself" becomes the same plus
  `rig.Movement.HasJumpedSinceGrounded`. Reverse `MovementTests.WalkingOffLedge_KeepsCoyoteJump`: just after leaving,
  `MovementRules.GroundJumpAvailable` is true; rename it `WalkingOffLedge_KeepsTheGroundJumpForCoyoteTime`. In
  `RollTests:349`, set `airJumpsUsed = 0` with `SetAirJumpCount(1)` if needed. Make `JumpHeightTests.OffSetting` return
  `"groundJump"`, override `TurnOffBySetting` to `rig.SetJumps(new JumpHeights(rig.GroundJump.minJumpHeight, 0f))`, and
  read `MinHeight`/`MaxHeight` from `rig.GroundJump`. In `EdgeCaseTuningTests:102-116`, six jumps become
  `SetAirJumpCount(5)`, with 5 `AirJumped` expected. Make `SpawnerTests` and `TutorialRingSceneTests` check
  `AirJumps.Count`.
- [ ] **Step 6: Run the hygiene check and the affected areas.** Run `python3 Tools/CI/check_project_hygiene.py`, then
  `python3 Tools/run_tests.py --area Movement`, `--area Abilities`, `--area Traversal`, `--area Spawning` and
  `--filter "TutorialRingSceneTests|MovementTuningPresetTests"`. Expected: all pass, the new tests included.
- [ ] **Step 7: Run `GoldenPathTests`.** Expected: pass. If a path fails, find the step where it diverges. It may be a
  walk off an edge followed by more than one jump in the air, which is the intended change. Then re-record only that
  path (`MERIDIAN_MOTION_RECORD_GOLDEN_PATHS=1`) and check its diff. Any other divergence is a bug.
- [ ] **Step 8: Commit.** `git commit -m "Split jumping into one ground jump and a list of air jumps"`

### Task 3: Capabilities and the movement envelope

**Files:**
- Modify: `Assets/MeridianMotion/Runtime/Characters/MovementModes/StandardMovementMode.Capabilities.cs:20-33,125-130,176-179`
- Modify: `Assets/MeridianMotion/Tests/PlayMode/Movement/MovementCapabilitiesTests.cs:55-132,229-231`
- Regenerate: `Tools/LevelSpec/envelope.json` (Write Movement Envelope), `Assets/Showcase/Levels/TutorialRing.level.json`
  (`python3 Tools/LevelSpec/examples/tutorial_ring.py`, then Build Level from Spec and Set Up Scene, keeping its post-processing)

**Interfaces:**
- Consumes: `Jumping.GroundJump`, `Jumping.AirJumps` (Task 2).
- `MinJumpHeight`/`MaxJumpHeight` come from the ground jump. `canJump` = ground max > 0. `airJumps` = `canJump` and
  `AirJumps.Count > 0` and `AirJumps[0].maxJumpHeight > 0`. The double-jump moves are simulated as now, so they use the
  first air jump's heights. `SearchDashJumpAndAirDash`'s copy clears `AirJumps` (instead of `MaxJumps = 1`), and the
  `AirJumped` guard and its comment go.

- [ ] **Step 1: Write the failing test** `DoubleJumps_AreMeasuredWithTheFirstAirJumpsHeights`. With air [(0.5, 1.0)]
  and the same ground jump, "double jump" and "double jump up" are shorter than with air [ground's heights], and both
  are absent with no air jumps. Move the other tests' `maxJumps` lines to `SetAirJumpCount`/`SetJumps`.
- [ ] **Step 2: Run it to see it fail.** Run `python3 Tools/run_tests.py --filter "MovementCapabilitiesTests"`.
  Expected: the new test fails, because the double jump is measured the same either way while the measurement still
  reads the ground heights.
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run tests.** Run `--filter "MovementCapabilitiesTests|MovementEnvelopeTests"`. Expected: pass except
  `MovementEnvelopeTests` if the envelope changed. Then run Write Movement Envelope from the command line (its
  `...FromCommandLine` entry in `MovementEnvelopeWriter`) and run again. Expected: pass. The default's reaches should be
  unchanged (same heights): if `envelope.json`'s diff shows anything but its order, find out why before going on.
- [ ] **Step 5: Regenerate the Tutorial Ring** and run `python3 -m pytest Tools/LevelSpec/tests` and `--area Levels`.
  Expected: pass; the spec's diff is empty if the envelope didn't change.
- [ ] **Step 6: Commit.** `git commit -m "Measure double jumps with the first air jump's heights"`

### Task 4: Docs, open tasks, full verification

**Files:**
- Modify: `docs/movement.md:51-57` (Jumping: ground jump, air jumps, coyote for the ground jump only, every jump off
  something is the ground jump, a new Jumping jumps from the ground), `docs/tuning.md:41`,
  `docs/adding-an-ability.md:71` (the rules: `GroundJumpAvailable`, `UseGroundJump`, `TryUseAirJump`,
  `GiveBackAirJumps`, `GiveBackAirMoves`, `JumpOff` always using the ground jump),
  `docs/showcase/levels.md:189` (an empty Air Jumps list), `docs/testing.md` (`GroundAndAirJumpTests` in the fixture table)
- Modify: `ReferenceAssets/OpenTasks.md` (strike R4 and S1, each with a line on what was done)

- [ ] **Step 1: Update the docs.** Name settings by inspector name and asset, never their values (AGENTS.md).
- [ ] **Step 2: Run the hygiene check.** `python3 Tools/CI/check_project_hygiene.py`. Expected: pass (the docs' links included).
- [ ] **Step 3: Run both full suites.** `python3 Tools/run_tests.py --all`. Expected: all pass. Report any failure with its output.
- [ ] **Step 4: Strike R4 and S1** in OpenTasks.md. Note what's left: S4, widening the wall-run gap.
- [ ] **Step 5: Commit.** `git commit -m "Document ground and air jumps"`
