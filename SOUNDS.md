# Sounds

The game makes all its sounds itself: there is not one recording in it. `Assets/sound_definitions.txt` says how each is made; the rest of this page is how one hears them.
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
| The air over a hull, the wind in one's ears | by the pressure of the flow, so it roars at re-entry; walls and caves keep the wind off |
| Rain | by how hard it falls: on the ground, or on the roof over one, dull under a thick one; snow is silent |
| The sea | by the wind and how near it is, loudest on a shore |
| Fires, geysers, fuses | by size |
| Air leaking out | by the pressure left: it hisses and dies away with the air |
| Machines | by the power that goes through them: a kilowatt is some 66 dB, a megawatt 90. At rest they are silent |
| One's steps | by what is underfoot, the pace, how far one fell |

In time warp only one's own ship is heard.

## The file

Save `Assets/sound_definitions.txt` while the game runs and the change is there a second later (under `dotnet run` the project's own file counts). A mistake is told on the screen; the last good version stays. The asset editor's Sounds tab edits it too.

| Key | |
|---|---|
| `id`, `id_name`, `about` | its number, its name in the code and in blocks, what it is (shown in the options) |
| `group` | which volume it goes by: `ships`, `world`, `machines`, `blocks`, `screen` |
| `level` | dB a metre away, where nothing works it out. A machine's: 66 is as loud as its power says, 70 is 4 dB more |
| `vary` | how much its pitch differs from time to time (0.1: a tenth) |
| `loop` | seconds it goes round in; without it, it is heard once |
| `file` | a recording of your own instead: a `.wav` (16 or 24 bit, or 32 bit float), from `Assets/`, such as `sounds/door.wav`. If it is missing the parts are used |
| `parts` | what it is made of: a list of the following |

A part (`make`):

* `noise`: a rush between `low` and `high` (Hz): wind, steam, a thud when it is low.
* `tone`: a note of `pitch` (Hz), gliding to `pitch_to`; `harmonics`: how many of its overtones (1: a whistle; 10: a motor).
* `metal`: something struck that rings at `pitch`.
* `grains`: `count` small knocks (a second, in one that loops) of `grain` seconds each, between `low` and `high`: gravel, crackling, drops.

All of them: `loud` (dB against the other parts), `at` (when it begins), `attack`, `hold`, `fade` (seconds); `beat` (times a second) and `depth` (0 to 1): a rotor, a pump; `swell` (0 to 1) and `period` (s): it comes and goes unevenly, as the wind.

`CubePlanet.exe --sounds FOLDER` writes all of them as `.wav` files.

## Blocks

`properties.definition.sounds` of a block:

* `material`: what it is made of: `stone`, `wood`, `metal`, `soil`, `sand`, `snow`, `ice`, `glass`, `leaves`, `cloth`. A step on it is then `metal_step`, breaking it `metal_break`; putting it down and hitting it are `metal_place` and `metal_hit` where there are such, else made from `metal_break`. A new material needs a `NAME_step` and a `NAME_break` in the file.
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
