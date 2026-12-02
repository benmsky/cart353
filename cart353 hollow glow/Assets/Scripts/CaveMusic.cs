using UnityEngine;

namespace HollowGlow
{
    // one faint looping music track (from Resources), faded in/out by whatever sets Level
    // used for the special room music + the spawn cave music. each track gets its own child object
    // so its filter only touches it. keeps playing silently when faded out, so it picks up where it left off
    public class CaveMusic : MonoBehaviour
    {
        private const float FadeIn = 3f;
        private const float FadeOut = 4f;
        private const float SeamFade = 4f; // dips out + back in around the loop point so it doesn't jump

        // 0-1, how much it should be playing right now. the cave generator sets this every frame
        public float Level;

        private string _clip;
        private float _volume;
        private float _lowPass;
        private AudioSource _source;
        private float _shown;

        // lowPass = cut everything above this many Hz (0 = leave it), softens it so it sits in the background
        public static CaveMusic Add(Transform parent, string clip, float volume, float lowPass = 0f)
        {
            var music = new GameObject("Music " + clip).AddComponent<CaveMusic>();
            music.transform.SetParent(parent, false);
            music._clip = clip;
            music._volume = volume;
            music._lowPass = lowPass;
            return music;
        }

        private void Start()
        {
            var song = Resources.Load<AudioClip>(_clip);
            if (song == null) return;
            _source = gameObject.AddComponent<AudioSource>();
            _source.clip = song;
            _source.loop = true;
            _source.volume = 0f;
            _source.spatialBlend = 0f;        // just music, not coming from anywhere
            _source.bypassReverbZones = true; // the cave echo would muddy it
            if (_lowPass > 0f)
            {
                var filter = gameObject.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = _lowPass;
                filter.lowpassResonanceQ = 1f;
            }
            _source.Play();
        }

        private void Update()
        {
            if (_source == null) return;
            float target = Mathf.Clamp01(Level);
            _shown = Mathf.MoveTowards(_shown, target, Time.deltaTime / (target > _shown ? FadeIn : FadeOut));
            // quiet near the very end and very start of the clip so the loop seam isn't a hard cut
            float time = _source.time;
            float length = _source.clip.length;
            float seam = Mathf.Clamp01(Mathf.Min(time, length - time) / SeamFade);
            _source.volume = _volume * _shown * seam;
        }
    }
}
