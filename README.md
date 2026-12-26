# Feather Ruse

An online shooter for phones where everyone is a pigeon. Up to 8 players fly around a city rooftop, perch on the
wires, shoot each other, and hide among ordinary pigeons. Matches last two minutes, and the most knockouts wins.

![Home screen](Blender/shooter/previews/in-game/10_home.jpg)

| | |
|---|---|
| ![Flying over the Christmas rooftop](Blender/shooter/previews/in-game/2_christmas_flying.jpg) | ![Flying over the rooftop by day](Blender/shooter/previews/in-game/3_day_flying.jpg) |
| ![Rocket launcher out](Blender/shooter/previews/in-game/8_rocket_launcher_out.jpg) | ![Kill replay through the attacker's scope](Blender/shooter/previews/in-game/12_kill_replay.jpg) |

- Online matches for up to 8 players: quick match, or a private match with a code
- Offline practice against Easy, Normal or Hard rivals
- A replay of each knockout through the attacker's eyes
- Two versions of the rooftop, Christmas and daytime

Unity 6000.7.1f1 (URP), Netcode for GameObjects 3.3.1, Multiplayer Services 2.6.0, Blender 5.3.1.

## Download

Get the Android app from [Releases](https://github.com/MuneebBeeNam/PVP-Pigeon-Game-Feather_Ruse-Unity/releases). It
needs Android 8 or newer on a 64-bit phone, and Android will ask you to allow installing it from your browser.

## Play

Open `Feather Ruse/` in Unity (the first import takes a while), open `Assets/Game/Scenes/Core.unity`, press Play.

| | Touch | Keyboard | Gamepad |
|---|---|---|---|
| Walk, or steer in the air | Left stick | WASD or arrows (Shift walks slowly) | Left stick |
| Aim | Drag the screen, Fire or Flap | Mouse | Right stick |
| Flap | Flap | Space | South button |
| Fire | Fire | Left button or F | Right trigger |
| Zoom | Zoom (tap on and off) | Right button (hold) | Left trigger |
| Reload | Reload | R | West button |
| Hide, pistol, rocket, sniper | Buttons at the bottom | Q, 1, 2, 3 | Down, left, up, right |
| Peck, while hidden | Peck | E | North button |
| Menu | Pause | Escape | |
| Skip a replay | Skip | Space | |

Tap Flap to take off, hold it to climb, let go to glide. Let go of the stick too, and the bird drops down to land.
Let go near a wire, railing or pole and it perches there. Climbing uses wing energy, which refills on landing.

**On a phone:** switch the build target to Android and build. It needs Android 8 or newer on a 64-bit phone.

**Online play** uses the Unity Cloud project named in the project settings. To run your own copy, link the project to
your own Unity Cloud project first. How it works is in [NETWORKING.md](NETWORKING.md).

## Rules

- **Hiding:** the gun and its harness only show while a gun is out. Put it away and you look like every other pigeon.
  Nothing on the network says which birds are players, and rivals only notice a bird that is holding a gun or has just
  shot them. Firing while hidden draws the gun first.
- **Guns:** everyone has a pistol. Rocket launchers (3 rockets) and snipers (5 rounds) lie in open places and come back
  20 seconds after someone takes one. All the numbers are in `Weapons.cs`.
- **Health:** 100, healing after five quiet seconds. Knocked out players come back as a different pigeon.
- **Ordinary pigeons:** knocking one out costs a point.
- **Practice:** Easy, Normal or Hard rivals. They differ in sight, reactions, aim and cunning, never in damage or
  health; the numbers are at the top of `RivalBrain.cs`. Online, empty seats get Normal rivals until people join.

## Models

The rooftop, pigeon and guns come from the scripts in `Blender/shooter/`, which write to `Blender/shooter/out/`:

    cd Blender/shooter
    blender -b --factory-startup --python pigeon.py -- out
    blender -b --factory-startup --python guns.py -- out
    blender -b --factory-startup --python fx.py -- out
    blender -b --factory-startup --python icons.py -- out
    blender -b --factory-startup --python rooftop.py -- out day
    blender -b --factory-startup --python rooftop.py -- out xmas
    python to_unity.py

`pigeon.py` needs the original pigeon at `Models/pigeon/pigeon_3.glb`, which is not in this repository.

Then use the **Feather Ruse** menu in Unity. **Rebuild Game** makes the prefabs and the core scene. **Rebuild Maps**
makes both rooftops and bakes their light, about a minute each. Both overwrite hand edits to those files. **Update
Pickups** moves the guns that lie on the roofs without baking again.

## Sounds

`Assets/Audio/` holds recordings named after the entries of `Sfx` in `GameAudio.cs`, with a number for each variant:
`PistolShot_1`, `PistolShot_2` and so on. Add or replace files, then choose **Rebuild Game**. `SOURCES.md` next to them
lists where each one came from. All of them are CC0.

The old market's models (`Blender/build_models.py`) and scene are still here but are no longer in the menu.

## Agreement and privacy

- On first launch players read the terms and the privacy policy, give their birth year and agree (`Agreement.cs`).
  Nothing is contacted before that. Raise `Agreement.Version` to ask everybody again after an important change.
- Under-13s get offline practice only, because Unity Authentication is not meant for children. The year is not stored.
- Settings > "Delete my data" deletes the anonymous player ID and everything on the device.
- The documents are in `Feather Ruse/Assets/Legal/`. Copies to publish, with blanks to fill in, are in `Publishing/`.
  Change both together. If you add adverts, analytics, chat or purchases, update the policy first.

## Speed

Measured on a Redmi Note 11 (Adreno 610): 58-60 fps in practice, with one dip to 53. It was 28-38.

- `Rooftop.shader` draws the map from baked light only. New map materials should use it.
- `Mobile_Renderer_OnTile` does the colour effects inside the graphics chip's tile memory. It has no bloom.
- `Sharpness.cs` lowers the screen resolution a step when a phone can't hold 60, and remembers it.

## Credits

- "Pigeon 3" by tomkranis, [CC-BY-4.0](https://creativecommons.org/licenses/by/4.0/).
  Changed: rigged, tail raised, open wings and harness added.
- ["School_[rooftop]"](https://sketchfab.com/3d-models/school-rooftop-068f29ea14134bc691cf97c2d51d2e9d) by yuuuusukeeee,
  [CC-BY-4.0](https://creativecommons.org/licenses/by/4.0/). Its layout was rebuilt from scratch for the arena.
- Sounds and music: CC0, listed one by one in [SOURCES.md](Feather%20Ruse/Assets/Audio/SOURCES.md).

Apart from those works and Unity's own packages, no licence to reuse this project is given yet.

## Add a map

1. Make a scene with a `MapRoot`. Fill in its air box, landing spots, perches and title focus.
2. Put colliders on the scenery, on the Default layer, or Fence for railings that shots should pass through.
3. The map needs no network objects. It owns its own light, fog, sky and post-processing.
4. Add it to the build scene list and to `Assets/Game/Data/Maps.asset`. The title screen lists every map there.
