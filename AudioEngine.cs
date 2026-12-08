using System;
using System.Collections.Generic;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DuoAudio
{
    public enum AudioEngineState
    {
        Stopped,
        Starting,
        Streaming,
        Error
    }

    public class AudioEngine : IDisposable
    {
        private WasapiLoopbackCapture? _capture;
        private WasapiOut? _output;
        private BufferedWaveProvider? _bufferedWave;
        private VolumeSampleProvider? _volumeProvider;
        private DelaySampleProvider? _delayProvider;

        private MMDevice? _primaryDevice;
        private MMDevice? _secondaryDevice;
        private int _maxBufferedMs = 350;

        private float _peakPrimary;
        private float _peakSecondary;
        private readonly object _peakLock = new();

        public AudioEngineState State { get; private set; } = AudioEngineState.Stopped;
        public string LastErrorMessage { get; private set; } = string.Empty;
        public string StreamDetails { get; private set; } = string.Empty;

        public event Action<AudioEngineState>? StateChanged;
        public event Action<string>? ErrorOccurred;

        public float PeakPrimary
        {
            get
            {
                lock (_peakLock)
                {
                    float val = _peakPrimary;
                    _peakPrimary *= 0.85f; // smooth decay
                    return val;
                }
            }
        }

        public float PeakSecondary
        {
            get
            {
                lock (_peakLock)
                {
                    float val = _peakSecondary;
                    _peakSecondary *= 0.85f; // smooth decay
                    return val;
                }
            }
        }

        public static List<AudioDeviceInfo> GetPlaybackDevices()
        {
            var list = new List<AudioDeviceInfo>();
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                string? defaultId = null;
                try
                {
                    var def = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    defaultId = def.ID;
                }
                catch { }

                var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                foreach (var d in devices)
                {
                    bool isDefault = (defaultId != null && d.ID == defaultId);
                    list.Add(new AudioDeviceInfo(d, isDefault));
                }

                // Sort: Default first, then HD Stereo, Hands-Free low-quality devices at the bottom
                list.Sort((a, b) =>
                {
                    if (a.IsDefault && !b.IsDefault) return -1;
                    if (!a.IsDefault && b.IsDefault) return 1;
                    if (a.IsHandsFree && !b.IsHandsFree) return 1;
                    if (!a.IsHandsFree && b.IsHandsFree) return -1;
                    if (a.IsStereo && !b.IsStereo) return -1;
                    if (!a.IsStereo && b.IsStereo) return 1;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error enumerating devices: {ex.Message}");
            }
            return list;
        }

        public void Start(MMDevice primaryDevice, MMDevice secondaryDevice, int bufferLatencyMs = 100, int syncDelayMs = 0, float secondaryVolume = 1.0f)
        {
            Stop();

            State = AudioEngineState.Starting;
            StateChanged?.Invoke(State);

            _primaryDevice = primaryDevice ?? throw new ArgumentNullException(nameof(primaryDevice));
            _secondaryDevice = secondaryDevice ?? throw new ArgumentNullException(nameof(secondaryDevice));

            try
            {
                // 1. Initialize Loopback Capture on Primary Device (lossless shared capture)
                _capture = new WasapiLoopbackCapture(_primaryDevice);
                var captureFormat = _capture.WaveFormat;

                // 2. Determine Secondary Device Target Format
                var targetFormat = _secondaryDevice.AudioClient.MixFormat;

                // 3. Setup intermediate ring buffer
                // ReadFully = true prevents glitching, crackling, or under-runs during quiet movie scenes
                _maxBufferedMs = Math.Max(300, bufferLatencyMs * 3);
                _bufferedWave = new BufferedWaveProvider(captureFormat, TimeSpan.FromSeconds(5))
                {
                    DiscardOnBufferOverflow = true,
                    ReadFully = true
                };

                // 4. High-Fidelity Sample Provider Pipeline
                ISampleProvider sampleSource = _bufferedWave.ToSampleProvider();

                // Surround-to-Stereo Cinema Downmixing (Preserves Center Dialogue and Subwoofer LFE Bass)
                if (sampleSource.WaveFormat.Channels != 2)
                {
                    sampleSource = new SurroundToStereoSampleProvider(sampleSource);
                }

                // Bit-Perfect Pass-Through vs Sinc Resampling
                bool isResampled = false;
                if (sampleSource.WaveFormat.SampleRate != targetFormat.SampleRate)
                {
                    sampleSource = new WdlResamplingSampleProvider(sampleSource, targetFormat.SampleRate);
                    isResampled = true;
                }

                // Phase-aligned Latency Delay Synchronizer with anti-clipping protection
                _delayProvider = new DelaySampleProvider(sampleSource, maxDelayMs: 1000);
                _delayProvider.SetDelayMs(syncDelayMs);

                // Volume multiplier with smooth digital gain
                _volumeProvider = new VolumeSampleProvider(_delayProvider)
                {
                    Volume = secondaryVolume
                };

                ISampleProvider finalSampleProvider = _volumeProvider;
                if (targetFormat.Channels == 1)
                {
                    finalSampleProvider = new StereoToMonoSampleProvider(finalSampleProvider);
                }

                // Determine whether target output prefers 32-bit IEEE Float or 16-bit PCM
                bool targetPrefersFloat = targetFormat.Encoding == WaveFormatEncoding.IeeeFloat ||
                                          (targetFormat is WaveFormatExtensible ext && ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);

                IWaveProvider finalWaveProvider;
                int outputBits;
                if (targetPrefersFloat)
                {
                    finalWaveProvider = finalSampleProvider.ToWaveProvider();
                    outputBits = 32;
                }
                else
                {
                    finalWaveProvider = finalSampleProvider.ToWaveProvider16();
                    outputBits = 16;
                }

                int sampleRate = finalSampleProvider.WaveFormat.SampleRate;
                int channels = finalSampleProvider.WaveFormat.Channels;
                int internalKbps = (sampleRate * outputBits * channels) / 1000;
                StreamDetails = $"{sampleRate:N0} Hz | {outputBits}-Bit {(channels == 1 ? "Mono" : "Stereo")} | ~{internalKbps:N0} kbps Lossless Internal | {(isResampled ? "Sinc Resampled" : "Bit-Perfect Pass-Through")}";

                // 5. Initialize WASAPI Output on Secondary Device with stable Bluetooth buffer
                _output = new WasapiOut(_secondaryDevice, AudioClientShareMode.Shared, false, bufferLatencyMs);
                _output.Init(finalWaveProvider);

                // 6. Connect capture events
                _capture.DataAvailable += OnCaptureDataAvailable;
                _capture.RecordingStopped += OnCaptureStopped;

                // 7. Start streaming
                _output.Play();
                _capture.StartRecording();

                State = AudioEngineState.Streaming;
                StateChanged?.Invoke(State);
            }
            catch (Exception ex)
            {
                LastErrorMessage = ex.Message;
                State = AudioEngineState.Error;
                StateChanged?.Invoke(State);
                ErrorOccurred?.Invoke($"Audio stream error: {ex.Message}");
                Stop();
            }
        }

        private void OnCaptureDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (_bufferedWave == null || e.BytesRecorded == 0) return;

            // Prevent hardware clock drift between independent Bluetooth devices from accumulating latency
            if (_bufferedWave.BufferedDuration.TotalMilliseconds > _maxBufferedMs)
            {
                _bufferedWave.ClearBuffer();
            }

            // Add raw bytes to buffer
            _bufferedWave.AddSamples(e.Buffer, 0, e.BytesRecorded);

            // Compute peak amplitude for visual meter
            float maxSample = 0f;
            var format = _capture?.WaveFormat;
            if (format != null)
            {
                bool isFloat32 = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                                 (format is WaveFormatExtensible wfe && wfe.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
                if (isFloat32 && format.BitsPerSample == 32)
                {
                    int sampleCount = e.BytesRecorded / 4;
                    for (int i = 0; i < sampleCount; i++)
                    {
                        float sample = Math.Abs(BitConverter.ToSingle(e.Buffer, i * 4));
                        if (sample > maxSample) maxSample = sample;
                    }
                }
                else if (format.BitsPerSample == 16)
                {
                    int sampleCount = e.BytesRecorded / 2;
                    for (int i = 0; i < sampleCount; i++)
                    {
                        short sample = BitConverter.ToInt16(e.Buffer, i * 2);
                        float abs = Math.Abs(sample / 32768f);
                        if (abs > maxSample) maxSample = abs;
                    }
                }
            }

            lock (_peakLock)
            {
                if (maxSample > _peakPrimary) _peakPrimary = maxSample;
                float secPeak = maxSample * (_volumeProvider?.Volume ?? 1.0f);
                if (secPeak > _peakSecondary) _peakSecondary = secPeak;
            }
        }

        private void OnCaptureStopped(object? sender, StoppedEventArgs e)
        {
            if (e.Exception != null && State == AudioEngineState.Streaming)
            {
                LastErrorMessage = e.Exception.Message;
                State = AudioEngineState.Error;
                StateChanged?.Invoke(State);
                ErrorOccurred?.Invoke(e.Exception.Message);
            }
        }

        public void SetSecondaryVolume(float volume)
        {
            if (_volumeProvider != null)
            {
                _volumeProvider.Volume = Math.Clamp(volume, 0f, 2.0f);
            }
        }

        public void SetSyncDelayMs(int delayMs)
        {
            _delayProvider?.SetDelayMs(delayMs);
        }

        public void Stop()
        {
            try
            {
                if (_capture != null)
                {
                    _capture.DataAvailable -= OnCaptureDataAvailable;
                    _capture.RecordingStopped -= OnCaptureStopped;
                    _capture.StopRecording();
                    _capture.Dispose();
                    _capture = null;
                }
            }
            catch { }

            try
            {
                if (_output != null)
                {
                    _output.Stop();
                    _output.Dispose();
                    _output = null;
                }
            }
            catch { }

            _bufferedWave?.ClearBuffer();
            _bufferedWave = null;
            _volumeProvider = null;
            _delayProvider = null;

            if (State != AudioEngineState.Error)
            {
                State = AudioEngineState.Stopped;
                StateChanged?.Invoke(State);
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
