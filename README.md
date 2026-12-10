# AudioMirror

AudioMirror is a small Windows 11 WASAPI utility for playing one audio stream
through two or three playback devices at the same time.

It was built for a practical setup with two monitors that both expose HDMI/DP
audio devices, but it can also be useful for USB speakers and other Windows
playback endpoints.

AudioMirror does not install a driver, does not create a virtual audio device,
and does not try to be a full audio mixer. It captures loopback audio from one
selected playback device and renders it to two selected playback devices, with
an optional third target for a USB soundbar or another output. Each target has
its own delay and gain controls.

## Why

Windows normally plays system audio through one default output device. Sending
the same audio to two independent devices is possible in user mode, but the
devices often have different buffering latency. AudioMirror exposes delay
controls so the outputs can be aligned by ear.

## Download / Run

Download the latest Windows build from the repository Releases page, unzip it,
and run `AudioMirrorApp.exe`.

The running app shows its version in the main window title and in Help -> About.

There are two release packages:

- `AudioMirrorSetup-win-x64.zip`: user-level installer. It installs AudioMirror
  into `%LocalAppData%\Programs\AudioMirror`, creates Start Menu shortcuts, and
  registers uninstall in Windows Apps & Features. During upgrades, it closes a
  running AudioMirror instance before replacing files.
- `AudioMirrorApp-win-x64.zip`: portable build. Unzip and run
  `AudioMirrorApp.exe` directly.

Requirements:

- Windows 11

The release packages are self-contained and do not require installing .NET
separately.

## Recommended Setup

Use an unused playback endpoint as the Windows default output, then let
AudioMirror send that sound to both real outputs.

On first launch, AudioMirror opens a setup wizard:

1. Choose Source: confirm the Windows default output device that AudioMirror
   will capture from.
2. Choose Targets: select the real speakers, monitors, or USB devices where
   sound should play.
3. Test speakers: verify Left, Right, optional Third, Both, and Loop playback.
4. Start: save the routing and begin mirroring.

Example device list:

```text
0: PL2492H (NVIDIA High Definition Audio)
1: Realtek Digital Output (Realtek USB Audio)
2: PL2492H Left (NVIDIA High Definition Audio)
```

In Windows:

1. Set `Realtek Digital Output` as the default playback device.
2. Restart the browser/player if it keeps using the old output.
3. Open `AudioMirrorApp.exe`.
4. Choose:

```text
Source:   1 Realtek Digital Output
Target 1: 0 PL2492H
Target 2: 2 PL2492H Left
```

Then press `Start`.

## Controls

- The main window uses a left navigation rail for the overview, Windows sound
  settings, speaker test, setup wizard, and help. The overview keeps the active
  routing, controls, format checks, and live status in one place.
- `Language`: switches the app UI between English, Russian, German, French,
  Spanish, Italian, Portuguese, Polish, Dutch, Chinese, and Japanese.
- `Target 3`: optional third output for a soundbar or another playback device.
- `Gain`: volume multiplier for each target.
  - `1.0` means unchanged.
  - `2.0` is louder.
  - Values that are too high can distort.
- `Delay ms`: manual offset added to each target on top of automatic alignment, in steps of 0.1 ms.
  - Try values like `0`, `60`, `75`, `90`, `105`, `120`.
  - If echo gets worse, put the delay on the other target.
- `Split L/R`: sends the source left channel to `Target 1` as dual-mono and
  the source right channel to `Target 2` as dual-mono. Turn it off for normal
  stereo mirroring.
- Default gain is `1.0` and default delay is `0 ms` for all targets.
- `Save`: writes settings to `%LocalAppData%\AudioMirror\settings.json`.
- `Autostart`: registers the app in the current user's Windows startup and
  starts mirroring automatically using saved settings.
- `Safe levels`: lowers gains above `1.0` back to `1.0` to avoid distortion.
- On start and auto-restart, AudioMirror automatically unmutes selected target
  devices if Windows leaves them muted or at `0%`. It does not auto-unmute
  Source, so the keyboard Mute key can still silence the mirrored audio.
- `Test`: opens a built-in speaker test with `Left`, `Right`, optional `Third`,
  `Both`, and `Loop`. It plays directly to the selected targets and animates
  the active speaker.
- `Auto restart`: watches the audio stream and recreates WASAPI streams if a
  display sleep, monitor power-off, or endpoint reset stalls audio. After
  sleep/resume it keeps refreshing devices briefly and restarts when the saved
  source/targets are active again.
- `Help`: opens the built-in user guide.
- `About`: shows the app name, repository, copyright, and MIT license summary.

The main window also has a standard menu bar:

- `File`: Start, Stop, Save settings, Autostart, Exit.
- `Actions`: Refresh devices, Sound settings, Safe levels, Test speakers,
  Split L/R.
- `Help`: Setup wizard, User help, and About.

Minimize or close the window to keep AudioMirror running in the system tray.
The tray menu can open the window, start/stop mirroring, open the speaker test,
open Windows sound settings, show help, or exit the app.

AudioMirror aligns the outputs automatically in shared-mode WASAPI. It timestamps captured frames against QPC, keeps a common frame history, and uses each output stream clock to schedule and gradually resample its own read position. The schedule starts with a 100 ms software timing reserve before application of the manual offsets. If an output clock cannot be read, it continues using padding for approximate timing.

The auto-sync status reports the estimated T2−T1 timing residual after manual offsets, the individual errors against the source-based targets, correction in ppm, and glitch counters. HDMI/DP raw values come from the driver when available. They have no confirmed unit or unknown-value convention in the Windows documentation and are used for diagnostics only.

The Output timing chart shows up to 60 seconds of the estimated T2−T1 offset and the residual after accounting for the requested manual delays. Positive values indicate that T2 is behind. The second plot follows the time from the source frame timestamp to each output's WASAPI playback position. If the driver timestamp is unusable, it shows a labeled estimate starting from receipt of the actual packet. Its scale zooms around the displayed measurements. Pale traces indicate provisional timing. Gaps mark missing frame mappings, changes of time reference, or stream restarts.

With mirroring and Split L/R on, select **Listen to sync** in the chart header. The eight-second test plays a left-to-right pass and four centered sounds through the selected source. Listen from your usual position for a smooth pass and single centered sounds.

The status area starts with a human-readable state such as `Running normally`,
`No source audio`, `Waiting for devices`, or `Target buffer dropping frames`.
Raw captured/written counters remain visible below for diagnostics. If no
audio reaches Source, set Source as the Windows default output and restart the
browser or player.

AudioMirror also reads the Windows mix format for the selected source and
targets. If the two target formats differ, the app shows a warning. For cleaner
sound, set both physical target devices to the same Windows format, for example
`48000 Hz, 16 bit` or `48000 Hz, 24 bit`.

The small meters next to each device show live signal level while mirroring is
running. They use a logarithmic dB-style scale so normal listening levels are
visible, and their border color also acts as the format status: green means
aligned, amber means possible resampling or target mismatch. Click a meter to
open Windows sound settings. `Safe levels` lowers gains above `1.0` without
changing Windows driver settings.

## PowerShell CLI

The original script is still available for quick testing:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\AudioMirror.ps1 -List
```

Mirror one source to two targets:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\AudioMirror.ps1 -SourceIndex 1 -TargetIndex 0 -SecondTargetIndex 2 -Gain 1 -SecondGain 1 -DelayMs 0 -SecondDelayMs 0 -DebugAudio
```

Stop with `Ctrl+C`.

## Build

```powershell
dotnet publish .\AudioMirrorApp\AudioMirrorApp.csproj -c Release -r win-x64 --self-contained true -o .\dist\AudioMirrorApp
```

The app has no NuGet package dependencies.

Run the deterministic synchronization tests with `dotnet run --project AudioMirror.SyncTests -c Release`. The optional `-- --hardware` argument runs a short digital-silence smoke test on the Realtek Digital Output and the two PL2492H endpoints described above, using Split L/R.

Build the installer package:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Build-Installer.ps1
```

## Limitations

- AudioMirror cannot make audio play before it is captured, so there is no
  negative delay. Use a silent/unused source endpoint and render to both real
  outputs when you need alignment in both directions.
- Independent audio devices can drift over long periods because they do not
  necessarily share the same hardware clock.
- Some HDMI/DP monitor endpoints show activity in Windows but do not produce
  sound until the monitor's own volume/input/audio-source settings are correct.
