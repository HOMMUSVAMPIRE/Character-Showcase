# Replays
A scene with a **Replay Recorder** records every play session of the player's character. Save the run as a replay file, send it in, and play it back to watch exactly what happened: what playtests are for. The pause menu has a **Replays** tab while the scene has a recorder (and only then): Save Replay and Load Replay.

*See also:* [UI Framework](ui.md#the-pause-menu), [Testing](testing.md), [Architecture](architecture.md#what-may-know-about-what).

## Adding it to a scene
**Tools > Meridian Motion > Add Replay Recorder** adds the Replay Recorder prefab (Assets/MeridianMotion/Content/UI) to the open scene. Set Up Scene adds it to the showcase's scenes by itself. From the command line:

```
<Unity> -batchmode -projectPath . -executeMethod MeridianMotion.UI.EditorTools.UISceneSetup.AddReplayRecorderFromCommandLine -scene <path> [-scene <path> ...]
```

The prefab is two components: `ReplayRecorder` (the character's side: it records and plays) and `ReplayMenu` (the pause menu's Replays tab and the dialog at a replay's end).

## Recording
From the player's character's first step, the recorder keeps two things:
- **Each step's input frame:** what the movement was given.
- **Keyframes:** the character's whole movement state (with the checkpoint it last reached) and the level's saved parts' (every SavedLevelPart's: ropes, crates, gates, switches, a project's own), and the level's clock. The first keyframe is the run's start. Then one's checked for every Keyframe Seconds, and with Keyframe On Change (on by default) kept only if the run could have gone its own way since the last: its input changed from the last keyframe's (the move input by more than Move Tolerance, the look by more than Look Tolerance, or a button), or it got onto or off moving ground (judged on the ground). One's kept at once at a respawn or a teleport (the feet more than Teleport Distance from where the last step's velocity takes them), and at least every Max Keyframe Seconds. Standing still, or running straight on, keeps none: a replay of that stays on its path by itself. With Keyframe On Change off, there's one every Keyframe Seconds. The settings are on the Replay Recorder. A held rope or crate in a keyframe names its holder as the replay's character, so a keyframe from partway through a run reads in any session.

  Measured on playtests' replays: keeping a keyframe as often as something changes made files bigger, as players change something nearly every moment; checking every Keyframe Seconds and skipping the unchanged ones made them smaller.

Nothing goes to a file until it's saved. A saved replay is compressed (gzip, about a tenth of its size: a keyframe is mostly the same bytes as the one before); one saved before that, uncompressed, still loads, and the analysis tool reads both. A recording that reaches the recorder's Max Minutes stops, keeping its start, until it's saved.

**Save Replay** writes the run to a replay file (`[scene] [date time].mmreplay`) in the Replays folder of the player's data folder, says where in a notification, and starts a new recording. The data folder is Unity's `Application.persistentDataPath`:
- **Windows:** `%USERPROFILE%\AppData\LocalLow\<company>\<product>\Replays`
- **macOS:** `~/Library/Application Support/<company>/<product>/Replays`
- **Linux:** `~/.config/unity3d/<company>/<product>/Replays`

`Replay.FolderOverride` puts them somewhere else instead (null: there): the tests set a folder of their own, so a run stopped mid-test leaves nothing among the player's replays.

**Results beside it.** In the Tutorial Ring, each saved replay gets a results file beside it, `[replay].results.json`: the time to each lesson and the respawns in it, the time, splits and respawns of every course run, each respawn (when, where the player was, what did it: the hazard, by its label, and the checkpoint it went to), and what the player played with: the control scheme they started on, each scheme's time, the devices, and the controls (the rebound buttons and Sprint's mode per scheme) as the session started and as it was written (its `PlaytestSessionLog`: see [The Tutorial Ring](showcase/tutorial-ring.md)).

**Playtests save themselves.** In a build, quitting from the pause menu saves the run first if nothing's been saved this session, and so does Load Replay. (`ReplayMenu`'s Save On Quit: In Builds by default, or Always, or Never.) A tester who plays and quits leaves a replay; ask them to send the Replays folder. Closing the window some other way (Alt+F4, the dock) doesn't save.

## Analysing playtests
`Tools/Playtest/analyse_replays.py` (Python 3, nothing to install) reads a folder of replays, with the results files beside them, and says how each session went:

```
python3 Tools/Playtest/analyse_replays.py                        # the Replays folder above, for this project
python3 Tools/Playtest/analyse_replays.py <folder or replay> ...  # a tester's
python3 Tools/Playtest/analyse_replays.py --json > sessions.json # the same, as data
```

It finds the default folder from the project's company and product names (ProjectSettings), for the platform it runs on. Per session, it reports:
- **Input:** the control scheme the tester started on, each scheme's time, the devices, the rebound buttons and Sprint's mode, from the results file; without one, a guess from the move input (a stick gives values a keyboard can't).
- **Sprint:** the share of the time moving with Sprint held (on, if it's toggled), its presses, the median and longest hold.
- **Each lesson:** when it was first entered, how long until the next was (or the course started), whether it was done and how quickly, its respawns, and each button's presses in it; and the lessons never entered.
- **Each course run:** each stretch's time (from the run's splits), its setbacks and where along the stretch they happened, and, where they cluster, the metres they cluster in. A run starts again each time its start gate's passed, so the first stretch also says how long since the tester first came into it.
- **The shortcuts:** when each was opened (its trigger reached) and taken. **Idle stretches:** no input for `--idle` seconds or more.

It reads only what hasn't changed with the movement's state: a replay's header, the position at the end of each keyframe's character state, and the input frames, so old replays read too. Without a results file, it places the player by the keyframes, which come where the input changes (and at least every Keyframe Seconds), so a long straight run between two of them is placed by where it began and ended. Where the lessons and stretches are comes from the level spec (`--spec`, the Tutorial Ring's by default: each `Placed` piece's frame, its `LessonZone`, `Checkpoint`, `TimingGate` and `ShortcutTrigger` pieces). Respawns come from the results' `respawnLog`; a results file from before it had one, or none, leaves them guessed from the keyframes (a jump back along a lesson or stretch), and the report says so. Its tests (`python3 -m unittest discover -s Tools/Playtest/tests`, as CI's hygiene job does) write small replays as the game does, so they need no Unity.

## Playing a replay
**Load Replay** plays a replay saved for the scene: the newest, if there's one, or with more than one a choice of the newest few (the pause menu's `MostReplaysListed`), each by when it was recorded, how long it runs and the build it was recorded on. Put a tester's file in your own Replays folder to watch it. Two saved within the same second are kept apart (the second's name gets a number). The pause menu closes, and then:
- the character is put back where the run began, and the level's saved parts as they were;
- the level's clock is offset, so the moving platforms are where they were;
- the character is driven by the recorded frames. The player's input no longer reaches it, but the camera is still yours to move.

At the end, a dialog offers three choices:
- **Continue playing:** from where the replay ended, the character's yours again, and a new recording starts.
- **Replay again:** from its start.
- **Reset level:** the scene again, as the pause menu's Restart does.

**On another build.** The movement is deterministic on one build: the same state and frames give the same steps there (see [Decisions](decisions.md)). On another build, or a tester's build played in the editor, it may drift a little between keyframes, so each keyframe puts the character back exactly where it was. A replay recorded with different movement tuning plays (and logs a warning), its keyframes keeping it on its path.

**What a replay doesn't put back:** the NPCs (they walk their routes as they will), the course timers (which time the replayed run afresh as it crosses their gates), and the camera. Respawns (at a level's checkpoints) happen again as they happened, at the same step.

## From code
- `ReplayRecorder`:
  - `Save()` returns the file's path;
  - `PlayFile(path)` or `Play(replay)`, then `PlaybackFinished`;
  - `StopPlayback()` gives the character back, and starts recording, by default;
  - `PlayAgain()`;
  - `StartRecording()` and `StopRecording()`.
- `Replay`, the file:
  - `Load` and `Save`;
  - its `Keyframes` and `Frames`, its `Scene` and `Build`;
  - `Replay.LatestFor(scene)`.

The UI knows nothing of replays. It shows the Replays tab while a game has registered replay controls (`ReplayControls.Register`, an `IReplayControls`), which `ReplayMenu`, in the bridge assembly `MeridianMotion.CharacterUI`, does.
