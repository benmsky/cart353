using UnityEngine;

namespace HollowGlow
{
    // mining sounds, all made in code from sine waves + noise
    // a few variations of each, made once the first time they're needed
    // + the water drip, cut out of a real cave recording (Resources/Audio/CaveDrips)
    public static class Sfx
    {
        private const int Rate = 44100;
        private static AudioClip[] _swing, _clink, _chip, _tap, _shatter, _tink, _chirp, _fill, _grow, _bloom;
        private static AudioClip _pour;
        private static System.Random _rng = new System.Random();
        private static AudioClip _drip;
        private static bool _dripFound;

        // make everything up front so the first shatter doesn't hitch
        public static void Warm()
        {
            Pick(ref _swing, 3, MakeSwing);
            Pick(ref _clink, 4, MakeClink);
            Pick(ref _chip, 4, MakeChip);
            Pick(ref _tap, 3, MakeTap);
            Pick(ref _shatter, 2, MakeShatter);
            Pick(ref _tink, 3, MakeTink);
            Pick(ref _chirp, 5, MakeChirp);
            Pick(ref _fill, 2, MakeFill);
            Pick(ref _grow, 3, MakeGrow);
            Pick(ref _bloom, 1, MakeBloom);
            PourLoop();
            DripClip();
        }

        // drop landing in a pool. the clip already has the cave's echo in it, so skip our reverb
        public static void Drip(Vector3 at)
        {
            AudioClip clip = DripClip();
            if (clip == null) return;
            var go = new GameObject("Sound Drip");
            go.transform.position = at;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Random.Range(0.55f, 0.85f);
            source.pitch = Random.Range(0.94f, 1.06f);
            source.spatialBlend = 1f;
            source.minDistance = 1.5f;
            source.maxDistance = 25f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.bypassReverbZones = true;
            source.Play();
            Object.Destroy(go, clip.length / source.pitch + 0.1f);
        }

        // finds the cleanest single drip in the recording and cuts it out with its echo tail
        private static AudioClip DripClip()
        {
            if (_dripFound) return _drip;
            var recording = Resources.Load<AudioClip>("Audio/CaveDrips");
            if (recording == null)
            {
                _dripFound = true;
                return null;
            }
            if (recording.loadState != AudioDataLoadState.Loaded)
            {
                recording.LoadAudioData();
                if (recording.loadState != AudioDataLoadState.Loaded) return null; // still loading, try next drop
            }
            _dripFound = true;

            // down to mono
            int channels = recording.channels;
            var raw = new float[recording.samples * channels];
            if (!recording.GetData(raw, 0)) return null;
            var mono = new float[recording.samples];
            for (int i = 0; i < mono.Length; i++)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++) sum += raw[i * channels + c];
                mono[i] = sum / channels;
            }
            _drip = CutDrip(mono, recording.frequency);
            return _drip;
        }

        // loudness in 5ms steps, overall + just the high end (sample to sample change ~ crude high pass)
        // a real drip = sharp high plip that dies fast. background hiss (the "fan") just sits there, so it loses
        private static AudioClip CutDrip(float[] mono, int rate)
        {
            int window = rate / 200;
            int frames = mono.Length / window;
            if (frames < 100) return null;
            var level = new float[frames];
            var bite = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float sum = 0, high = 0;
                for (int i = 0; i < window; i++)
                {
                    int s = f * window + i;
                    float v = mono[s];
                    float d = s > 0 ? v - mono[s - 1] : 0;
                    sum += v * v;
                    high += d * d;
                }
                level[f] = Mathf.Sqrt(sum / window);
                bite[f] = Mathf.Sqrt(high / window);
            }

            // background level = quiet end of the recording (20th percentile)
            var sorted = (float[])level.Clone();
            System.Array.Sort(sorted);
            float floor = Mathf.Max(sorted[frames / 5], 1e-5f);
            var sortedBite = (float[])bite.Clone();
            System.Array.Sort(sortedBite);
            float biteFloor = Mathf.Max(sortedBite[frames / 5], 1e-6f);

            const int tailFrames = 320; // 1.6s
            int best = -1;
            float bestScore = 0;
            int lastPeak = -1000;
            // backup if nothing passes every check: just the sharpest fast-dying peak
            int loose = -1;
            float looseScore = 0;
            for (int f = 20; f < frames - tailFrames; f++)
            {
                // a peak: louder than everything 100ms either side, and way above the hiss
                if (level[f] < floor * 8f) continue;
                bool peak = true;
                for (int i = Mathf.Max(0, f - 20); i <= Mathf.Min(frames - 1, f + 20) && peak; i++)
                    if (level[i] > level[f]) peak = false;
                if (!peak) continue;

                // how fast it hit: from quiet to peak in under ~15ms
                float before = 0;
                for (int i = f - 20; i < f - 3; i++) before += level[i];
                before /= 17f;
                float attack = level[f] / (before + floor);
                // how fast it dies: 100ms later it should be way down
                float decay = level[f] / (level[Mathf.Min(frames - 1, f + 20)] + floor * 0.5f);
                // how much high end at the hit compared to the hiss
                float sharp = bite[f] / biteFloor;
                // nothing else loud while its echo rings out
                bool clean = true;
                for (int i = f + 25; i < f + tailFrames && clean; i++)
                    if (level[i] > level[f] * 0.45f) clean = false;
                float rough = attack * decay * Mathf.Sqrt(sharp);
                if (rough > looseScore)
                {
                    looseScore = rough;
                    loose = f;
                }
                if (attack < 3f || decay < 2.5f || !clean) continue;

                float score = attack * decay * Mathf.Sqrt(sharp) * (level[f] / floor);
                if (f - lastPeak > 20 && score > bestScore)
                {
                    bestScore = score;
                    best = f;
                }
                lastPeak = f;
            }
            if (best < 0) best = loose;
            if (best < 0) return null;

            // back up to where the hit starts rising out of the hiss
            int startFrame = best;
            while (startFrame > best - 6 && level[startFrame - 1] > floor * 2f) startFrame--;
            int start = Mathf.Max(0, startFrame * window - rate / 200);
            int length = Mathf.Min(tailFrames * window, mono.Length - start);
            var data = new float[length];
            System.Array.Copy(mono, start, data, 0, length);

            // hiss gate: anything near the background level gets pulled down to silence,
            // the drip + the louder echoes stay. smoothed so it doesn't chatter
            float gain = 0;
            float follow = 0;
            float attackRate = 1f - Mathf.Exp(-1f / (rate * 0.001f));
            float releaseRate = 1f - Mathf.Exp(-1f / (rate * 0.08f));
            for (int i = 0; i < length; i++)
            {
                float a = Mathf.Abs(data[i]);
                follow += (a - follow) * (a > follow ? attackRate : 1f - Mathf.Exp(-1f / (rate * 0.02f)));
                float open = Mathf.Clamp01((follow - floor * 2.5f) / (floor * 6f));
                gain += (open - gain) * (open > gain ? attackRate : releaseRate);
                data[i] *= gain;
            }

            // quick fade in, smooth fade out over the echo
            int fadeIn = rate / 400;
            for (int i = 0; i < Mathf.Min(fadeIn, length); i++) data[i] *= (float)i / fadeIn;
            int fadeOutStart = (int)(length * 0.5f);
            for (int i = fadeOutStart; i < length; i++)
            {
                float k = 1f - (float)(i - fadeOutStart) / (length - fadeOutStart);
                data[i] *= k * k;
            }
            float max = 0;
            foreach (float d in data) max = Mathf.Max(max, Mathf.Abs(d));
            if (max > 0)
                for (int i = 0; i < length; i++) data[i] *= 0.9f / max;
            AudioClip clip = AudioClip.Create("Drip", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static void Swing(Vector3 at) => Play(Pick(ref _swing, 3, MakeSwing), at, 0.35f, 0.2f);
        public static void Clink(Vector3 at) => Play(Pick(ref _clink, 4, MakeClink), at, 0.55f);
        public static void Chip(Vector3 at) => Play(Pick(ref _chip, 4, MakeChip), at, 0.7f);
        public static void Tap(Vector3 at) => Play(Pick(ref _tap, 3, MakeTap), at, 0.45f);
        public static void Shatter(Vector3 at) => Play(Pick(ref _shatter, 2, MakeShatter), at, 0.9f);
        public static void Tink(Vector3 at) => Play(Pick(ref _tink, 3, MakeTink), at, 0.4f);
        public static void Fill(Vector3 at) => Play(Pick(ref _fill, 2, MakeFill), at, 0.6f, 0.3f);
        public static void Grow(Vector3 at) => Play(Pick(ref _grow, 3, MakeGrow), at, 0.5f);
        public static void Bloom(Vector3 at) => Play(Pick(ref _bloom, 1, MakeBloom), at, 0.7f);

        // looping trickle for the watering can, the can hand plays it on its own source
        public static AudioClip PourLoop()
        {
            if (_pour != null) return _pour;
            const float length = 2f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(800);
            float low = 0, high = 0, previous = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                // band passed noise = running water
                low += (Noise(rng) - low) * 0.35f;
                high = 0.97f * (high + low - previous);
                previous = low;
                // little bubbly wobble on top, whole number of cycles so it loops clean
                float wobble = 0.75f + 0.15f * Mathf.Sin(t * Mathf.PI * 2f * 7f) + 0.1f * Mathf.Sin(t * Mathf.PI * 2f * 13f);
                data[i] = high * wobble;
            }
            // little glassy twinkles sprinkled through it, none in the crossfade bit so the loop stays clean
            int blendLength = Rate / 5;
            for (int k = 0; k < 14; k++)
            {
                int start = blendLength + rng.Next(data.Length - blendLength * 2 - Rate / 6);
                float hz = 3200f + (float)rng.NextDouble() * 3000f;
                float loud = 0.25f + (float)rng.NextDouble() * 0.2f;
                for (int i = 0; i < Rate / 6; i++)
                {
                    float t = (float)i / Rate;
                    data[start + i] += (Partial(t, hz, 0.04f) + 0.4f * Partial(t, hz * 2.32f, 0.025f)) * loud;
                }
            }
            // crossfade the last 0.2s into the start so the loop has no click
            int blend = Rate / 5;
            for (int i = 0; i < blend; i++)
            {
                float k = (float)i / blend;
                data[i] = data[i] * k + data[data.Length - blend + i] * (1f - k);
            }
            var trimmed = new float[data.Length - blend];
            System.Array.Copy(data, trimmed, trimmed.Length);
            // not through Clip(), its end fade would put a gap in the loop
            float peak = 0;
            foreach (float d in trimmed) peak = Mathf.Max(peak, Mathf.Abs(d));
            if (peak > 0)
                for (int i = 0; i < trimmed.Length; i++) trimmed[i] *= 0.9f / peak;
            _pour = AudioClip.Create("Pour", trimmed.Length, 1, Rate, false);
            _pour.SetData(trimmed, 0);
            return _pour;
        }

        public static void Chirp(Vector3 at, float volume) => Play(Pick(ref _chirp, 5, MakeChirp), at, volume, 0.95f);

        // random variation, makes the set on first use
        private static AudioClip Pick(ref AudioClip[] set, int count, System.Func<int, AudioClip> make)
        {
            if (set == null || set[0] == null)
            {
                set = new AudioClip[count];
                for (int i = 0; i < count; i++) set[i] = make(i);
            }
            return set[_rng.Next(set.Length)];
        }

        // one shot sound in the world, slightly random pitch so repeats don't sound copy pasted
        private static void Play(AudioClip clip, Vector3 at, float volume, float spatial = 0.85f)
        {
            var go = new GameObject("Sound " + clip.name);
            go.transform.position = at;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.pitch = Random.Range(0.93f, 1.07f);
            source.spatialBlend = spatial;
            source.minDistance = 2f;
            source.maxDistance = 35f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.Play();
            Object.Destroy(go, clip.length / source.pitch + 0.1f);
        }

        // whoosh: noise through a filter that opens then closes, swelling in and out
        private static AudioClip MakeSwing(int variant)
        {
            float length = 0.28f + variant * 0.03f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(100 + variant);
            float low = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / data.Length;
                float cutoff = Mathf.Lerp(0.02f, 0.18f, Mathf.Sin(t * Mathf.PI)); // filter sweep
                low += (Noise(rng) - low) * cutoff;
                data[i] = low * Mathf.Pow(Mathf.Sin(t * Mathf.PI), 2f) * 1.6f;
            }
            return Clip("Swing", data);
        }

        // pick on rock: short metallic ring + a dull thud + a click
        private static AudioClip MakeClink(int variant)
        {
            float length = 0.35f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(200 + variant);
            float baseHz = 820f + variant * 90f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                float ring = Partial(t, baseHz, 0.06f) + 0.6f * Partial(t, baseHz * 2.76f, 0.04f) + 0.35f * Partial(t, baseHz * 5.4f, 0.025f);
                float thud = Mathf.Sin(t * 2f * Mathf.PI * 110f) * Mathf.Exp(-t / 0.05f);
                float click = Noise(rng) * Mathf.Exp(-t / 0.004f);
                data[i] = ring * 0.4f + thud * 0.5f + click * 0.6f;
            }
            return Clip("Clink", data);
        }

        // glassy chime: out of tune partials (that's what makes it sound like glass), bright click at the start
        private static AudioClip MakeChip(int variant)
        {
            float length = 0.9f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(300 + variant);
            float baseHz = 1700f + variant * 260f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                data[i] = Chime(t, baseHz) * 0.5f + Noise(rng) * Mathf.Exp(-t / 0.006f) * 0.5f;
            }
            return Clip("Chip", data);
        }

        // hitting an already broken stump: lower, shorter, duller chime
        private static AudioClip MakeTap(int variant)
        {
            float length = 0.4f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(400 + variant);
            float baseHz = 1100f + variant * 150f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                data[i] = (Partial(t, baseHz, 0.09f) + 0.4f * Partial(t, baseHz * 2.32f, 0.05f)) * 0.45f
                          + Noise(rng) * Mathf.Exp(-t / 0.005f) * 0.4f;
            }
            return Clip("Tap", data);
        }

        // whole cluster breaking: a dozen chimes tumbling over each other + crunch + low thump
        private static AudioClip MakeShatter(int variant)
        {
            float length = 1.6f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(500 + variant);
            int chimes = 12;
            var starts = new float[chimes];
            var pitches = new float[chimes];
            var loud = new float[chimes];
            for (int c = 0; c < chimes; c++)
            {
                // most right at the start, a few trickling after like falling bits
                starts[c] = Mathf.Pow((float)rng.NextDouble(), 2f) * 0.45f;
                pitches[c] = Mathf.Lerp(1400f, 3600f, (float)rng.NextDouble());
                loud[c] = Mathf.Lerp(0.25f, 0.6f, (float)rng.NextDouble());
            }
            float low = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                float sum = 0;
                for (int c = 0; c < chimes; c++)
                    if (t >= starts[c]) sum += Chime(t - starts[c], pitches[c]) * loud[c];
                low += (Noise(rng) - low) * 0.25f;
                float crunch = low * Mathf.Exp(-t / 0.09f) * 1.4f;
                float thump = Mathf.Sin(t * 2f * Mathf.PI * 70f) * Mathf.Exp(-t / 0.12f);
                data[i] = sum * 0.35f + crunch * 0.5f + thump * 0.45f;
            }
            return Clip("Shatter", data);
        }

        // thrown shard sticking in: tiny high glass tink
        private static AudioClip MakeTink(int variant)
        {
            float length = 0.35f;
            var data = new float[(int)(Rate * length)];
            var rng = new System.Random(600 + variant);
            float baseHz = 2800f + variant * 400f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                data[i] = (Partial(t, baseHz, 0.07f) + 0.5f * Partial(t, baseHz * 2.32f, 0.04f)) * 0.4f
                          + Noise(rng) * Mathf.Exp(-t / 0.003f) * 0.35f;
            }
            return Clip("Tink", data);
        }

        // scooping water: a few glugs, each a bubble popping up in pitch
        private static AudioClip MakeFill(int variant)
        {
            var rng = new System.Random(900 + variant);
            float length = 0.95f;
            var data = new float[(int)(Rate * length)];
            for (int g = 0; g < 4; g++)
            {
                int start = (int)((0.04f + g * 0.13f + (float)rng.NextDouble() * 0.03f) * Rate);
                float from = 180f + (float)rng.NextDouble() * 80f;
                float to = from * 2.4f;
                int count = (int)(0.09f * Rate);
                float phase = 0;
                for (int i = 0; i < count && start + i < data.Length; i++)
                {
                    float k = (float)i / count;
                    phase += Mathf.Lerp(from, to, k * k) / Rate * Mathf.PI * 2f;
                    data[start + i] += Mathf.Sin(phase) * Mathf.Sin(k * Mathf.PI) * (1f - g * 0.15f);
                }
            }
            // sparkly little chime once it's full
            float[] notes = variant == 0 ? new[] { 1568f, 2093f, 2637f } : new[] { 1760f, 2349f, 2960f };
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)((0.5f + n * 0.05f) * Rate);
                for (int i = start; i < data.Length; i++)
                    data[i] += Partial((float)(i - start) / Rate, notes[n], 0.12f) * 0.35f;
            }
            return Clip("Fill", data);
        }

        // flower grows a step: soft three note rising chime
        private static AudioClip MakeGrow(int variant)
        {
            float[] notes = variant == 0 ? new[] { 523f, 659f, 784f } : variant == 1 ? new[] { 587f, 740f, 880f } : new[] { 494f, 622f, 740f };
            var data = new float[(int)(Rate * 1.4f)];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(n * 0.12f * Rate);
                for (int i = start; i < data.Length; i++)
                {
                    float t = (float)(i - start) / Rate;
                    data[i] += (Partial(t, notes[n], 0.5f) + 0.3f * Partial(t, notes[n] * 2f, 0.3f)) * 0.3f;
                }
            }
            return Clip("Grow", data);
        }

        // full bloom: a shimmering chord + sparkly high pips
        private static AudioClip MakeBloom(int variant)
        {
            var data = new float[(int)(Rate * 2.4f)];
            var rng = new System.Random(1000 + variant);
            float[] chord = { 392f, 494f, 587f, 784f, 988f };
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                float sum = 0;
                for (int n = 0; n < chord.Length; n++)
                {
                    float start = n * 0.06f;
                    if (t >= start) sum += Chime(t - start, chord[n]) * 0.25f;
                }
                data[i] = sum;
            }
            for (int s = 0; s < 10; s++)
            {
                int start = (int)((0.2f + (float)rng.NextDouble() * 1.2f) * Rate);
                float hz = 2500f + (float)rng.NextDouble() * 2500f;
                for (int i = start; i < Mathf.Min(data.Length, start + Rate / 3); i++)
                    data[i] += Partial((float)(i - start) / Rate, hz, 0.06f) * 0.15f;
            }
            return Clip("Bloom", data);
        }

        // rock footsteps, a few variations, made once
        private static AudioClip[] _rockSteps;

        public static AudioClip[] RockSteps()
        {
            if (_rockSteps != null && _rockSteps[0] != null) return _rockSteps;
            _rockSteps = new AudioClip[6];
            for (int v = 0; v < _rockSteps.Length; v++) _rockSteps[v] = MakeRockStep(v);
            return _rockSteps;
        }

        // boot on rock: dull thud + a scuff of grit + a couple of tiny pebble clicks
        private static AudioClip MakeRockStep(int variant)
        {
            var rng = new System.Random(1100 + variant);
            var data = new float[(int)(Rate * 0.28f)];
            float thudHz = 95f + (float)rng.NextDouble() * 50f;
            float low = 0, previous = 0, high = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate;
                float thud = Mathf.Sin(t * Mathf.PI * 2f * thudHz) * Mathf.Exp(-t / 0.035f);
                low += (Noise(rng) - low) * 0.08f;
                float scuff = low * Mathf.Exp(-t / 0.06f) * 2.2f;
                // gritty: high noise in random little grains
                high = 0.6f * (high + Noise(rng) - previous);
                previous = high;
                float grit = high * Mathf.Exp(-t / 0.025f) * (rng.NextDouble() < 0.3 ? 1f : 0.25f);
                data[i] = thud * 0.7f + scuff * 0.5f + grit * 0.35f;
            }
            for (int c = 0; c < 2 + rng.Next(2); c++)
            {
                int start = (int)((0.02f + (float)rng.NextDouble() * 0.12f) * Rate);
                float hz = 2200f + (float)rng.NextDouble() * 2500f;
                for (int i = start; i < Mathf.Min(data.Length, start + Rate / 40); i++)
                    data[i] += Partial((float)(i - start) / Rate, hz, 0.006f) * 0.25f;
            }
            return Clip("Rock Step", data);
        }

        // cuts single footsteps out of a recording of someone walking: every sharp jump out of the background is a step
        // keeps up to `max` of the clearest ones, each `length` seconds with a fade out
        public static System.Collections.Generic.List<AudioClip> CutSteps(AudioClip recording, float length, int max)
        {
            var steps = new System.Collections.Generic.List<AudioClip>();
            if (recording == null) return steps;
            if (recording.loadState != AudioDataLoadState.Loaded) recording.LoadAudioData();
            if (recording.loadState != AudioDataLoadState.Loaded) return steps;
            int channels = recording.channels, rate = recording.frequency;
            var raw = new float[recording.samples * channels];
            if (!recording.GetData(raw, 0)) return steps;
            var mono = new float[recording.samples];
            for (int i = 0; i < mono.Length; i++)
            {
                float sum = 0;
                for (int c = 0; c < channels; c++) sum += raw[i * channels + c];
                mono[i] = sum / channels;
            }

            // loudness in 5ms steps + the background level (quiet fifth of the recording)
            int window = rate / 200;
            int frames = mono.Length / window;
            if (frames < 40) return steps;
            var level = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float sum = 0;
                for (int i = 0; i < window; i++)
                {
                    float v = mono[f * window + i];
                    sum += v * v;
                }
                level[f] = Mathf.Sqrt(sum / window);
            }
            var sorted = (float[])level.Clone();
            System.Array.Sort(sorted);
            float floor = Mathf.Max(sorted[frames / 5], 1e-5f);

            // peaks: loudest thing 60ms either side, well above the background, at least 200ms apart
            int lengthFrames = (int)(length * 200f);
            var peaks = new System.Collections.Generic.List<(int frame, float loud)>();
            for (int f = 12; f < frames - lengthFrames; f++)
            {
                if (level[f] < floor * 4f) continue;
                bool top = true;
                for (int i = f - 12; i <= f + 12 && top; i++) if (level[i] > level[f]) top = false;
                if (!top) continue;
                if (peaks.Count > 0 && f - peaks[peaks.Count - 1].frame < 40) continue;
                peaks.Add((f, level[f]));
            }
            peaks.Sort((a, b) => b.loud.CompareTo(a.loud));

            for (int p = 0; p < Mathf.Min(max, peaks.Count); p++)
            {
                // back up to where it rises out of the background
                int startFrame = peaks[p].frame;
                while (startFrame > peaks[p].frame - 6 && startFrame > 0 && level[startFrame - 1] > floor * 2f) startFrame--;
                int start = Mathf.Max(0, startFrame * window - rate / 200);
                int count = Mathf.Min((int)(length * rate), mono.Length - start);
                var data = new float[count];
                System.Array.Copy(mono, start, data, 0, count);
                int fadeIn = rate / 500;
                for (int i = 0; i < Mathf.Min(fadeIn, count); i++) data[i] *= (float)i / fadeIn;
                int fadeOut = (int)(count * 0.6f);
                for (int i = fadeOut; i < count; i++)
                {
                    float k = 1f - (float)(i - fadeOut) / (count - fadeOut);
                    data[i] *= k * k;
                }
                float peak = 0;
                foreach (float d in data) peak = Mathf.Max(peak, Mathf.Abs(d));
                if (peak > 0)
                    for (int i = 0; i < count; i++) data[i] *= 0.9f / peak;
                AudioClip clip = AudioClip.Create("Step", count, 1, rate, false);
                clip.SetData(data, 0);
                steps.Add(clip);
            }
            return steps;
        }

        // bat chirp: 2-4 tiny pips, each a quick high sweep downward
        private static AudioClip MakeChirp(int variant)
        {
            var rng = new System.Random(700 + variant);
            int pips = 2 + rng.Next(3);
            float gap = 0.045f + (float)rng.NextDouble() * 0.04f;
            float pipLength = 0.022f + (float)rng.NextDouble() * 0.012f;
            float length = pips * gap + 0.05f;
            var data = new float[(int)(Rate * length)];
            for (int p = 0; p < pips; p++)
            {
                float top = 8500f + (float)rng.NextDouble() * 2500f;
                float bottom = top * (0.5f + (float)rng.NextDouble() * 0.15f);
                int start = (int)(p * gap * Rate);
                int count = (int)(pipLength * Rate);
                float phase = 0;
                for (int i = 0; i < count && start + i < data.Length; i++)
                {
                    float k = (float)i / count;
                    float hz = Mathf.Lerp(top, bottom, k);
                    phase += hz / Rate * Mathf.PI * 2f;
                    float shape = Mathf.Sin(k * Mathf.PI);
                    data[start + i] += (Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f)) * shape * shape * (1f - p * 0.15f);
                }
            }
            return Clip("Chirp", data);
        }

        // glass bell: partial ratios that aren't whole numbers, high ones die faster
        private static float Chime(float t, float baseHz) =>
            Partial(t, baseHz, 0.35f) + 0.6f * Partial(t, baseHz * 2.32f, 0.22f) + 0.4f * Partial(t, baseHz * 4.25f, 0.12f)
            + 0.25f * Partial(t, baseHz * 6.63f, 0.07f);

        // one sine that dies away
        private static float Partial(float t, float hz, float decay) => Mathf.Sin(t * 2f * Mathf.PI * hz) * Mathf.Exp(-t / decay);

        private static float Noise(System.Random rng) => (float)rng.NextDouble() * 2f - 1f;

        private static AudioClip Clip(string name, float[] data)
        {
            // keep it from clipping
            float peak = 0;
            foreach (float d in data) peak = Mathf.Max(peak, Mathf.Abs(d));
            if (peak > 0.95f)
                for (int i = 0; i < data.Length; i++) data[i] *= 0.95f / peak;
            // tiny fade at the end so it doesn't pop
            int fade = Mathf.Min(400, data.Length);
            for (int i = 0; i < fade; i++) data[data.Length - 1 - i] *= (float)i / fade;
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
