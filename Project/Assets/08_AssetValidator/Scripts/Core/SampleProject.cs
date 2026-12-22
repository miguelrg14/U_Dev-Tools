// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.AssetValidator
{
    /// <summary>
    ///     A made-up game project that passes every rule, then has known problems put into it, each written down. The
    ///     tests check the validator finds exactly those; the demo shows them
    /// </summary>
    public static class SampleProject
    {
        public readonly struct Seeded
        {
            public readonly string Rule, Path;
            public Seeded(string rule, string path)
            {
                Rule = rule;
                Path = path;
            }
            public override string ToString() => $"{Rule}: {Path}";
        }

        static readonly string[] Characters = { "Hero", "Goblin", "Orc", "Wizard", "Knight", "Archer" };
        static readonly string[] Props = { "Barrel", "Crate", "Torch", "Chest", "Fence", "Lamp", "Cart", "Well", "Anvil", "Sign" };
        static readonly string[] Icons = { "Health", "Mana", "Coin", "Sword", "Shield", "Map" };
        static readonly string[] Sounds = { "Hit", "Step", "Coin", "Door", "Swing", "Jump" };
        static readonly string[] Levels = { "Village", "Forest", "Castle" };

        public static AssetSet Clean(int seed)
        {
            var random = new Random(seed);
            var set = new AssetSet();
            int counter = 0;
            string Guid() => (seed * 7919 + ++counter).ToString("x8") + random.Next().ToString("x8") + random.Next().ToString("x8") + random.Next().ToString("x8");
            string Hash() => random.Next().ToString("x8") + random.Next().ToString("x8");
            Asset Add(string path, Kind kind, Action<Asset> fill = null)
            {
                var a = new Asset { Guid = Guid(), Path = path, Kind = kind, Hash = Hash(), MaxSize = 2048 };
                fill?.Invoke(a);
                set.Add(a);
                return a;
            }
            Asset Texture(string path, int size) => Add(path, Kind.Texture, a =>
            {
                a.Width = a.Height = size;
                a.MaxSize = size;
                a.Bytes = size * (long)size * 3;
            });

            var prefabs = new List<Asset>();
            void Model(string folder, string name, int size, int triangles)
            {
                var albedo = Texture($"Assets/Art/{folder}/{name}/T_{name}_Albedo.png", size);
                var normal = Texture($"Assets/Art/{folder}/{name}/T_{name}_Normal.png", size);
                var material = Add($"Assets/Art/{folder}/{name}/M_{name}.mat", Kind.Material, a => a.References.AddRange(new[] { albedo.Guid, normal.Guid }));
                var mesh = Add($"Assets/Art/{folder}/{name}/SM_{name}.fbx", Kind.Mesh, a => a.Triangles = triangles);
                prefabs.Add(Add($"Assets/Prefabs/{folder}/P_{name}.prefab", Kind.Prefab, a => a.References.AddRange(new[] { mesh.Guid, material.Guid })));
            }
            foreach (var c in Characters) Model("Characters", c, 2048, 6000 + random.Next(12000));
            foreach (var p in Props) Model("Props", p, 1024, 400 + random.Next(4000));

            var icons = new List<Asset>();
            foreach (var i in Icons) icons.Add(Texture($"Assets/Art/UI/T_Icon_{i}.png", 256));
            var hud = Add("Assets/Prefabs/UI/P_Hud.prefab", Kind.Prefab, a => a.References.AddRange(icons.ConvertAll(i => i.Guid)));
            var sounds = new List<Asset>();
            foreach (var s in Sounds) sounds.Add(Add($"Assets/Audio/Sfx/A_{s}.wav", Kind.Audio, a => a.Seconds = 0.2f + (float)random.NextDouble()));
            hud.References.AddRange(sounds.ConvertAll(s => s.Guid)); // the interface plays every sound at some point
            // Characters make the sounds
            foreach (var p in prefabs)
                if (p.Path.Contains("/Characters/")) p.References.Add(sounds[random.Next(sounds.Count)].Guid);

            foreach (var level in Levels)
            {
                var music = Add($"Assets/Audio/Music/A_{level}_Theme.ogg", Kind.Audio, a =>
                {
                    a.Seconds = 90 + random.Next(120);
                    a.Streaming = true;
                });
                var scene = Add($"Assets/Scenes/{level}.unity", Kind.Scene, a =>
                {
                    a.References.Add(music.Guid);
                    a.References.Add(hud.Guid);
                    a.Hash = null;
                });
                // Each level uses the hero and some of everything else
                scene.References.Add(prefabs[0].Guid);
                foreach (var p in prefabs)
                    if (p != prefabs[0] && random.NextDouble() < 0.45) scene.References.Add(p.Guid);
                set.Roots.Add(scene.Guid);
            }
            // Anything no level picked goes into the first, so the clean project has nothing unused
            var used = set.Reachable();
            foreach (var p in prefabs)
                if (!used.Contains(p.Guid)) set.Find(set.Roots[0]).References.Add(p.Guid);
            foreach (var a in set.Assets)
                a.Bytes = a.Bytes > 0 ? a.Bytes : 1000 + random.Next(100000);
            return set;
        }

        /// <summary> The clean project with <paramref name="perRule"/> problems of each kind, each on a different asset </summary>
        public static AssetSet WithProblems(int seed, int perRule, out List<Seeded> seeded)
        {
            var set = Clean(seed);
            var random = new Random(seed + 1);
            var list = new List<Seeded>();
            var taken = new HashSet<string>();
            Asset Pick(Func<Asset, bool> where)
            {
                var pool = set.Assets.FindAll(a => where(a) && !taken.Contains(a.Guid));
                var a = pool[random.Next(pool.Count)];
                taken.Add(a.Guid);
                return a;
            }
            int extra = 0;

            for (int k = 0; k < perRule; k++)
            {
                // Naming: one of the usual slips
                var named = Pick(a => a.Kind == Kind.Texture || a.Kind == Kind.Material || a.Kind == Kind.Prefab);
                string bare = named.Name.Substring(named.Name.IndexOf('_') + 1);
                string wrong = (k % 4) switch
                {
                    0 => bare,                                   // no prefix
                    1 => bare.ToLowerInvariant().Replace('_', ' '), // spaces and lower case
                    2 => NamingRule.Prefix(named.Kind) + bare + " Final",       // a space
                    _ => NamingRule.Prefix(named.Kind) + char.ToLowerInvariant(bare[0]) + bare.Substring(1),
                };
                named.Path = $"{named.Folder}/{wrong}{named.Extension}";
                list.Add(new Seeded("Naming", named.Path));

                var odd = Pick(a => a.Kind == Kind.Texture && a.Path.Contains("/Characters/"));
                odd.Width = 1000 - 8 * k; // never a power of two
                odd.MaxSize = 2048;
                list.Add(new Seeded("Power of two", odd.Path));

                var big = Pick(a => a.Kind == Kind.Texture && (a.Path.Contains("/UI/") || a.Path.Contains("/Props/")));
                big.Width = big.Height = big.MaxSize = 4096;
                list.Add(new Seeded("Texture budget", big.Path));

                var readable = Pick(a => a.Kind == Kind.Texture);
                readable.Readable = true;
                list.Add(new Seeded("Read/Write", readable.Path));

                var music = set.Assets.FindAll(a => a.Kind == Kind.Audio && a.Seconds > StreamingRule.Long && !taken.Contains(a.Guid));
                if (music.Count > 0)
                {
                    var clip = music[random.Next(music.Count)];
                    taken.Add(clip.Guid);
                    clip.Streaming = false;
                    list.Add(new Seeded("Audio streaming", clip.Path));
                }

                var heavy = Pick(a => a.Kind == Kind.Mesh && a.Path.Contains("/Props/"));
                heavy.Triangles = 12000 + random.Next(30000);
                list.Add(new Seeded("Mesh budget", heavy.Path));

                var broken = Pick(a => a.Kind == Kind.Material || a.Kind == Kind.Prefab);
                broken.References.Add($"dead{seed:x4}{k:x4}" + new string('0', 20));
                list.Add(new Seeded("Missing reference", broken.Path));

                // A leftover nobody uses
                var orphan = new Asset { Guid = $"{seed:x8}{++extra:x8}" + new string('a', 16), Kind = Kind.Texture, Path = $"Assets/Art/Old/T_Backup_{k + 1}.png", Width = 512, Height = 512, MaxSize = 512, Hash = random.Next().ToString("x8") };
                set.Add(orphan);
                taken.Add(orphan.Guid);
                list.Add(new Seeded("Unused", orphan.Path));

                // A copy of a used texture, and a material pointed at the copy, so both stay in use
                var material = Pick(a => a.Kind == Kind.Material && a.References.Count == 2 && !taken.Contains(a.References[0]));
                var source = set.Find(material.References[0]);
                taken.Add(source.Guid);
                var copy = source.Clone();
                copy.Guid = $"{seed:x8}{++extra:x8}" + new string('c', 16);
                copy.Path = source.Path.Replace(".png", "_Copy.png");
                set.Add(copy);
                taken.Add(copy.Guid);
                material.References[0] = copy.Guid;
                // The source is now used only if another material points at it: give it one
                var other = Pick(a => a.Kind == Kind.Material && a != material && a.References.Count == 2);
                other.References.Add(source.Guid);
                list.Add(new Seeded("Duplicate", copy.Path));
            }
            seeded = list;
            return set;
        }
    }
}
