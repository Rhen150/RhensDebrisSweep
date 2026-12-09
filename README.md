# Rhenium Aerospace Debris Cleanup

Rhenium Aerospace is the label Rhen (GitHub [Rhen150](https://github.com/Rhen150)) publishes his Kitten Space Agency mods under. Its id in KSA and StarMap is `DebrisSweep`.

A Kitten Space Agency mod (KSA 2026.11.16, loaded by StarMap) that removes craft which are only in the way,
chosen by what they lack and by where they are. Drawn in SpatialHud's hand.

Rhen, 2026-12-05: "can you make a mod that i can use to remove debris? a few ways im thinking of is by type and
by area. first the types would just be whether it's anything, only parts that don't have a command module, or
parts that have no engine and/or no command module, and/or no docking part. then by area, one should be for per
body, another should be lasso select and the last should be by selected launch platform." Then: "build this tool
in the spatial UI aesthetic until it is fully functional".

![the panel in the game](docs/debris_sweep_in_game_2026-12-05.png)

## Using it

The panel starts closed. Open it from SpatialHud's panel bar, the row of icons at the top right of the view: the
debris icon, the last before the bar's own mark. Without SpatialHud a round red button stands where the panel will be, at the right of
the view a third of the way down, and a click on it opens the panel. There are no keys.

The panel has the top bar every panel of these mods has (2026-12-06; `src/Chrome.cs`, a copy of SpatialHud's):
the navball bar's outline, black as dark as the opacity control sets it, with or without its white line as
SpatialHud's BARS setting says (`MenuLink.Sync`; without SpatialHud the line stays).
Pull the bar to move the panel. The triangle after DEBRIS collapses the panel to one row (the count, where it
looked, and REMOVE) and expands it again. At the right: opacity and scale (press and pull), minimize (the panel
becomes its icon; a click on the icon opens it again) and close (the panel menu brings it back).

The picture above is from before the bar: it shows the row names LACKS, WHERE and FOUND, which the owner had
removed on 2026-12-06 ("we can also remove 'lacks', 'where' and 'found' from debris"). The rows are in the same
order, and the names are kept below as headings only.

**KEEP**, the first rows (LACKS until 2026-12-09, when the owner found the switches unclear and asked for the row to "just say KEEP"), says what a craft must be missing to count, read as what is kept: a lit COMMAND keeps every craft with a command module. Three switches: COMMAND (no command module), ENGINE,
DOCKING (no docking port).

| switched on | what it takes |
|---|---|
| nothing | anything at all |
| COMMAND | craft with no command module |
| two or three | KEEP ANY OF: removes craft missing all of them. KEEP ALL OF: removes craft missing any one. The switch at the right of the row |

**WHERE**, the next rows, says where it must be.

- BODY: everything round the chosen bodies. ALL BODIES, or any of the system's bodies in a grid that scrolls
  (0.2.0; before, arrows stepped through the bodies that had craft). Each session starts with the flown craft's body.
- LAUNCH SITE: everything within a radius of a launch site, 100 m to 100 km. The arrows pick the body and the
  radius; below them every launch site of the body, from any mod, in a list that scrolls, nearest to the craft you
  fly first, with how many craft are within the radius at the right (0.2.0; before, only sites with a craft within
  100 km, or the twelve nearest).
- Lists that scroll have a scroll bar at the right: the wheel, the arrows or the bar move them.
- LASSO: click DRAW A LOOP, then press and pull a loop round the craft on screen, in flight or in the map. The
  craft inside it are kept as the choice until CLEAR or the next loop, and LACKS and CREWED TOO then pick among
  them. Small grey rings show what could be looped.

**FOUND**, the last rows, lists what would go, eight names and a count of the rest. Each of them also has a red diamond on it in
the world, so the list can be checked against the sky. A name under the pointer gets a ring round its craft.

**REMOVE n** asks once more, "REMOVE n CRAFT FOR GOOD?", and YES does it. The question goes away by itself after
six seconds, and when the list changes under it. **Removal cannot be undone.**

Three kinds of craft are never taken:

- the craft you are flying;
- a kitten on a spacewalk (the game makes it a vehicle);
- a craft with a kitten aboard, unless CREWED TOO is switched on. Those show an amber ring and a count, "2 with a
  crew kept". With CREWED TOO on, the crew's mission is ended as the game does when a craft is recovered; nobody dies.

The filters are not saved between sessions: the tool starts each time from KEEP COMMAND, BODY. The panel's place and
whether it is open are saved in `Documents\My Games\Kitten Space Agency\DebrisSweep\settings.txt`.


## AUTO

Owner, 2026-12-09: "can we make an auto mode for debris cleanup? basically a checkbox with a slider for how frequently
to clean objects and on what bodies. i think it should be its own tab." The expanded panel has two tabs under its
bar, MANUAL (everything above) and AUTO. The panel keeps one size whichever tab is shown.

- **AUTO**, the checkbox: on, it sweeps by itself, panel open or not. At the right: NEXT and the time to the next
  sweep, OFF, or NO BODY when no body is chosen.
- **EVERY**: a slider over 10 s, 30 s, 1, 2, 5, 10, 15, 30 and 60 min, in real time (under time warp a game-time
  interval would sweep many times a second).
- **ALL BODIES**, a checkbox: every body, whatever is chosen below.
- **Bodies**: every body in the system (54 in KSA 2026.11.16), in the system's own order, four to a row. Eight rows
  show; the mouse wheel over the grid or the arrows at the right of ALL BODIES scroll the rest. Click one to choose it
  (owner, 2026-12-09: "can you add all of the other bodies to the list? also an 'all bodies' option?").
- **COMMAND, ENGINE, DOCKING**: KEEP, as on MANUAL (ANY OF / ALL OF with two or more). It starts at
  COMMAND alone. With none switched on it takes nothing.
- **LAST**: how many craft the last sweep took, and how long ago.

It never takes the craft being flown, a kitten on a spacewalk, or a craft with a kitten aboard: there is no CREWED TOO
on this tab. Unlike MANUAL's filters, the AUTO settings are saved in settings.txt (`auto`, `auto_every_s`,
`auto_bodies`, `auto_all`, `auto_no_*`, `auto_any`). Collapsed on the AUTO tab, the panel is the checkbox and NEXT.

## The look, checked against SpatialHud's code (2026-12-06)

- `src/Pen.cs` is SpatialHud's file: `diff` shows the namespace and one comment, nothing else. Every line, arc
  and letter is therefore drawn by the same code: hairlines over a dark under-stroke, text with a dark edge.
- The colors are SpatialHud's values, byte for byte: ink `e6ebf2`, dim `8e9bb0`, warning red `ff5d4d`, amber
  `ffc857`, sky `5aa9ff` (`Panel.cs` line 25 against `SpatialHud/src/Hud.cs` line 43 and `Alerts.cs` line 33).
- It is drawn on the view's background list like the HUD, sized by the view's height like the HUD, and takes
  clicks through an invisible button like the HUD's own buttons. It reads no key anywhere.
- A switch is a word with a hairline under it when on, names of craft show where the pointer is, and the panel
  has the same black backing as SpatialHud's flight panel (seen side by side in the picture at 5120 x 1392).

Whether it pleases, and whether it sits in the right place, is the owner's call.

## Build and install

    cd DebrisSweep
    ./tools/deploy.sh --enable      # the game must be closed

## Files

| | |
|---|---|
| `src/Sweep.cs` | the rule: what each craft has, which filters it passes, the bodies and launch sites on offer, removal |
| `src/Panel.cs` | everything seen and clicked: the bar, the panel, its minimized icon, the marks on the world, the loop |
| `src/DebrisSweepMod.cs` | the mod's entry, its settings, its entry in SpatialHud's panel menu (`MenuLink`), and the `debris` command for KsaBridge (`panel`: open, minimized or closed; `expanded`) |
| `src/Pen.cs` | SpatialHud's drawing layer, copied unchanged |
| `src/Chrome.cs`, `src/Icons.cs` | SpatialHud's top bar and icon set, copied with the namespace changed; change them there and copy again |
| `tools/deploy.sh` | build and install (`--enable` also switches it on in the game's manifest) |
| `tools/bridge_try.py` | send bridge commands to a running game and print the state |
| `tools/real_mouse.ps1` | move and press the real Windows pointer over the game, for testing real clicks |
| `tools/real_flow.py` | a whole player's session by the real pointer, twelve steps, each one printed |

## How the game is read (KSA 2026.11.16)

- Every craft: `Universe.CurrentSystem.All`, the entries that are `Vehicle`.
- Command module: `vehicle.Parts.Controls.NumModules > 0`, what the game's own `HasControlModule` asks, without
  its debug override. Engine: an `EngineController` module (RCS thrusters do not count). Docking port: a
  `DockingPort` module. Crew: a seat with a kitten assigned.
- Removal: the crew's mission is ended (`vehicle.EndAllCrewMissions()`), then the craft is put in
  `InputEvents.VehicleDestroyBuffer`, the queue behind the game's own Abandon button. Not `Universe.DestroyVehicle`
  straight from a draw call: that fails when the craft is in contact with another.
- Launch sites: the body's `LandmarkReference` locations, which is what the game's launch menu lists. Names
  starting `LC_` are left out: LaunchCatapult registers every ground piece of its airfields as a landmark.
- On screen: `camera.EgoToScreen(camera.GetPositionEgo(vehicle))`, right in flight and in the map (checked
  against the map's own icons).

## Tested (2026-12-05 and 2026-12-06, nine launches, through KsaBridge)

By the `debris` command and by a scripted pointer that goes through the panel's own click and loop code:

- LACKS: nothing, COMMAND, ALL OF and ANY OF, DOCKING, on a rocket staged apart into 29 pieces.
- BODY; LAUNCH SITE with the radius and site arrows (distances from 12 m to 10,791 km read right); LASSO with a
  pulled loop: 31 craft inside taken, the wing outside left out, the flown craft inside left out.
- REMOVE, NO, REMOVE, YES: 35 craft down to 6 (and 35 down to 9 in the first launch); the game's log clean after.
- CREWED TOO: two crewed craft kept without it, offered with it (not removed in the test).
- Move grip, close, the saved settings file.

With the real pointer (2026-12-06; `tools/real_mouse.ps1` moves the Windows pointer and presses its button over
the game's window, then puts the pointer and the front window back):

- A click on the round button opened the panel; clicks on COMMAND, LASSO and DRAW A LOOP did what they say.
- A loop dragged round two craft took those two and not the flown craft 117 pixels from its centre.
- REMOVE then NO removed nothing. REMOVE then YES removed the two: 7 craft down to 5.
- A drag of the move grip moved the panel by exactly the drag (-80, +60). A click on the cross closed it.
- The same clicks at the owner's full 5120 x 1392: the button, COMMAND and LAUNCH SITE all answered, and the
  panel stood clear of SpatialHud's panels (picture read, `exports/screenshots/ksa_20261206_095414_5120x1392.png`).

Two set-ups the `debris` command has for tests only (`test_orbit`, `test_eva`, in `src/DebrisSweepMod.cs`):

- A second body: a craft put in orbit round Luna. BODY then offered Earth and Luna, the arrows stepped between
  them both ways, and Luna listed that one craft.
- A spacewalk: a kitten sent out of Gemini7. With control back on another craft the kitten read "spacewalk" and
  was not offered, with CREWED TOO on as well. While the kitten itself is flown it is kept as the flown craft.

Last launch (2026-12-06), after one change to the loop:

- **The loop now holds every craft inside it**, bar the flown craft and spacewalkers. Before, it held only what
  the switches allowed at the moment it was drawn, so a switch thrown afterwards could narrow the choice and
  never widen it. Checked: a loop drawn with COMMAND on and CREWED TOO off held a crewed craft and a wing and
  offered neither; COMMAND off offered the wing; CREWED TOO on offered both.
- **A crewed craft removed with CREWED TOO on.** REMOVE, YES took both. The roster then had the craft's kitten
  alive, not retired and on no craft, and the next craft spawned was crewed by that same kitten.
- **Removal in the map view.** A loop round the Cape took the two test craft there; REMOVE, YES removed them and
  left the flown craft at the same spot on the map.
- The owner's saved world is not changed by any of this: each test launch started with Gemini7 and Rocket and
  their four kittens aboard, the spacewalker of the launch before included.

For those checks the `debris` command also answers `crews: true` (who is aboard what) and `roster: [names]`.

A whole session by the real pointer (`python tools/real_flow.py`, 2026-12-06, all twelve steps passed): open;
COMMAND off; BODY arrow to Luna and REMOVE, YES there; CREWED TOO on, with a spacewalker not offered; LASSO in
flight round a crewed craft and a wing, REMOVE, YES, the kitten alive and free afterwards; the map view, a loop
round the Cape, REMOVE, YES; close. The game's log had no error after it.

That session found the one serious fault, now mended. **A craft touching another craft could not be removed**:
the panel said "removed 0 craft", the game logged "the shapes registry cannot be mutated while the vehicle
update is stepping" and one physics step failed. The removal was called while the game draws, and craft in
contact are stepped on another thread at that moment. Removal now goes through the game's own queue for
destroyed craft, emptied at its safe point, with the crew's mission ended first (`Sweep.Remove`). Checked after
the change: the same session, and five pods dropped on one spot removed together, no error.

A lesson for the test script, not the mod: in the map view the game has a second, small window, and Windows
sometimes calls that one the process's main window. `real_mouse.ps1` now takes the largest window.

Not machine-tested: nothing that the panel offers. Not judged: how it looks and sits to the owner's eye.
