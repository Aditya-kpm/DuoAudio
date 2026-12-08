using System;
using NAudio.Wave;

namespace DuoAudio
{
    /// <summary>
    /// Introduces an adjustable millisecond delay to the audio stream to synchronize
    /// headphones with differing Bluetooth latencies.
    /// Strictly guarantees channel-frame alignment and applies anti-clipping protection.
    /// </summary>
    public class DelaySampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly float[] _buffer;
        private int _writePos;
        private int _readPos;
        private int _currentDelaySamples;
        private int _targetDelaySamples;
        private readonly object _lock = new();

        public WaveFormat WaveFormat => _source.WaveFormat;

        public DelaySampleProvider(ISampleProvider source, int maxDelayMs = 1000)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            int maxSamples = (int)((long)WaveFormat.SampleRate * WaveFormat.Channels * maxDelayMs / 1000);
            
            // Align buffer size to channel count
            int channels = Math.Max(1, WaveFormat.Channels);
            maxSamples = Math.Max(maxSamples, 4096);
            maxSamples += (channels - (maxSamples % channels)) % channels;
            
            _buffer = new float[maxSamples];
            _writePos = 0;
            _readPos = 0;
            _currentDelaySamples = 0;
            _targetDelaySamples = 0;
        }

        public void SetDelayMs(int delayMs)
        {
            lock (_lock)
            {
                delayMs = Math.Max(0, delayMs);
                int desiredSamples = (int)((long)WaveFormat.SampleRate * WaveFormat.Channels * delayMs / 1000);
                
                // CRITICAL: Always align to complete channel frames (stereo = 2 samples per frame)
                // If unaligned, Left and Right channels swap or phase-cancel, causing hollow/tinny audio!
                int channels = Math.Max(1, WaveFormat.Channels);
                desiredSamples -= (desiredSamples % channels);
                
                desiredSamples = Math.Min(desiredSamples, _buffer.Length - channels);
                _targetDelaySamples = desiredSamples;
            }
        }

        public int Read(Span<float> buffer)
        {
            lock (_lock)
            {
                int samplesRead = _source.Read(buffer);
                if (samplesRead <= 0) return 0;

                // Adjust delay pointer when slider moves, strictly frame-aligned
                if (_currentDelaySamples != _targetDelaySamples)
                {
                    _currentDelaySamples = _targetDelaySamples;
                    int channels = Math.Max(1, WaveFormat.Channels);
                    int offset = (_writePos - _currentDelaySamples + _buffer.Length) % _buffer.Length;
                    offset -= (offset % channels);
                    _readPos = offset;
                }

                // If no delay is active, apply anti-clipping and pass through
                if (_targetDelaySamples == 0 && _currentDelaySamples == 0)
                {
                    ApplySoftLimiter(buffer[..samplesRead]);
                    return samplesRead;
                }

                for (int i = 0; i < samplesRead; i++)
                {
                    float inputSample = buffer[i];

                    // Write to ring buffer
                    _buffer[_writePos] = inputSample;
                    _writePos = (_writePos + 1) % _buffer.Length;

                    // Read from delay position
                    buffer[i] = _buffer[_readPos];
                    _readPos = (_readPos + 1) % _buffer.Length;
                }

                ApplySoftLimiter(buffer[..samplesRead]);
                return samplesRead;
            }
        }

        /// <summary>
        /// Soft saturation to eliminate harsh digital clipping during explosive movie scenes.
        /// </summary>
        private static void ApplySoftLimiter(Span<float> samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                float s = samples[i];
                if (s > 1.0f)
                {
                    samples[i] = 1.0f - (float)Math.Exp(-(s - 0.5f)) * 0.5f;
                }
                else if (s < -1.0f)
                {
                    samples[i] = -1.0f + (float)Math.Exp(-(-s - 0.5f)) * 0.5f;
                }
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                Array.Clear(_buffer, 0, _buffer.Length);
                _writePos = 0;
                _readPos = 0;
                _currentDelaySamples = _targetDelaySamples;
            }
        }
    }
}
