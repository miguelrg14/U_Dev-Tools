// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Ecs
{
    /// <summary>
    ///     About 16 KB of entities of one archetype: an array for each kind of component, one next to the other. A loop
    ///     over one of them reads memory in order and nothing it does not need, which is what processors are fast at
    /// </summary>
    public sealed class Chunk
    {
        public const int Bytes = 16 * 1024;

        public readonly Archetype Archetype;
        public readonly Entity[] Entities;
        public int Count { get; internal set; }
        internal readonly Array[] Columns;

        internal Chunk(Archetype archetype)
        {
            Archetype = archetype;
            Entities = new Entity[archetype.Capacity];
            Columns = new Array[archetype.Kinds.Length];
            for (int i = 0; i < Columns.Length; i++) Columns[i] = Component.Column(archetype.Kinds[i], archetype.Capacity);
        }

        /// <summary> The components of one kind: only the first <see cref="Count"/> belong to anyone </summary>
        public T[] Get<T>() where T : struct
        {
            int column = Archetype.ColumnOf(Component.Id<T>());
            if (column < 0) throw new InvalidOperationException($"{Archetype} has no {typeof(T).Name}");
            return (T[])Columns[column];
        }

        public bool Has<T>() where T : struct => (Archetype.Mask & Component.Mask<T>()) != 0;
    }

    /// <summary> All the entities with exactly the same kinds of component. Every chunk is full but the last </summary>
    public sealed class Archetype
    {
        public readonly ulong Mask;
        public readonly int[] Kinds;
        public readonly int Capacity;
        public readonly List<Chunk> Chunks = new List<Chunk>();
        readonly sbyte[] columns = new sbyte[64];
        // Where an entity goes when it gains or loses each kind: looked up once, then remembered
        internal readonly Archetype[] With = new Archetype[64], Without = new Archetype[64];

        internal Archetype(ulong mask)
        {
            Mask = mask;
            var kinds = new List<int>();
            int size = 8;
            for (int id = 0; id < 64; id++)
            {
                columns[id] = -1;
                if ((mask >> id & 1) == 0) continue;
                columns[id] = (sbyte)kinds.Count;
                kinds.Add(id);
                size += Component.Size(id);
            }
            Kinds = kinds.ToArray();
            Capacity = Math.Max(1, Chunk.Bytes / size);
        }

        internal int ColumnOf(int id) => columns[id];

        public int Count => Chunks.Count == 0 ? 0 : (Chunks.Count - 1) * Capacity + Chunks[Chunks.Count - 1].Count;

        public override string ToString()
        {
            var names = new List<string>();
            foreach (int id in Kinds) names.Add(Component.Name(id));
            return names.Count == 0 ? "(nothing)" : string.Join(" · ", names);
        }
    }

    /// <summary>
    ///     Entities and their components, kept by archetype. Giving or taking a component moves the entity to another
    ///     archetype; whoever was last fills the hole, so there are never gaps to skip
    /// </summary>
    public sealed class World
    {
        struct Slot
        {
            public Archetype Archetype;
            public int Chunk, Row, Version;
        }

        Slot[] slots = new Slot[1024];
        int used;
        readonly Stack<int> free = new Stack<int>();
        readonly Dictionary<ulong, Archetype> byMask = new Dictionary<ulong, Archetype>();
        readonly Dictionary<(ulong, ulong), Query> queries = new Dictionary<(ulong, ulong), Query>();
        public readonly List<Archetype> Archetypes = new List<Archetype>();

        public int Count { get; private set; }
        /// <summary> Times an entity went from one archetype to another </summary>
        public long Moves { get; private set; }

        /// <summary> While above zero someone is walking the chunks, and moving entities would pull the rug from under them </summary>
        internal int Walking;

        Archetype For(ulong mask)
        {
            if (byMask.TryGetValue(mask, out var archetype)) return archetype;
            byMask[mask] = archetype = new Archetype(mask);
            Archetypes.Add(archetype);
            foreach (var query in queries.Values) query.Consider(archetype);
            return archetype;
        }

        void CheckNobodyWalks()
        {
            if (Walking > 0) throw new InvalidOperationException("Entities cannot move while a query is walking them: write it down in Commands and play it after");
        }

        public bool Alive(Entity e) => e.Index < used && slots[e.Index].Version == e.Version && slots[e.Index].Archetype != null;

        ref Slot Find(Entity e)
        {
            if (!Alive(e)) throw new InvalidOperationException($"entity {e} is not alive");
            return ref slots[e.Index];
        }

        /// <summary> A new entity with these kinds of component, all at zero </summary>
        public Entity Create(ulong mask = 0)
        {
            CheckNobodyWalks();
            int index = free.Count > 0 ? free.Pop() : used++;
            if (index == slots.Length) Array.Resize(ref slots, slots.Length * 2);
            var entity = new Entity(index, slots[index].Version);
            Settle(entity, For(mask));
            Count++;
            return entity;
        }

        public void Destroy(Entity e)
        {
            CheckNobodyWalks();
            ref var slot = ref Find(e);
            Leave(slot);
            slot.Archetype = null;
            slot.Version++;
            free.Push(e.Index);
            Count--;
        }

        public bool Has<T>(Entity e) where T : struct => (Find(e).Archetype.Mask & Component.Mask<T>()) != 0;
        public Archetype ArchetypeOf(Entity e) => Find(e).Archetype;

        public ref T Get<T>(Entity e) where T : struct
        {
            ref var slot = ref Find(e);
            return ref slot.Archetype.Chunks[slot.Chunk].Get<T>()[slot.Row];
        }

        /// <summary> Gives the component, or changes its value if the entity had it already </summary>
        public void Add<T>(Entity e, T value) where T : struct
        {
            Move(e, Component.Id<T>(), true);
            Get<T>(e) = value;
        }

        public void Remove<T>(Entity e) where T : struct => Move(e, Component.Id<T>(), false);

        internal void Give(Entity e, int id, ValueList values, int index)
        {
            Move(e, id, true);
            var slot = slots[e.Index];
            values.Give(index, slot.Archetype.Chunks[slot.Chunk], slot.Archetype.ColumnOf(id), slot.Row);
        }

        internal void Move(Entity e, int id, bool with)
        {
            CheckNobodyWalks();
            var old = Find(e);
            var from = old.Archetype;
            if ((from.Mask >> id & 1) != 0 == with) return;
            var way = with ? from.With : from.Without;
            var to = way[id] ?? (way[id] = For(from.Mask ^ 1UL << id));
            Settle(e, to);
            var now = slots[e.Index];
            Chunk a = from.Chunks[old.Chunk], b = to.Chunks[now.Chunk];
            for (int i = 0; i < from.Kinds.Length; i++)
            {
                int column = to.ColumnOf(from.Kinds[i]);
                if (column >= 0) Array.Copy(a.Columns[i], old.Row, b.Columns[column], now.Row, 1);
            }
            Leave(old);
            Moves++;
        }

        /// <summary> Puts the entity at the end of an archetype </summary>
        void Settle(Entity e, Archetype archetype)
        {
            var chunks = archetype.Chunks;
            if (chunks.Count == 0 || chunks[chunks.Count - 1].Count == archetype.Capacity) chunks.Add(new Chunk(archetype));
            var chunk = chunks[chunks.Count - 1];
            int row = chunk.Count++;
            chunk.Entities[row] = e;
            for (int i = 0; i < chunk.Columns.Length; i++) Array.Clear(chunk.Columns[i], row, 1);
            slots[e.Index] = new Slot { Archetype = archetype, Chunk = chunks.Count - 1, Row = row, Version = e.Version };
        }

        /// <summary> Closes the hole an entity leaves with the last one of its archetype </summary>
        void Leave(Slot hole)
        {
            var chunks = hole.Archetype.Chunks;
            Chunk last = chunks[chunks.Count - 1], chunk = chunks[hole.Chunk];
            int row = --last.Count;
            if (last != chunk || row != hole.Row)
            {
                var moved = last.Entities[row];
                chunk.Entities[hole.Row] = moved;
                for (int i = 0; i < chunk.Columns.Length; i++) Array.Copy(last.Columns[i], row, chunk.Columns[i], hole.Row, 1);
                slots[moved.Index].Chunk = hole.Chunk;
                slots[moved.Index].Row = hole.Row;
            }
            if (last.Count == 0) chunks.RemoveAt(chunks.Count - 1);
        }

        /// <summary> Everyone with all of these kinds and none of those. The same question gives back the same query </summary>
        public Query Query(ulong all, ulong none = 0)
        {
            if (queries.TryGetValue((all, none), out var query)) return query;
            queries[(all, none)] = query = new Query(this, all, none);
            foreach (var archetype in Archetypes) query.Consider(archetype);
            return query;
        }
    }

    /// <summary> Which archetypes answer a question. It is settled once for each archetype, never for each entity </summary>
    public sealed class Query
    {
        readonly World world;
        readonly ulong all, none;
        readonly List<Archetype> archetypes = new List<Archetype>();
        readonly List<Chunk> chunks = new List<Chunk>();

        internal Query(World world, ulong all, ulong none)
        {
            this.world = world;
            this.all = all;
            this.none = none;
        }

        internal void Consider(Archetype a)
        {
            if ((a.Mask & all) == all && (a.Mask & none) == 0) archetypes.Add(a);
        }

        public int Count
        {
            get
            {
                int n = 0;
                foreach (var a in archetypes) n += a.Count;
                return n;
            }
        }

        /// <summary> Runs the work on every chunk, on several cores if asked. Chunks share nothing, so there is nothing to lock </summary>
        public void Each(Action<Chunk, int> work, bool spread = false)
        {
            chunks.Clear();
            foreach (var a in archetypes) chunks.AddRange(a.Chunks);
            world.Walking++;
            try
            {
                if (spread) DevTools.Shared.Threads.For(0, chunks.Count, i => work(chunks[i], i));
                else
                    for (int i = 0; i < chunks.Count; i++) work(chunks[i], i);
            }
            finally
            {
                world.Walking--;
            }
        }

        public int ChunkCount
        {
            get
            {
                int n = 0;
                foreach (var a in archetypes) n += a.Chunks.Count;
                return n;
            }
        }
    }

    /// <summary>
    ///     Changes written down while walking the chunks and made afterwards. One for each chunk, played in the order of
    ///     the chunks: the result is the same however many cores wrote them
    /// </summary>
    public sealed class Commands
    {
        enum What : byte { Add, Remove, Destroy }

        readonly List<(What what, Entity entity, int kind, int index)> list = new List<(What, Entity, int, int)>();
        readonly ValueList[] values = new ValueList[64];

        public int Count => list.Count;

        public void Add<T>(Entity e, T value) where T : struct
        {
            int id = Component.Id<T>();
            var mine = (ValueList<T>)(values[id] ?? (values[id] = Component.List(id)));
            list.Add((What.Add, e, id, mine.Values.Count));
            mine.Values.Add(value);
        }

        public void Remove<T>(Entity e) where T : struct => list.Add((What.Remove, e, Component.Id<T>(), 0));
        public void Destroy(Entity e) => list.Add((What.Destroy, e, 0, 0));

        /// <summary> An entity that died since is skipped: two systems may both have wanted something of it </summary>
        public void Play(World world)
        {
            foreach (var (what, entity, kind, index) in list)
            {
                if (!world.Alive(entity)) continue;
                if (what == What.Destroy) world.Destroy(entity);
                else if (what == What.Add) world.Give(entity, kind, values[kind], index);
                else world.Move(entity, kind, false);
            }
            list.Clear();
            foreach (var v in values) v?.Clear();
        }
    }
}
