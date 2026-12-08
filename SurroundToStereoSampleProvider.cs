using System;
using System.Buffers;
using NAudio.Wave;

namespace DuoAudio
{
    /// <summary>
    /// Intelligently downmixes 5.1 / 7.1 surround movie audio into high-fidelity stereo headphones
    /// using standard ITU-R cinema downmixing coefficients.
    /// Preserves center channel dialogue and subwoofer LFE bass impact.
    /// </summary>
    public class SurroundToStereoSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly WaveFormat _waveFormat;
        private readonly int _srcChannels;

        public WaveFormat WaveFormat => _waveFormat;

        public SurroundToStereoSampleProvider(ISampleProvider source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _srcChannels = source.WaveFormat.Channels;
            _waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 2);
        }

        public int Read(Span<float> buffer)
        {
            if (_srcChannels == 2)
            {
                return _source.Read(buffer);
            }

            int outPairs = buffer.Length / 2;
            int srcNeeded = outPairs * _srcChannels;
            float[] temp = ArrayPool<float>.Shared.Rent(srcNeeded);

            try
            {
                int read = _source.Read(temp.AsSpan(0, srcNeeded));
                int validOutPairs = read / _srcChannels;

                for (int p = 0; p < validOutPairs; p++)
                {
                    int srcIdx = p * _srcChannels;
                    float fl = temp[srcIdx];
                    float fr = temp[srcIdx + 1];

                    if (_srcChannels >= 6) // 5.1 / 7.1 Surround (L, R, C, LFE, Ls, Rs, ...)
                    {
                        float center = temp[srcIdx + 2];
                        float lfe = temp[srcIdx + 3];
                        float ls = temp[srcIdx + 4];
                        float rs = temp[srcIdx + 5];

                        // ITU-R standard cinema fold-down with clear dialogue and rich bass
                        float leftDownmix = (fl + 0.707f * center + 0.707f * ls + 0.5f * lfe) * 0.72f;
                        float rightDownmix = (fr + 0.707f * center + 0.707f * rs + 0.5f * lfe) * 0.72f;

                        buffer[p * 2] = Math.Clamp(leftDownmix, -1.0f, 1.0f);
                        buffer[p * 2 + 1] = Math.Clamp(rightDownmix, -1.0f, 1.0f);
                    }
                    else if (_srcChannels == 1) // Mono to stereo
                    {
                        buffer[p * 2] = fl;
                        buffer[p * 2 + 1] = fl;
                    }
                    else
                    {
                        buffer[p * 2] = fl;
                        buffer[p * 2 + 1] = fr;
                    }
                }

                return validOutPairs * 2;
            }
            finally
            {
                ArrayPool<float>.Shared.Return(temp);
            }
        }
    }
}
