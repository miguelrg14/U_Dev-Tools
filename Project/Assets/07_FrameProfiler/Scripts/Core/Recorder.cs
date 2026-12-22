// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DevTools.FrameProfiler
{
    /// <summary> One timed section of one frame: which marker, inside which other section, and when </summary>
    public struct Sample
    {
        public int Marker, Parent, Depth;
        public long Start, End, Allocated;
    }

    /// <summary> A marker merged over a frame: every call of the same name under the same parent counts once </summary>
    public struct Node
    {
        public int Marker, Depth, Calls;
        public double Total, Self; // milliseconds
        public long Allocated;
    }

    /// <summary>
    ///     Times named sections of code, nested, every frame, and keeps a history of whole frames. Begin and End write
    ///     into arrays that are reused, so measuring allocates nothing after the first frames. The clock and the
    ///     allocation counter can be replaced, which is how the tests drive it. Allocation is read as growth of the managed
    ///     heap: Mono's per-thread byte counter always reads 0, and the heap grows in whole blocks, so small allocations show
    ///     up as a few kilobytes every so often rather than byte by byte
    /// </summary>
    public sealed class Recorder
    {
        public const int MaxTracked = 12; // top-level markers kept in the history, by colour

        readonly Func<long> clock;
        readonly Func<long> allocated;
        readonly double toMs;
        readonly Dictionary<string, int> ids = new Dictionary<string, int>();
        public readonly List<string> Names = new List<string>();

        Sample[] samples = new Sample[256];
        int count, open = -1, frameStart;
        long frameBegan;
        public int Unbalanced { get; private set; }

        // History: a ring of frames
        public readonly int Capacity;
        readonly float[] totals, work;
        readonly float[] split; // per frame, the milliseconds of each tracked top-level marker
        readonly long[] allocations;
        readonly bool[] collected;
        int written;
        int gcCount;
        readonly Func<int> collections;

        /// <summary> The samples of the last finished frame, and of the worst frame kept by <see cref="Capture"/> </summary>
        public Sample[] Last = new Sample[0], Held = new Sample[0];
        public int LastCount, HeldCount, HeldFrame = -1;
        public float HeldMs;

        public Recorder(int capacity = 600, Func<long> clock = null, long frequency = 0, Func<long> allocated = null, Func<int> collections = null)
        {
            Capacity = capacity;
            this.clock = clock ?? Stopwatch.GetTimestamp;
            toMs = 1000.0 / (frequency > 0 ? frequency : Stopwatch.Frequency);
            this.allocated = allocated ?? (() => GC.GetTotalMemory(false));
            this.collections = collections ?? (() => GC.CollectionCount(0));
            totals = new float[capacity];
            work = new float[capacity];
            split = new float[capacity * MaxTracked];
            allocations = new long[capacity];
            collected = new bool[capacity];
            gcCount = this.collections();
            frameBegan = this.clock();
        }

        public int Id(string name)
        {
            if (ids.TryGetValue(name, out int id)) return id;
            id = Names.Count;
            ids[name] = id;
            Names.Add(name);
            return id;
        }

        public void Begin(string name) => Begin(Id(name));

        public void Begin(int marker)
        {
            if (count == samples.Length) Array.Resize(ref samples, samples.Length * 2);
            samples[count] = new Sample { Marker = marker, Parent = open, Depth = open < 0 ? 0 : samples[open].Depth + 1, Start = clock(), End = -1, Allocated = allocated() };
            open = count++;
        }

        public void End()
        {
            if (open < 0)
            {
                Unbalanced++;
                return;
            }
            ref var s = ref samples[open];
            s.End = clock();
            s.Allocated = Math.Max(0, allocated() - s.Allocated); // a collection inside the section shrinks the heap
            open = s.Parent;
        }

        public Scope Measure(string name)
        {
            Begin(name);
            return new Scope(this);
        }

        /// <summary> Disposing it ends the section, so <c>using (recorder.Measure("Physics"))</c> times a block </summary>
        public readonly struct Scope : IDisposable
        {
            readonly Recorder recorder;
            public Scope(Recorder r) => recorder = r;
            public void Dispose() => recorder.End();
        }

        public int Frames => written;

        /// <summary>
        ///     Closes the frame: anything still open is ended and counted as unbalanced, the frame goes into the history, and
        ///     <paramref name="frameMs"/> is its full length, render and waiting included
        /// </summary>
        public void EndFrame(float frameMs, long allocatedThisFrame = -1)
        {
            while (open >= 0)
            {
                Unbalanced++;
                End();
            }
            int slot = written % Capacity;
            totals[slot] = frameMs;
            Array.Clear(split, slot * MaxTracked, MaxTracked);
            double busy = 0;
            long bytes = 0;
            for (int i = 0; i < count; i++)
            {
                if (samples[i].Parent >= 0) continue;
                double ms = (samples[i].End - samples[i].Start) * toMs;
                busy += ms;
                bytes += samples[i].Allocated;
                if (samples[i].Marker < MaxTracked) split[slot * MaxTracked + samples[i].Marker] += (float)ms;
            }
            work[slot] = (float)busy;
            allocations[slot] = allocatedThisFrame >= 0 ? allocatedThisFrame : bytes;
            int gc = collections();
            collected[slot] = gc != gcCount;
            gcCount = gc;

            if (Last.Length < count) Last = new Sample[samples.Length];
            Array.Copy(samples, Last, count);
            LastCount = count;
            written++;
            count = 0;
            frameBegan = clock();
        }

        /// <summary> Keeps the last frame's samples as the one to look at </summary>
        public void Capture()
        {
            if (Held.Length < LastCount) Held = new Sample[Last.Length];
            Array.Copy(Last, Held, LastCount);
            HeldCount = LastCount;
            HeldFrame = written - 1;
            HeldMs = Total(0);
        }

        // ───────────────────────────── History ─────────────────────────────

        int Slot(int ago) => ((written - 1 - ago) % Capacity + Capacity) % Capacity;
        public int Kept => Math.Min(written, Capacity);
        /// <summary> Full length of the frame <paramref name="ago"/> frames back, 0 being the last </summary>
        public float Total(int ago) => totals[Slot(ago)];
        public float Work(int ago) => work[Slot(ago)];
        public float Split(int ago, int marker) => split[Slot(ago) * MaxTracked + marker];
        public long Allocated(int ago) => allocations[Slot(ago)];
        public bool Collected(int ago) => collected[Slot(ago)];

        readonly List<float> scratch = new List<float>();

        /// <summary> The <paramref name="p"/>-th percentile (0 to 100) of the last <paramref name="frames"/> frame lengths, interpolated </summary>
        public float Percentile(float p, int frames)
        {
            frames = Math.Min(frames, Kept);
            if (frames == 0) return 0f;
            scratch.Clear();
            for (int i = 0; i < frames; i++) scratch.Add(Total(i));
            scratch.Sort();
            return Percentile(scratch, p);
        }

        public static float Percentile(List<float> sorted, float p)
        {
            if (sorted.Count == 0) return 0f;
            double at = Math.Max(0, Math.Min(1, p / 100.0)) * (sorted.Count - 1);
            int lo = (int)Math.Floor(at), hi = Math.Min(sorted.Count - 1, lo + 1);
            return (float)(sorted[lo] + (sorted[hi] - sorted[lo]) * (at - lo));
        }

        /// <summary> Frames per second over the slowest 1 % of the last frames: what a player feels as stutter </summary>
        public float OnePercentLow(int frames)
        {
            frames = Math.Min(frames, Kept);
            if (frames == 0) return 0f;
            scratch.Clear();
            for (int i = 0; i < frames; i++) scratch.Add(Total(i));
            scratch.Sort();
            int worst = Math.Max(1, frames / 100);
            double sum = 0;
            for (int i = 0; i < worst; i++) sum += scratch[scratch.Count - 1 - i];
            return (float)(1000.0 / (sum / worst));
        }

        /// <summary> A frame is a spike when it takes longer than <paramref name="factor"/> times the median of the frames before it </summary>
        public bool IsSpike(int ago, float factor = 2f, int window = 120)
        {
            int n = Math.Min(window, Kept - ago - 1);
            if (n < 10) return false;
            scratch.Clear();
            for (int i = 1; i <= n; i++) scratch.Add(Total(ago + i));
            scratch.Sort();
            return Total(ago) > factor * Percentile(scratch, 50f);
        }

        // ───────────────────────────── Trees ─────────────────────────────

        /// <summary>
        ///     Merges the samples of one frame into a tree in depth-first order: calls of the same marker under the same
        ///     parent become one node with their count, total and self time
        /// </summary>
        public List<Node> Tree(Sample[] frame, int n, List<Node> into = null)
        {
            var nodes = into ?? new List<Node>();
            nodes.Clear();
            var children = new List<int>[n + 1];
            for (int i = 0; i < n; i++)
            {
                int p = frame[i].Parent < 0 ? n : frame[i].Parent;
                (children[p] ??= new List<int>()).Add(i);
            }
            WalkGroup(frame, children, new List<int> { n }, 0, nodes);
            return nodes;
        }

        void WalkGroup(Sample[] frame, List<int>[] children, List<int> parents, int depth, List<Node> nodes)
        {
            var merged = new List<int>();
            CollectSiblings(children, parents, merged);
            var byMarker = new List<(int marker, List<int> samples)>();
            foreach (int c in merged)
            {
                int k = byMarker.FindIndex(b => b.marker == frame[c].Marker);
                if (k < 0) byMarker.Add((frame[c].Marker, new List<int> { c }));
                else byMarker[k].samples.Add(c);
            }
            foreach (var (marker, group) in byMarker)
            {
                double total = 0, inner = 0;
                long bytes = 0;
                foreach (int c in group)
                {
                    total += (frame[c].End - frame[c].Start) * toMs;
                    bytes += frame[c].Allocated;
                    if (children[c] != null)
                        foreach (int g in children[c]) inner += (frame[g].End - frame[g].Start) * toMs;
                }
                nodes.Add(new Node { Marker = marker, Depth = depth, Calls = group.Count, Total = total, Self = total - inner, Allocated = bytes });
                WalkGroup(frame, children, group, depth + 1, nodes);
            }
        }

        static void CollectSiblings(List<int>[] children, List<int> parents, List<int> into)
        {
            foreach (int p in parents)
                if (children[p] != null) into.AddRange(children[p]);
        }

        public double Ms(Sample s) => (s.End - s.Start) * toMs;
    }
}
