# Level checks from a played route (S15), and replays that keyframe on divergence (S16)

Open tasks S15 and S16 (ReferenceAssets/OpenTasks.md). Status: approved; phases 1 (sampled paths and the quick check) and 2 (the route player) built, 3 (tempo) and 4 (S16) to come.

## Why

The Tutorial Ring's crossings are sized and checked by `Tools/LevelSpec/levelspec/locks.py`. It holds each crossing to a
share of a move's measured flat-ground distance (`OTHER_SHARE`, `INTENDED_SHARE`, the stretches' `SHARES`). That kept
getting the wall-run gap wrong. Between two decks, a real jump crossed far more than the flat figure: coyote-time jumps,
taking off past the lip, step-ups, and the air vault catching a lip with the feet well below it all added distance. Each
was found by a playtest or a scene test, not by the check. The check needs to know what the character actually does over
the geometry that's actually there.

## What the user decided (2026-11-28)

- **Margins come from timing.** An intended move must work for any input from 0.125 s before its ideal moment to
  0.125 s after it: a 0.25 s reaction window. The character's ground speed up to the input is held constant. So the margin
  in metres is that speed times 0.125 s each side.
- **Difficulty rises by timing, not by tighter margins.** The window is 0.25 s everywhere. The four course stretches get
  steadily harder in how hard their inputs are to time: more timed inputs in a row, less time between them, combinations.
  Shrinking margins "would just be frustrating". `SHARES` goes.
- **The check plays a route and keeps it.** It plays the level in the movement simulation, finds a route through every
  crossing, and saves it as a replay. A later check fast-forwards along the saved route, looking for anything it can no
  longer get through. There it rolls back 3 s, searches for a correction past the new obstacle, then picks the old replay
  up where it rejoins. An obstacle that hasn't changed isn't searched again.
- **Replays keyframe on divergence (S16).** Keep a keyframe only where the path differs from where it would have gone
  with the last keyframe's input held as it was: none while standing still or running in a straight line.

## Approaches

- **A. Two layers: a quick table check in Python, and the played route in Unity as the authority (chosen).**
  - The envelope gains sampled paths. The Python check (`locks.py`) uses them to size crossings quickly as the script
    writes the spec.
  - A Unity route player plays the built level, saves the route and is the final word.
  - The script keeps its fast loop: sizing without Unity. The route player catches what tables can't: fixtures, moving
    parts, the real geometry.
- **B. Unity only.** The script stops sizing, and the route player sizes everything by search. Rejected: every spec write
  would need Unity, minutes per edit, and the script couldn't lay out the ring by itself.
- **C. Python only, with richer tables.** Rejected: ropes, wall runs, bounce pads into wall runs, moving blockers and
  vaults can't be tabled faithfully. They're exactly where the table check has been wrong.

## How

### 1. Sampled paths in the envelope (`MovementEnvelopeWriter`, `StandardMovementMode.Capabilities`)

- **Samples:** for each measured move, the envelope keeps its best path as samples every 0.1 s, relative to take-off.
  Each sample holds:
  - position and velocity (between samples, the arc interpolates almost exactly from them);
  - the body's lowest and highest points;
  - the heights it can still catch: step-up, vault reach and ledge-grab reach above the feet, and how far ahead.
- **The window:** the timed input's ideal moment, and the ground speed at it.
- **Its range:** the earliest and latest moments the move still works on flat ground, measured. Ideal is the middle of
  that range.
- These are measured where the widest-gap search already runs (`CapabilitiesWithGaps`), so they cost nothing more per
  capability check.

### 2. The quick check (`locks.py`)

- **Walking the path:** a crossing is checked by walking a move's samples over the crossing's geometry, as it is in the
  spec's frames. Does the path reach the landing, or catch its lip (step-up, vault, ledge), before dipping into a hazard or
  hitting something?
- **An intended move** is checked at three moments only, no denser (the user's call): the window's start, middle and end.
  The start and end are the ideal moment shifted by ∓0.125 s at the run-up's speed, so ∓(speed × 0.125) metres along the
  way. If all three pass, only the middle result is saved.
- **Off a ledge, the window ends at coyote time (the user's call).** Where the move is a jump off a ledge or lip, the
  window's end is never later than the last step a jump still counts from the ground (Jumping's Coyote Time after leaving
  it). If that comes before ideal + 0.125 s, the end is that step, and the ideal is placed so the window still spans
  0.25 s back from it.
- **An unintended move** must fail at every moment in its own measured range. That's its best case, because a player
  will find it.
- **Sizing:** the script sizes each crossing to the largest gap (or height, or passage) where the intended move still
  passes across the whole window. That's the hardest it can be without shrinking the window, and it rules out as much as
  possible. If the unintended moves still reach at that size, the crossing goes on the known-holes list with the
  measured reason, as now.
- `OTHER_SHARE`, `INTENDED_SHARE` and `SHARES` go, and with them the step-up allowance and lip-catch rules added in S4's
  passes. The samples carry what those rules approximated.

### 3. Difficulty by timing (`tutorial_ring.py`)

- **Each stretch gets a tempo instead of a share:**
  - the least time between one timed input and the next along the route;
  - how many timed inputs a crossing chains: one press; then press and air dash; then bounce, air dash and wall run.
- **Stretch 1** has long run-ups and single inputs. **Stretch 4** chains inputs with little time between them.
- **The layout follows from it:** run-ups and landings are sized from the tempo and the speed. A landing is
  `speed × time between inputs` long before the next take-off.
- **The window stays 0.25 s everywhere.**
- The tempo values are the user's to tune. I'll propose a starting set after a first played route shows where the ring
  is now.

### 4. The route player (Unity, `Assets/Showcase/Editor/LevelChecks` and its PlayMode runner)

- **Where it runs:** in PlayMode on the built scene, as the Tutorial Ring's scene tests do. The real level runs, with its
  moving platforms on `LevelClock`, ropes, pushables, gates and hazards. One character is driven by a route input source,
  faster than real time.
- **Saving and rolling back:** state is saved and restored with `StateSerializer` (the character and the level's moving
  parts) at each section's start and every second. Those snapshots are what "roll back 3 s" goes back to.
- **Sections:** the route is split at each lesson's and course stretch's checkpoint. Each section starts standing still on
  its checkpoint. That standing start is the rejoin point the user's design needs: the state there is the same however the
  route arrived, so a section that hasn't changed can be taken from the old replay as it is.
- **Inside a section:** crossings come from the spec, in order, each with its intended move. Between crossings the route
  steers along the lane's centre line (as `WaypointInputSource` steers along a route). At a crossing it runs the intended
  move's input template:
  - sprint to the take-off, press at a timing, hold through the peak, an air dash after;
  - wall runs steer in toward the marked wall;
  - ropes catch, swing and let go at a timing;
  - bounce pads, dashes and climbs have their own.

  These templates generalise the scene tests' scripted attempts (`TryTheWallRunGap`, `TryTheBounce`, `TryTheRollLesson`)
  and the capability measurements.
- **Finding the window:** for each crossing, it searches the template's timing for the range of moments that get across.
  The window's middle is the ideal. The crossing passes if every step from ideal − 0.125 s to ideal + 0.125 s gets across,
  about 13 tries at 50 Hz.
- **Unintended moves:** each taught move other than the intended one is tried at every timing its template allows, and
  none may get across. These are cached per crossing (below), since they're the costly part.
- **The saved route:** written beside the spec as `[scene].route.mmreplay`, with a `.route.json` index. It's a replay
  (the input frames and keyframes), plus per section:
  - its geometry's hash (its pieces' JSON);
  - the tuning fingerprint (`MMotionMotor.TuningFingerprint`);
  - its crossings' verdicts: windows, and the unintended moves' results.
- **A later check:**
  1. For each section whose hash and tuning are unchanged, it fast-forwards the replay through it and confirms the
     character arrives where it did (the keyframes). It keeps the cached verdicts.
  2. If it diverges or fails, it rolls back to the snapshot 3 s before the failure, searches a correction past the
     obstacle (the template's timing, then the steering line), and continues to the next checkpoint.
  3. From there it picks the old replay up again.
  4. A changed section is replayed and its crossings' verdicts are worked out again, but only that section's.
- **Output:** a report of every crossing (window, ideal, the unintended moves' best tries, pass or fail), the known holes
  it confirms, and the replay. A PlayMode test in the Levels area runs it on the Tutorial Ring and fails on any lock that
  doesn't hold. Watching the saved route as a replay shows exactly how the check got through.
- **Speed:** the first full check is the slow one. 46 crossings, each with its window and unintended tries, at a few
  seconds of simulation each, is a few minutes in batch. Later checks replay unchanged sections at full speed and
  re-search only what changed.

### 5. Keyframes on divergence (S16, `ReplayRecorder`)

- **Exact prediction is too costly.** Predicting where the character would have gone with the last keyframe's input held
  means simulating the whole level forward each step. That's the same machinery as the route player, too heavy for the
  game's own recorder.
- **So the recorder keyframes on what makes the path diverge:**
  - the input frame changing from the last keyframe's beyond a small tolerance (the stick's direction and size, the look
    yaw, buttons);
  - a discontinuity: a respawn, a teleport, or landing on or leaving moving ground;
  - a long cap (Max Keyframe Seconds), so a replay from another build still snaps back now and then.

  Standing still or running straight makes none.
- **The route player can check the cheaper rule offline:** when it saves its route, it can drop every keyframe whose
  position the replay reaches anyway, and report how many the rule kept that weren't needed.
- **Playback is unchanged:** it still snaps to each keyframe.

## Non-goals

- No change to the movement itself.
- The other levels (MeridianComplex, LevelPlayground, MeridianBasin) aren't checked by the route player at first. It's
  built for spec-built levels with crossings, which is the Tutorial Ring today.
- No AI for NPCs from this. The route templates are for checks, not for play.

## Left to decide

- **The tempo values** for the four stretches. The user asked for today's tempo to be recorded first (below, The tempo
  today), then they'll say how to change it.
- **Route templates for each crossing kind:** the builder's call, generalised from the scene tests.
- **Where it runs in CI (decided):** the slow check runs only when a spec or the tuning changes. Otherwise the saved route
  is replayed at full speed.

## The tempo today (recorded 2026-11-28, before the user says how to change it)

Measured from the Tutorial Ring's spec as it stands: each course stretch's obstacles along its way, in order, and the
time between one timed input and the next at Walking And Running's Run Speed (on the StandardMovementMode asset). It's
an estimate from the geometry, not a played route, and it mixes the main route's and the mastery line's obstacles. The
route player will measure it exactly. A timed input is a press the obstacle needs at a moment: a jump at a gap's lip, a
slide at a beam, a catch and a let-go on a rope, a bounce, a climb's jump.

| Stretch | Timed inputs | Over | Between inputs: median | Least | Most | Under 0.6 s apart |
| --- | --- | --- | --- | --- | --- | --- |
| Course 1 (slide into a jump, ropes, zipline, mastery: dash line) | 14 | 113 m | 5.2 m (0.52 s) | 2.0 m (0.20 s) | 20.7 m (2.07 s) | 7 |
| Course 2 (slide into a jump, bounce into a wall run, mastery: wall-run line) | 10 | 113 m | 8.8 m (0.88 s) | 2.5 m (0.25 s) | 27.2 m (2.72 s) | 4 |
| Course 3 (slide into a jump, wall-run corridor, mastery: chimney line) | 10 | 97 m | 6.0 m (0.60 s) | 2.0 m (0.20 s) | 26.6 m (2.66 s) | 4 |
| Course 4 (slide into a jump, dash gap to a ledge, crate, panel) | 7 | 72 m | 13.0 m (1.30 s) | 4.5 m (0.45 s) | 29.4 m (2.94 s) | 3 |

**So the tempo doesn't rise today.** Course 1 is the densest: the ropes and zipline come close together, and its mastery
line adds more. Course 4 is the sparsest: long run-ups to few obstacles. Difficulty rises only through the shares the
crossings are sized to, which is what S15 replaces.

## Order of work

1. Sampled paths in the envelope, and the quick check on them (it replaces the share rules, and the ring is re-laid
   with it).
2. The route player: sections, templates, windows, unintended tries, and the saved route with incremental checks.
3. Tempo-based difficulty, once a played route shows the ring's current timing.
4. S16's keyframes on divergence.
