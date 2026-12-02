using System;
using UnityEngine;

namespace HollowGlow
{
    // loud stuff happening somewhere (pickaxe hits etc), anything that cares listens in
    public static class Noise
    {
        // where + how loud (0-1)
        public static event Action<Vector3, float> Made;

        public static void Make(Vector3 position, float loudness) => Made?.Invoke(position, loudness);
    }
}
