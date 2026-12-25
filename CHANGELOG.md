# Changelog

## 2.2.2
- Fixed: on the Modstoke loader the title screen showed no buttons. Modern UI doesn't support Modstoke: it now stays off there and says so in the log: "This mod requires official RedLoader, you can install it using the SOTF Mods Launcher at https://sotf-mods.com/launcher". Nothing changes on RedLoader.
- If a game update ever breaks one of the menu hooks, you get the game's own menus instead of a title screen without buttons, and the minimap keeps working.

## 2.2.1
- Fixed: a page of the title screen you had already opened (host, load game, custom game, mods, servers) threw an error and wasn't brought up to date when you came back to it from another one.

## 2.2.0
- Other mods can show their own areas on the minimap and the full map: a coloured border with a light tint, an icon in the middle and a name. **Captives 2.0** uses it for your colonies.
- Areas are a new group in the full map's list, so you can hide, highlight or target them like everything else.
- Fixed: the first time you paused in a game, the names of the pause menu's pages lay on top of each other.

## 2.1.0
- New loading screen in the same style: black with a slow red glow, the logo small in the top-left corner, which save is loading (day and mode), the game's tip as a sentence, and a thin red progress line with the percentage along the bottom.
- With the SotF Mods Launcher, its own loading screen covers the game as before.

## 2.0.0: Modern UI
Modern Minimap is now **Modern UI**: the same minimap and pause map, plus new menus.
- New title screen: a thin menu in the bottom-left corner, the logo smaller in the top-left, the build number and mod count in the bottom-right. Continue shows your last save's day, mode and age.
- New full-screen pages in the same style: Settings (switches, button groups, steppers, the list of values, changed key bindings marked with a reset link), Load game for single player and multiplayer (save details: time on the island, map explored, story, kills, strength, companions), Mods (with each mod's settings in its card), Custom game, Host and the server browser.
- The game's pop-ups (join by address, quit, errors) are a plain dark card with a clear answer button.
- The pause menu is a bar across the top of the map: day and time, the pages as tabs (Q / E or the shoulder buttons), Quit, and Resume at the bottom. Map icons no longer show under it.
- Settings show the right values when a tab opens (they could show a stale choice before).
- New settings: Modern menus and Pause bar, both on.

## 1.4.2
- The map follows the game's snow. When it snows or winter comes, the ground turns white down to the beach, forests and conifers show snow, broadleaf trees are bare and lakes are frozen over. When the snow melts, the map goes back to its colours.
- Snow changes show on the map within about 10 seconds instead of 30.

## 1.4.1
- No more short freezes right after loading a game: the map's tree list is now built a few milliseconds per frame instead of in chunks that could stall a frame for up to 0.2 s.

## 1.4.0
- The N is smaller and rides the minimap's frame line, like a car's satnav. It is always a black badge with a white N, day and night.
- The waypoint is now a small diamond with its distance in a tag beside it, instead of the big yellow pin. Teammates' waypoints are diamonds in their own colour.
- Strength uses the game's own arm icon, with your level beside it and a ring that fills toward the next level.
- Vitals now show what the game's gauge showed: the health bar flashes when you are hurt, the cold's bite shows on the stamina bar, armour plates take each armour's own colour, and the badges glow gold (well fed or watered) or purple (well rested).
- New setting "Hide blueprint gather list", on by default: hides the "Gather Sticks 1/24" list the game shows at the left while you place a blueprint.
- Buildings in unexplored ground no longer show on the minimap or the full map. They appear as you explore.

## 1.3.0
- New vitals: the game's round gauge and the GPS tracker's round map give way to slim armour, health and stamina bars and round badges for strength, water, food and rest in the bottom-right corner. Low values pulse, the stamina bar shows how far vitality lets it refill, and armour shows one plate per piece worn. You can turn it off in the settings ("Vitals bars").
- Pause map: hold the right mouse button and drag to orbit the map (turn and tilt). On a gamepad, use the right stick. Click the N, or press the right stick, to go back to north up.
- Map icons are now round GPS-style badges, centred and easier to read on snow and forest.
- Caves have their names: Cave A to G and Snow cave A to C, with west/east when a cave has two entrances.
- The list on the pause map has a backing plate, and icons no longer show under it.
- On the minimap, icons on the edge stay whole and the N stays inside the frame.

## 1.2.4
- Streams with gaps of up to two map points are joined, so rivers run as one line from the mountain to the sea.

## 1.2.3
- Thin streams are one continuous line on the map: one-point gaps between stream water are filled in.
- No more loose blue dots in the snow: lone specks of water that belong to no stream or lake are left out.

## 1.2.2
- Rivers and streams are soft lines on the map at every zoom: the hard zigzag along the mountain streams is gone.

## 1.2.1
- Streams and lake shores on the map are soft lines instead of jagged steps, at every zoom.
- Fog of war paints per corner, so explored edges blend smoothly.
- Marker icons in the list update at once when you change a marker's colour or icon.
- The marker card opens beside the marker, and the map centres on it.
- The scale bar sits on a small plate so it reads over any ground.
- Multiplayer checked: players list with names, marker add/edit/delete sync and late join.

## 1.2.0
- Renamed to Modern Minimap.
- New list on the full map: everything on it grouped by Players, Companions, Places, Caves, Bunkers, Vehicles and Waypoints, with distances. Hide, highlight or target any item or a whole group; folds, scrolls and remembers your choices.
- Markers for the team: Shift + click (or the + in the list) adds a named marker with its own colour and a GPS icon. Saved with the world and shared in multiplayer.
- Target a moving companion or player and your waypoint follows them.
- Highlighted icons grow, pulse and stay on the edge of the minimap.
- New buttons on the full map: minimap icons, structures, and the minimap mode (AUTO / ON / OFF).
- Gamepad: a MAP button in the pause menu; move, zoom, place waypoints and markers, and use the list and buttons with the pad.
- A wider minimap with rounded corners, and a time-of-day light for both maps.
- The minimap comes up when you travel 20 m within 5 seconds and stays for 15 seconds.
- The minimap shows the game's own GPS icons: caves, bunkers, vehicles, companions and known places.
- Trees right around you turn see-through, and the snow line shows on the mountain.
- The scale bar reads over snow.

## 1.1.0
- Round minimap and a full-screen pause map you can drag, zoom with the wheel and with buttons.

## 1.0.0
- First release.
