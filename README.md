# Feather Ruse

An online shooter for phones where everyone is a pigeon. Up to 8 players fly around a city rooftop, perch on the
wires, and hide among ordinary pigeons. It is being rebuilt from the first version, a Christmas market game.

**Done:** the pigeon, the rooftop in daytime and Christmas versions, flying, perching and the ordinary flock.
**Next:** shooting, sounds, scores and online tuning.

Unity 6000.7.1f1 (URP), Netcode for GameObjects 3.3.1, Multiplayer Services 2.6.0, Blender 5.3.1.

## Play

Open `Feather Ruse/` in Unity, open `Assets/Game/Scenes/Core.unity`, press Play.

| | Touch | Keyboard | Gamepad |
|---|---|---|---|
| Walk, or steer in the air | Left stick | WASD or arrows (Shift walks slowly) | Left stick |
| Look | Drag the screen | Drag with the mouse | Right stick |
| Flap | Flap | Space | South button |
| Peck | Peck | E | North button |

Tap Flap to take off, hold it to climb, let go to glide. Let go of the stick too, and the bird drops down to land.
Let go near a wire, railing or pole and it perches there. Climbing uses wing energy, which refills on landing.

## Models

The rooftop, pigeon and guns come from the scripts in `Blender/shooter/`, which write to `Blender/shooter/out/`:

    cd Blender/shooter
    blender -b --factory-startup --python pigeon.py -- out
    blender -b --factory-startup --python guns.py -- out
    blender -b --factory-startup --python rooftop.py -- out day
    blender -b --factory-startup --python rooftop.py -- out xmas
    python to_unity.py

`pigeon.py` needs the original pigeon at `Models/pigeon/pigeon_3.glb`, which is not in this repository.

Then use the **Feather Ruse** menu in Unity. **Rebuild Game** makes the prefabs and the core scene. **Rebuild Maps**
makes both rooftops and bakes their light, about a minute each. Both overwrite hand edits to those files.

The old market's models (`Blender/build_models.py`) and scene are still here but are no longer in the menu.

## Credits

- "Pigeon 3" by tomkranis, CC-BY-4.0. Changed: rigged, tail raised, open wings and harness added.
- "School_[rooftop]" by yuuuusukeeee, CC-BY-4.0. Its layout was rebuilt from scratch for the arena.

## Add a map

1. Make a scene with a `MapRoot`. Fill in its air box, landing spots, perches and title focus.
2. Put colliders on the scenery, on the Default layer, or Fence for railings that shots should pass through.
3. The map needs no network objects. It owns its own light, fog, sky and post-processing.
4. Add it to the build scene list and to `Assets/Game/Data/Maps.asset`. The title screen lists every map there.
