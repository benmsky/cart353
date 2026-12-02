using UnityEngine;

namespace HollowGlow
{
    // background cave sound (Resources/Audio/CaveAmbience), loops forever
    // fades in once you leave the sunlit cave, back out if you go back to the daylight
    // cleaned up once at load: warmer, the big splash squashed down a bit, seamless loop
    public class CaveAmbience : MonoBehaviour
    {
        private const float Volume = 0.45f;
        private const float FadeTime = 3f;

        // 0 = in the daylight, 1 = in the caves. the cave generator sets this
        public float Depth;

        private AudioSource _source;

        private void Start()
        {
            var recording = Resources.Load<AudioClip>("Audio/CaveAmbience");
            if (recording == null) return;
            _source = gameObject.AddComponent<AudioSource>();
            _source.clip = MakeLoop(recording);
            _source.loop = true;
            _source.volume = 0f;
            _source.spatialBlend = 0f;        // same everywhere, it's the room tone
            _source.bypassReverbZones = true; // already a cave recording, no double echo
            _source.Play();
        }

        private void Update()
        {
            if (_source == null) return;
            _source.volume = Mathf.MoveTowards(_source.volume, Depth * Volume, Volume / FadeTime * Time.deltaTime);
        }

        // cleans up the recording into a loop. falls back to the raw file if it can't read it
        private static AudioClip MakeLoop(AudioClip recording)
        {
            if (recording.loadState != AudioDataLoadState.Loaded) recording.LoadAudioData();
            if (recording.loadState != AudioDataLoadState.Loaded) return recording;
            int channels = recording.channels;
            int rate = recording.frequency;
            int frames = recording.samples;
            var data = new float[frames * channels];
            if (!recording.GetData(data, 0)) return recording;

            // 1. warmer: take the harsh hiss off the top (~6.5kHz) + the muddy rumble off the bottom (~40Hz)
            float lowPass = 1f - Mathf.Exp(-2f * Mathf.PI * 6500f / rate);
            float highPass = Mathf.Exp(-2f * Mathf.PI * 40f / rate);
            for (int c = 0; c < channels; c++)
            {
                float low = 0, high = 0, previous = 0;
                for (int i = c; i < data.Length; i += channels)
                {
                    low += (data[i] - low) * lowPass;
                    high = highPass * (high + low - previous);
                    previous = low;
                    data[i] = high;
                }
            }

            // 2. squash the splash: loudness in 50ms steps, anything way above the usual level gets pulled down
            int window = rate / 20;
            int steps = frames / window + 1;
            var level = new float[steps];
            for (int s = 0; s < steps; s++)
            {
                float sum = 0;
                int count = 0;
                for (int f = s * window; f < Mathf.Min(frames, (s + 1) * window); f++)
                for (int c = 0; c < channels; c++)
                {
                    float v = data[f * channels + c];
                    sum += v * v;
                    count++;
                }
                level[s] = count > 0 ? Mathf.Sqrt(sum / count) : 0;
            }
            var sorted = (float[])level.Clone();
            System.Array.Sort(sorted);
            float usual = Mathf.Max(sorted[steps / 2], 1e-5f);
            float threshold = usual * 2.5f;
            var gain = new float[steps];
            float g = 1f;
            for (int s = 0; s < steps; s++)
            {
                float want = level[s] > threshold ? Mathf.Pow(threshold / level[s], 0.6f) : 1f;
                // clamps down fast, lets go slowly (~0.5s) so it doesn't pump
                g = want < g ? want : Mathf.Lerp(g, want, 0.1f);
                gain[s] = g;
            }
            for (int f = 0; f < frames; f++)
            {
                float step = (float)f / window;
                int a = Mathf.Min((int)step, steps - 1);
                int b = Mathf.Min(a + 1, steps - 1);
                float k = Mathf.Lerp(gain[a], gain[b], step - a);
                for (int c = 0; c < channels; c++) data[f * channels + c] *= k;
            }

            // 3. seamless loop: last 3 seconds crossfade into the start (equal power so the volume doesn't dip)
            int blend = Mathf.Min(rate * 3, frames / 4);
            int loopFrames = frames - blend;
            for (int f = 0; f < blend; f++)
            {
                float t = (float)f / blend;
                float fadeIn = Mathf.Sin(t * Mathf.PI * 0.5f);
                float fadeOut = Mathf.Cos(t * Mathf.PI * 0.5f);
                for (int c = 0; c < channels; c++)
                    data[f * channels + c] = data[f * channels + c] * fadeIn + data[(loopFrames + f) * channels + c] * fadeOut;
            }

            // 4. level it
            float peak = 0;
            for (int i = 0; i < loopFrames * channels; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            float scale = peak > 0 ? 0.85f / peak : 1f;

            // into a new clip a second at a time (keeps the extra memory small)
            AudioClip loop = AudioClip.Create("Cave Ambience Loop", loopFrames, channels, rate, false);
            var chunk = new float[rate * channels];
            for (int start = 0; start < loopFrames; start += rate)
            {
                int length = Mathf.Min(rate, loopFrames - start);
                if (length * channels != chunk.Length) chunk = new float[length * channels];
                for (int i = 0; i < length * channels; i++) chunk[i] = data[start * channels + i] * scale;
                loop.SetData(chunk, start);
            }
            Resources.UnloadAsset(recording); // free the original, only the loop's needed now
            return loop;
        }
    }
}
