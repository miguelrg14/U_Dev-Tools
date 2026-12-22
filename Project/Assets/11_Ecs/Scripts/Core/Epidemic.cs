// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DevTools.Ecs
{
    public struct Position { public float X, Y; }
    public struct Velocity { public float X, Y; }
    /// <summary> On fire, for so many seconds more, and lighting up whoever comes close </summary>
    public struct Burning { public float Left; }
    /// <summary> Been through it: cannot catch fire for a while </summary>
    public struct Immune { public float Left; }

    /// <summary>
    ///     Sparks that catch fire from each other. Being on fire is not a flag but a component, had or not: each system
    ///     asks for exactly who it needs and never looks at the rest
    /// </summary>
    public sealed class Epidemic
    {
        public const float Width = 1600, Height = 900;
        const int Cell = 10, CellsX = (int)Width / Cell, CellsY = (int)Height / Cell;

        public readonly World World = new World();
        public int Target;
        public float Catch = 1.2f, BurnTime = 2.5f, ImmuneTime = 7f, Deaths = 0.25f;
        public bool Spread = true;
        public float MoveMs, SpreadMs, BurnMs, ChangeMs;
        public int Changes { get; private set; }
        public int Frame { get; private set; }

        readonly int[] heat = new int[CellsX * CellsY];
        readonly List<Commands> commands = new List<Commands> { new Commands() };
        readonly Query everyone, burning, healthy, immune;
        readonly Random random;

        public Epidemic(int count, int seed)
        {
            Target = count;
            random = new Random(seed);
            everyone = World.Query(Component.Mask<Position, Velocity>());
            burning = World.Query(Component.Mask<Position, Burning>());
            healthy = World.Query(Component.Mask<Position>(), Component.Mask<Burning, Immune>());
            immune = World.Query(Component.Mask<Immune>());
            while (World.Count < count) Spawn();
        }

        void Spawn()
        {
            var e = World.Create(Component.Mask<Position, Velocity>());
            World.Get<Position>(e) = new Position { X = (float)random.NextDouble() * Width, Y = (float)random.NextDouble() * Height };
            double way = random.NextDouble() * Math.PI * 2, speed = 15 + random.NextDouble() * 45;
            World.Get<Velocity>(e) = new Velocity { X = (float)(Math.Cos(way) * speed), Y = (float)(Math.Sin(way) * speed) };
        }

        static int CellOf(Position p) => Math.Min(CellsY - 1, Math.Max(0, (int)(p.Y / Cell))) * CellsX + Math.Min(CellsX - 1, Math.Max(0, (int)(p.X / Cell)));

        /// <summary> A number from 0 to 1 that depends only on who asks and when: no shared generator between cores </summary>
        static float Chance(int who, int when)
        {
            uint h = (uint)who * 0x9E3779B1u ^ (uint)when * 0x85EBCA77u;
            h = (h ^ h >> 15) * 0xC2B2AE3Du;
            h = (h ^ h >> 13) * 0x27D4EB2Fu;
            return (h ^ h >> 16) * (1f / 4294967296f);
        }

        /// <summary> The commands of each chunk of a query, played once nobody walks it any more </summary>
        void Run(Query query, Action<Chunk, Commands> work)
        {
            while (commands.Count < query.ChunkCount) commands.Add(new Commands());
            query.Each((chunk, i) => work(chunk, commands[i]), Spread);
        }

        void Play()
        {
            var watch = Stopwatch.StartNew();
            foreach (var c in commands)
            {
                Changes += c.Count;
                c.Play(World);
            }
            ChangeMs += (float)watch.Elapsed.TotalMilliseconds;
        }

        public void Step(float dt)
        {
            Frame++;
            Changes = 0;
            ChangeMs = 0;
            var watch = Stopwatch.StartNew();
            everyone.Each((chunk, _) => Movement.Move(chunk.Get<Position>(), chunk.Get<Velocity>(), chunk.Count, dt), Spread);
            MoveMs = (float)watch.Elapsed.TotalMilliseconds;

            watch.Restart();
            Array.Clear(heat, 0, heat.Length);
            burning.Each((chunk, _) =>
            {
                var p = chunk.Get<Position>();
                for (int i = 0; i < chunk.Count; i++) heat[CellOf(p[i])]++;
            });
            // The same crowd ten times denser should not burn ten times faster
            float each = 7f * CellsX * CellsY / Math.Max(1, Target);
            Run(healthy, (chunk, c) =>
            {
                var p = chunk.Get<Position>();
                for (int i = 0; i < chunk.Count; i++)
                {
                    int near = heat[CellOf(p[i])];
                    if (near == 0) continue;
                    float share = Catch * dt * Math.Min(near * each, 4);
                    if (Chance(chunk.Entities[i].Index, Frame) < share) c.Add(chunk.Entities[i], new Burning { Left = BurnTime * (0.7f + 0.6f * Chance(chunk.Entities[i].Index, -Frame)) });
                }
            });
            SpreadMs = (float)watch.Elapsed.TotalMilliseconds;
            Play();

            watch.Restart();
            Run(burning, (chunk, c) =>
            {
                var b = chunk.Get<Burning>();
                for (int i = 0; i < chunk.Count; i++)
                {
                    if ((b[i].Left -= dt) > 0) continue;
                    var e = chunk.Entities[i];
                    if (Chance(e.Index, Frame) < Deaths) c.Destroy(e);
                    else
                    {
                        c.Remove<Burning>(e);
                        c.Add(e, new Immune { Left = ImmuneTime * (0.7f + 0.6f * Chance(e.Index, -Frame)) });
                    }
                }
            });
            BurnMs = (float)watch.Elapsed.TotalMilliseconds;
            Play();
            watch.Restart();
            Run(immune, (chunk, c) =>
            {
                var m = chunk.Get<Immune>();
                for (int i = 0; i < chunk.Count; i++)
                    if ((m[i].Left -= dt) <= 0) c.Remove<Immune>(chunk.Entities[i]);
            });
            BurnMs += (float)watch.Elapsed.TotalMilliseconds;
            Play();

            watch.Restart();
            for (int i = 0; i < 20000 && World.Count < Target; i++) Spawn();
            if (World.Count > Target) Thin();
            ChangeMs += (float)watch.Elapsed.TotalMilliseconds;
        }

        void Thin()
        {
            int over = Math.Min(40000, World.Count - Target);
            everyone.Each((chunk, i) =>
            {
                for (int k = 0; k < chunk.Count && over > 0; k++, over--) commands[0].Destroy(chunk.Entities[k]);
            });
            commands[0].Play(World);
        }

        /// <summary> Lights up, or protects, whoever is within reach of a place </summary>
        public int Touch(float x, float y, float reach, bool protect)
        {
            int touched = 0;
            everyone.Each((chunk, _) =>
            {
                if (protect ? chunk.Has<Immune>() : chunk.Has<Burning>() || chunk.Has<Immune>()) return;
                var p = chunk.Get<Position>();
                for (int i = 0; i < chunk.Count; i++)
                {
                    float dx = p[i].X - x, dy = p[i].Y - y;
                    if (dx * dx + dy * dy > reach * reach) continue;
                    touched++;
                    if (protect)
                    {
                        commands[0].Remove<Burning>(chunk.Entities[i]);
                        commands[0].Add(chunk.Entities[i], new Immune { Left = ImmuneTime });
                    }
                    else commands[0].Add(chunk.Entities[i], new Burning { Left = BurnTime });
                }
            });
            commands[0].Play(World);
            return touched;
        }

        public int Healthy => healthy.Count;
        public int Burnt => burning.Count;
        public int Protected => immune.Count;
        public Query Everyone => everyone;
    }

    public static class Movement
    {
        /// <summary> The same sum for the race below and for the sparks: only where the numbers are kept changes </summary>
        public static void Move(Position[] p, Velocity[] v, int count, float dt)
        {
            for (int i = 0; i < count; i++)
            {
                float x = p[i].X + v[i].X * dt, y = p[i].Y + v[i].Y * dt;
                if (x < 0 || x > Epidemic.Width)
                {
                    v[i].X = -v[i].X;
                    x = x < 0 ? -x : 2 * Epidemic.Width - x;
                }
                if (y < 0 || y > Epidemic.Height)
                {
                    v[i].Y = -v[i].Y;
                    y = y < 0 ? -y : 2 * Epidemic.Height - y;
                }
                p[i].X = x;
                p[i].Y = y;
            }
        }
    }

    /// <summary> The usual way: an object for each thing, with all it may ever need, and a method everyone overrides </summary>
    public abstract class Thing
    {
        public string Name;
        public bool Active = true, Visible = true;
        public int Layer, Team;
        public float Health = 100, Speed, Burning, Immune;
        public object Target, Weapon, Parent;
        public abstract void Tick(float dt);
    }

    public sealed class Spark : Thing
    {
        public float X, Y, VX, VY;

        public override void Tick(float dt)
        {
            if (!Active) return;
            X += VX * dt;
            Y += VY * dt;
            if (X < 0 || X > Epidemic.Width)
            {
                VX = -VX;
                X = X < 0 ? -X : 2 * Epidemic.Width - X;
            }
            if (Y < 0 || Y > Epidemic.Height)
            {
                VY = -VY;
                Y = Y < 0 ? -Y : 2 * Epidemic.Height - Y;
            }
        }
    }

    /// <summary> Moves the same number of things kept in four ways, and says how long a frame of each takes </summary>
    public static class Race
    {
        public static readonly string[] Names = { "Objects, shuffled", "Objects, in order", "Components", "Components, all cores" };

        public static float[] Run(int count, int frames = 15, int seed = 1)
        {
            var random = new Random(seed);
            var things = new Thing[count];
            var world = new World();
            for (int i = 0; i < count; i++)
            {
                float x = (float)random.NextDouble() * Epidemic.Width, y = (float)random.NextDouble() * Epidemic.Height, vx = (float)random.NextDouble() * 100 - 50, vy = (float)random.NextDouble() * 100 - 50;
                things[i] = new Spark { X = x, Y = y, VX = vx, VY = vy };
                var e = world.Create(Component.Mask<Position, Velocity>());
                world.Get<Position>(e) = new Position { X = x, Y = y };
                world.Get<Velocity>(e) = new Velocity { X = vx, Y = vy };
            }
            var query = world.Query(Component.Mask<Position, Velocity>());
            const float dt = 1 / 60f;
            var ms = new float[4];
            ms[1] = Time(frames, () => { foreach (var t in things) t.Tick(dt); });
            // After playing for a while, things are no longer in memory in the order they are visited
            for (int i = count - 1; i > 0; i--)
            {
                int k = random.Next(i + 1);
                (things[i], things[k]) = (things[k], things[i]);
            }
            ms[0] = Time(frames, () => { foreach (var t in things) t.Tick(dt); });
            ms[2] = Time(frames, () => query.Each((c, _) => Movement.Move(c.Get<Position>(), c.Get<Velocity>(), c.Count, dt)));
            ms[3] = Time(frames, () => query.Each((c, _) => Movement.Move(c.Get<Position>(), c.Get<Velocity>(), c.Count, dt), true));
            return ms;
        }

        /// <summary> The middle one of several, so that a hiccup does not count </summary>
        static float Time(int frames, Action frame)
        {
            var times = new float[frames];
            for (int i = 0; i < frames; i++)
            {
                var watch = Stopwatch.StartNew();
                frame();
                times[i] = (float)watch.Elapsed.TotalMilliseconds;
            }
            Array.Sort(times);
            return times[frames / 2];
        }
    }
}
