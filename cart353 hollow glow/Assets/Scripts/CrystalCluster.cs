using UnityEngine;

namespace HollowGlow
{
    // one minable crystal cluster, keeps what mining needs
    public class CrystalCluster : MonoBehaviour
    {
        public Vector3 Root;   // where it grows out of the rock
        public Vector3 Normal; // which way it grows
        public float Size;     // length of the biggest crystal
        public Light Glow;     // its light, if it got one
    }
}
