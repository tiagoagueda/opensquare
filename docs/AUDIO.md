# Sound and music

How the game sounds: the mixer, the ambience that follows the camera, the
interface sounds, the music player, and how packages add or replace any of it.
Everything here is presentation: sound never changes the simulation.

Code: `Assets/OpenSquare/Presentation/Audio/` (mixer, catalog, ambience,
music, other apps' music; `Rules/` holds decisions free of Unity), `UI/Common/UiSounds.cs`
(interface), `UI/Common/AudioPackages.cs` (which packages are heard),
`UI/Hud/MusicWidget.cs` and the Sound and Music tabs of `UI/Menu/SettingsPage.cs`.
Tests: `Tests/EditMode/AudioTests.cs`, `Tests/EditMode/Audio/`, `Audio*Tests.cs` and
`Tests/PlayMode/MixerVolumesTests.cs`.

## Mixer

`Resources/Audio/GameMixer.mixer`, loaded by `GameAudio`:

```
Master ─┬─ World ─┬─ Effects     city sounds: traffic, industry, building work
        │         └─ Ambience    wind, sea, rivers, birds, insects, crowds
        ├─ Interface             clicks and alerts
        └─ Music
```

Each group has an exposed volume (`MasterVolume`, `EffectsVolume`,
`AmbienceVolume`, `InterfaceVolume`, `MusicVolume`) set from the Sound and
Music settings. The World group has a low-pass filter (`WorldLowpass`) that
muffles the city while the game is paused, and more under the pause menu
(`GameAudio.Muffle`, `AudioSystem.CoveredByMenu`); interface sounds and music
stay clear. The underground view muffles the city too (`AudioSystem.Update`).
Every `AudioSource` is routed with `GameAudio.Route(source,
channel)`. Sound stops while the window is in the background if the player
chose so. The saved volumes are sent to the mixer again once the first scene
runs (`SoundDucking.Start`), since Unity may lose what is set before it.

**Headroom.** The World group plays 4 dB down (`WorldVolume`,
`GameAudio.WorldHeadroom`), and a compressor at the end of Master (threshold
-9 dB, attack 10 ms, release 100 ms) holds back what would go over full level,
as in a storm over a busy city.

**Lowering for warnings** (`SoundDucking`, `Rules/DuckingRules.cs`). A critical
alert lowers Music and World by 8 dB for 2 s; they come back over 1 s. A
warning siren lowers Music and Ambience only, for as long as it is heard, since
the siren itself plays inside World. The setting **Lower other sounds for
warnings** (Sound tab, on by default) turns both off.

**Priorities** (`Rules/SoundPriorities.cs`). The game mixes 48 sounds at once;
when more play, those with the lower number are kept and the others are silent
until there is room:

| Priority | Sounds |
| --- | --- |
| 0 | Music |
| 16 | Interface clicks and alerts |
| 32 | Warning sirens |
| 64 | Emergency sirens |
| 128 | Crossing bells, vehicles, ambience loops |
| 192 | Cranes and drills |
| 200 | Short sounds of the city: build actions, horns, thunder, ambience details |

The console command `sound voices` lists what plays.

## Playing a sound

```csharp
GameSounds.Play("city.bulldoze");                 // by id, from anywhere
GameSounds.Play("ui.error", volume: 0.8f, pan: -0.3f);
```

Unknown ids play nothing, and nothing plays in tests. The channel comes from
the id: `ui.*` is the interface, `ambience.*` the ambience, anything else a
city sound. A sound with several files plays one of them at random.

Player commands can have a sound without any code: the `[commands]` table
of an `audio.toml` maps a command's class name to a sound id, played when the
command is applied (once per stroke for brushes).

**Refusals and undo** (#1931). A refused command never sounds like a finished
one. When the game shows why by the pointer, `ui.error` plays
(`Rules/RefusalSoundRules.cs`): at most once every 0.6 s, and while a held brush
keeps getting the same reason, at most every 3 s; a new click or key press is
answered again. A command done in part plays its own sound and no error sound,
and a wish sent for approval ("Proposed: ...") plays neither. In the base game
undoing, and putting things back (`Restore...Command`), sounds as `city.remove`.

## Ambience

`AmbiencePlayer` keeps one loop per `AmbienceLayer` (wind, sea, water, birds,
insects, crowd, traffic, industry, rain, calmwater) and sets their volumes four times a second
from `AmbienceListener`, which samples a 9 × 9 grid of places around the
point the camera looks at (wider as it rises), weighted towards the centre.
Close to the ground it listens near the camera instead, and surf carries from
further off (up to 400 m away, for a camera below 200 m). At each place every
source adds what is heard there:

| Source | Hears |
| --- | --- |
| `TerrainAmbience` | from the map's water: surf on open coasts, running water in rivers and streams, calm water in harbours, sheltered bays, lagoons and lakes |
| `LandUseAmbience` | birds by day and insects at night on dry land, most on natural, protected, park, farm and unplanned land (fewer near roads and in rain) |
| `ActivityAmbience` | crowds and traffic from `AmbienceSources.Activity`: the people and vehicles really out |
| `IndustryAmbience` | the works really working (below) |

The share of places where a layer is heard sets its volume, and where they lie
(left or right of the camera) its stereo position. Close to the ground every
layer is at its full level; from high up the crowds and nature fade, the city
becomes a hum and the wind rises (more over hills and the open sea). Day and
night are those of the sky shown, not of the faster calendar: birds sing by its
light, insects in its dark. The streets
are as busy as the city's own day makes them. The weather (`WeatherReport`, from the sky
system) sets the rain and the strength of the wind; rain keeps birds and
crowds quieter. The rain loop follows the weather hour by hour, easing in and
out as the volumes glide (in photo mode the sound keeps the city's real
weather, not the previewed one).

**Coasts** (`Rules/OpenCoast.cs`). Water level with the sea has surf only where
it is open: where it goes on for 15 km, or to the map's edge, over a wide arc of
16 directions (some surf from 3 neighbouring ones, all from 5). The rest is calm
water. Inland water is calm where the map knows a lake or basin, or where it is
250 m wide or not much longer than wide. Surf is half as loud in a calm as in a
strong breeze.

**Works** (`IndustryAmbience.cs`). Land only painted for industry is silent. A
building with industry in it is heard while its firm is active with workers and
it has electricity and is not abandoned, burnt out, being built or being pulled
down. It is louder with more pollution and floor area, heard to 60 m beyond its
plot, and at 30 % outside the firm's hours, by the hour the sky shows.

**Tunnels.** With the camera in a tunnel every ambience layer fades out, and no
thunder is heard. People and vehicles under the ground are not part of the
streets' hum.

**Thunder** belongs to the flashes on screen. Each strike the sky shows raises
`SkyPresenter.LightningFlashed` with its place and distance; `ThunderQueue`
(`ThunderRules.cs`, Unity-free, `ThunderRulesTests`) plays
`ambience.rain.detail` once the sound has had time to arrive (343 m/s: about
1 to 18 s), quieter and deeper from further off (full within 300 m, 30 % from
6 km) and from the side the flash was on. Claps due within 2 s of one another
are heard as one. It needs no rain, so a dry storm is heard too. With reduced
motion the flashes are toned down (see [SKY.md](SKY.md)) but every strike
still thunders.

Each layer can also have a detail sound played now and then on top, more often
the louder the layer (chirps at most about 0.15 a second): gulls over the sea, a
bird, a frog, a clang. (Horns are
no longer a random detail of the traffic: see [Sirens, horns and
bells](#sirens-horns-and-bells). A package may still give
`ambience.traffic.detail` a sound of its own.)

**The real city.** The crowd and traffic layers are the traffic simulation's
own agents (read only). Twice a second the ambience player counts those around
the listening square into `AmbienceSources.Agents` (`ActivityGrid` in
`CityNoise.cs`, 48 m cells, each agent also heard at 35 % in the eight cells
around):

- **Crowd**: people walking. Five in and around a cell are a busy shopping
  street. People indoors, in vehicles or waiting at stops are not counted.
- **Traffic**: cars, vans, lorries, buses, trams and trains. Six moving cars
  in and around a cell are as loud as it gets; a lorry or bus counts 1.5, a
  train 2, a standing vehicle (and everyone while paused) 45 %, a bicycle
  nothing. Parked vehicles and buses standing at their stops are out of
  traffic and not counted.

Beyond 3,000 agents in view every few stand for the rest. Empty streets are
silent, whatever the plan allows. The road density
(`AmbienceSources.Roads`) now only keeps birds away. Traffic beyond the
governed municipality that runs as summed flows has no agents and is not heard.

```csharp
AmbienceSources.Activity = new MyActivity();      // implements ICityActivity: People(xz), Vehicles(xz)
AmbienceSources.Register(new StadiumAmbience());  // an extra IAmbienceSource, heard on top
```

The console command `sound ambience` shows the levels playing.

## Vehicles

`VehicleSoundPlayer` gives the vehicles near the camera their own sound: eight
looping voices (on the Effects channel), each following one of the loudest
vehicles heard. Ten times a second it reads the traffic (`TrafficSim.GetPose`,
read only), works out how each vehicle is heard (`VehicleSoundRules`) and
hands out the voices (`VehicleVoiceMixer`); volume, pitch and stereo position
glide in between, so it costs little however big the city.

- **Kind**: car, lorry (a road vehicle 7.5 m or longer), bus, tram (and
  trolleybus) or train, each with its own loop `vehicle.<kind>`. Bicycles are
  quiet.
- **Speed**: standing, an engine idles low and quiet and an electric vehicle
  barely hums; the faster it goes, the louder and higher the loop plays (pitch
  1 at the kind's cruising speed). While the game is paused vehicles idle.
- **Distance**: full level within 12 m, then falling as 1/distance and fading
  to nothing at the kind's range (cars 150 m, lorries 220 m, buses and trams
  200 m, trains 450 m), measured from the camera itself. From high up nothing
  is near enough, and the ambience's traffic layer is the city's hum.
- **Voices** stay with their vehicle while it is at least 70 % as loud as the
  quietest of the loudest, so they do not jump from car to car; a voice handed
  to another vehicle fades out quickly first, and each vehicle starts its loop
  at a random point so two never sound in step.

**Tunnels** (#1932, `Rules/HeardUnderground.cs`). A vehicle in a tunnel, or
under the ground, is heard only with the camera in the same joined tunnel, and
vehicles in the open are not heard from inside. Within 20 m of an open end a
vehicle is heard from outside and from its own tunnel. With the camera in a
tunnel the vehicle loops get an echo. Emergency sirens and horns follow the same
rule.

Without a package file the loops are synthesised at load from noise and sine
waves (`VehicleSynth`, CC0: engine harmonics pulsing like the cylinders,
tyre and wheel rumble, an electric whine for trams, rail-joint clacks for
trains), two seconds each and seamless. A package replaces one by giving the
id a file (best a seamless loop recorded at a steady cruising speed), or
silences it with an empty list. The rules, the voice picking and the
synthesis are Unity-free and tested in `Tests/EditMode/VehicleSoundsTests.cs`.

Later, perhaps: brakes as one-shots, electric cars with their own whine,
Doppler shift for fast trains.

## Sirens, horns and bells

`AlertSoundPlayer` looks at the traffic five times a second (read only; the
rules are in `CityNoise.cs`). All play on the Effects channel, from the camera,
and are silent while the game is paused. With the camera in a tunnel no crossing
bell is heard.

| Sound | When | At once | Heard to |
| --- | --- | --- | --- |
| `alert.siren`, or `alert.siren.<vehicle kind>` | A service vehicle drives to an emergency call (`ServiceDispatcher.IsEmergency`, the blue lights): not on its way back, not on site, and not one with no vehicle on the road (a helicopter, or a leg timed by estimate) | 3 loops, the loudest | 600 m |
| `alert.crossing-bell` | A level crossing's barriers are down (`TrafficSim.IsCrossingClosed`) | 2 loops, the loudest | 250 m |
| `vehicle.horn` | A driver of a car, van or lorry is stuck in a jam | 1 blast every 1.5 s at most | 220 m |

**Horns** (`JamHorns`): a driver loses patience after 30 simulation seconds
standing in a lane with at least 4 standing vehicles. Where the first of the
queue waits at a red light it takes 90 s, longer than a red, so queuing at
lights is silent; nobody honks in a queue at a level crossing's barriers, and
vehicles loading at the kerb, stopped by a crash or on an emergency call never
do. Standing is timed from when the vehicle comes within earshot. The more
impatient drivers, the more horns (0.03 a second each, up to 0.35), and one
driver waits 20 s before honking again.

The base siren is a two-tone, with a wail for `police`. These differ from
country to country: a package replaces them by their ids (or silences a kind
with an empty list).

## Warning sirens

Each siren that sounded for a warning in force (`DisasterWarning.Sirens`: a
disaster's, or a dam's own warning plan; both go through `WarningSession.Centre`)
wails from where it stands, on the ground there (`AlertSoundPlayer.Warnings.cs`, the rules in
`WarningSirenSounds.cs`, `WarningSirenSoundsTests`). It is heard in a tunnel too,
on purpose: a warning must reach the player. It sounds from the moment the
warning goes out until the all clear, in bursts of 40 s with 20 s of rest, on the
Effects channel, panned and fading with the distance from the camera, out to the
distance the siren is heard over (3 km at most). Three at once, the loudest. Silent
while the game is paused. Reads the warnings only; it never affects the simulation.

| Sound | When | At once | Heard to |
| --- | --- | --- | --- |
| `alert.warning-siren` | A siren of a warning that is out or has struck | 3 loops, the loudest | the siren's own reach |

The wail is made in the game at load (`WarningSirenSynth`, CC0: it rises and falls
between 400 and 800 Hz over 8 s). A package replaces it by its id, or silences it with
an empty list. A warning with no siren (alerts only) makes no sound.

## Building sites

Cranes and drills are heard at the building and demolition sites near the
camera (#794; `AlertSoundPlayer.Sites.cs`, the rules in `SiteSounds.cs`,
`SiteSoundsTests`). What a site sounds like comes from what it shows at its
progress (`SiteStages`, [ASSETS.md](ASSETS.md) "Building and demolition
sites"):

| Sound | When | At once | Heard to |
| --- | --- | --- | --- |
| `site.crane` | A tower or mobile crane stands on the site (never on a demolition) | 2 loops, the loudest | 220 m |
| `site.drill` | Excavation to finishing, loudest at the foundations and quietest at the fit-out; stripping out, taking down (loudest) and clearing a demolition | 3 loops, the loudest | 260 m |

Each works in bursts with rests between, at a period and phase of its own,
so a row of sites never sounds in step. Sites work from 07:00 to 19:00 by the
hour the sky shows and are silent at night, while the game is paused and with
the camera in a tunnel. Both play
on the Effects channel. Without a package file the loops are synthesised at
load (`SiteSynth`, CC0); a package replaces one by its id, or silences it
with an empty list.

Later, perhaps: working hours and rest days from the ruleset (they differ
from place to place), pile drivers and reversing beepers.

## Interface sounds

`UiSounds.Attach` listens on the root of every UI document (`Ui.CreateDocument`
calls it), so every screen has sounds without doing anything: hover and click
on buttons and list items, check boxes on and off, slider ticks, drop-down
choices. The pause menu plays `ui.open` and `ui.close`. Notifications play
`ui.notify.<importance>` when the player's timeline filter would show them; a
critical one also lowers the rest ([Mixer](#mixer)).
Add the class `os-silent` to an element to keep it and its children quiet.

## Music

`MusicPlayer` plays a playlist: the tracks of the loaded packages, then the
player's own .ogg, .mp3 and .wav files in `<persistent data>/Music` (and
`StreamingAssets/Music`). The packages' tracks come first, in load order and by
file path within a package, then the loose files by file name. Tracks fade in and
out with a pause between them,
in order or shuffled (each track once before any repeats). The top bar has
a music button that opens a mini player beside it: the track's name, then
previous, play/pause and next (it stays open or closed as left for the rest
of the session); the Music
settings tab shows the playlist, where tracks can be left out
(`UserSettings.ExcludedMusic`) or played at once with a click. The console
command `music` does the same.

A track that can't be read is logged and left out until its file or package
changes, or the player presses **Look for new tracks** (also `music rescan` and
`sound reload`). The asset editor plays no music; its sound button turns all its
sound off and on, and is saved apart from the game's volumes.

## Music from other apps

Many players listen to their own music while they build. The same top bar
buttons can pause and skip the music **another app** is playing (Spotify, a
browser tab, foobar2000, VLC, Rhythmbox, Apple Music...), through the
operating system, so it never takes an alt-tab. The Music tab's **music
source** chooses (`UserSettings.MusicSource`, console `music source`):

| Source | Pictogram | The controls play |
| --- | --- | --- |
| Game music (default) | `music` | the game's playlist, as above |
| System media | `headphones` | the other app's music, whenever the system can reach it |
| Automatic | `sparkles` | the other app's music while it plays; the game's playlist otherwise |

While the controls point at the other app, the top bar's music button turns
into headphones, the mini player shows the title, artist and app, and the game's own
music waits, paused where it was (`MusicPlayer.Yielding`), so two tracks
never play at once. In Automatic, pausing the other app from the game keeps
the controls on it (so play resumes it); pausing it in the app itself hands
back to the game's music after a couple of seconds. The Music volume does not
reach other apps.

Code: `Presentation/Audio/SystemMedia/`. `SystemMedia` runs one backend
(`IExternalMediaSession`) on a worker thread that polls it twice a second and
carries out the button presses, so a slow app never stalls a frame; the main
thread reads the latest `ExternalMediaInfo` from `MusicPlayer.Update`. The
decisions (which source, which player) are in `SystemMediaRules`, tested in
`Tests/EditMode/SystemMediaTests.cs`. Everything but `SystemMedia` itself is
Unity-free and also builds in `DotNet/OpenSquare.Pure`. No native plugins:
each backend calls the system's own libraries through P/Invoke.

| System | Backend | What works |
| --- | --- | --- |
| Windows 10 1809+, 11 | `WindowsMediaSession`: the Global System Media Transport Controls (the sessions the volume flyout shows), called through the WinRT ABI (`RoGetActivationFactory` and vtable slots from `Windows.Media.winmd`), since Mono cannot call WinRT | Previous, play/pause, next; title, artist, app; follows the session Windows calls current |
| Older Windows | `WindowsMediaKeys`: presses the media keys (`keybd_event`) | The buttons; no track information |
| Linux | `MprisMediaSession`: MPRIS 2 on the D-Bus session bus, through `libdbus-1.so.3` | Previous, play/pause, next; title, artist, app; follows the player that plays, else the last one that played. Works on X11 and Wayland, and with Flatpak and Snap apps |
| macOS | `MacMediaKeys`: posts the play, next and previous media key events (`NSEvent`, `CGEventPost`) | The buttons, once the player allows the game under Privacy & Security, Accessibility; no track information |

macOS's system-wide now-playing information is the private MediaRemote
framework, closed to third-party apps since macOS 15.4, so it is not used; it
may be tried later as an optional experiment, never in a way that could
block notarisation. With media keys only, Automatic cannot tell whether
anything plays and keeps the game's music.

When nothing works (no D-Bus session, an unknown system, an error), the
controls play the game's music exactly as before: nothing shows in the HUD,
one line goes to the log, and `music source` and the Music tab say why.

Later, perhaps: seeking and the other app's volume, a picker when several
apps play, album art, and pausing the other app while the game is paused or
minimised (opt-in).

## Sounds in packages

Any package can carry an `audio.toml` at its root (read by `AudioCatalog`):

```toml
[sounds]                 # id = file, or a list of files to pick from at random
"ui.click" = ["sounds/click-1.ogg", "sounds/click-2.ogg"]
"ambience.sea" = "ambience/my-sea.ogg"
"ambience.traffic.detail" = []          # an empty list silences a sound

[gain]                   # optional, 0 to 1: a sound id or a music file
"ui.click" = 0.6
"music/fado-da-cidade.ogg" = 0.8

[music]                  # file = title
"music/fado-da-cidade.ogg" = "Fado da cidade"

[playlist]
replace = true           # drop the music of the packages loaded before this one

[commands]               # command class name = sound id
BulldozeRoadCommand = "city.bulldoze"
```

The base game gives every command that builds, changes, removes or undoes something
a sound; settings, policies and the economy make none. An undo is one command and
plays one sound, also when its name starts with Restore. A command that did
nothing plays no sound of its own, and one done in part plays it without the error
sound (`ICommandOutcome`, docs/UI.md, "Refusals at the pointer", #1931).
`CityNoiseTests.EveryCommandHasASoundOrIsSilentOnPurpose` fails for a new command
that has no sound here, is not listed there as silent and does not start with
Lobby, Rename or Appoint.

Files are .ogg (best), .wav or .mp3, inside the package. Packages are read in
load order, so a mod replaces a base sound by using its id; a sound mod should
`[dependencies] "core.audio" = ">=1.0"` so it loads after the base sounds.
Problems (a missing file, a wrong value) are logged, listed on the Sound
settings tab and by `sound list`, and skip only their entry.

A gain only turns a sound down: 1 is the file as it is, and a higher value is
taken as 1 and reported. A sound you replace starts at 1, whatever gain the base
game gave it. `[gain]` also takes a music file that the same package lists under
`[music]`.

**Which packages are heard** (#1935). In a city, the packages it was loaded
with; in the main menu, the game's own and those switched on. A package with a
broken signature is left out. **Look for new tracks**, `music rescan` and `sound
reload` all read them again from disk, so a package you are working on can be
changed and read again under the same version. Ambience loops
should loop seamlessly and be 20 to 60 seconds long; mono or stereo both work.

**Licences.** Only CC0, public domain or CC BY files, never anything taken from
another game. Every package with sounds carries a `CREDITS.md` naming the
author, source and licence of each file; without one it still plays, with a mild
warning. The Content page shows a package's credits (the first 8,000
characters), and the Credits tab shows those of the game's own packages.

### Sound ids of the base game

| Id | When |
| --- | --- |
| `ui.hover`, `ui.click`, `ui.toggle.on`, `ui.toggle.off`, `ui.slider`, `ui.select` | Interface controls |
| `ui.open`, `ui.close` | The pause menu |
| `ui.notify.info`, `ui.notify.notable`, `ui.notify.warning`, `ui.notify.critical` | A notification arrives |
| `ui.error` | Something cannot be done |
| `ui.achievement` | An achievement is earned (the celebration banner, [ACHIEVEMENTS.md](ACHIEVEMENTS.md) "Celebration") |
| `city.road.build` | A road or rail built or changed (this and the rows below through `[commands]`) |
| `city.bulldoze` | A road, building or structure demolished |
| `city.terraform` | The ground shaped, canals dug, the map editor's rock painted |
| `city.zone` | Zones, the land-use plan, districts, protected areas and territory painted or drawn |
| `city.build` | Buildings, props, dams and walls placed, repaired or moved |
| `city.service`, `city.utility`, `city.transit` | A service building; utility lines, facilities and pipelines; stops, stations, hubs, lines and vehicles |
| `city.remove` | A transit line, utility line, pipeline, district, hub or protected view taken away |
| `alert.siren`, `alert.siren.police`, `alert.crossing-bell` | Emergency sirens and level crossing bells |
| `alert.warning-siren` | Disaster and dam warning sirens (synthesised in the game unless a package gives a file) |
| `vehicle.horn` | A horn in a jam |
| `site.crane`, `site.drill` | Cranes and drills at building and demolition sites (synthesised in the game unless a package gives a file) |
| `ambience.wind`, `.sea`, `.water`, `.calmwater`, `.birds`, `.insects`, `.crowd`, `.traffic`, `.industry`, `.rain` | Ambience loops |
| `ambience.<layer>.detail` | Occasional sounds on top of a layer; `ambience.rain.detail` is thunder |
| `vehicle.car`, `.truck`, `.bus`, `.tram`, `.train` | Loops of the vehicles near the camera, pitched by speed (synthesised in the game unless a package gives a file) |

## The base sounds

The package `core.audio` (`StreamingAssets/Packages/core.audio`) holds every
base sound; its `CREDITS.md` names the author, source and licence of each:

- interface clicks and alerts from Kenney's "Interface Sounds" (CC0);
- river, birds and pond loops cut from field recordings on Wikimedia Commons
  (CC0, public domain, CC BY) by `Tools/audio/loop_recordings.py`, which picks
  the steadiest stretch and crossfades its end into its start (the recordings
  are not in the repository; the script lists them);
- three tracks by Kevin MacLeod (CC BY 3.0, his name in the track titles);
- everything else synthesised from noise and sine waves by
  `Tools/audio/synth.py` (CC0): wind, sea, calm water, crowd, traffic, industry, rain and thunder, the
  detail sounds, the horns (their files are still named `ambience/traffic-detail-*`),
  the city action sounds, sirens and the crossing bell, two alerts and three music tracks.
  It is deterministic; run it from the repository root (numpy and ffmpeg with
  libvorbis).

Better recordings can replace any of these later through the same ids.

The base package turns these down (`[gain]` in its `audio.toml`); everything
else plays at 1:

| Sounds | Gain |
| --- | --- |
| `ui.hover`, `ui.slider` | 0.3, 0.4 |
| `ui.click`, `ui.open`, `ui.close` | 0.6 |
| `ui.toggle.on`, `ui.toggle.off`, `ui.select`, `ui.notify.info` | 0.7 |
| `ui.notify.notable` | 0.39 |
| `city.bulldoze`, `city.transit` | 0.69, 0.75 |
| `ambience.birds.detail`, `ambience.insects.detail` | 0.35, 0.6 |
| `music/local-forecast-slower.mp3` | 0.54 |

## Levels

`Tools/audio/measure.py` measures the files as encoded, and with the base
gains for the whole package (numpy and ffmpeg). Aim for:

- ambience loops between -19 and -15 LUFS;
- a true peak below -1 dBFS in the sounds we make (some files taken unchanged,
  MP3 tracks and Kenney's clicks, go over it);
- loudest 0.4 s: build actions within about 3 dB of -19, a critical alert near
  -16;
- the alerts info, notable, warning and critical each at least 2 dB above the
  one before (a test holds this from `loudest` in `sources.json`);
- the music tracks within 2 dB of each other.

## Where sounds may come from

Allowed: **CC0, public domain and CC BY**, which let anyone play, change and
pass on the files, in the game and in this repository, CC BY with a credit.
Found fitting when checked (28 December 2026), file by file: our own scripts,
Kenney (CC0), Wikimedia Commons (not its BY-SA files), the US National Park
Service's sound gallery (public domain), Freesound, OpenGameArt and the Free
Music Archive (their CC0 and CC BY files only) and Kevin MacLeod's
incompetech.com (CC BY).

Not allowed:

| Source | Why |
| --- | --- |
| NonCommercial licences | no commercial use, so the game would not be free to reuse |
| ShareAlike licences | would put their licence on what is made from them |
| Sonniss GDC bundle | the sounds may not be passed on as sounds, and the repository does that |
| Pixabay | no passing on of a file by itself |
| BBC Sound Effects | personal and educational use, or a bought licence |
| Scott Buckley (music) | CC BY with further limits on passing on; ask the author first |
| Sound or music made with AI tools | unclear who owns the result and what it copies, and several tools' terms forbid our use |

Sounds computed by our own code (`synth.py`, the loops the game makes at load)
are welcome. The rule on AI tools is to be looked at again when the law is
clearer; this is not legal advice.

## Adding a sound

1. The file's own page says CC0, public domain or CC BY: not "royalty free" or
   "free for personal use".
2. The uploader made it, or the page says who did and how they agreed. Be wary
   of sound taken from videos, station announcements and jingles.
3. Keep proof for `Tools/audio/sources.json`: the page (`page`), the day it was
   read (`checked`), an archived copy (`archive`), author and licence with its
   version, and the SHA-256 of the original file (`original_sha256`).
4. Listen to all of it: no understandable speech, no name or number, no
   recognisable tune, broadcast, advert or company jingle.
5. For music, both the tune and the recording must be free.
6. Name the file, author, source and licence in its package's `CREDITS.md`, with
   what was changed (cut, looped, levelled).
7. A loop cut from a recording gets its recipe in `Tools/audio/loop_recordings.py`,
   so it can be made again.
8. Measure loudness, clipping and the loop's seam with `measure.py`.

Every sound file in `Assets/StreamingAssets`, in any package, must be listed in
`sources.json`; `Tools/ci/check_audio.py` checks the list ([CI.md](CI.md)).
`python Tools/audio/sources.py --update` writes the new hashes of listed files; a
new entry is written by hand. Some sounds have several versions: `synth.py --try
FOLDER` writes the others to listen to, and `--use FILE=VERSION` puts one in the
package and updates the list (the same for `loop_recordings.py`, which also
takes the folder of downloads).
