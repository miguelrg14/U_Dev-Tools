// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.AssetValidator
{
    public enum Kind { Texture, Material, Mesh, Audio, Prefab, Scene, Other }

    /// <summary>
    ///     What the validator knows about one asset: plain data, filled from the AssetDatabase in the editor or made up
    ///     by <see cref="SampleProject"/> for the demo. References are by GUID, as in Unity, so a rename breaks nothing
    /// </summary>
    public sealed class Asset
    {
        public string Guid, Path, Hash;
        public Kind Kind;
        public long Bytes;
        // Textures
        public int Width, Height, MaxSize;
        public bool Readable, Mipmaps = true;
        // Audio
        public float Seconds;
        public bool Streaming;
        // Meshes
        public int Triangles;
        public List<string> References = new List<string>();

        public string Name
        {
            get
            {
                int slash = Path.LastIndexOf('/'), dot = Path.LastIndexOf('.');
                return Path.Substring(slash + 1, (dot > slash ? dot : Path.Length) - slash - 1);
            }
        }

        public string Folder => Path.Substring(0, Math.Max(0, Path.LastIndexOf('/')));
        public string Extension => Path.LastIndexOf('.') > Path.LastIndexOf('/') ? Path.Substring(Path.LastIndexOf('.')) : "";

        public Asset Clone()
        {
            var a = (Asset)MemberwiseClone();
            a.References = new List<string>(References);
            return a;
        }

        /// <summary> Memory once imported: compressed at a byte a pixel, a third more for mipmaps, and a full RGBA copy kept on the CPU when readable </summary>
        public long TextureMemory
        {
            get
            {
                if (Kind != Kind.Texture) return 0;
                float scale = Math.Min(1f, MaxSize / (float)Math.Max(1, Math.Max(Width, Height)));
                long w = Math.Max(1, (long)(Width * scale)), h = Math.Max(1, (long)(Height * scale));
                long gpu = Mipmaps ? w * h * 4 / 3 : w * h;
                return gpu + (Readable ? w * h * 4 : 0);
            }
        }
    }

    /// <summary> A project: its assets by GUID, and the scenes in the build, from which everything used must be reachable </summary>
    public sealed class AssetSet
    {
        public readonly List<Asset> Assets = new List<Asset>();
        readonly Dictionary<string, Asset> byGuid = new Dictionary<string, Asset>();
        public readonly List<string> Roots = new List<string>();

        public int Count => Assets.Count;

        public void Add(Asset a)
        {
            Assets.Add(a);
            byGuid[a.Guid] = a;
        }

        public void Remove(Asset a)
        {
            Assets.Remove(a);
            byGuid.Remove(a.Guid);
            Roots.Remove(a.Guid);
        }

        public Asset Find(string guid) => guid != null && byGuid.TryGetValue(guid, out var a) ? a : null;

        public Asset FindPath(string path) => Assets.Find(a => a.Path == path);

        public AssetSet Clone()
        {
            var s = new AssetSet();
            foreach (var a in Assets) s.Add(a.Clone());
            s.Roots.AddRange(Roots);
            return s;
        }

        /// <summary> Every asset reachable from the build's scenes, by breadth-first search over the references </summary>
        public HashSet<string> Reachable()
        {
            var seen = new HashSet<string>();
            var queue = new Queue<string>();
            foreach (var r in Roots)
                if (byGuid.ContainsKey(r) && seen.Add(r)) queue.Enqueue(r);
            while (queue.Count > 0)
                foreach (var g in byGuid[queue.Dequeue()].References)
                    if (byGuid.ContainsKey(g) && seen.Add(g)) queue.Enqueue(g);
            return seen;
        }

        /// <summary> Assets that reference <paramref name="guid"/> </summary>
        public List<Asset> UsedBy(string guid) => Assets.FindAll(a => a.References.Contains(guid));

        public long TextureMemory()
        {
            long sum = 0;
            foreach (var a in Assets) sum += a.TextureMemory;
            return sum;
        }
    }
}
