using UnityEngine;

namespace HollowGlow
{
    // very faint music in the special rooms (glow-worm halls + crystal grottos), Resources/Audio/SpecialMusic
    // keeps playing silently the rest of the time so it picks up where it left off instead of restarting
    public class CaveMusic : MonoBehaviour
    {
        private const float Volume = 0.12f;
        private const float FadeIn = 3f;
        private const float FadeOut = 4f;
        private const float SeamFade = 4f; // dips out + back in around the loop point so it doesn't jump

        // the cave generator sets this
        public bool InSpecialRoom;

        private AudioSource _source;
        private float _level;

        private void Start()
        {
            var song = Resources.Load<AudioClip>("Audio/SpecialMusic");
            if (song == null) return;
            _source = gameObject.AddComponent<AudioSource>();
            _source.clip = song;
            _source.loop = true;
            _source.volume = 0f;
            _source.spatialBlend = 0f;        // just music, not coming from anywhere
            _source.bypassReverbZones = true; // the cave echo would muddy it
            _source.Play();
        }

        private void Update()
        {
            if (_source == null) return;
            _level = Mathf.MoveTowards(_level, InSpecialRoom ? 1f : 0f, Time.deltaTime / (InSpecialRoom ? FadeIn : FadeOut));
            // quiet near the very end and very start of the clip so the loop seam isn't a hard cut
            float time = _source.time;
            float length = _source.clip.length;
            float seam = Mathf.Clamp01(Mathf.Min(time, length - time) / SeamFade);
            _source.volume = Volume * _level * seam;
        }
    }
}
