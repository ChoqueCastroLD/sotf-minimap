# Modern UI

A modern look for Sons of the Forest, formerly **Modern Minimap**. A clean title screen and menus, a pause menu bar over a full-screen 3D map of the island, and a GTA 6 inspired minimap that only comes up when it helps. The game's own buttons, lists and settings still do the work underneath, so everything keeps working with the keyboard, the mouse and a gamepad.

![The title screen: the logo top left, a thin menu bottom left, the build and mod count bottom right](screenshots/5-title.png)

Single player and multiplayer. Every player needs the mod for the shared map; the menus are your own. Requires [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.

## Menus

The title screen and every page under it are redrawn in one style: black with a slow red glow, thin type, rows that light up under the mouse or the gamepad, and the description of the row in hand on the right.

- **Title screen:** the logo smaller in the top-left corner, the menu as a thin list in the bottom-left, the build number and how many mods are loaded in the bottom-right corner. **Continue** shows the day, mode and age of your last save. The camera leans a little toward the mouse.
- **Settings:** full screen instead of the torn window. Tabs at the top; two choices become a switch, three become a button group, longer lists a stepper with the values listed on the right. Changed key bindings get a red edge and a **Reset** link.
- **Saves** (single player and multiplayer): each save with its picture, day, mode, when it was saved, story progress, kills and companions; the chosen one large on the right with time on the island, map explored, strength and how Kelvin and Virginia feel about you.
- **Mods:** every mod with its version, author and description; its settings right in the card.
- **Custom game**, **Host** (world name, players, friends only) and **Servers** (filters on the left, the server list on the right, Join on the row in hand).
- **Loading screen:** the logo small in the top-left corner, the save's day and mode, the game's tip, and a thin red progress line with the percentage.
- **Pop-ups:** join by address, quit, a full lobby, errors: a plain dark card with a white button for the answer.

![Settings: tabs, switches, button groups and the value list](screenshots/6-settings.png)

![Load game: the save list and the chosen save in detail](screenshots/7-saves.png)

![Mods: every mod in a card, the chosen one on the right](screenshots/8-mods.png)

The pause menu's own settings page stays the game's. Turn **Modern menus** off in the settings to get the game's menus back (after a restart).

## Pause menu

The pause menu is a bar across the top of the full map: the day and the time on the left, the pages as tabs in the middle (**Map**, **Options**, **Players**, **Save**, **Mods**), **Quit** on the right and **Resume** at the bottom. **Q** / **E** or the shoulder buttons go through the tabs. Turn **Pause bar** off to get the game's buttons at the bottom.

![The pause menu: the bar across the top and the whole island on the map](screenshots/9-pause-bar.png)

## The minimap

The minimap is a small live 3D model of the ground around you, seen from above and behind:

- the terrain with its slopes, beaches, rock and snow. The snow follows the game's: when it snows or winter comes, the map turns white down to the shore, the woods and conifers carry snow, broadleaf trees go bare and lakes freeze over;
- the sea, lakes and rivers;
- every standing tree, in its own shape and colour. Trees you cut down disappear from the map, and the trees right around you turn see-through so you always see yourself;
- what you and your friends built, from log walls and floors to placed furniture (only on ground you have explored);
- the game's own GPS icons: caves, bunkers, vehicles, Kelvin and Virginia, and the places your GPS knows about;
- your waypoint, a small diamond with its distance;
- other players' arrows and waypoints, and the team's markers. Far away ones ride the edge of the map;
- areas from other mods, such as your colonies with Captives 2.0: a coloured border, an icon and a name.

A small **N** rides the frame line and goes round it as you turn. It zooms out as you go faster, so you can see further ahead when gliding or driving. The light follows the time of day: warm at dawn and dusk, cool and dim at night.

### When it shows

By default the map stays out of the way and shows up only when it is useful:

- when you travel: 20 m within 5 seconds keeps it up for 15 seconds;
- while you glide or drive;
- while you have a waypoint;
- for a moment when you find new ground;
- when you tap **N**. Double-tap **N** to keep it on, and double-tap again to let it hide.

It hides in the inventory, in caves and whenever the game hides its HUD. While it is up, the game's pickup messages move above it.

## The full map

Open the pause menu and the map fills the whole screen under the pause bar, north up, tilted a little so the hills show. Hold the right button and drag to turn and tilt it; click the **N** to go back to north up.

![The full map with the whole island explored, the list on the left and the buttons on the right](screenshots/2-full-map.png)

| Input | What it does |
|---|---|
| Drag (left or middle button) | Move the map; let go while moving and it glides |
| Wheel | Zoom in and out around the cursor (over the list, it scrolls the list) |
| WASD or arrow keys | Move the map (hold Shift to go faster) |
| Q / E or - / + | Zoom out and in |
| Space or C | Back to where you are |
| Click | Place your waypoint |
| Right drag | Orbit: turn and tilt the map |
| Right click | Remove your waypoint |
| Shift + click | Add a marker for the team |

A scale bar in the corner shows the distance at the current zoom.

### The list

Down the left side, everything on the map is listed by group: **Players** (when you play online), **Companions**, **Areas** (from other mods), **Places**, **Caves**, **Bunkers**, **Vehicles**, **Other**, and **Waypoints** last. Caves go by the game's own letters (Cave A to G, Snow cave A to C), with west/east or north/south when one cave has two entrances. Each line shows how far away it is. Click a name to look at it on the map.

Each line and each group has three buttons:

- **eye**: hide it, on the full map and on the minimap;
- **highlight**: make it bigger, with a pulsing ring, and fade everything else. Highlighted icons stay on the edge of the minimap however far away they are;
- **target**: set your waypoint on it. For a moving target such as Kelvin or a friend, the waypoint follows it. On a group, it targets the nearest one.

Click a group's name to fold it. The list scrolls with the wheel. What you hide, fold and highlight is remembered.

![A colony of Captives 2.0 on the full map, with its border, icon and name](screenshots/12-areas.jpg)

### Markers

Markers are named places on the map that the whole team shares. Add one with Shift + click, with the **+** next to **Waypoints**, or keep your current waypoint with the **+** on its line. A small card opens beside it:

- type a name (Enter when done);
- pick one of 9 colours;
- pick an icon from the GPS's own set;
- **Set as waypoint**, **Delete** or **Done**.

The pencil on a marker's line opens the card again. Markers are saved with the world. In multiplayer the host keeps the list, and everyone sees every change at once.

![The marker card: name, colour and icon](screenshots/3-markers.png)

### Buttons

On the right side of the map:

- **+** / **−**: zoom in and out;
- **◎**: back to where you are;
- **icons**: show or hide icons on the minimap;
- **house**: show or hide structures on the minimap;
- **window**: the minimap mode, **AUTO** (when useful), **ON** (always) or **OFF**.

### Gamepad

Press **A** on the **Map** tab of the pause bar and the map takes the controls:

| Button | What it does |
|---|---|
| Left stick / D-pad | Move the map |
| Right stick | Orbit: turn and tilt the map |
| Right stick press | North up again |
| LT / RT | Zoom out / in |
| A | Place your waypoint at the centre |
| X | Add a marker at the centre |
| Y | Back to where you are |
| LB / RB | Move between the map, the list and the buttons |
| B | Back to the map, then to the menu |

In the list and on the buttons, move with the stick and press **A**. Hints at the bottom of the screen show what each button does.

## Vitals

The game's round vitals gauge, and the GPS tracker's round map inside it, are replaced with a quieter set in the bottom-right corner:

- three slim bars: **armour** (one plate per piece worn, in that armour's own colour, fading as it wears), **health** (the healing still to come shows paler above it, and it flashes when you are hurt), and **stamina** (the part that vitality keeps out of reach is shaded from the top, and the part the cold takes away shows pale blue);
- a column of round badges with the game's own icons: **strength** (the game's arm icon, with your level beside it and a ring that fills toward the next level), then **water**, **food** and **rest**, each filling its ring. When you are well fed or watered beyond full the ring turns gold, and well rested turns it purple, like the game's own buffs.

When something runs low, its bar or badge pulses red. The health bar turns frosty when you are cold and greenish when you are sick. The bars hide with the rest of the game's HUD. Turn **Vitals bars** off in the settings to get the game's gauge back.

## Fog of war

Ground you have not been near is dark: only a faint trace of its relief shows through. Walking uncovers about 80 m around you, and a high place such as a cliff, a tree or a glider shows much further. Buildings on ground you have not explored stay hidden too, on the minimap and on the full map, until you get there. What you uncover is saved with the world.

![The full map early on: only the ground around the player is explored](screenshots/4-fog.png)

## Multiplayer

What one player uncovers, everybody sees. A player who joins later gets the whole explored map and every marker from the host. Each player has their own waypoint, in their own colour, and everyone sees the others' waypoints and arrows. Fog is sent in small compressed blocks, only when something changes.

## Settings

In the mod settings menu (**Modern UI**):

- **Minimap:** *When useful* (default), *Always*, or *Off* (no minimap and no full map).
- **Size:** how big the minimap is.
- **Fog of war:** turn it off to see the whole island from the start.
- **Show minimap:** the key, **N** by default.
- **Map icons** and **Structures:** what the minimap shows (also on the full map's buttons).
- **Vitals bars:** the new vitals in the bottom-right corner (off: the game's round gauge).
- **Modern menus:** the title screen, its pages, the loading screen and the pop-ups in the new style (takes effect after a restart).
- **Pause bar:** the pause menu as a bar across the top of the map.
- **Hide blueprint gather list:** on by default, hides the "Gather Sticks 1/24" list the game shows at the left of the screen while you place a blueprint. Turn it off to get the list back.

## Console commands

For testing, in the game's debug console: `minimap_reveal` uncovers the whole island, `minimap_fog_reset` covers it again, `minimap_waypoint x z` places a waypoint, and `minimap_stats` prints timings.

## For modders

Your mod can put its own round areas on both maps. Modern UI doesn't have to be installed: look the class up by name.

```csharp
var api = HarmonyLib.AccessTools.TypeByName("Minimap.Api"); // null without Modern UI
// key, name, x, z, radius in metres, colour. Call it again with the same key to change it.
api?.GetMethod("Zone")?.Invoke(null, new object[] { "MyMod1", "Old Mill", -792f, 515f, 40f, Color.red });
api?.GetMethod("Unzone")?.Invoke(null, new object[] { "MyMod1" });
```

An area is drawn only on the computer that asks for it, so in multiplayer call it for every player. All areas are cleared when you leave the world.

## Performance

The map is drawn from simple meshes into a small texture, separately from the game's camera. The ground is built in 128 m pieces around you and kept until you move away. The game's trees are read once at load, and after that the map waits for the game to report changes such as cut trees or new buildings. Drawing the minimap takes about half a millisecond per frame. The list on the full map only refreshes twice a second, and only while the map is open.

## Install

Copy the contents of the zip into the game folder, so that `Mods/Minimap.dll` and `Mods/Minimap/manifest.json` end up in the game's `Mods` folder.

## Building

`dotnet build -c Release`. The project expects the game in the default Steam folder; pass `-p:GameDir=...` if yours is elsewhere. The release zip is written to `ReleaseBuild/`.

## License

MIT
