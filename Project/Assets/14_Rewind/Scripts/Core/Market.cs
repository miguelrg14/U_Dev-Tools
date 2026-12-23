// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Rewind
{
    public enum Doing { Home, Going, Queuing, Leaving }
    public enum Prowl { Lurking, Stalking, Running }

    public class Purse : IRecorded
    {
        public int Minted;   // the coins there are in the market
        public int Sales;
        public int Seed;     // the dice of the game, part of its state
        public int Tick;
        public int Brushes;  // how often somebody has come close by a wall

        public void Record(Fields f)
        {
            f.Int("minted", () => ref Minted); f.Int("sales", () => ref Sales); f.Int("seed", () => ref Seed); f.Int("tick", () => ref Tick); f.Int("brushes", () => ref Brushes);
        }
    }

    public class Stall : IRecorded
    {
        public string Name;
        public float X, Y, Front; // Front: towards which the queue grows
        public int Till, Serving = -1, Until;

        public void Record(Fields f) { f.Int("till", () => ref Till); f.Int("serving", () => ref Serving); f.Int("until", () => ref Until); }
    }

    public class Walker : IRecorded
    {
        public string Name;
        public int Id;
        public float X, Y, Heading;
        public float Dx => (float)Math.Cos(Heading);
        public float Dy => (float)Math.Sin(Heading);

        public virtual void Record(Fields f) { f.Float("x", () => ref X, Market.Grain); f.Float("y", () => ref Y, Market.Grain); f.Float("heading", () => ref Heading, 1f / 16f); }
    }

    public class Shopper : Walker
    {
        public Doing Doing;
        public int Goal, Coins, Cart, Need, Until;
        public float Mood;
        public bool Beside; // already close by a wall

        public override void Record(Fields f)
        {
            f.Int("doing", () => (int)Doing, v => Doing = (Doing)v);
            f.Int("goal", () => ref Goal); f.Int("coins", () => ref Coins); f.Int("cart", () => ref Cart); f.Int("need", () => ref Need); f.Int("until", () => ref Until);
            f.Float("mood", () => ref Mood, 0.125f); f.Bool("beside", () => ref Beside);
            base.Record(f);
        }
    }

    public class Thief : Walker
    {
        public Prowl Doing;
        public int Mark = -1, Victim = -1, Loot, Until, Since;
        public bool Hidden, Jailed;

        public override void Record(Fields f)
        {
            f.Int("doing", () => (int)Doing, v => Doing = (Prowl)v);
            f.Int("mark", () => ref Mark); f.Int("victim", () => ref Victim); f.Int("loot", () => ref Loot); f.Int("until", () => ref Until); f.Int("since", () => ref Since);
            f.Bool("hidden", () => ref Hidden); f.Bool("jailed", () => ref Jailed);
            base.Record(f);
        }
    }

    public class Guard : Walker
    {
        public int Target = -1, Post, OrderX = -1, OrderY = -1;

        public override void Record(Fields f)
        {
            f.Int("target", () => ref Target); f.Int("post", () => ref Post); f.Int("orderx", () => ref OrderX); f.Int("ordery", () => ref OrderY);
            base.Record(f);
        }
    }

    /// <summary>
    ///     A toy market: shoppers with coins and carts, five stalls, a thief and two guards. It runs from its state and its inputs alone,
    ///     unless a cause of desync is switched on. It has three bugs planted in it, to be hunted.
    /// </summary>
    public class Market : IGame
    {
        public const float Grain = 1f / 128f, Seconds = 1f / 30f, Radius = 0.3f, HalfWide = 14f, HalfTall = 8f;
        public const int Rate = 30, Columns = 56, Rows = 32, Shoppers = 16;

        /// <summary> x, y, wide, tall of each wall: hedges, a garden wall, a fence, the fountain and the shed </summary>
        public static readonly (float X, float Y, float W, float H, int Look)[] Walls =
        {
            (-4.6f, -2.2f, 0.5f, 5f, 0), (1.8f, 1f, 4.8f, 0.5f, 1), (8.4f, 0.6f, 0.45f, 3.6f, 2), (-10.8f, -0.9f, 3.4f, 0.45f, 0),
            (-1.7f, -2.6f, 2.2f, 2.2f, 3), (9.4f, -3.4f, 3.2f, 2f, 4),
        };
        public static readonly (float X, float Y) Hideout = (12.9f, -5.6f), Jail = (-12.6f, -6.6f);
        static readonly (float X, float Y)[] Gates = { (-13.4f, 1.4f), (13.4f, 1.8f), (0.6f, -7.4f) };
        static readonly (float X, float Y)[][] Rounds =
        {
            new[] { (-11f, 2.2f), (-3f, 3f), (7f, 2.4f), (7.2f, -2f), (-2.5f, -4f), (-11f, -3.2f) },
            new[] { (11.5f, 2f), (11f, -6f), (2f, -3f), (2.2f, -0.4f), (7f, -1f) },
        };
        static readonly string[] Names = { "Ada", "Bea", "Carl", "Dora", "Emil", "Fina", "Gus", "Hilda", "Ivo", "Juno", "Kai", "Lola", "Milo", "Nora", "Otto", "Pia" };

        public readonly Purse Purse = new Purse();
        public readonly Stall[] Stalls =
        {
            new Stall { Name = "Bakery", X = -9f, Y = 5.4f, Front = -1f }, new Stall { Name = "Orchard", X = -1.6f, Y = 5.9f, Front = -1f },
            new Stall { Name = "Fishmonger", X = 5.8f, Y = 5.5f, Front = -1f }, new Stall { Name = "Florist", X = -7.4f, Y = -5.8f, Front = 1f },
            new Stall { Name = "Dairy", X = 5f, Y = -5.6f, Front = 1f },
        };
        public readonly Shopper[] People = new Shopper[Shoppers];
        public readonly Thief Magpie = new Thief { Name = "Magpie" };
        public readonly Guard[] Guards = { new Guard { Name = "Bruno" }, new Guard { Name = "Olga" } };
        public readonly List<Walker> Walkers = new List<Walker>();

        // ─── the planted bugs, and two real causes of desync
        public bool PushThroughWalls = true, CountTwice = true, ForgetTarget = true;
        public bool OutsideDice, LooseOrder;
        /// <summary> The five switches as text, a letter each </summary>
        public string Rules
        {
            get => (PushThroughWalls ? "w" : "") + (CountTwice ? "c" : "") + (ForgetTarget ? "g" : "") + (OutsideDice ? "d" : "") + (LooseOrder ? "o" : "");
            set { PushThroughWalls = value.Contains('w'); CountTwice = value.Contains('c'); ForgetTarget = value.Contains('g'); OutsideDice = value.Contains('d'); LooseOrder = value.Contains('o'); }
        }
        // what a game should never lean on: it is not in the state, so a second run does not get the same
        Random outside = new Random(77);

        static readonly bool[] blocked = new bool[Columns * Rows];
        static readonly Dictionary<int, byte[]> ways = new Dictionary<int, byte[]>();
        static readonly int[] open = new int[Columns * Rows];
        static readonly (int X, int Y)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) };
        Recorder record;


        static Market()
        {
            for (int i = 0; i < blocked.Length; i++)
            {
                float x = CellX(i % Columns), y = CellY(i / Columns);
                foreach (var w in Walls) if (x > w.X - 0.3f && x < w.X + w.W + 0.3f && y > w.Y - 0.3f && y < w.Y + w.H + 0.3f) blocked[i] = true;
            }
        }

        public Market(int seed = 5)
        {
            Purse.Seed = seed * 7919 + 1;
            int id = 1 + Stalls.Length;
            for (int i = 0; i < Shoppers; i++)
            {
                var p = People[i] = new Shopper { Name = Names[i], Id = id++ };
                Walkers.Add(p);
                var gate = Gates[i % Gates.Length];
                p.X = gate.X; p.Y = gate.Y;
                p.Until = 2 + i * 9;
            }
            Magpie.Id = id++; Walkers.Add(Magpie); Magpie.X = Hideout.X; Magpie.Y = Hideout.Y; Magpie.Until = 120;
            for (int i = 0; i < Guards.Length; i++) { Guards[i].Id = id++; Walkers.Add(Guards[i]); Guards[i].X = Rounds[i][0].X; Guards[i].Y = Rounds[i][0].Y; }
        }

        public void Replaying() => outside = new Random(4321);

        public void Register(Recorder r)
        {
            r.Watch("Market", Purse);
            foreach (var s in Stalls) r.Watch(s.Name, s);
            foreach (var w in Walkers) r.Watch(w.Name, w);
            foreach (var e in new[] { "sale", "steal", "caught", "arrive", "leave", "order", "hid" }) r.EventKind(e);
        }

        public static bool InWall(double x, double y)
        {
            foreach (var w in Walls) if (x > w.X && x < w.X + w.W && y > w.Y && y < w.Y + w.H) return true;
            return false;
        }

        public static string WallAt(double x, double y)
        {
            foreach (var w in Walls) if (x > w.X && x < w.X + w.W && y > w.Y && y < w.Y + w.H) return new[] { "a hedge", "the stone wall", "the fence", "the fountain", "the shed" }[w.Look];
            return null;
        }

        public Walker Of(int id) { int i = id - 1 - Stalls.Length; return i >= 0 && i < Walkers.Count ? Walkers[i] : null; }

        // ───────────────────────────── Dice ─────────────────────────────

        int Dice(int sides)
        {
            uint x = (uint)Purse.Seed;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            Purse.Seed = (int)x;
            return (int)(x % (uint)sides);
        }

        // ───────────────────────────── A tick ─────────────────────────────

        public void Step(IReadOnlyList<int> inputs, Recorder recorder)
        {
            record = recorder;
            Purse.Tick++;
            Orders(inputs); Done("Orders");
            foreach (var p in People) Think(p);
            Done("Shoppers.think");
            foreach (var p in People) Walk(p);
            Done("Shoppers.walk");
            Push(); Done("Crowd.push");
            Serve(); Done("Stalls.serve");
            Steal(); Done("Thief.act");
            foreach (var g in Guards) Watch(g, inputs);
            Done("Guards.watch");
            Drawings();
        }

        void Done(string who) => record?.By(who);

        void Say(string what, int from = -1, int to = -1, int value = 0) => record?.Event(what, from, to, value);

        /// <summary> An order to walk somewhere, or a push of the keys: (who, where) packed in one number </summary>
        public static int Order(int who, float x, float y) => who << 16 | Math.Clamp(Column(x), 0, Columns - 1) << 8 | Math.Clamp(Row(y), 0, Rows - 1);
        public static int Steer(int who, int dx, int dy) => 1 << 30 | who << 16 | (dx + 1) << 2 | (dy + 1);

        void Orders(IReadOnlyList<int> inputs)
        {
            foreach (int code in inputs)
            {
                var w = Of(code >> 16 & 255);
                if (w == null) continue;
                if ((code & 1 << 30) != 0) { Move(w, (code >> 2 & 3) - 1, (code & 3) - 1, 3.2f * Seconds); Collide(w); }
                else if (w is Guard g) { g.OrderX = code >> 8 & 255; g.OrderY = code & 255; Say("order", w.Id); }
            }
        }

        // ───────────────────────────── Walking ─────────────────────────────

        static int Column(float x) => (int)((x + HalfWide) * 2f);
        static int Row(float y) => (int)((y + HalfTall) * 2f);
        static float CellX(int c) => c * 0.5f - HalfWide + 0.25f;
        static float CellY(int r) => r * 0.5f - HalfTall + 0.25f;
        static int Cell(float x, float y) => Math.Clamp(Row(y), 0, Rows - 1) * Columns + Math.Clamp(Column(x), 0, Columns - 1);

        /// <summary> From every cell, which side leads to the goal. It depends only on the map, so it can be kept </summary>
        static byte[] Way(int goal)
        {
            if (ways.TryGetValue(goal, out var way)) return way;
            way = new byte[blocked.Length];
            for (int i = 0; i < way.Length; i++) way[i] = 255;
            way[goal] = 8;
            int from = 0, to = 0;
            open[to++] = goal;
            while (from < to)
            {
                int at = open[from++], x = at % Columns, y = at / Columns;
                for (int k = 0; k < 8; k++)
                {
                    int nx = x - Sides[k].X, ny = y - Sides[k].Y, n = ny * Columns + nx;
                    if (nx < 0 || ny < 0 || nx >= Columns || ny >= Rows || way[n] != 255 || blocked[n]) continue;
                    if (k > 3 && (blocked[ny * Columns + x] || blocked[y * Columns + nx])) continue;
                    way[n] = (byte)k;
                    open[to++] = n;
                }
            }
            return ways[goal] = way;
        }

        static bool Sees(float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            int n = 1 + (int)((Math.Abs(dx) + Math.Abs(dy)) * 4f);
            for (int i = 0; i <= n; i++) if (blocked[Cell(ax + dx * i / n, ay + dy * i / n)]) return false;
            return true;
        }

        /// <summary> A step towards a place, going round the walls. True on arriving </summary>
        bool Toward(Walker w, float x, float y, float speed, float near = 0.15f)
        {
            float dx = x - w.X, dy = y - w.Y, far = (float)Math.Sqrt(dx * dx + dy * dy);
            if (far <= near) return true;
            if (!Sees(w.X, w.Y, x, y))
            {
                int at = Cell(w.X, w.Y), k = Way(Cell(x, y))[at];
                if (k < 8) { dx = CellX(at % Columns + Sides[k].X) - w.X; dy = CellY(at / Columns + Sides[k].Y) - w.Y; }
            }
            Move(w, dx, dy, Math.Min(speed * Seconds, far));
            Collide(w);
            return false;
        }

        static void Move(Walker w, float dx, float dy, float length)
        {
            float l = (float)Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-5f) return;
            w.X += dx / l * length; w.Y += dy / l * length;
            w.Heading = (float)Math.Atan2(dy, dx);
        }

        static void Collide(Walker w)
        {
            foreach (var wall in Walls)
            {
                float left = w.X - (wall.X - Radius), right = wall.X + wall.W + Radius - w.X, low = w.Y - (wall.Y - Radius), high = wall.Y + wall.H + Radius - w.Y;
                if (left <= 0f || right <= 0f || low <= 0f || high <= 0f) continue;
                float m = Math.Min(Math.Min(left, right), Math.Min(low, high));
                if (m == left) w.X -= left; else if (m == right) w.X += right; else if (m == low) w.Y -= low; else w.Y += high;
            }
            w.X = Math.Clamp(w.X, -HalfWide + Radius, HalfWide - Radius);
            w.Y = Math.Clamp(w.Y, -HalfTall + Radius, HalfTall - Radius);
        }

        /// <summary> People do not stand inside one another; the thief in a hurry shoves them aside. Then the walls have their say </summary>
        void Push()
        {
            for (int i = 0; i < Walkers.Count; i++)
                for (int j = i + 1; j < Walkers.Count; j++)
                {
                    Walker a = Walkers[i], b = Walkers[j];
                    if (Away(a) || Away(b)) continue;
                    bool shove = a == Magpie && Magpie.Doing == Prowl.Running || b == Magpie && Magpie.Doing == Prowl.Running;
                    float dx = b.X - a.X, dy = b.Y - a.Y, d = dx * dx + dy * dy, room = shove ? 1.5f : Radius * 2f;
                    if (d >= room * room) continue;
                    float l = (float)Math.Sqrt(d);
                    if (l < 1e-4f) { dx = 1f; dy = 0f; l = 1f; }
                    float shift = (room - l) * 0.35f;
                    if (shove) shift = 0.9f;
                    dx /= l; dy /= l;
                    if (a != Magpie || !shove) { a.X -= dx * shift; a.Y -= dy * shift; }
                    if (b != Magpie || !shove) { b.X += dx * shift; b.Y += dy * shift; }
                }
            foreach (var w in Walkers) if (!Away(w)) Collide(w);
            foreach (var p in People) Brush(p);
        }

        /// <summary> Somebody coming close by a hedge or the stone wall steps aside </summary>
        void Brush(Shopper p)
        {
            if (p.Doing == Doing.Home) { p.Beside = false; return; }
            bool beside = false;
            foreach (var w in Walls)
            {
                if (w.Look > 1) continue;
                float nx = Math.Clamp(p.X, w.X, w.X + w.W), ny = Math.Clamp(p.Y, w.Y, w.Y + w.H), reach = Radius + 0.35f;
                if ((p.X - nx) * (p.X - nx) + (p.Y - ny) * (p.Y - ny) >= reach * reach) continue;
                beside = true;
                if (p.Beside) break;
                Purse.Brushes++;
                // the bug: every third such step aside is taken without asking the walls, and ends inside
                if (PushThroughWalls && Purse.Brushes % 3 == 1) { p.X = Math.Clamp(p.X, w.X + 0.15f, w.X + w.W - 0.15f); p.Y = Math.Clamp(p.Y, w.Y + 0.15f, w.Y + w.H - 0.15f); }
                break;
            }
            p.Beside = beside;
        }

        bool Away(Walker w) => w is Shopper s ? s.Doing == Doing.Home : w == Magpie && (Magpie.Hidden || Magpie.Jailed);

        // ───────────────────────────── Shoppers ─────────────────────────────

        void Think(Shopper p)
        {
            switch (p.Doing)
            {
                case Doing.Home:
                    if (Purse.Tick < p.Until) return;
                    var gate = Gates[Dice(Gates.Length)];
                    p.X = gate.X; p.Y = gate.Y;
                    p.Coins = 6 + Dice(9); p.Need = 2 + Dice(3); p.Cart = 0;
                    p.Mood = 12 + Dice(30);
                    Purse.Minted += p.Coins;
                    p.Goal = Choose(-1);
                    p.Doing = Doing.Going;
                    Say("arrive", p.Id);
                    break;
                case Doing.Going:
                    var s = Stalls[p.Goal];
                    if (Near(p, s.X, s.Y + s.Front * 1.5f, 1.7f)) { p.Doing = Doing.Queuing; p.Until = Purse.Tick; }
                    break;
                case Doing.Queuing:
                    p.Mood -= 0.125f * (Purse.Tick % 2);
                    if (p.Mood < -4f) Leave(p);
                    break;
            }
        }

        int Choose(int not)
        {
            int k = OutsideDice ? outside.Next(Stalls.Length) : Dice(Stalls.Length);
            return k == not ? (k + 1) % Stalls.Length : k;
        }

        static bool Near(Walker w, float x, float y, float d) => (w.X - x) * (w.X - x) + (w.Y - y) * (w.Y - y) < d * d;

        void Leave(Shopper p)
        {
            p.Doing = Doing.Leaving;
            int best = 0;
            for (int g = 1; g < Gates.Length; g++) if (Math.Abs(Gates[g].X - p.X) + Math.Abs(Gates[g].Y - p.Y) < Math.Abs(Gates[best].X - p.X) + Math.Abs(Gates[best].Y - p.Y)) best = g;
            p.Goal = best;
        }

        void Walk(Shopper p)
        {
            if (p.Doing == Doing.Home) return;
            if (p.Doing == Doing.Leaving)
            {
                if (!Toward(p, Gates[p.Goal].X, Gates[p.Goal].Y, 2.3f, 0.5f)) return;
                Purse.Minted -= p.Coins; // what was not spent goes home
                p.Coins = 0; p.Cart = 0; p.Doing = Doing.Home; p.Until = Purse.Tick + 60 + Dice(200);
                Say("leave", p.Id);
                return;
            }
            var s = Stalls[p.Goal];
            int ahead = 0;
            if (p.Doing == Doing.Queuing && s.Serving != p.Id)
            {
                ahead = 1;
                foreach (var o in People) if (o != p && o.Doing == Doing.Queuing && o.Goal == p.Goal && o.Id != s.Serving && (o.Until < p.Until || o.Until == p.Until && o.Id < p.Id)) ahead++;
            }
            // the queue bends along the stall
            float x = s.X + (ahead > 1 ? (ahead - 1) * 0.72f : 0f), y = s.Y + s.Front * (ahead == 0 ? 1.15f : 1.95f);
            Toward(p, x, y, 1.9f + p.Id % 4 * 0.15f);
        }

        void Serve()
        {
            for (int k = 0; k < Stalls.Length; k++)
            {
                var s = Stalls[k];
                if (s.Serving >= 0)
                {
                    var p = (Shopper)Of(s.Serving);
                    if (p.Doing != Doing.Queuing || p.Goal != k) { s.Serving = -1; continue; }
                    if (Purse.Tick < s.Until) continue;
                    int price = Math.Min(p.Coins, 1 + Dice(2));
                    p.Coins -= price; s.Till += price; Purse.Sales++;
                    // the bug: on every seventh sale the coins are booked by the hand and by the till as well
                    if (CountTwice && Purse.Sales % 7 == 0) s.Till += price;
                    p.Cart++; p.Need--;
                    Say("sale", p.Id, 1 + k, price);
                    s.Serving = -1;
                    if (p.Need <= 0 || p.Coins <= 0) Leave(p); else { p.Goal = Choose(k); p.Doing = Doing.Going; }
                    continue;
                }
                Shopper next = null;
                long best = long.MaxValue;
                foreach (var p in People)
                {
                    if (p.Doing != Doing.Queuing || p.Goal != k || !Near(p, s.X, s.Y, 4.5f)) continue;
                    // loose order: who is next hangs on how a set happens to be laid out in this run
                    long turn = LooseOrder ? (uint)((p.Id * 31 + outside.Next(8)) * 2654435761u) : (long)p.Until * 64 + p.Id;
                    if (turn < best) { best = turn; next = p; }
                }
                if (next != null) { s.Serving = next.Id; s.Until = Purse.Tick + 60; }
            }
        }

        // ───────────────────────────── The thief ─────────────────────────────

        void Steal()
        {
            var t = Magpie;
            if (t.Jailed)
            {
                if (Purse.Tick < t.Until) return;
                t.Jailed = false; t.Doing = Prowl.Lurking; t.Until = Purse.Tick + 90;
                return;
            }
            if (t.Hidden)
            {
                if (Purse.Tick < t.Until) return;
                t.Hidden = false; t.Doing = Prowl.Lurking; t.Until = Purse.Tick + 45;
                return;
            }
            switch (t.Doing)
            {
                case Prowl.Lurking:
                    Toward(t, -0.5f, 1.6f, 1.5f, 0.6f);
                    if (Purse.Tick < t.Until) return;
                    int start = Dice(Shoppers);
                    for (int i = 0; i < Shoppers; i++)
                    {
                        var p = People[(start + i) % Shoppers];
                        if (p.Doing != Doing.Queuing || p.Coins < 3) continue;
                        t.Mark = p.Id; t.Doing = Prowl.Stalking; t.Until = Purse.Tick + 300;
                        return;
                    }
                    break;
                case Prowl.Stalking:
                    var mark = (Shopper)Of(t.Mark);
                    if (mark.Doing == Doing.Home || Purse.Tick > t.Until) { t.Mark = -1; t.Doing = Prowl.Lurking; t.Until = Purse.Tick + 30; return; }
                    Toward(t, mark.X, mark.Y, 2.5f, 0.1f);
                    if (!Near(t, mark.X, mark.Y, 0.75f)) return;
                    t.Loot = Math.Min(mark.Coins, 4); mark.Coins -= t.Loot; mark.Mood -= 12f;
                    t.Victim = t.Mark; t.Mark = -1; t.Doing = Prowl.Running; t.Since = Purse.Tick;
                    Say("steal", t.Id, t.Victim, t.Loot);
                    break;
                case Prowl.Running:
                    if (!Toward(t, Hideout.X, Hideout.Y, 3.1f, 0.3f)) return;
                    t.Hidden = true; t.Until = Purse.Tick + 150;
                    Purse.Minted -= t.Loot; t.Loot = 0; t.Victim = -1; // spent in the dark
                    Say("hid", t.Id);
                    break;
            }
        }

        // ───────────────────────────── The guards ─────────────────────────────

        void Watch(Guard g, IReadOnlyList<int> inputs)
        {
            var t = Magpie;
            foreach (int code in inputs) if ((code & 1 << 30) != 0 && (code >> 16 & 255) == g.Id) return; // in somebody's hands
            if (g.Target >= 0 && (t.Hidden || t.Jailed)) g.Target = -1;
                        // a theft is heard all over the market, but only as it happens
            if (g.Target < 0 && t.Doing == Prowl.Running && !t.Hidden && !t.Jailed && Purse.Tick - t.Since < 8) g.Target = t.Id;
            // the bug: a timer meant for a thief out of sight runs from the theft and never looks: after it, the chase is dropped
            if (ForgetTarget && g.Target >= 0 && Purse.Tick - t.Since >= 24) g.Target = -1;
            if (g.Target >= 0)
            {
                Toward(g, t.X, t.Y, 3.25f, 0.1f);
                if (!Near(g, t.X, t.Y, 0.7f) || t.Hidden || t.Jailed) return;
                if (t.Victim >= 0) ((Shopper)Of(t.Victim)).Coins += t.Loot; else Purse.Minted -= t.Loot;
                Say("caught", g.Id, t.Id, t.Loot);
                // a victim already gone takes nothing home
                if (t.Victim >= 0 && ((Shopper)Of(t.Victim)).Doing == Doing.Home) { var v = (Shopper)Of(t.Victim); Purse.Minted -= v.Coins; v.Coins = 0; }
                t.Loot = 0; t.Victim = -1; t.Jailed = true; t.Until = Purse.Tick + 240; t.X = Jail.X; t.Y = Jail.Y; t.Doing = Prowl.Lurking;
                g.Target = -1;
                return;
            }
            if (g.OrderX >= 0)
            {
                if (Toward(g, CellX(g.OrderX), CellY(g.OrderY), 2.4f, 0.55f)) g.OrderX = g.OrderY = -1;
                return;
            }
            var round = Rounds[g == Guards[0] ? 0 : 1];
            if (Toward(g, round[g.Post % round.Length].X, round[g.Post % round.Length].Y, 1.7f, 0.5f)) g.Post = (g.Post + 1) % round.Length;
        }

        void Drawings()
        {
            if (record == null) return;
            var t = Magpie;
            foreach (var g in Guards) if (g.Target >= 0) { record.Line(g.X, g.Y, t.X, t.Y, 1); record.Ring(g.X, g.Y, 0.55f, 1); }
            if (t.Doing == Prowl.Stalking && !t.Hidden && !t.Jailed) { var m = Of(t.Mark); record.Line(t.X, t.Y, m.X, m.Y, 2); }
        }

        /// <summary> Whoever rules the market in the first recording: now and then a guard is sent somewhere </summary>
        public static void Mayor(Random random, int tick, Market market, List<int> into)
        {
            into.Clear();
            if (tick % 230 != 100) return;
            var g = market.Guards[random.Next(2)];
            into.Add(Order(g.Id, (float)random.NextDouble() * 20f - 10f, (float)random.NextDouble() * 8f - 4f));
        }
    }
}
