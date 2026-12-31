# Sounds

Every sound is a file in `Assets/sounds/`, and `Assets/sound_definitions.txt` lists them: what each is, how loud, which files belong to it (`SoundRegistry`, as `BlockRegistry` for blocks). Steps, breaking, placing and
knocks of every material and fire are recordings, free for any use (`Assets/sounds/CREDITS.txt`); the others are made by `AssetEditor/make_sounds.py`. Put your own in their place as you like. The rest of this page is how one hears them.
Options, SOUND: how loud each kind is, and every sound to click on and listen to.

## How it is heard (`Sounds/Hearing.cs`)

One rule for everything that sounds. A sound has a **level**: how many dB it is a metre away in Earth's air. What arrives:

* **Distance**: 6 dB less for each doubling, and it takes its time: 338 m a second on Earth, 236 on Mars, 438 on Venus. A blast a kilometre off is seen three seconds before it is heard, thunder comes after the lightning, an engine switched off far away is heard a while longer.
* **Air** carries it as well as its density times its speed of sound, at both ends: nothing on the Moon or in space, some 40 dB less on Mars, 8 more on Titan, 37 more on Venus. It swallows high notes on the way, thin air more of them: what is far off is dull.
* **Walls** by what they weigh: the heavier, the weaker and the duller. In the same air it also finds a way round (11 dB less outside, 6 in a room).
* **A ship's hull** carries its own engines, pumps and knocks to all who are aboard, in space too: loud and clear in a cabin with air, a dull shaking through the boots without. Who floats beside the ship hears nothing.
* **A closed room** echoes, a hall longer than a cabin; a cave a little. In the open there is no echo.
* **Under water** all from above is faint and dull.
* **Going by**: a ship is heard as it was when the sound left it, so it is higher as it comes and lower as it goes. One faster than sound is not heard at all until its bang has gone by.
* **The ears** are the player's own (seated: in the seat), wherever the picture is taken from; the free camera's place when there is no player.

A rocket and a footstep are some 130 dB apart, more than loudspeakers do: 10 dB are played as 3 or 4, and nothing ever clips.

## What sounds by itself (`Sounds/SoundSources.cs`)

| What | How loud |
|---|---|
| Rocket engines | half a percent of the jet's power is sound; a far smaller share shakes the hull. A bigger engine is deeper |
| Jets, rotors, propellers, ship's screws, thrusters | by their thrust or shaft power |
| Wheels, rails, skidding tyres | by speed and how many touch the ground |
| The air over a hull, the wind in one's ears | by the pressure of the flow, so it roars at re-entry; a light breeze is next to nothing, a fresh wind is under one's steps, a storm is loud (`WindDb`); walls and caves keep the wind off |
| Rain | by how hard it falls: on the ground, or on the roof over one, dull under a thick one; snow is silent |
| The sea | by the wind and how near it is, loudest on a shore |
| Fires, geysers, fuses | by size |
| Air leaking out | by the pressure left: it hisses and dies away with the air |
| Machines | by the power that goes through them: a kilowatt is some 66 dB, a megawatt 90. At rest they are silent |
| One's steps | by what is underfoot, the pace, how far one fell |

In time warp only one's own ship is heard.

## Which sound goes with what

`Assets/sound_definitions.txt` has three lists; the asset editor's **Sound uses** tab shows them as tables, with a button to hear each:

* `sounds`: the sounds and their files (below).
* `materials`: what each material sounds like, `{"id_name": "stone", "step": "stone_step", "break": ..., "place": ..., "hit": ...}`. A block says what it is made of (`"material"` in its `sounds`), and may have a step, break, place, hit, use, shut or run of its own.
* `events`: everything the game itself makes a sound for, `{"id_name": "dock", "about": "Ships docking", "sound": "dock"}`; `"sound": ""`: none; `"lasts"`: it goes on, so its sound has to `loop`. The code names the event (`Sounds.Play("dock", at)`); test_editor.py checks that the list and the code have the same.

## The file

```json
{"id": 1, "id_name": "stone_step", "about": "A step on stone", "group": "blocks", "level": 59, "vary": 0.12, "files": ["sounds/blocks/stone_step_1.wav", "sounds/blocks/stone_step_2.wav"]}
```

| Key | |
|---|---|
| `id`, `id_name`, `about` | its number, its name in the code and in blocks, what it is (shown in the options) |
| `group` | which volume it goes by: `ships`, `world`, `machines`, `blocks`, `screen` |
| `level` | dB a metre away, where nothing works it out. A machine's: 66 is as loud as its power says, 70 is 4 dB more. How loud the file itself is does not matter: all are made equally strong |
| `vary` | how much its pitch differs from time to time (0.1: a tenth) |
| `loop` | `true`: it goes round and round (an engine, the wind); without it, it is heard once |
| `files` | one or more `.wav` files (16 or 24 bit, or 32 bit float, any rate; stereo is made one channel), from `Assets/`. Of several another one is played each time |

**Your own sounds**: save a `.wav` over one of the files, or add one and name it in the list. Save it (or the list) while the game runs and it is heard a second later; under `dotnet run` the project's own `Assets` count. A mistake is told on the
screen and the last good list stays; a file that is missing is silent, with a warning at the start. The asset editor's Sounds tab edits the list and plays the files.

**The tool**: `python AssetEditor/make_sounds.py` (needs numpy) makes the files that are missing (of those that are not recordings), `... rocket wind` these again, `--all` all of them (also over your own of the same name). Each sound is a line or a function in it: `body` is something
struck (many short notes at once), `cracks` many tiny cracks (rain, grinding, sparks), `rubble` pieces falling, `noise` wind and steam, `tone` motors, `drops` water.

## Blocks

`properties.definition.sounds` of a block:

* `material`: what it is made of: `stone`, `wood`, `metal`, `soil`, `sand`, `snow`, `ice`, `glass`, `leaves`, `cloth`. A step on it is then `metal_step`, breaking it `metal_break`; putting it down and hitting it are `metal_place` and `metal_hit` where there are such, else made from `metal_break`. A new material needs a `NAME_step` and a `NAME_break` in the list.
* `break`, `place`, `step`, `hit`: a sound of its own for one of these.
* `use`, `shut`: when it is used, opened; closed.
* `run`: while power goes through it (one that loops).

## In the code

```csharp
Sounds.Play("dock", at, ship: v);            // once; with a ship: through its hull too
Sounds.Hold(key, "hiss", at, ship, 90);      // as long as it is asked for again
Sounds.Of(id, "break", at);                  // what a block sounds like
Sounds.Knock(id, at, joules, ship);          // something struck
Sounds.Ui("click");
```

`Sounds/Mixer.cs` puts it together (voices, echo, limit) and `Sounds/SoundOut.cs` gives it to Windows, on a thread of its own. Off (tests, benches) every call returns at once.
Benches: `CP_SOUND=1` with `CP_PLAY="...;10:tape=C:/x.wav;20:sounds=;30:tape="` records what the player hears and prints what sounds now, without a loudspeaker. Test: `SoundTest`.

Not in it: animals' voices, music.
