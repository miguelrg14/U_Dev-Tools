// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace DevTools.FrameProfiler
{
    /// <summary>
    ///     Something to measure: a town of walkers with the usual systems of a game, each with a cheap way and a costly
    ///     one. Neighbours by testing every pair or through a grid, paths searched for a few walkers each frame, labels
    ///     built as new strings or into a reused buffer, and an autosave that writes everything out every few seconds, by
    ///     adding strings together or into one reused builder
    /// </summary>
    public sealed class Town
    {
        public const int Size = 64;
        public readonly bool[] Wall = new bool[Size * Size];
        public Vector2[] Position = new Vector2[0], Velocity = new Vector2[0];
        public int[] Target = new int[0];
        public List<int>[] Route = new List<int>[0];
        public string[] Labels = new string[0];
        public int Count { get; private set; }

        // The switches the panel shows
        public bool GridNeighbours = true, PooledLabels = true, Autosave = true, BuilderSave = true;
        public int PathsPerFrame = 4;
        public float AutosaveEvery = 3f;

        readonly System.Random random;
        readonly Recorder recorder;
        int nextPath, cursor;
        float sinceSave, time;

        // Reused buffers: the cheap paths allocate nothing once warm
        readonly int[] cellStart = new int[Size * Size + 1], cellItems = new int[4096], cellOf = new int[4096], cellFill = new int[Size * Size];
        readonly int[] cameFrom = new int[Size * Size];
        readonly float[] cost = new float[Size * Size];
        readonly List<int> open = new List<int>(256);
        readonly StringBuilder builder = new StringBuilder(1 << 16);
        char[][] labelBuffers = new char[0][];
        int[] labelLength = new int[0];

        public Town(int seed, Recorder recorder)
        {
            random = new System.Random(seed);
            this.recorder = recorder;
            for (int i = 0; i < Size; i++) Wall[i] = Wall[(Size - 1) * Size + i] = Wall[i * Size] = Wall[i * Size + Size - 1] = true;
            // Blocks of houses with streets between them
            for (int by = 4; by < Size - 6; by += 9)
                for (int bx = 4; bx < Size - 6; bx += 9)
                    for (int y = by; y < by + 6; y++)
                        for (int x = bx; x < bx + 6; x++)
                            if (random.NextDouble() < 0.85) Wall[y * Size + x] = true;
        }

        public void Resize(int n)
        {
            n = Mathf.Clamp(n, 1, cellItems.Length);
            int old = Count;
            Array.Resize(ref Position, n);
            Array.Resize(ref Velocity, n);
            Array.Resize(ref Target, n);
            Array.Resize(ref Route, n);
            Array.Resize(ref Labels, n);
            Array.Resize(ref labelBuffers, n);
            Array.Resize(ref labelLength, n);
            for (int i = old; i < n; i++)
            {
                Position[i] = Free();
                Velocity[i] = Vector2.zero;
                Target[i] = -1;
                Route[i] = new List<int>(64);
                labelBuffers[i] = new char[32];
            }
            Count = n;
        }

        Vector2 Free()
        {
            while (true)
            {
                int c = random.Next(Size * Size);
                if (!Wall[c]) return new Vector2(c % Size + 0.5f, c / Size + 0.5f);
            }
        }

        public static int Cell(Vector2 p) => Mathf.Clamp((int)p.y, 0, Size - 1) * Size + Mathf.Clamp((int)p.x, 0, Size - 1);

        public void Step(float dt)
        {
            time += dt;
            using (recorder.Measure("Steering"))
            {
                using (recorder.Measure("Neighbours")) Separate(dt);
                using (recorder.Measure("Follow")) Follow(dt);
            }
            using (recorder.Measure("Paths")) Paths();
            using (recorder.Measure("Labels")) Label();
            if (!Autosave) return;
            sinceSave += dt;
            if (sinceSave < AutosaveEvery) return;
            sinceSave = 0f;
            using (recorder.Measure("Autosave")) Save();
        }

        // ───────────────────────────── Systems ─────────────────────────────

        void Separate(float dt)
        {
            const float Reach = 1f; // no further than one cell, so the 3 × 3 cells around a walker hold every neighbour
            if (GridNeighbours)
            {
                using (recorder.Measure("Grid")) Bucket();
                for (int i = 0; i < Count; i++)
                {
                    var push = Vector2.zero;
                    int cx = (int)Position[i].x, cy = (int)Position[i].y;
                    for (int y = Math.Max(0, cy - 1); y <= Math.Min(Size - 1, cy + 1); y++)
                        for (int x = Math.Max(0, cx - 1); x <= Math.Min(Size - 1, cx + 1); x++)
                        {
                            int c = y * Size + x;
                            for (int k = cellStart[c]; k < cellStart[c + 1]; k++) push += Away(i, cellItems[k], Reach);
                        }
                    Velocity[i] += push * dt * 6f;
                }
            }
            else
                for (int i = 0; i < Count; i++)
                {
                    var push = Vector2.zero;
                    for (int j = 0; j < Count; j++) push += Away(i, j, Reach);
                    Velocity[i] += push * dt * 6f;
                }
        }

        Vector2 Away(int i, int j, float reach)
        {
            if (i == j) return Vector2.zero;
            var d = Position[i] - Position[j];
            float l = d.sqrMagnitude;
            if (l > reach * reach || l < 1e-6f) return Vector2.zero;
            return d / l * 0.1f;
        }

        /// <summary> Counting sort of the walkers by cell </summary>
        void Bucket()
        {
            Array.Clear(cellStart, 0, cellStart.Length);
            for (int i = 0; i < Count; i++) cellStart[(cellOf[i] = Cell(Position[i])) + 1]++;
            for (int c = 1; c < cellStart.Length; c++) cellStart[c] += cellStart[c - 1];
            Array.Copy(cellStart, cellFill, cellFill.Length);
            for (int i = 0; i < Count; i++) cellItems[cellFill[cellOf[i]]++] = i;
        }

        void Follow(float dt)
        {
            for (int i = 0; i < Count; i++)
            {
                var route = Route[i];
                var want = Vector2.zero;
                if (route.Count > 0)
                {
                    var next = new Vector2(route[route.Count - 1] % Size + 0.5f, route[route.Count - 1] / Size + 0.5f);
                    if ((next - Position[i]).sqrMagnitude < 0.25f) route.RemoveAt(route.Count - 1);
                    want = (next - Position[i]).normalized * 3f;
                }
                Velocity[i] = Vector2.Lerp(Velocity[i], want, 1f - Mathf.Exp(-6f * dt));
                var p = Position[i] + Velocity[i] * dt;
                if (Wall[Cell(new Vector2(p.x, Position[i].y))]) p.x = Position[i].x;
                if (Wall[Cell(new Vector2(p.x, p.y))]) p.y = Position[i].y;
                Position[i] = p;
            }
        }

        void Paths()
        {
            for (int k = 0; k < PathsPerFrame && Count > 0; k++)
            {
                int i = nextPath++ % Count;
                if (Route[i].Count > 0) continue;
                int goal = Cell(Free());
                Target[i] = goal;
                Search(Cell(Position[i]), goal, Route[i]);
            }
        }

        /// <summary> A* on the grid, four ways, into reused arrays. The route comes out goal first </summary>
        public bool Search(int from, int to, List<int> route)
        {
            route.Clear();
            for (int c = 0; c < cost.Length; c++) cost[c] = float.MaxValue;
            open.Clear();
            cost[from] = 0f;
            cameFrom[from] = -1;
            open.Add(from);
            int gx = to % Size, gy = to / Size;
            while (open.Count > 0)
            {
                int best = 0;
                float score = float.MaxValue;
                for (int k = 0; k < open.Count; k++)
                {
                    int c = open[k];
                    float f = cost[c] + Math.Abs(c % Size - gx) + Math.Abs(c / Size - gy);
                    if (f >= score) continue;
                    score = f;
                    best = k;
                }
                int here = open[best];
                open[best] = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                if (here == to)
                {
                    for (int c = to; c != from; c = cameFrom[c]) route.Add(c);
                    return true;
                }
                int hx = here % Size, hy = here / Size;
                for (int w = 0; w < 4; w++)
                {
                    int nx = hx + (w == 0 ? 1 : w == 1 ? -1 : 0), ny = hy + (w == 2 ? 1 : w == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= Size || ny >= Size) continue;
                    int n = ny * Size + nx;
                    if (Wall[n] || cost[here] + 1f >= cost[n]) continue;
                    if (cost[n] == float.MaxValue) open.Add(n);
                    cost[n] = cost[here] + 1f;
                    cameFrom[n] = here;
                }
            }
            return false;
        }

        void Label()
        {
            for (int i = 0; i < Count; i++)
            {
                int left = Route[i].Count;
                if (PooledLabels)
                {
                    // Written by hand into a buffer that lives as long as the walker
                    var buffer = labelBuffers[i];
                    int n = 0;
                    buffer[n++] = '#';
                    n = Digits(i, buffer, n);
                    buffer[n++] = ' ';
                    n = Digits(left, buffer, n);
                    buffer[n++] = ' ';
                    buffer[n++] = 's';
                    buffer[n++] = 't';
                    buffer[n++] = 'e';
                    buffer[n++] = 'p';
                    buffer[n++] = 's';
                    labelLength[i] = n;
                }
                else Labels[i] = "#" + i + " " + left + " steps";
            }
        }

        static int Digits(int value, char[] into, int at)
        {
            if (value == 0)
            {
                into[at] = '0';
                return at + 1;
            }
            int start = at;
            for (; value > 0; value /= 10) into[at++] = (char)('0' + value % 10);
            Array.Reverse(into, start, at - start);
            return at;
        }

        public string LabelOf(int i) => PooledLabels ? new string(labelBuffers[i], 0, labelLength[i]) : Labels[i];

        /// <summary> Everything written out as text, the way a quick save often is </summary>
        public void Save()
        {
            if (BuilderSave)
            {
                builder.Clear();
                builder.Append("{\"time\":").Append(time).Append(",\"walkers\":[");
                for (int i = 0; i < Count; i++)
                {
                    builder.Append("{\"x\":").Append(Position[i].x).Append(",\"y\":").Append(Position[i].y).Append(",\"route\":[");
                    for (int k = 0; k < Route[i].Count; k++)
                    {
                        if (k > 0) builder.Append(',');
                        builder.Append(Route[i][k]);
                    }
                    builder.Append("]}");
                    if (i < Count - 1) builder.Append(',');
                }
                builder.Append("]}");
                LastSave = builder.Length;
                return;
            }
            // Each walker's text is added to the whole: every addition copies everything written so far, so the cost
            // grows with the square of the walkers. Adding every number this way took 29 s for 800 walkers
            string text = "{\"time\":" + time + ",\"walkers\":[";
            for (int i = 0; i < Count; i++)
                text += "{\"x\":" + Position[i].x + ",\"y\":" + Position[i].y + ",\"route\":[" + string.Join(",", Route[i]) + "]}" + (i < Count - 1 ? "," : "");
            text += "]}";
            LastSave = text.Length;
        }

        /// <summary> Characters written by the last save </summary>
        public int LastSave { get; private set; }
    }
}
