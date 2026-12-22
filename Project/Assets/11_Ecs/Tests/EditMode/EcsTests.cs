// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace DevTools.Ecs.Tests
{
    public class EcsTests
    {
        struct Health { public int Value; }
        struct Poison { public int Value; }
        struct Name { public int Value; }

        [Test]
        public void AComponent_IsThereWhileItIsHad()
        {
            var world = new World();
            var e = world.Create();
            Assert.IsFalse(world.Has<Health>(e));
            world.Add(e, new Health { Value = 7 });
            Assert.AreEqual(7, world.Get<Health>(e).Value);
            world.Get<Health>(e).Value++;
            world.Add(e, new Poison { Value = 3 });
            Assert.AreEqual(8, world.Get<Health>(e).Value, "it moves with the entity");
            world.Remove<Health>(e);
            Assert.IsFalse(world.Has<Health>(e));
            Assert.AreEqual(3, world.Get<Poison>(e).Value);
            Assert.Throws<InvalidOperationException>(() => world.Get<Health>(e));
        }

        [Test]
        public void ADeadEntity_IsNotMistakenForWhoeverTakesItsPlace()
        {
            var world = new World();
            var old = world.Create(Component.Mask<Health>());
            world.Destroy(old);
            var heir = world.Create(Component.Mask<Health>());
            Assert.AreEqual(old.Index, heir.Index);
            Assert.IsFalse(world.Alive(old));
            Assert.IsTrue(world.Alive(heir));
            Assert.AreEqual(0, world.Get<Health>(heir).Value, "it inherits nothing");
            Assert.Throws<InvalidOperationException>(() => world.Destroy(old));
        }

        [Test]
        public void ThousandsOfRandomChanges_AgreeWithDictionaries()
        {
            var world = new World();
            var random = new Random(1);
            var model = new Dictionary<Entity, int?[]>();
            var alive = new List<Entity>();
            for (int step = 0; step < 60000; step++)
            {
                int what = random.Next(10);
                if (alive.Count == 0 || what < 2 && alive.Count < 5000)
                {
                    var e = world.Create();
                    alive.Add(e);
                    model[e] = new int?[3];
                    continue;
                }
                int at = random.Next(alive.Count), kind = random.Next(3), value = random.Next();
                var who = alive[at];
                if (what == 2)
                {
                    world.Destroy(who);
                    model.Remove(who);
                    alive[at] = alive[alive.Count - 1];
                    alive.RemoveAt(alive.Count - 1);
                }
                else if (what < 7)
                {
                    if (kind == 0) world.Add(who, new Health { Value = value });
                    else if (kind == 1) world.Add(who, new Poison { Value = value });
                    else world.Add(who, new Name { Value = value });
                    model[who][kind] = value;
                }
                else
                {
                    if (kind == 0) world.Remove<Health>(who);
                    else if (kind == 1) world.Remove<Poison>(who);
                    else world.Remove<Name>(who);
                    model[who][kind] = null;
                }
            }
            Assert.AreEqual(model.Count, world.Count);
            foreach (var pair in model)
            {
                Assert.AreEqual(pair.Value[0], world.Has<Health>(pair.Key) ? world.Get<Health>(pair.Key).Value : (int?)null);
                Assert.AreEqual(pair.Value[1], world.Has<Poison>(pair.Key) ? world.Get<Poison>(pair.Key).Value : (int?)null);
                Assert.AreEqual(pair.Value[2], world.Has<Name>(pair.Key) ? world.Get<Name>(pair.Key).Value : (int?)null);
            }
            int seen = 0;
            foreach (var a in world.Archetypes)
            {
                for (int i = 0; i < a.Chunks.Count; i++)
                {
                    seen += a.Chunks[i].Count;
                    if (i + 1 < a.Chunks.Count) Assert.AreEqual(a.Capacity, a.Chunks[i].Count, "only the last chunk may have room");
                }
            }
            Assert.AreEqual(world.Count, seen);
            // And questions find exactly who they should, archetypes made after asking included
            Assert.AreEqual(model.Values.Count(v => v[0] != null && v[1] == null), world.Query(Component.Mask<Health>(), Component.Mask<Poison>()).Count);
            Assert.AreEqual(model.Values.Count(v => v[1] != null && v[2] != null), world.Query(Component.Mask<Poison, Name>()).Count);
        }

        [Test]
        public void AQuery_KnowsArchetypesThatCameLater()
        {
            var world = new World();
            var query = world.Query(Component.Mask<Health>());
            Assert.AreEqual(0, query.Count);
            world.Add(world.Create(), new Health());
            world.Create(Component.Mask<Health, Name>());
            Assert.AreEqual(2, query.Count);
            Assert.AreSame(query, world.Query(Component.Mask<Health>()));
        }

        [Test]
        public void MovingEntitiesWhileWalkingThem_IsRefused_AndCommandsDoIt()
        {
            var world = new World();
            for (int i = 0; i < 5000; i++) world.Add(world.Create(), new Health { Value = i });
            var query = world.Query(Component.Mask<Health>());
            Assert.Throws<InvalidOperationException>(() => query.Each((chunk, _) => world.Remove<Health>(chunk.Entities[0])));
            var commands = new Commands();
            query.Each((chunk, _) =>
            {
                var h = chunk.Get<Health>();
                for (int i = 0; i < chunk.Count; i++)
                    if (h[i].Value % 3 == 0) commands.Destroy(chunk.Entities[i]);
                    else if (h[i].Value % 3 == 1) commands.Add(chunk.Entities[i], new Poison { Value = h[i].Value * 2 });
            });
            commands.Play(world);
            Assert.AreEqual(5000 - 1667, world.Count);
            int poisoned = 0;
            world.Query(Component.Mask<Health, Poison>()).Each((chunk, _) =>
            {
                for (int i = 0; i < chunk.Count; i++) Assert.AreEqual(chunk.Get<Health>()[i].Value * 2, chunk.Get<Poison>()[i].Value);
                poisoned += chunk.Count;
            });
            Assert.AreEqual(1667, poisoned);
        }

        [Test]
        public void Chunks_AreAboutSixteenKilobytes()
        {
            var world = new World();
            var e = world.Create(Component.Mask<Position, Velocity>());
            Assert.AreEqual(16 * 1024 / (8 + 8 + 8), world.ArchetypeOf(e).Capacity);
        }

        [Test]
        public void OneCoreOrAll_TheSameSparksBurn()
        {
            ulong Run(bool spread)
            {
                var e = new Epidemic(20000, 5) { Spread = spread };
                e.Touch(800, 450, 80, false);
                for (int i = 0; i < 240; i++) e.Step(1 / 60f);
                Assert.Greater(e.Burnt, 50);
                ulong hash = 17;
                e.Everyone.Each((chunk, _) =>
                {
                    for (int i = 0; i < chunk.Count; i++)
                        hash = hash * 31 + (ulong)chunk.Entities[i].GetHashCode() + (ulong)BitConverter.ToInt32(BitConverter.GetBytes(chunk.Get<Position>()[i].X), 0);
                });
                return hash;
            }
            Assert.AreEqual(Run(false), Run(true));
        }

        [Test]
        public void Sparks_KeepTheirNumber_AndStayInside()
        {
            var e = new Epidemic(5000, 2) { Deaths = 1 };
            e.Touch(800, 450, 300, false);
            for (int i = 0; i < 400; i++) e.Step(1 / 60f);
            Assert.AreEqual(5000, e.World.Count);
            Assert.AreEqual(5000, e.Healthy + e.Burnt + e.Protected);
            e.Everyone.Each((chunk, _) =>
            {
                foreach (var p in chunk.Get<Position>().Take(chunk.Count))
                {
                    Assert.That(p.X, Is.InRange(0, Epidemic.Width));
                    Assert.That(p.Y, Is.InRange(0, Epidemic.Height));
                }
            });
            e.Target = 1000;
            e.Step(1 / 60f);
            Assert.AreEqual(1000, e.World.Count);
        }

        [Test]
        public void ObjectsAndComponents_EndInTheSamePlace()
        {
            var p = new[] { new Position { X = 5, Y = 890 } };
            var v = new[] { new Velocity { X = -40, Y = 70 } };
            var spark = new Spark { X = 5, Y = 890, VX = -40, VY = 70 };
            for (int i = 0; i < 600; i++)
            {
                Movement.Move(p, v, 1, 1 / 60f);
                spark.Tick(1 / 60f);
            }
            Assert.AreEqual(spark.X, p[0].X, 1e-3f);
            Assert.AreEqual(spark.Y, p[0].Y, 1e-3f);
        }

        [Test]
        public void SteppingAllocatesNothingForEachSpark()
        {
            var e = new Epidemic(20000, 1) { Spread = false };
            e.Touch(800, 450, 200, false);
            for (int i = 0; i < 600; i++) e.Step(1 / 60f);
            long before = GC.GetTotalMemory(true);
            for (int i = 0; i < 60; i++) e.Step(1 / 60f);
            Assert.Less(GC.GetTotalMemory(false) - before, 2_000_000, "a few chunks and closures a frame, not something for each spark");
        }
    }
}
