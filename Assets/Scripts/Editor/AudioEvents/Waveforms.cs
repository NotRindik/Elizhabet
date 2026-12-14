using System.Collections.Generic;
using UnityEngine;

namespace AudioEvents
{
    public sealed class Waveforms
    {
        private const int Bins = 600;
        private readonly Dictionary<AudioClip, float[]> _cache = new();

        public float[] Get(AudioClip clip)
        {
            if (clip == null)
                return null;
            if (_cache.TryGetValue(clip, out var peaks))
                return peaks;
            peaks = Build(clip);
            _cache[clip] = peaks;
            return peaks;
        }

        private static float[] Build(AudioClip clip)
        {
            var peaks = new float[Bins];
            try
            {
                if (clip.loadState != AudioDataLoadState.Loaded)
                    clip.LoadAudioData();
                int frames = clip.samples;
                int ch = Mathf.Max(1, clip.channels);
                if (frames <= 0 || clip.loadType == AudioClipLoadType.Streaming)
                    return peaks;
                var data = new float[frames * ch];
                if (!clip.GetData(data, 0))
                    return peaks;
                int per = Mathf.Max(1, frames / Bins);
                for (int b = 0; b < Bins; b++)
                {
                    int from = b * frames / Bins;
                    int to = Mathf.Min(frames, from + per);
                    float max = 0f;
                    for (int f = from; f < to; f++)
                        for (int c = 0; c < ch; c++)
                            max = Mathf.Max(max, Mathf.Abs(data[f * ch + c]));
                    peaks[b] = max;
                }
            }
            catch
            {
            }
            return peaks;
        }
    }
}
