// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace DevTools.LevelBrush
{
    /// <summary> One kind of thing to place, with the rules for where it may go </summary>
    [Serializable]
    public sealed class Palette
    {
        public string Name;
        public float Spacing = 2f;                // no two things closer than the mean of their spacings
        public float MaxSlope = 30f;              // degrees
        public float MinHeight = -100f, MaxHeight = 100f;
        public float MinScale = 0.8f, MaxScale = 1.25f;
        public bool AlignToGround;
        public Color Color = Color.white;
    }

    public struct Instance : IEquatable<Instance>
    {
        public int Id, Type;
        public Vector3 Position, Up;
        public float Yaw, Scale;

        public bool Equals(Instance other) => Id == other.Id;
        public override bool Equals(object obj) => obj is Instance other && Equals(other);
        public override int GetHashCode() => Id;

        public Matrix4x4 Matrix => Matrix4x4.TRS(Position, Quaternion.FromToRotation(Vector3.up, Up) * Quaternion.Euler(0f, Yaw, 0f), Vector3.one * Scale);
    }

    /// <summary> A grid of buckets over the ground plane, for "what is near this point" without looking at everything </summary>
    public sealed class SpatialHash
    {
        readonly float cell;
        readonly Dictionary<long, List<int>> buckets = new Dictionary<long, List<int>>();

        public SpatialHash(float cell) => this.cell = cell;

        long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        public void Clear() => buckets.Clear();

        public void Add(int index, Vector3 p)
        {
            long k = Key(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.z / cell));
            if (!buckets.TryGetValue(k, out var list)) buckets[k] = list = new List<int>(4);
            list.Add(index);
        }

        /// <summary> Every index whose bucket touches the square around <paramref name="p"/>; callers check the distance </summary>
        public void Near(Vector3 p, float radius, List<int> into)
        {
            into.Clear();
            int x0 = Mathf.FloorToInt((p.x - radius) / cell), x1 = Mathf.FloorToInt((p.x + radius) / cell);
            int z0 = Mathf.FloorToInt((p.z - radius) / cell), z1 = Mathf.FloorToInt((p.z + radius) / cell);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (buckets.TryGetValue(Key(x, z), out var list)) into.AddRange(list);
        }
    }

    /// <summary>
    ///     Placed things, and the strokes of a brush that adds or removes them. A stroke throws darts at random inside the
    ///     brush and keeps those that pass the type's rules and are far enough from everything already there: Poisson
    ///     disc sampling by rejection, so painting the same spot again fills gaps and then stops adding. Each stroke
    ///     remembers what it added and removed, for undo and redo
    /// </summary>
    public sealed class Placement
    {
        public readonly Heightfield Ground;
        public readonly List<Palette> Types;
        public readonly List<Instance> Instances = new List<Instance>();
        readonly SpatialHash hash;
        readonly float widest;
        readonly List<int> near = new List<int>();
        readonly int seed;
        int strokes, nextId = 1;

        /// <summary> Why the darts of the last dab were turned down: outside, slope, height, spacing </summary>
        public readonly int[] Rejected = new int[4];
        public static readonly string[] Reasons = { "outside", "slope", "height", "spacing" };

        sealed class Stroke
        {
            public readonly List<Instance> Added = new List<Instance>(), Removed = new List<Instance>();
        }

        readonly List<Stroke> done = new List<Stroke>(), undone = new List<Stroke>();
        Stroke current;

        public Placement(Heightfield ground, List<Palette> types, int seed = 1)
        {
            Ground = ground;
            Types = types;
            this.seed = seed;
            foreach (var t in types) widest = Mathf.Max(widest, t.Spacing);
            hash = new SpatialHash(Mathf.Max(0.5f, widest));
        }

        public float Distance(int a, int b) => (Types[a].Spacing + Types[b].Spacing) * 0.5f;

        /// <summary> Whether a thing of <paramref name="type"/> may stand at <paramref name="p"/> (on the ground) </summary>
        public bool Allowed(int type, Vector3 p, out string reason)
        {
            var t = Types[type];
            reason = null;
            if (!Ground.Inside(p.x, p.z)) reason = "outside";
            else if (Ground.Slope(p.x, p.z) > t.MaxSlope) reason = "slope";
            else if (p.y < t.MinHeight || p.y > t.MaxHeight) reason = "height";
            else
            {
                // Spacings can change while painting, so the reach is taken from them every time
                float reach = 0f;
                foreach (var k in Types) reach = Mathf.Max(reach, k.Spacing);
                hash.Near(p, reach, near);
                foreach (int i in near)
                {
                    var o = Instances[i];
                    float dx = o.Position.x - p.x, dz = o.Position.z - p.z, d = Distance(type, o.Type);
                    if (dx * dx + dz * dz < d * d)
                    {
                        reason = "spacing";
                        break;
                    }
                }
            }
            return reason == null;
        }

        public void BeginStroke()
        {
            current = new Stroke();
            undone.Clear();
        }

        public void EndStroke()
        {
            if (current != null && (current.Added.Count > 0 || current.Removed.Count > 0)) done.Add(current);
            current = null;
        }

        /// <summary> One dab of the brush: <paramref name="darts"/> tries per square metre at most. Returns how many were placed </summary>
        public int Paint(Vector3 centre, float radius, int type, float darts = 1.5f)
        {
            bool own = current == null;
            if (own) BeginStroke();
            var random = new Random(seed * 7919 + strokes++);
            int tries = Mathf.CeilToInt(darts * Mathf.PI * radius * radius), placed = 0;
            var t = Types[type];
            System.Array.Clear(Rejected, 0, Rejected.Length);
            for (int k = 0; k < tries; k++)
            {
                // Uniform in the disc: the square root keeps the centre from getting more
                float r = radius * Mathf.Sqrt((float)random.NextDouble()), a = (float)(random.NextDouble() * Math.PI * 2);
                float x = centre.x + r * Mathf.Cos(a), z = centre.z + r * Mathf.Sin(a);
                var p = new Vector3(x, Ground.Height(x, z), z);
                if (!Allowed(type, p, out var reason))
                {
                    Rejected[System.Array.IndexOf(Reasons, reason)]++;
                    continue;
                }
                var instance = new Instance
                {
                    Id = nextId++,
                    Type = type,
                    Position = p,
                    Up = t.AlignToGround ? Ground.Normal(x, z) : Vector3.up,
                    Yaw = (float)random.NextDouble() * 360f,
                    Scale = Mathf.Lerp(t.MinScale, t.MaxScale, (float)random.NextDouble()),
                };
                Add(instance);
                current.Added.Add(instance);
                placed++;
            }
            if (own) EndStroke();
            return placed;
        }

        /// <summary> Removes what stands inside the brush, of one type or of all (<paramref name="type"/> &lt; 0) </summary>
        public int Erase(Vector3 centre, float radius, int type = -1)
        {
            bool own = current == null;
            if (own) BeginStroke();
            int removed = 0;
            for (int i = Instances.Count - 1; i >= 0; i--)
            {
                var o = Instances[i];
                float dx = o.Position.x - centre.x, dz = o.Position.z - centre.z;
                if (dx * dx + dz * dz > radius * radius || (type >= 0 && o.Type != type)) continue;
                current.Removed.Add(o);
                Instances.RemoveAt(i);
                removed++;
            }
            if (removed > 0) Rehash();
            if (own) EndStroke();
            return removed;
        }

        void Add(Instance instance)
        {
            Instances.Add(instance);
            hash.Add(Instances.Count - 1, instance.Position);
        }

        void Rehash()
        {
            hash.Clear();
            for (int i = 0; i < Instances.Count; i++) hash.Add(i, Instances[i].Position);
        }

        public bool CanUndo => done.Count > 0;
        public bool CanRedo => undone.Count > 0;

        public void Undo()
        {
            if (done.Count == 0) return;
            var s = done[done.Count - 1];
            done.RemoveAt(done.Count - 1);
            foreach (var a in s.Added) Instances.Remove(a);
            Instances.AddRange(s.Removed);
            Rehash();
            undone.Add(s);
        }

        public void Redo()
        {
            if (undone.Count == 0) return;
            var s = undone[undone.Count - 1];
            undone.RemoveAt(undone.Count - 1);
            foreach (var r in s.Removed) Instances.Remove(r);
            Instances.AddRange(s.Added);
            Rehash();
            done.Add(s);
        }

        public void Clear()
        {
            BeginStroke();
            current.Removed.AddRange(Instances);
            Instances.Clear();
            Rehash();
            EndStroke();
        }

        public int Count(int type)
        {
            int n = 0;
            foreach (var i in Instances)
                if (i.Type == type) n++;
            return n;
        }
    }
}
