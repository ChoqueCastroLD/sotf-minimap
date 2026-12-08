# Minimap

A modern low-poly 3D minimap for Sons of the Forest. It sits in a round window in the bottom-left corner and turns with your view, and it only comes up when it helps. Open the pause menu for a full map of the island, set a waypoint and follow the route. The fog of war lifts as you explore, is saved with your world, and is shared with everyone in multiplayer.

![The round minimap in the bottom-left corner on a sunny day](screenshots/1-minimap.png)

Single player and multiplayer. Every player needs the mod. Requires [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.

## The minimap

The minimap is a small live 3D model of the ground around you, seen from above and behind:

- the terrain with its slopes, beaches, rock and snow;
- the sea, lakes and rivers;
- every standing tree, in its own shape and colour. Trees you cut down disappear from the map;
- what you and your friends built, from log walls and floors to placed furniture;
- your waypoint, with its distance and a route line to it;
- other players' arrows and waypoints, held at the rim when they are far away.

It zooms out as you go faster, so you can see further ahead when gliding or driving. The light follows the time of day: warm at dawn and dusk, cool and dim at night.

### When it shows

By default the map stays out of the way and shows up only when it is useful:

- while you run, glide or drive;
- while you have a waypoint;
- for a moment when you find new ground;
- when you tap **N**. Double-tap **N** to keep it on, and double-tap again to let it hide.

It hides in the inventory, in caves and whenever the game hides its HUD. While it is up, the game's pickup messages move above it.

## The full map

Open the pause menu and the map fills the whole screen above the menu buttons, north up, tilted a little so the hills show.

| Input | What it does |
|---|---|
| Drag (left or middle button) | Move the map; let go while moving and it glides |
| Wheel | Zoom in and out around the cursor |
| **+** / **−** buttons | Zoom in and out |
| **◎** button | Back to where you are |
| Click | Place your waypoint |
| Right click | Remove your waypoint |

A scale bar in the corner shows the distance at the current zoom.

![The full map with the island explored](screenshots/2-full-map.png)

## Fog of war

Ground you have not been near is dark: only a faint trace of its relief shows through. Walking uncovers about 80 m around you, and a high place such as a cliff, a tree or a glider shows much further. What you uncover is saved with the world.

![The full map early on: only the ground around the player is explored](screenshots/3-fog.png)

## Multiplayer

What one player uncovers, everybody sees. A player who joins later gets the whole explored map from the host. Each player has their own waypoint, in their own colour, and everyone sees the others' waypoints and arrows. Fog is sent in small compressed blocks, only when something changes.

## Settings

In the mod settings menu:

- **Minimap:** *When useful* (default), *Always*, or *Off* (no minimap and no full map).
- **Size:** how big the minimap is.
- **Fog of war:** turn it off to see the whole island from the start.
- **Show minimap:** the key, **N** by default.

## Console commands

For testing, in the game's debug console: `minimap_reveal` uncovers the whole island, `minimap_fog_reset` covers it again, `minimap_waypoint x z` places a waypoint, and `minimap_stats` prints timings.

## Performance

The map is drawn from simple meshes into a small texture, separately from the game's camera. The ground is built in 128 m pieces around you and kept until you move away. The game's trees are read once at load, and after that the map waits for the game to report changes such as cut trees or new buildings. Drawing the minimap takes about half a millisecond per frame.

## Install

Copy the contents of the zip into the game folder, so that `Mods/Minimap.dll` and `Mods/Minimap/manifest.json` end up in the game's `Mods` folder.

## Building

`dotnet build -c Release`. The project expects the game in the default Steam folder; pass `-p:GameDir=...` if yours is elsewhere. The release zip is written to `ReleaseBuild/`.

## License

MIT
