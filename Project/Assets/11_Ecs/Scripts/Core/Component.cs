// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DevTools.Ecs
{
    /// <summary> A name for a thing, nothing else. The version tells a dead one from whoever took its place </summary>
    public readonly struct Entity : IEquatable<Entity>
    {
        public readonly int Index, Version;

        public Entity(int index, int version)
        {
            Index = index;
            Version = version;
        }

        public bool Equals(Entity other) => Index == other.Index && Version == other.Version;
        public override bool Equals(object other) => other is Entity e && Equals(e);
        public override int GetHashCode() => Index * 397 ^ Version;
        public override string ToString() => $"{Index}v{Version}";
    }

    /// <summary> Gives each kind of component a number, so that a set of kinds is the bits of one integer </summary>
    public static class Component
    {
        sealed class Kind
        {
            public string Name;
            public int Size;
            public Func<int, Array> Column;
            public Func<ValueList> List;
        }

        static readonly List<Kind> kinds = new List<Kind>();
        static readonly object gate = new object();

        static class Of<T> where T : struct
        {
            public static readonly int Id = Register();

            static int Register()
            {
                lock (gate)
                {
                    if (kinds.Count == 64) throw new InvalidOperationException("64 kinds of component at most: a set of them is one ulong");
                    kinds.Add(new Kind { Name = typeof(T).Name, Size = Marshal.SizeOf<T>(), Column = n => new T[n], List = () => new ValueList<T>() });
                    return kinds.Count - 1;
                }
            }
        }

        public static int Id<T>() where T : struct => Of<T>.Id;
        public static ulong Mask<T>() where T : struct => 1UL << Of<T>.Id;
        public static ulong Mask<A, B>() where A : struct where B : struct => Mask<A>() | Mask<B>();
        public static ulong Mask<A, B, C>() where A : struct where B : struct where C : struct => Mask<A, B>() | Mask<C>();

        public static string Name(int id) => kinds[id].Name;
        public static int Size(int id) => kinds[id].Size;
        internal static Array Column(int id, int length) => kinds[id].Column(length);
        internal static ValueList List(int id) => kinds[id].List();
    }

    /// <summary> Values of one kind waiting to be given to entities, without boxing any </summary>
    abstract class ValueList
    {
        public abstract void Clear();
        public abstract void Give(int index, Chunk chunk, int column, int row);
    }

    sealed class ValueList<T> : ValueList where T : struct
    {
        public readonly List<T> Values = new List<T>();
        public override void Clear() => Values.Clear();
        public override void Give(int index, Chunk chunk, int column, int row) => ((T[])chunk.Columns[column])[row] = Values[index];
    }
}
