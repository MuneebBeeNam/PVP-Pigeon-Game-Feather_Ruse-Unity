# Feather Ruse

An online hidden-player game for phones. Up to 8 rival pigeons hide among a flock of AI birds at a Christmas
market, steal presents, and unmask each other with snowball launchers.

Unity 6000.7.1f1 (URP), Netcode for GameObjects 3.3.1, Multiplayer Services 2.6.0, Blender 5.3.1.

## Play

Open `Feather Ruse/` in Unity, open `Assets/Game/Scenes/Core.unity`, press Play.

| | Touch | Keyboard | Gamepad |
|---|---|---|---|
| Move | Left stick | WASD or arrows | Left stick |
| Look | Drag the screen | Drag with the mouse | Right stick |
| Peck (steal, bank) | Peck | E | North button |
| Throw snowball | Throw | F or Enter | West button |
| Dash | Dash | Left Shift | Left stick press |

## Rules

- Peck beside a present to steal it (carry up to 3). Peck beside a sled to bank them: +2 each.
- Unmask a rival with a snowball: +3. They drop what they carry and take a new disguise.
- Hit an innocent bird: -2, and a gold marker exposes you for 5 seconds.
- Throwing shows your launcher for 2.5 seconds.
- The highest score after 4 minutes wins. Computer rivals fill a match up to 4 competitors.

Tuning values are on `Assets/Game/Prefabs/Match.prefab` and at the top of `MatchManager.cs`.

## Models

Every model comes from `Blender/build_models.py`. `Blender/FeatherRuse_Models.blend` holds the same models for viewing.
To rebuild, run this from the repository root:

    blender -b --factory-startup --python Blender/build_models.py -- "Feather Ruse/Assets/Art/Models"

Then run **Feather Ruse > Rebuild Everything** in Unity. That menu item regenerates the materials, prefabs, `Core` and
`XmasMarket` from `ProjectBuilder.cs`, so hand edits to those files are lost.

## Add a map

1. Make a scene with a `MapRoot`, and fill in its play radius, sleds, present spots and title focus.
2. Put colliders on the scenery. The map needs no network objects. It owns its own light, fog and sky colours.
3. Add the scene to the build scene list, and to `Assets/Game/Data/Maps.asset`.
4. Set `GameBoot.ChosenMap` before hosting. There is no map picker in the menu yet.
