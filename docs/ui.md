# UI Framework
A window framework for any game, on Unity's uGUI: a window manager with its canvases and the Back key, a base for every window, modal dialogs, a pause menu, data lists, tabs, context menus, notifications, controls gated on rules, and labels anchored to the world. It's its own assembly (`MeridianMotion.UI`, in Assets/MeridianMotion/Runtime/UI) and knows nothing of the character, the level or the camera: it tells the game what its windows need through events the scene connects (see [How it meets the game](#how-it-meets-the-game)). Like the camera, whether it ships with the package is undecided; nothing else that ships depends on it.

*See also:* [Architecture](architecture.md#what-may-know-about-what), [Glossary](glossary.md), [Unity Basics](unity-basics.md).

## The layers
- **The window framework:** `UIManager`, a scene singleton (its `instance`) that owns three canvases (In World, for labels anchored to the world; Default, for windows; Overlay, over every window) and which window is open; `RootUIPrefab`, the base every window has on its root; the dialogs; the click blockers; and the labels anchored to the world.
- **Showing data:** `DataDisplay<T>` (one row) and `DataDisplayList<T,U>` (a pooled, searchable list of them).
- **Widgets and services:** tabs, the context menu, notifications, rule-gated controls, and `LayoutRebuildHelper`.
- **The game** sits outside them all, reached only through what a list fetches (its data source), what a gated control asks (the rules service), and what a menu item or a dialog's button does (its callback).

## Setting it up
**Tools > Meridian Motion > Set Up Scene…** adds the UI to the scene it sets up (see [Spawning the Character](spawning.md#setting-up-a-scene)): an instance of the UI Manager prefab (Assets/MeridianMotion/Content/UI), or the scene's own UI Manager if it has one, connected to the camera and the player's input. The prefab holds the three canvases, an EventSystem whose input module reads the input actions' UI map (Navigate, Submit, Cancel, Point, Click and the rest), the notifications, and every field set: the framework's own dialogs, the context menu, the click blockers, the Back and Submit keys, and the window catalog. A scene with an EventSystem of its own keeps it, and the UI Manager's is turned off.

The UI's prefabs (the UI Manager, the dialogs, the pause menu, the context menu and its entries, the notifications' styles, the click blockers, the widgets, the window catalog, the theme) are made by **Tools > Meridian Motion > Utilities > Create UI Assets** where they're missing, drawn in the theme (see [The look](#the-look)), then edited by hand: Create UI Assets remakes none that's there. **Rebuild UI Assets** (or `UIAssets.CreateFromCommandLine` with `-rebuild`) remakes every one but the UI Manager in place, from `UIAssets`: their hand edits are lost, but their GUIDs and their roots stay, so what names them (the UI Manager, the window catalog, a scene) still does. The UI Manager is never rebuilt, since scenes hold it with their own connections; Create UI Assets only fills its empty fields (a new notification style's prefab, say).

## The look
The UI's look is one asset, its theme (`UITheme`: UI Theme, in Assets/MeridianMotion/Content/UI, named by the UI Manager's Theme). It holds a colour for each role (`UIColorRole`: Backdrop, Panel, Panel Raised, Outline, Text, Accent, Highlight, Disabled, Positive, Warning, Danger and the rest), how far a panel's corners are cut (Chamfer Size), an outline's width, a glow's size and strength, the fonts, and the tints of a control's states (hovered, pressed, selected, disabled; `StateTints` gives them as a Selectable's colours). What's drawn asks for a role, never a colour, so retuning the theme restyles all of it, at once: a change to it redraws every shape and every Themed Text, in the editor too. To retheme, edit UI Theme, or make a theme of your own (Create > Meridian Motion > UI > Theme) and set it on the UI Manager. Without a theme, the built-in one (`UITheme.BuiltIn`) is used.

The shapes (Add Component > Meridian Motion > UI > Shapes) draw themselves as meshes, with no sprites: sharp at any size, their edges smoothed by a feathered band a pixel wide. Each has a Fill Role and an Outline Role (and its own Theme, to draw in another), and its Color tints both:
- **Chamfered Box:** a panel or button, each corner cut or square (Corners, Chamfer: the theme's unless set), with an optional Header Tab and "//" Gloss.
- **Skewed Bar:** a slanted bar, continuous or in Segments, filled to its Fraction (progress, pips).
- **Diamond Shape:** a marker or toggle, with an optional Glow.
- **Ring Shape:** radial progress: its track, and its Fraction filled from Start Angle.
- **Stripe Fill:** hazard stripes or hatching (Stripe Width, Gap, Angle), clipped to its rect with a chamfered box's corners.
- **Corner Brackets** and **Divider** (with its accent segment).

### Fonts
When there's no UI Manager with a theme (a prefab being edited, the gallery), shapes and text are drawn in `UITheme.Fallback`, which the editor sets to the package's theme (`UIThemeFallback`); without it, in the built-in one.

The theme's Display Font (headers, numerals, buttons) is Chakra Petch Bold, and its Body Font Chakra Petch Regular: TextMeshPro font assets in Assets/MeridianMotion/Content/UI/Fonts, made from the font files beside them by **Tools > Meridian Motion > Utilities > Rebuild UI Fonts** (`UIFonts.RebuildFromCommandLine`), with the characters `UIFonts.Characters` lists baked into a static atlas. Rebuild them after adding a character there. Chakra Petch is under the SIL Open Font License 1.1 (its text, Chakra Petch OFL.txt, is beside it), which lets it be bundled with software, sold or not, as long as the licence goes with it and the font isn't sold on its own; it names no Reserved Font Name. To use other fonts, set the theme's.

- **Trapezoid Shape:** a tab of a tab bar, its sides slanted in by Slant (Upside Down: the wide edge at the top).

### Themed text and buttons
**Themed Text** (beside a TextMeshPro text) sets its font to the theme's Display or Body font and its colour to its Role's, and keeps them so as the theme changes: set them there, not on the text. **Themed Button** is a Button drawn in the theme: its Shape (a chamfered box, its target graphic) is coloured by its Kind (Primary: the accent, for the main choice; Secondary: light; Highlight; Outline: a panel outlined in the accent, for the lesser choices), its Label coloured to suit, its states tinted by the theme's state tints, and its Hatch (stripes) shown while it can't be used. Gloss gives it the "//" at its left, for long buttons only.

The widgets (Assets/MeridianMotion/Content/UI/Widgets) are prefabs for a project's own windows: **Button** (a themed button), **List Row** (a toggle on a panel row, the accent's with a filled diamond while selected: add your `DataDisplay` to it and put it in a list's Item Prefabs), **Scrollbar**, **Radio Toggle** (a diamond) and **Checkbox**. The dialogs are panels with the accent's tab along their top and corner brackets outside them, the pause menu's pages tabs of a trapezoid tab bar, and the click blockers the theme's backdrop.

A shape of your own derives `UIShapeGraphic` and builds its mesh in `Build` with `UIShapeMesh` (filled and outlined convex polygons, glows, arcs, clipping).

### Icons
`UIIcon` (Add Component > Meridian Motion > UI > Icon) draws an icon of the library's (`UIIconLibrary`) by its Icon Name, as a mesh in its Fill Role, fitted to its rect and centred: sharp at any size, recoloured by role. An unknown name draws a crossed box. The names are `UIIconLibrary`'s constants (`UIIconLibrary.Names` lists them all, and the gallery's Icons page shows them):
- **The system set:** markers, alerts and tools (pin, waypoint, alert, help, info, plus, gear, wrench, clipboard, database, download), places and locks (lock, unlock, elevator, stairs, door), marks (check, cross, warning), crate, chevrons, the four arrows, and the Meridian emblem.
- **The ability set:** simple figures for what the character does (grab, push, ladder, run, sprint, zipline, rope, wall-run, dash, crouch, slide, roll).

A name never changes once an icon's in use: every UIIcon showing it saves it, and a theme's override names it. A new icon is a new name.

**Drawing one.** An icon is a method of `UIIconLibrary` (`UIIconLibrary.System.cs`, `.Abilities.cs`), listed in its Icons with its name, drawing with a `UIIconPainter` on its grid (`UIIconPainter.GridSize` units across): (0, 0) its bottom left, y up, its content kept a little in from the edge, as the library's are. The painter has strokes with round ends and corners (`Line`, `Loop`, `Frame`), filled convex polygons (`Poly`, `Box`), `Dot`, `Circle` and `Arc`, and `Turned` and `Ellipse` for points. Its strokes come in the library's weights (its constants: Stroke for most, Bold for glyphs and arrows, Fine for cables and ropes, Limb for a figure's body and legs), and a figure's head is a dot of HeadRadius. Everything's drawn in one colour and added together, so an icon has no holes: draw a hole's surround as strokes. Look at a new icon on the gallery's Icons page, at its large size as well as on a tile.

**An artist's icons.** A theme's Icon Overrides put a sprite in an icon's place, by name: every UIIcon of that name draws the sprite (fitted, its aspect kept, tinted by its role, so draw it white) until the override's taken out. So a set can be replaced one icon at a time.

### The gallery
**Tools > Meridian Motion > Utilities > Open UI Gallery** builds every shape and widget, in each of its states, in a new scene, on the theme's backdrop. To get pictures of it (to look at beside a reference, or after retuning the theme), run `UIGallery.CaptureFromCommandLine` with the editor closed:

```
<Unity> -batchmode -projectPath . -executeMethod MeridianMotion.UI.EditorTools.UIGallery.CaptureFromCommandLine
```

It writes a PNG of each page to Logs/UIGallery. A page is a method of a part of `UIGallery` (`UIGallery.<Page>.cs`), listed in its Pages.

## Windows
Every window has a `RootUIPrefab` on its root (or a class deriving it). In its inspector:
- **Window:** Parent Canvas (the canvas it goes on), Allow Multiple (opening it again makes another copy, rather than bringing the open one to the front), Exempt From Auto Close (it stays when every window's closed: a HUD).
- **Back key:** Close On Cancel Button, and Cancel Action Overrides (what Back does instead of closing it: go back a page, say).
- **Click blocker:** what's put behind it to stop clicks reaching what's under it: Dim, Invisible, Darken or Blackout Background (the UI Manager's four blocker prefabs).
- **Animation:** an Animator playing its open and close. Its close is the Animator's "Close" trigger into a state tagged "Close" (`RootUIPrefab.CloseTrigger`, `CloseStateTag`), or an animation event calling `Animator_OnCloseComplete`. Animators run in unscaled time, so a window animates while the game is paused.
- **Gamepad and keyboard:** First Selected (what's selected first when the window's navigated by a gamepad or the keyboard; empty, its first control that can be used: see [Gamepad and keyboard navigation](#gamepad-and-keyboard-navigation)).
- **The game:** Needs Cursor (the cursor's freed while it's open) and Blocks Game Input (the player's input stops while it's open).

A window is opened through the UI Manager, never by instantiating it: `UIManager.instance.OpenUI<T>(prefab)` returns the window's component T (a window's own class needn't derive `RootUIPrefab`: a component beside it on the prefab is what's returned). Closing (`Close()`) raises OnClosing, closes its blocker, plays its close, then raises OnClosed and destroys it: closed windows aren't kept, and the next open makes another. `HideAllUI` hides every window, keeping its state (for a cutscene), and `RestorePreviouslyShownUI` shows them again as they were stacked. `CloseAllRootUIs` closes all but those exempt.

### A window of your own
1. Make its prefab: a RectTransform with a `RootUIPrefab` (or your class deriving it) on its root, and your own component for what it does.
2. Add the prefab to the window catalog (UI Window Catalog, in Assets/MeridianMotion/Content/UI, or a catalog of your own set on the UI Manager), so it's found by its component.
3. Give your class a static `Open` that opens it and sets it up, so nothing else touches the prefab:

```csharp
public class InventoryWindow : MonoBehaviour
{
    public static InventoryWindow Open(Inventory inventory)
    {
        InventoryWindow window = UIManager.instance.Open<InventoryWindow>();
        window.Initialize(inventory);
        return window;
    }

    public void Initialize(Inventory inventory) { /* fill it */ }
}
```

## The Back key
Back (the UI map's Cancel: Escape, or the gamepad's Cancel button, B on most) goes to the top window that takes it: the last opened that's still shown, isn't closing, and does something with Back. That window closes, or runs its Cancel Action Overrides; pressed again, Back goes to the next. The Menu key (the UI map's Menu: Escape, or the gamepad's Start, + on a Switch controller) does the same, and with no window to take it, the UI Manager's fallback runs (`RegisterFallbackHandler`): on the UI Manager prefab, `PauseMenuOnBack` makes it open the pause menu. So Start opens the pause menu and closes it, and B backs out of windows but never opens it. Escape is both, taken once, as Menu. (A UI Manager with no Menu Action has Back run the fallback too, as it did.) Back does nothing while a text field has the keyboard, or while something's capturing the input (`UIManager.CaptureInput`: a control being rebound). Submit (Enter) goes to the top window too: a dialog takes it as OK. Code can press either: `HandleBack`, `HandleSubmit`.

## Gamepad and keyboard navigation
uGUI's navigation (the UI module's Navigate and Submit: a gamepad's sticks, d-pad and A, the keyboard's arrows and Enter) moves from, and presses, what's selected, and a pointer selects what it clicks, but a gamepad has nothing to start from. So once the player uses the gamepad or the keyboard to navigate (Navigate, Submit or Back), the UI Manager keeps a control of the frontmost window selected (`UIManager.FocusedWindow`: the last opened or brought to the front that's shown, takes the pointer or stops the game's input, and has a control that can be used; a HUD never takes it): its First Selected, else its first control, whenever nothing of it is (a window just opened, one closed over it). Moving or clicking the pointer stops it, so a mouse player doesn't see a control highlighted for nothing. `NavigatingByButtons` says which the player's using.

## The pause menu
`PauseMenu` (Assets/MeridianMotion/Content/UI/Windows) has Resume, Restart (the scene again), Controls and Quit (asked first, with a yes/no dialog). While it's open the game is paused (the time scale's put back as it was when it closes) and, as it Needs Cursor and Blocks Game Input, the cursor's freed and the player stops. Controls is a tab with the controls list (see [Controls and rebinding](#controls-and-rebinding)), of its Actions' Action Map, the actions in its Hidden Actions left out, and Reset, which asks first (a yes/no dialog: its Reset Controls Question) and then puts every control back as the game has it (see [Controls and rebinding](#controls-and-rebinding)). Replays is a tab shown only while the game has registered replay controls (`ReplayControls.Register`, an `IReplayControls`): Save Replay and Load Replay, each greyed out when the controls say it can't be done, and their status. With more than one saved replay to play (the controls' `SavedReplays`, newest first), Load Replay asks which (its Choose Replay Text, the newest `MostReplaysListed`, and Cancel: its Cancel Label) and plays the one chosen (`LoadReplay(index)`). Quit tells them first (`BeforeQuit`). The package's are the Replay Recorder's (see [Replays](replays.md)).

## Controls and rebinding
`ControlsList` is a data list of the controls: a row each (`ControlBindingDisplay`, the Control Row prefab) naming an input action and showing its binding in the control scheme the player's using now. Switch from the keyboard and mouse to a gamepad (or back), and the list shows that scheme's bindings at once: `ControlSchemeTracker` follows the device of the last action used (any action, the UI's too, so it works while the game's paused) and names the input actions' control scheme that suits it. A composite (WASD) shows each part's first key; an action with no binding in the scheme shows "-". A line of guidance can name controls the same way: `PromptText.Format("Press {Jump} to jump", actions, ControlSchemeTracker.CurrentScheme(actions))` writes each action in braces as its binding in the scheme (the Tutorial Ring's lesson prompts do, written again on `ControlSchemeTracker.Changed`).

A button's binding is on a button: click it (or press Submit on it), and its row reads "Press a button" until the next button pressed on the scheme's devices, which becomes its binding. Escape, or the gamepad's Start, cancels, as does waiting longer than its Rebind Timeout. Sticks, the mouse's movement and composites are shown but not rebound. While it listens, the UI's Back and Submit keys are held off (`UIManager.CaptureInput`), and for Rebind Cooldown after, so the key that ended it doesn't start another or close the menu.

A rebinding is an override on the input actions themselves, so the game (reading the same actions, through the Input Manager's Player Input) follows it at once; a row shows a diamond while its binding isn't the asset's. **Saved Bindings** (on the UI Manager) saves the overrides to PlayerPrefs (under its Key) when one changes and puts them back as the game starts. The prompts that show a binding (the interact prompt) follow the device in use too.

**A button used twice.** A row whose button another action of the map also uses in the scheme says so after its name (its Conflict Format, "ALSO ATTACK", in the theme's Warning colour), naming the other action even if the list doesn't show it (one in its Hidden Actions, as Attack). A rebinding onto a button in use is allowed, since the player may mean it or be about to move the other, and warned of: a Warning notification naming both actions (the list's Conflict Title, if the UI Manager's notifications have the Warning style) and the list's `RebindConflicted` event. Buttons are compared by the controls they name on the devices there are, so one button under two names (a gamepad's `a` and `buttonSouth`) counts as one; a composite's parts (WASD) count, so W taken for Jump names Move, and Move's row names Jump.

**Reset Controls** puts every control back as the game has it, for the next player on a machine (a playtest's tester): `SavedBindings.ResetToDefaults` removes every binding override from the actions each Saved Bindings keeps (every map's, hidden actions' too), forgets what's saved of them, and asks every control option the game's registered to go back to its default (`ControlOptions.ResetAll`, each option's `IControlOption.ResetToDefault`; the Sprint option forgets every scheme's choice, so a gamepad's toggles and the keyboard's is held again). The list draws itself again (`SavedBindings.ControlsReset`). The pause menu's Reset asks first (`PauseMenu.AskToResetControls`; without a yes/no dialog it resets at once); the Tutorial Ring's dev keys have one that doesn't (see [The Tutorial Ring](showcase/levels.md#the-tutorial-ring)).

The controls page also has the game's control options: on/off choices of how its controls work, each a button reading its name and state ("SPRINT: HOLD", "SPRINT: TOGGLE") that flips it (a `ControlOptionToggle`, naming the option it shows). The UI knows nothing of what they do: the game implements an option (`IControlOption`: its name, what it's called off and on, its value) and registers it (`ControlOptions.Register`); a button whose option isn't registered hides. The pause menu's is Sprint: `SprintModeOption` (in the bridge, `MeridianMotion.CharacterUI`; Set Up Scene puts it beside the player's input reader) shows and sets whether Sprint is held or toggled in the control scheme the player's using now (the reader's Sprint is per scheme: a gamepad's toggles and the keyboard's is held by default; see [Movement](movement.md#input)). Switch device and the button shows the new scheme's (the reader's `SchemeChanged`, passed on by `ControlOptions.NotifyChanged`). Each scheme's choice is kept between runs apart from the others' (in PlayerPrefs, under its Key and the scheme's name, `KeyFor`); the one choice for every device kept before Sprint was per scheme (under the Key alone) is dropped as it starts, so each scheme starts from its default.

## The HUD widgets
Pieces for a game's HUD, in Assets/MeridianMotion/Content/UI/HUD, each driven by setting it: they know nothing of the character or the level. What connects them to the game is in [The HUD, connected](#the-hud-connected), below. A widget has no place on the screen of its own: whoever shows it puts it on the UI Manager's Default Canvas, anchored where it says (`HUDWidget` does that for any widget prefab, and shows or hides it with `SetShown`, for an event to call).
- **Interact Prompt** (a window: `InteractPrompt.Open(label, icon)`, `Hide`, `SetHold` or `Hold(seconds)`): a hazard-striped call-out with the binding of its Action (in the scheme in use; `UseAction(name)` shows another action's, found by name in the same actions), a hold ring round it, a label and an icon. Anything can ask for its hints to give way meanwhile (`InteractPrompt.HoldBackHints(by, holding)`: the Tutorial Ring's lesson prompts do, as they say the same thing): whoever fills the prompt leaves hints out while `HintsHeldBack`.
- **Radial Progress** (`UIRadialProgress`): a ring filled to its Fraction, or by a Hold over seconds on the UI's clock (Completed says when it's full); Drain shows what's left, for a cooldown.
- **Ability Bar** and **Ability Tile**: `SetAbilities` (an ID and an icon name each) shows a tile each; `SetState` puts one Unavailable, Ready, Active or Cooling Down (with the fraction left).
- **Reticle**: a Crosshair, Dotted ring, Brackets or Lock On, drawn as a mesh; `LockOn` closes it in from Lock On Scale over Lock On Seconds.
- **World Marker** (a window on the In World canvas: `WorldMarker.Open(place or transform)`): a diamond with the distance (from Distance From, else the camera), where the place shows; off the screen or behind the camera, held at the safe area's edge in its direction, its arrow pointing the way.
- **Minimap** (`MinimapView`): a round map of an `IMinimapSource`'s picture (its texture, and the ground it covers; a `TextureMinimapSource` is a texture set in the inspector), north up, centred on the player (`SetPlayer(position, heading)`), View Size metres across, with the player's arrow and markers (`AddMarker`), a far one held at the rim. Where the picture comes from is the game's.
- **Compass** (`UICompass`): a strip of the points slid along by the Heading (degrees clockwise from north; `HeadingOf` a forward direction), or a turning rose.
- **Dialogue Panel** (a window: `DialoguePanel.Open(lines, onFinished)`): the speaker on the accent's tab, their portrait, the line written out at Characters Per Second; Submit shows the rest of a line, then the next; after the last it closes and calls onFinished. Back skips the rest.
 To do something else with Back, take `PauseMenuOnBack` off the UI Manager and register your own fallback.

## The HUD, connected
Set Up Scene adds these to every scene it sets up (each on an object of its own under Meridian Motion Setup, unless the scene has one outside the setup: the setup is made afresh each time it's set up, so a scene that wants other settings, Show Hints off or other abilities, keeps its own outside it). They're the bridge's (`MeridianMotion.CharacterUI`), each showing the player's character (its Character, else the spawner's player, once it spawns):

| Added | Shows |
| --- | --- |
| **Interaction Prompts** (`InteractionPrompts`) | the interact prompt for the best of what the character could do with what's near it: a press before a hint, then the nearest (see [Movement](movement.md#interaction-offers)). A press is what a button starts (Interact, held by a crate); a hint, something in reach got going some other way (jumping to a rope or a zipline, walking into a ladder), within its Hint Reach. Show Hints, the scene's own choice, turns the hints off. Hidden while a window stops the game's input (the pause menu, a dialog) |
| **Ability Bar Link** (`AbilityBarLink`) | the ability bar (its Bar, or one made from Bar Prefab, at Anchor and Offset): a tile for each ability in its Abilities list (a movement component, by its class or inspector name, and an icon name), Active while it has the character, Cooling Down while its cooldown runs (`MovementComponent.CooldownLeft`), Unavailable while it's turned off or the movement hasn't got it, else Ready |
| **Minimap Link** (`MinimapLink`) | the scene's minimap, centred on the character's feet, its arrow the way it faces. The picture is the game's (the showcase's levels: their Level Map, [the showcase levels' HUD](showcase/levels.md#the-hud)) |
| **Reticle** (a `HUDWidget` of the Reticle prefab) | the reticle, while the camera aims: the camera rig's On Aiming Changed is connected to its Set Shown |

A project's own HUD connects the same way: drive the widgets from a component of its own on the bridge's base (`PlayerCharacterLink`), or from anything that knows what to show.

## Dialogs
`UIMessageBox.Open(text, onOk)`, `OpenError(text, onOk)` and `OpenYesNoDialog(text, onYes, onNo)` open the UI Manager's dialog prefabs and return at once: the callbacks are called when a button's pressed, and the dialog then closes itself. Back declines (No), or, for a dialog with only OK, presses OK, so the caller always hears. `UIMessageBox_PromptForString.Open(prompt, onSubmit)` asks for a line of text, passed to onSubmit on OK (or Enter in its field). `UIChoiceDialog.Open(text, cancelIndex, options)` offers any number of choices (`UIChoiceDialog.Option`: a label, an action, a button kind), a button each from its template, the first selected for a gamepad: the one pressed closes it and runs. Back picks `options[cancelIndex]`, or nothing (the dialog stays) for -1.

## Data lists
A list of records is two small classes over the framework's: a row (`DataDisplay<T>`, drawing one record) and a list (`DataDisplayList<T,U>`, saying where the records come from). The list fetches them (`GetData`), keeps those matching every word of its search terms (`HasSearchTerm`, `SetSearchTerms`) and of the IDs it's given (`Populate`), and shows each in a row from its pool: rows are made from its Item Prefabs in turn (two give alternating rows), reused, and hidden when unused. Its selection is kept across refreshes (else the first row's), and On Item Selected tells its panel. Shown If Items and Shown If No Items show an empty state; a loading indicator and a refresh button show while it fetches. `DataDisplayList_Categorized` puts a header (its Category Header Prefab) before each category's rows. A record derives `Identifiable` (`IdentifiableElement`, with a category):

```csharp
public class ItemData : Identifiable { public string name; public int price; }

public class ItemDisplay : DataDisplay<ItemData>
{
    [SerializeField] private TMPro.TextMeshProUGUI label;
    protected override void Refresh() => label.text = $"{Data.name}  {Data.price}";
    public override void InitializeFromID(string id) { /* look the record up */ }
}

public class ItemDisplayList : DataDisplayList<ItemData, ItemDisplay>
{
    protected override async Awaitable<Dictionary<string, ItemData>> GetData() => await MyShop.LoadItems();
    protected override bool HasSearchTerm(ItemData item, string term) => item.name.Contains(term);
}
```

## Tabs
A `TabGroup` holds its `Tab`s, one selected at a time: clicking a tab (its button calls `OnClicked`) shows its Selected State and its Tab Contents and hides the others'. With Allow Deselection, clicking the selected tab deselects it. A tab can track a window (Root UI To Track): selecting it opens the window, and the window's closing deselects it (a toolbar kept in step with its windows). Tabs find their group by themselves.

## Context menus
`UIRightClickMenu.Open(items)` opens the UI Manager's context menu at the pointer, flipped to stay on the screen, with an entry for each `MenuItemData` (its text, icon and callback; Featured for the main choice; ShowIf to leave it out). `MenuItemData.Spacer` splits the items into groups, each entry drawn for its place in its group (rounded at a group's ends). It closes when an entry's clicked, when the pointer leaves it, or if the pointer never comes onto it (its Never Entered Close Seconds).

## Notifications
`UIManager.instance.ShowNotification(title, message)` shows a toast (`Notifications.ShowNotification` takes a duration, a place on the screen and a style too). Each style (`Notifications.Type`: Passive, a toast; Center, a banner across the middle; and Success, Warning, Info, Item and Locked, toasts with their own icon and colour role) has its prefab, and each place (`Notifications.Location`) its parent, on the UI Manager's Notifications. At most Max Notif Count of a style show at once (the oldest closes for a new one), each for its duration (or Default Duration), on the UI's clock, so they run while the game's paused. A message of several lines shows its first until Read More's clicked. `ClearAllPassiveNotifications` closes the toasts. Add values to both enums for a game's own styles and places (on the end: a style's saved by its number); Create UI Assets makes a new style's prefab in the output folder, a toast to restyle.

## Rule-gated controls
To hide a control, or grey it out, unless the player's allowed to use it, add **Permission Visibility** (shows its Target, its own object unless set) or **Permission Interactability** (its Selectable) and pick its Feature and Permission: rules, `UIRule` assets (Create > Meridian Motion > UI > Rule), each permitted or not by default. The game sets them (`RulesService.Set(rule, permitted)`), and every gated control is evaluated again at once, with no window opened again; code drawing its own controls listens to `RulesService.OnSelfPermissionsUpdated`. A gated control registers as it wakes, so put it on an object that starts active (pointing its Target at what starts hidden).

## Labels in the world
`FollowWorldTransformUIPrefab` is a window anchored to something in the world (a name tag): each frame, after the camera's moved, it's put where its target (plus World Position Offset) shows on its canvas (plus UI Position Offset), hidden while the target's behind the camera, and closed when the target's destroyed (Destroy On Follow Target Null). Its subclass `FollowWorldTransformWithSafeAreaUIPrefab` stays inside the screen's safe area (Safe Area Padding in from it). A label of your own derives one and calls `Initialize(target, camera)` from its static Open; on the In World canvas, behind the windows.

## Time
Every UI timer (notifications, a close animation's limit, a menu never pointed at) goes by `UIClock.Now`: unscaled time, so the UI runs while the game is paused. Tests set `UIClock.TimeSource` to drive it themselves (see [Automated Tests](testing.md#ui-the-ui-category)).

## How it meets the game
The UI raises; the scene connects. Set Up Scene connects these, as persistent listeners (the UI's editor tools do it, through `CharacterSceneSetup.AfterSettingUp`, so a package cut without the UI sets scenes up without it):

| The UI Manager's | Connected to | So that |
| --- | --- | --- |
| On Cursor Needed Changed | the camera rig's Set Cursor Requested | a window that needs the pointer frees the cursor, and it locks again when the last one closes |
| On Game Input Blocked Changed | the player's input reader's Set Suppressed | a window that stops the game (a dialog, the pause menu) stops the player; a key held through it isn't taken as a press when it closes |

Back is the UI's: Set Up Scene sets the camera's Unlock Key to None, and the pause menu frees the cursor. In a scene without the UI, Escape still releases the cursor as before.

For what reacts to the UI as a whole without knowing its windows (its sounds, say: the showcase's are in [Audio](showcase/audio.md)), the UI raises four static events, with nothing of the game in them:

| Event | Raised |
| --- | --- |
| `RootUIPrefab.AnyOpened` | with any window as it opens, or is shown again after Hide All UI (beside its own On Opened) |
| `RootUIPrefab.AnyClosed` | with any window as its closing ends (beside its own On Closed) |
| `UIManager.BackPressed` | as the Back key is given to a window or the fallback (not while a text field has the keyboard) |
| `Notifications.AnyShown` | with each notification shown |

They're static, so a listener stops listening as it goes (in its OnDisable): a restarted scene doesn't hear the old one's.
