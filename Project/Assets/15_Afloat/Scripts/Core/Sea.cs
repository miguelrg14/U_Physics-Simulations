// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsSim.Afloat
{
    /// <summary> One trochoidal wave on deep water: the water goes round in circles and ω² = g k </summary>
    public struct Wave
    {
        public float Dx, Dz, K, Amp, Omega, Phase, Pinch;

        /// <summary> <paramref name="towards"/> is a yaw in radians; pinch 0 is a sine, 1 sharp crests </summary>
        public Wave(float length, float height, float towards, float phase = 0f, float pinch = 0.7f)
        {
            K = 2f * Mathf.PI / length; Amp = height / 2f; Dx = Mathf.Sin(towards); Dz = Mathf.Cos(towards);
            Omega = Mathf.Sqrt(Sea.G * K); Phase = phase; Pinch = pinch;
        }
    }

    /// <summary> The surface of the water: a sum of waves, and the height over any point </summary>
    public sealed class Sea
    {
        public const float G = 9.81f, Density = 1025f;
        public readonly List<Wave> Waves = new List<Wave>();
        public float Time;

        public bool Flat => Waves.Count == 0;

        /// <summary> Swell from far away and the waves of the local wind, spread around it </summary>
        public static Sea Make(float swellLength, float swellHeight, float swellTowards, float windSea, float windTowards, int seed = 1)
        {
            var s = new Sea(); var random = new System.Random(seed);
            float R() => (float)random.NextDouble();
            if (swellHeight > 0f)
            {
                s.Waves.Add(new Wave(swellLength, swellHeight * 0.75f, swellTowards, R() * 6.3f, 0.6f));
                s.Waves.Add(new Wave(swellLength * 0.73f, swellHeight * 0.4f, swellTowards + 0.25f, R() * 6.3f, 0.6f));
            }
            if (windSea > 0f)
            {
                float[] lengths = { 17f, 12.3f, 8.9f, 6.1f, 4.4f, 3.1f, 2.3f };
                for (int i = 0; i < lengths.Length; i++)
                {
                    float l = lengths[i] * Mathf.Max(0.55f, Mathf.Min(1.6f, windSea * 1.3f));
                    // The same steepness at every length: short waves are low
                    s.Waves.Add(new Wave(l, windSea * l / 22f, windTowards + (R() - 0.5f) * 1.5f, R() * 6.3f, 0.75f));
                }
            }
            return s;
        }

        /// <summary> Where the water that rests over (px, pz) is now </summary>
        public Vector3 Surface(float px, float pz)
        {
            float x = px, y = 0f, z = pz;
            for (int i = 0; i < Waves.Count; i++)
            {
                var w = Waves[i];
                float a = w.K * (w.Dx * px + w.Dz * pz) - w.Omega * Time + w.Phase;
                float s = Mathf.Sin(a) * w.Amp * w.Pinch;
                x -= w.Dx * s; z -= w.Dz * s; y += w.Amp * Mathf.Cos(a);
            }
            return new Vector3(x, y, z);
        }

        /// <summary> The water that is over (x, z) comes from somewhere else: find from where (Newton) </summary>
        public void Source(float x, float z, out float px, out float pz, int turns = 3)
        {
            px = x; pz = z;
            for (int turn = 0; turn < turns; turn++)
            {
                float ex = px - x, ez = pz - z, jxx = 1f, jxz = 0f, jzz = 1f;
                for (int i = 0; i < Waves.Count; i++)
                {
                    var w = Waves[i];
                    float a = w.K * (w.Dx * px + w.Dz * pz) - w.Omega * Time + w.Phase;
                    float s = Mathf.Sin(a) * w.Amp * w.Pinch, c = Mathf.Cos(a) * w.Amp * w.Pinch * w.K;
                    ex -= w.Dx * s; ez -= w.Dz * s;
                    jxx -= w.Dx * w.Dx * c; jxz -= w.Dx * w.Dz * c; jzz -= w.Dz * w.Dz * c;
                }
                float det = jxx * jzz - jxz * jxz;
                if (det < 0.05f) break;
                px -= (jzz * ex - jxz * ez) / det; pz -= (jxx * ez - jxz * ex) / det;
            }
        }

        /// <summary>
        ///     Height and speed of the water over (x, z) in one pass, for points asked again and again: (ox, oz) keeps
        ///     where the water came from last time, and one turn of Newton from there is enough
        /// </summary>
        public float Track(float x, float z, ref float ox, ref float oz, out Vector3 flow)
        {
            float px = x + ox, pz = z + oz, ex = ox, ez = oz, jxx = 1f, jxz = 0f, jzz = 1f, y = 0f, yx = 0f, yz = 0f, u = 0f, v = 0f, w = 0f;
            for (int i = 0; i < Waves.Count; i++)
            {
                var wave = Waves[i];
                float angle = wave.K * (wave.Dx * px + wave.Dz * pz) - wave.Omega * Time + wave.Phase;
                float s = Mathf.Sin(angle), c = Mathf.Cos(angle), side = wave.Amp * wave.Pinch, stretch = side * wave.K * c;
                ex -= wave.Dx * side * s; ez -= wave.Dz * side * s;
                jxx -= wave.Dx * wave.Dx * stretch; jxz -= wave.Dx * wave.Dz * stretch; jzz -= wave.Dz * wave.Dz * stretch;
                y += wave.Amp * c; float slope = -wave.Amp * wave.K * s; yx += slope * wave.Dx; yz += slope * wave.Dz;
                float fast = wave.Amp * wave.Omega; u += wave.Dx * fast * c; w += wave.Dz * fast * c; v += fast * s;
            }
            flow = new Vector3(u, v, w);
            float det = jxx * jzz - jxz * jxz;
            if (det < 0.05f) return y;
            float dx = -(jzz * ex - jxz * ez) / det, dz = -(jxx * ez - jxz * ex) / det;
            ox += dx; oz += dz;
            return y + yx * dx + yz * dz;
        }

        /// <summary> Height of the surface over (x, z) </summary>
        public float Height(float x, float z, int turns = 3)
        {
            if (Flat) return 0f;
            Source(x, z, out float px, out float pz, turns);
            float y = 0f;
            for (int i = 0; i < Waves.Count; i++)
            {
                var w = Waves[i];
                y += w.Amp * Mathf.Cos(w.K * (w.Dx * px + w.Dz * pz) - w.Omega * Time + w.Phase);
            }
            return y;
        }

        /// <summary> Velocity of the water: circles that shrink with depth </summary>
        public Vector3 Flow(Vector3 at)
        {
            float x = 0f, y = 0f, z = 0f;
            for (int i = 0; i < Waves.Count; i++)
            {
                var w = Waves[i];
                float a = w.K * (w.Dx * at.x + w.Dz * at.z) - w.Omega * Time + w.Phase;
                float u = w.Amp * w.Omega * (float)Math.Exp(w.K * Mathf.Min(0f, at.y));
                float along = u * Mathf.Cos(a);
                x += w.Dx * along; z += w.Dz * along; y += u * Mathf.Sin(a);
            }
            return new Vector3(x, y, z);
        }
    }
}
