// Miguel Rodríguez Gallego
using UnityEngine;

namespace DevTools.LevelBrush
{
    /// <summary>
    ///     A heightfield: heights on a square grid, read between samples by bilinear interpolation, with normals and
    ///     slopes from central differences, and rays cast against it by marching then bisecting
    /// </summary>
    public sealed class Heightfield
    {
        public readonly int Resolution; // samples per side
        public readonly float Size;     // metres per side, centred on the origin
        public readonly float[] Heights;

        public Heightfield(int resolution, float size, int seed)
        {
            Resolution = resolution;
            Size = size;
            Heights = new float[resolution * resolution];
            var offset = new Vector2(seed * 17.31f, seed * 9.77f);
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    var p = new Vector2(x, z) / (resolution - 1) * 4f + offset;
                    // Rolling ground, a ridge across it and a few steep bumps
                    float h = Fbm(p) * 9f + Mathf.Pow(Mathf.Max(0f, Fbm(p * 1.6f + Vector2.one * 5f) - 0.45f), 2f) * 45f;
                    Heights[z * resolution + x] = h;
                }
        }

        float Spacing => Size / (Resolution - 1);

        public float Sample(int x, int z) => Heights[Mathf.Clamp(z, 0, Resolution - 1) * Resolution + Mathf.Clamp(x, 0, Resolution - 1)];

        public bool Inside(float x, float z) => Mathf.Abs(x) <= Size * 0.5f && Mathf.Abs(z) <= Size * 0.5f;

        public float Height(float x, float z)
        {
            float gx = (x + Size * 0.5f) / Spacing, gz = (z + Size * 0.5f) / Spacing;
            int ix = Mathf.Clamp(Mathf.FloorToInt(gx), 0, Resolution - 2), iz = Mathf.Clamp(Mathf.FloorToInt(gz), 0, Resolution - 2);
            float fx = Mathf.Clamp01(gx - ix), fz = Mathf.Clamp01(gz - iz);
            float a = Sample(ix, iz), b = Sample(ix + 1, iz), c = Sample(ix, iz + 1), d = Sample(ix + 1, iz + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }

        public Vector3 Normal(float x, float z)
        {
            float e = Spacing;
            float dx = Height(x + e, z) - Height(x - e, z), dz = Height(x, z + e) - Height(x, z - e);
            return new Vector3(-dx, 2f * e, -dz).normalized;
        }

        /// <summary> Slope in degrees from flat </summary>
        public float Slope(float x, float z) => Vector3.Angle(Vector3.up, Normal(x, z));

        /// <summary> First point where the ray goes under the ground, or null </summary>
        public Vector3? Raycast(Vector3 origin, Vector3 direction, float maxDistance = 500f)
        {
            direction.Normalize();
            // Small steps: with half a cell a ray could pass through a thin ridge between two of them (a test caught it)
            float step = Spacing * 0.05f, t = 0f;
            bool Below(float s)
            {
                var p = origin + direction * s;
                return p.y <= Height(p.x, p.z);
            }
            if (Below(0f)) return null;
            for (; t < maxDistance; t += step)
            {
                var p = origin + direction * (t + step);
                if (!Inside(p.x, p.z) && !Inside((origin + direction * t).x, (origin + direction * t).z)) continue;
                if (!Below(t + step)) continue;
                float lo = t, hi = t + step;
                for (int i = 0; i < 24; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (Below(mid)) hi = mid;
                    else lo = mid;
                }
                var hit = origin + direction * hi;
                return Inside(hit.x, hit.z) ? hit : (Vector3?)null;
            }
            return null;
        }

        static float Fbm(Vector2 p)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += amplitude * Mathf.PerlinNoise(p.x, p.y);
                total += amplitude;
                p *= 2.03f;
                amplitude *= 0.5f;
            }
            return sum / total;
        }
    }
}
