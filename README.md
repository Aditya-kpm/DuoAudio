# DuoAudio

Stream Windows system audio simultaneously to two Bluetooth or wired headphones with independent volume controls, live VU meters, and a millisecond delay offset to compensate for Bluetooth codec latency.

![DuoAudio Screenshot](assets/screenshot.png)

## Overview

Windows defaults playback to a single output endpoint. DuoAudio captures the primary Windows output via WASAPI Loopback (`NAudio`) and streams it concurrently to a secondary audio endpoint without virtual audio cables or custom drivers.

## Features

- Native Windows CoreAudio / WASAPI endpoints (Bluetooth headphones, USB DACs, wired headsets, speakers)
- Frame-aligned ring buffer (`DelaySampleProvider`) supporting `0 ms` to `+400 ms` delay offset
- Clock-drift guard to prevent buffer growth across mismatched Bluetooth receivers
- ITU-R 5.1/7.1 to stereo downmix (`SurroundToStereoSampleProvider`)
- Independent volume sliders (up to 150% digital gain on the secondary output), mute toggles, and peak VU meters with soft-clipping protection
- Detection for low-bandwidth Bluetooth `Hands-Free (HFP)` endpoints versus `[HD Stereo]` (`A2DP`) profiles
- System tray minimize support

## Quick Start

### Standalone Executable

1. Download `DuoAudio.exe` from [Releases](../../releases).
2. Connect both Bluetooth headphones in Windows Settings.
3. Launch `DuoAudio.exe`, choose **Headphone 1** (primary) and **Headphone 2** (secondary) using `[HD Stereo]` profiles.
4. Click **Start Dual Audio** and adjust the **Latency Offset** slider until both streams align.

### Build from Source

Requires Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Aditya-kpm/DuoAudio.git
cd DuoAudio

# Run directly
dotnet run

# Or publish a standalone executable
dotnet publish DuoAudio.csproj -c Release -r win-x64 --self-contained true -o publish_standalone
```

## Audio Pipeline

```text
Windows Primary Endpoint (WasapiLoopbackCapture)
  -> BufferedWaveProvider (5s ring buffer + clock-drift clamp)
  -> SurroundToStereoSampleProvider (ITU-R 5.1/7.1 -> stereo fold-down)
  -> WdlResamplingSampleProvider (sinc resampling on rate mismatch)
  -> DelaySampleProvider (frame-aligned 0..400 ms offset + soft limiter)
  -> VolumeSampleProvider -> Mono Downmix (if 1-ch) -> WasapiOut (Secondary Endpoint)
```

## Troubleshooting

- **Muffled or mono audio:** Windows selected the `Hands-Free AG Audio` telephony profile. Pick `[HD Stereo]` in both dropdowns or disable the Hands-Free recording device in `mmsys.cpl`.
- **Echo between headphones:** Increase the sync delay slider in 10-20 ms steps (place the lower-latency headset on Headphone 1 and the higher-latency headset on Headphone 2).
- **Crackling on low-signal Bluetooth links:** Switch the buffer mode from `100 ms` to `150 ms`.

## License

MIT License. See [LICENSE](LICENSE).
