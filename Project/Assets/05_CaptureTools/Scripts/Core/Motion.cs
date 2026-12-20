// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.CaptureTools
{
    /// <summary> Easing curves: each maps 0 to 0 and 1 to 1; the in-out ones are symmetric about the middle </summary>
    public static class Ease
    {
        public enum Kind { Linear, InOutSine, InOutCubic, OutBack, OutElastic, OutBounce }

        public static readonly Kind[] All = (Kind[])Enum.GetValues(typeof(Kind));

        public static float Evaluate(Kind kind, float t)
        {
            t = Mathf.Clamp01(t);
            switch (kind)
            {
                case Kind.InOutSine: return 0.5f - 0.5f * Mathf.Cos(Mathf.PI * t);
                case Kind.InOutCubic: return t < 0.5f ? 4f * t * t * t : 1f - 4f * Mathf.Pow(1f - t, 3f);
                case Kind.OutBack:
                {
                    // Overshoots by 10 % before settling
                    const float s = 1.70158f;
                    float u = t - 1f;
                    return 1f + u * u * ((s + 1f) * u + s);
                }
                case Kind.OutElastic:
                    return t <= 0f ? 0f : t >= 1f ? 1f : Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (2f * Mathf.PI / 3f)) + 1f;
                case Kind.OutBounce:
                {
                    // Four parabolic arcs, each a quarter as high as the last
                    const float n = 7.5625f, d = 2.75f;
                    if (t < 1f / d) return n * t * t;
                    if (t < 2f / d) return n * (t -= 1.5f / d) * t + 0.75f;
                    if (t < 2.5f / d) return n * (t -= 2.25f / d) * t + 0.9375f;
                    return n * (t -= 2.625f / d) * t + 0.984375f;
                }
                default: return t;
            }
        }

        /// <summary> Goes out and back over one period: 0 at both ends, 1 in the middle, so loops close </summary>
        public static float PingPong(Kind kind, float phase)
        {
            phase -= Mathf.Floor(phase);
            return phase < 0.5f ? Evaluate(kind, phase * 2f) : Evaluate(kind, (1f - phase) * 2f);
        }
    }

    /// <summary> A camera orbiting a target: yaw and pitch in degrees, distance in metres </summary>
    public struct OrbitKey
    {
        public float Yaw, Pitch, Distance;

        public OrbitKey(float yaw, float pitch, float distance)
        {
            Yaw = yaw;
            Pitch = pitch;
            Distance = distance;
        }

        public Vector3 Position(Vector3 target)
        {
            var rotation = Quaternion.Euler(Pitch, Yaw, 0f);
            return target + rotation * new Vector3(0f, 0f, -Distance);
        }
    }

    /// <summary>
    ///     Keys spaced evenly over one loop, joined by Catmull-Rom splines: the curve passes through every key with a
    ///     continuous velocity. Past the last key it wraps to the first, with the yaw a full turn further on, so a
    ///     turntable loops without a seam or a stop
    /// </summary>
    public sealed class OrbitPath
    {
        public readonly List<OrbitKey> Keys = new List<OrbitKey>();
        public float Period = 4f;
        public float TurnPerLoop = 360f;

        OrbitKey Key(int i)
        {
            int n = Keys.Count;
            int lap = Mathf.FloorToInt(i / (float)n);
            var k = Keys[i - lap * n];
            k.Yaw += lap * TurnPerLoop;
            return k;
        }

        public OrbitKey Evaluate(float time)
        {
            if (Keys.Count == 0) return new OrbitKey(0f, 20f, 6f);
            float loops = time / Period;
            float lap = Mathf.Floor(loops);
            float u = (loops - lap) * Keys.Count;
            int i = Mathf.FloorToInt(u);
            float t = u - i;
            OrbitKey a = Key(i - 1), b = Key(i), c = Key(i + 1), d = Key(i + 2);
            return new OrbitKey(
                CatmullRom(a.Yaw, b.Yaw, c.Yaw, d.Yaw, t) + lap * TurnPerLoop,
                CatmullRom(a.Pitch, b.Pitch, c.Pitch, d.Pitch, t),
                CatmullRom(a.Distance, b.Distance, c.Distance, d.Distance, t));
        }

        public static float CatmullRom(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }
    }

    /// <summary> Averages each 2×2 (or n×n) block: rendering larger and shrinking is cheap antialiasing for captures </summary>
    public static class Downsample
    {
        /// <param name="source"> Bottom row first, as the GPU gives it </param>
        /// <returns> Top row first, as GIF wants it </returns>
        public static Color32[] BoxFlip(Color32[] source, int width, int height, int factor)
        {
            int w = width / factor, h = height / factor, area = factor * factor;
            var output = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int r = 0, g = 0, b = 0;
                for (int dy = 0; dy < factor; dy++)
                for (int dx = 0; dx < factor; dx++)
                {
                    var c = source[(y * factor + dy) * width + x * factor + dx];
                    r += c.r;
                    g += c.g;
                    b += c.b;
                }
                output[(h - 1 - y) * w + x] = new Color32((byte)((r + area / 2) / area), (byte)((g + area / 2) / area), (byte)((b + area / 2) / area), 255);
            }
            return output;
        }
    }
}
