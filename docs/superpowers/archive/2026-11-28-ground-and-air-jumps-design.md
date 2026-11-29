# One ground jump, and air jumps apart from it

Open tasks S1 / R4 (ReferenceAssets/OpenTasks.md). Approved approach: A (below).

## Why

Today Jumping has one count of jumps (Max Jumps), and leaving the ground without jumping doesn't spend one. A
character that walks or dashes off an edge keeps every jump for the air, so a one-jump character can still jump in
mid-air. The playtests showed it: testers crossed the Tutorial Ring's wall-run and rope gaps that way, skipping both
lessons. A double-jump character that walks off an edge also gets two jumps in the air, which makes it play like a
triple jump and is hard to balance around.

The user also wants designers to tune each jump on its own, for example air jumps that rise less each time, so jumps
alone can't cross huge distances.

## What it does

- **Settings (Jumping).** A **Ground Jump** (Min Jump Height, Max Jump Height) and a list of **Air Jumps** (each with
  Min and Max Jump Height). Max Jumps goes away: the list's length is the number of air jumps (one element is today's
  Max Jumps 2). Tap and hold work for every jump as they do now (a tap rises the min, holding rises up to the max), and
  heights scale with size and the jump strength modifier as now. **Coyote Time** and **Jump Input Buffer** stay on the
  component. Coyote time is for the ground jump only; the buffer is for every jump.
- **The ground jump** is available on the ground, or within Coyote Time after walking **or dashing** off an edge, if
  the character hasn't jumped since. A jump off a wall run, a wall slide, a climb, a ledge, a rope, a zipline, a bounce
  pad or water *is* the ground jump: it keeps its own launch (set on that component, as now) and counts as the ground
  jump. Letting go of any of those without jumping gives no coyote time: the ground jump is gone.
- **Air jumps** are used in order, one per fresh press in the air once the ground jump is unavailable (used, or lost by
  leaving the ground). Landing, or catching hold of something (`MovementRules.GiveBackAirMoves`: a wall run, a climb, a
  ledge, a rope, a zipline, a vault), gives them all back. A kick off the same wall as last time (`WallSliding`'s
  `givesBackJumps: false`) gives none back, as now.
- **For every character,** walking or dashing off an edge now loses the ground jump after coyote time. That's
  intended: the default double-jump character gets one jump in the air, not two.

## Approaches

- **A. Worked out each step (chosen).** The ground jump's availability isn't stored: it's on the ground, or in coyote
  time since the ground with no jump since (`MMotionMotor.HasJumpedSinceGrounded`). A jump off something is the ground
  jump by construction, since it's only made while holding on. The state keeps only how many air jumps have been used
  (`JumpState.airJumpsUsed`, replacing `remaining`) and when the last jump started. Nothing can leave a ground jump
  standing by mistake.
- **B. A "ground jump ready" flag,** set on landing and catching hold, cleared on jumping, on coyote time running out,
  and on every way of letting go. Rejected: each ability that lets go would have to clear it, and one that forgot would
  bring the bug back.

## How (decided)

- A serializable struct for one jump's heights (`JumpHeights`: `minJumpHeight`, `maxJumpHeight`), a `groundJump` field
  and an `airJumps` list on `Jumping`. `MovementRules` gains `GroundJumpAvailable(motor, step)`, `UseGroundJump` and
  `TryUseAirJump` (returning the air jump's heights) in place of `TryUseJump`, `GiveBackJumps` and `MaxJumps`.
- **Every jump off something records the jump** (`lastJumpTick`), including the same-wall kick that gives nothing back.
  Today that kick doesn't, and since a wall jump also restarts the time since grounded
  (`StartWallJumpSteeringRecovery`), coyote time would hand it a ground jump.
- Dashing's jump out of a dash (`hasJump`) asks for the ground jump or an air jump left. Bounce pads use the ground jump
  and leave the air jumps.
- **Tuning presets** learn to copy the struct and the list (`MovementSettings.Copy`), and the hygiene check's setting
  kinds (check 11) allow them. Presets name settings by field (`groundJump`, `airJumps`).
- **The assets move to the new layout:** StandardMovementMode.asset (Max Jumps 2: the ground jump with today's heights,
  and one air jump with the same heights), Fox Movement.asset (its own values carried over), and the Tutorial Ring's
  preset (`Tutorial No Air Jumps`: an empty Air Jumps list). Also `TutorialRingAssets` and `FoxGenerator`, which write
  them, and the golden paths' `Tuning.json`.
- **Capabilities and the envelope:** "double jump" (and "double jump up", "double jump and air dash") are measured with
  the first air jump's heights, and left out when there are none. The envelope is still the default character's (one
  air jump), so the Tutorial Ring's checks still strip its double jumps (`locks.no_air_jumps`): now that's true of its
  character, not a workaround. The "dash, jump and air dash" measurement no longer needs its `AirJumped` guard. Write
  Movement Envelope, and regenerate the Tutorial Ring's spec and check its locks.
- **Tests:** the tests that read `maxJumps` by name move to the new fields (the hygiene check finds them). New kit
  tests: a one-jump character can't jump after walking or dashing off an edge (past coyote time) but can within it; a
  double-jump character that walks off an edge gets exactly one air jump; air jumps use their own heights, in order;
  letting go of a rope (or a wall run) without jumping leaves only the air jumps; a jump off a rope, a wall or a pad
  leaves every air jump. `GoldenPathTests`: re-record only paths that walk off an edge and jump in the air, and check
  the diff.
- **Docs:** docs/movement.md (Jumping), docs/tuning.md, docs/adding-an-ability.md (the shared jump rules) and
  docs/showcase/levels.md (the Tutorial Ring's one jump). Strike S1 and R4 in OpenTasks.md.

## Left to the builder

- Where the struct lives (Jumping.cs, beside the component, is the natural place), and its inspector label (the
  default list drawer is fine).
- The order of the changes, so the tests stay green along the way.

## Non-goals

- No change to the launches of jumps off walls, ropes, ziplines, bounce pads or water.
- No change to air dashes.
- Widening the wall-run gap (S4) comes after this, as its own task.
