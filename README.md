# DuoAudio HD — Simultaneous Dual-Headphone Audio & Sync for Windows

Stream Windows system audio to **two Bluetooth or wired headphones at the same time**, with independent per-headphone volume controls, live VU meters, and a millisecond delay offset slider to eliminate Bluetooth echo.

![DuoAudio HD Screenshot](assets/screenshot.png)

---

## Why DuoAudio?

Windows natively restricts default playback to a single output endpoint. When two people want to watch a movie together on a laptop or desktop using two pairs of Bluetooth headphones:
1. Only one pair normally receives audio.
2. Two different Bluetooth models often have different codec/DSP decode latencies (e.g., 80 ms vs. 180 ms), creating an annoying echo.

**DuoAudio HD** captures your primary Windows output losslessly via **WASAPI Loopback** (`NAudio`) and streams it concurrently to any second audio endpoint on your PC — no virtual audio cables, no driver hacks, and no hardware lock-in.

---

## Features

- **Universal Windows 10/11 Compatibility:** Uses native Windows CoreAudio / WASAPI endpoints — works with any combination of Bluetooth headphones, USB DACs, wired headsets, or speakers.
- **Millisecond Sync Offset (`0 ms` – `+400 ms`):** Frame-aligned ring buffer (`DelaySampleProvider`) aligns dialogue and effects between mismatched Bluetooth receivers without channel-swap or phase glitches.
- **Hardware Clock Drift Guard:** Prevents long-session buffer accumulation when two separate Bluetooth headsets run on slightly different internal sample clocks.
- **Cinema Surround-to-Stereo Fold-Down:** ITU-R downmix (`SurroundToStereoSampleProvider`) preserves center-channel dialogue and LFE subwoofer bass if Windows outputs 5.1/7.1 audio.
- **Independent Volume, Boost & Mute:** Separate volume sliders (up to 150% digital gain on the secondary headset) and live peak VU meters with soft-clipping limiter protection.
- **Hands-Free Mode Detection:** Flags low-bandwidth Bluetooth `Hands-Free (HFP)` endpoints and recommends `[HD Stereo (A2DP)]` profiles.
- **System Tray Support:** Minimize cleanly to the notification tray during playback.

---

## Quick Start

### Option 1: Standalone Executable (No .NET Installation Required)
1. Download the latest `DuoAudio.exe` from [**Releases**](../../releases).
2. Connect both Bluetooth headphones in **Windows Settings → Bluetooth & devices**.
3. Launch `DuoAudio.exe`.
4. Select **Headphone 1** (Primary / Windows default) and **Headphone 2** (Secondary). Make sure both show `[HD Stereo]`, **not** `Hands-Free`.
5. Click **Start Dual Audio** and adjust the **Latency Offset** slider until both headphones sound perfectly in sync.

### Option 2: Build from Source
Requires Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/Aditya-kpm/DuoAudio.git
cd DuoAudio

# Run directly
dotnet run

# Or publish a standalone self-contained single-file executable (~50 MB)
dotnet publish DuoAudio.csproj -c Release -r win-x64 --self-contained true -o publish_standalone
```

---

## Audio Pipeline Architecture

```text
Windows Primary Endpoint (WasapiLoopbackCapture)
   │
   ▼
BufferedWaveProvider (5s ring buffer + clock-drift clamp)
   │
   ▼
SurroundToStereoSampleProvider (ITU-R 5.1/7.1 -> Stereo fold-down if needed)
   │
   ▼
WdlResamplingSampleProvider (Sinc resampling only when sample rates differ)
   │
   ▼
DelaySampleProvider (Frame-aligned 0..400 ms offset + soft limiter)
   │
   ▼
VolumeSampleProvider ──▶ Mono Downmix (if target is 1-ch) ──▶ WasapiOut (Secondary Endpoint)
```

---

## Troubleshooting Tips

- **Sounds muffled / mono:** Windows switched your Bluetooth headphones into `Hands-Free AG Audio` (telephony mode). Select the `[HD Stereo]` entry in both dropdowns, or disable the microphone hands-free profile in **Windows Sound Panel (`mmsys.cpl`) → Recording**.
- **Echo between headphones:** Increase the **Dialogue & Movie Sync** slider in `10–20 ms` steps until the two audio streams lock together. *(Tip: Put the lower-latency headset on Headphone 1 and the higher-latency one on Headphone 2, or add delay to Headphone 2.)*
- **Crackling on low-signal Bluetooth USB dongles:** Switch **Buffer / Stability** from `100 ms` to `150 ms`.

---

## License

[MIT License](LICENSE)
