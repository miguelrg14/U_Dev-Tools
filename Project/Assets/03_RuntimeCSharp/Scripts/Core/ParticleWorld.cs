// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.RuntimeCSharp
{
    public sealed class Particle
    {
        public Vector2 Position, Velocity;
        public Color Color = Color.white;
        public float Age, Life, Seed, Size = 0.06f;
    }

    /// <summary>
    ///     What scripts see as <c>this</c>: settings they can read and change, plus a few helpers. Every public field
    ///     shows up as a live variable in the demo's panel
    /// </summary>
    public sealed class World
    {
        public Vector2 Gravity = new Vector2(0f, -6f);
        public float Spin = 2f, Pull = 0.6f, Bounce = 0.6f, Floor = -4f;
        public float Time;
        public int Count = 1500;
        public float Life = 4f;
        public Color Hot = new Color(1f, 0.55f, 0.2f), Cold = new Color(0.3f, 0.7f, 1f);

        public readonly List<string> Output = new List<string>();

        public void Log(object value)
        {
            Output.Add(value?.ToString() ?? "null");
            if (Output.Count > 200) Output.RemoveAt(0);
        }

        public float Noise(float x, float y) => Mathf.PerlinNoise(x, y) * 2f - 1f;
        public float Wave(float x) => Mathf.Sin(x);
    }

    /// <summary>
    ///     Particles from a fountain at the origin; a script compiled at runtime decides how each one moves every
    ///     frame, and the engine then moves it by its velocity and ages it
    /// </summary>
    public sealed class ParticleSystem2D
    {
        public readonly World World = new World();
        public readonly List<Particle> Particles = new List<Particle>();
        public Action<World, Particle, float> Rule;
        public Exception Failure { get; private set; }
        public double RuleMilliseconds { get; private set; }

        readonly System.Random random;
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        public ParticleSystem2D(int seed) => random = new System.Random(seed);

        float R() => (float)random.NextDouble();

        public void Respawn(Particle p)
        {
            float angle = Mathf.Lerp(70f, 110f, R()) * Mathf.Deg2Rad;
            p.Position = new Vector2(R() * 0.2f - 0.1f, -3.5f);
            p.Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Lerp(6f, 9f, R());
            p.Age = 0f;
            p.Life = World.Life * Mathf.Lerp(0.6f, 1f, R());
            p.Seed = R();
            p.Color = World.Cold;
        }

        /// <summary> Puts a new rule in and clears a previous failure </summary>
        public void SetRule(Action<World, Particle, float> rule)
        {
            Rule = rule;
            Failure = null;
        }

        public void Step(float dt)
        {
            World.Time += dt;
            int wanted = Mathf.Clamp(World.Count, 0, 20000);
            while (Particles.Count < wanted)
            {
                var p = new Particle();
                Respawn(p);
                p.Age = R() * p.Life; // spread the first wave out
                Particles.Add(p);
            }
            if (Particles.Count > wanted) Particles.RemoveRange(wanted, Particles.Count - wanted);

            watch.Restart();
            if (Rule != null && Failure == null)
            {
                try
                {
                    foreach (var p in Particles) Rule(World, p, dt);
                }
                catch (Exception e)
                {
                    // A script that throws stops running until it is changed; the game carries on
                    Failure = e;
                }
            }
            watch.Stop();
            RuleMilliseconds = watch.Elapsed.TotalMilliseconds;

            foreach (var p in Particles)
            {
                p.Position += p.Velocity * dt;
                p.Age += dt;
                if (p.Age > p.Life || p.Position.sqrMagnitude > 400f || float.IsNaN(p.Position.x)) Respawn(p);
            }
        }
    }
}
