// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using DevTools.Shared;
using Keys = UnityEngine.InputSystem.Key;

namespace DevTools.Rewind
{
    /// <summary> A toy market and the debugger that records it: stop, drag back, ask when, and play on from any moment </summary>
    [DemoScene("RW_Rewind")]
    public partial class RewindDemo : MonoBehaviour
    {
        const int MostLanes = 4;
        static readonly float[] Speeds = { 1f, 0.25f, 0.1f, 4f };
        Market market;
        Session session;
        Track track, ghost;
        readonly System.Random mayor = new System.Random(3);
        int seed;
        readonly List<int> inputs = new List<int>(), differ = new List<int>();
        Paint paint, ground;
        Camera cam;

        int direction = 1, speed, picked, matchAt = -1, order = -1, field = -1;
        float owed, viewFrom, viewTo = 1f;
        bool follow = true, trails = true, still;
        readonly List<int> lanes = new List<int>();
        Search search;
        string question = "wall(*)", complaint, told, proof, checkSays, compareSays;
        float toldUntil, recordMicros, seekMillis;
        int investigating = -1;
        bool[] broken = { true, true, true };

        void Awake()
        {
            cam = Camera.main;
            paint = new Paint(1);
            ground = new Paint();
            MarketView.Ground(ground);
            ground.Upload();
            if (cam != null) { cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color32(20, 23, 32, 255); }
            Record(null);
            var args = Environment.GetCommandLineArgs();
            string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            if (Array.IndexOf(args, "-captureScene") >= 0)
            {
                still = true;
                if (Arg("-rwHideHelp") != null) Invoke(nameof(HideHelp), 1f);
                if (Arg("-rwCase") is string c) Hunt(int.Parse(c) - 1);
                if (Arg("-rwText") is string q) { question = q; Ask(); Jump(1); }
                if (Arg("-rwPick") is string who) Pick(session.Recorder.FindObject(who));
                if (Arg("-rwAt") is string t) Seek(int.Parse(t));
                if (Arg("-rwBranch") is string b)
                {
                    Seek(int.Parse(b)); Branch();
                    var g = market.Guards[0];
                    for (int i = 0; i < 160; i++) Play1(i == 0 ? Market.Order(g.Id, 8f, -5f) : i == 1 ? Market.Order(market.Guards[1].Id, -9f, 3f) : 0);
                    Pick(g.Id); direction = 0;
                }
                if (Arg("-rwCause") is string cause) { Plant(int.Parse(cause)); Check(); }
                if (Arg("-rwRun") != null) { direction = 1; Invoke(nameof(Report), 6f); frames = Time.frameCount; since = Time.realtimeSinceStartup; Invoke(nameof(Mark), 2f); }
            }
        }

        int frames;
        float since;
        void Mark() { frames = Time.frameCount; since = Time.realtimeSinceStartup; }
        void Report() => UnityEngine.Debug.Log("[Rewind] " + ((Time.frameCount - frames) / (Time.realtimeSinceStartup - since)).ToString("0") + " frames a second, tick " + session.Now + ", vsync " + QualitySettings.vSyncCount);

        // the overlay with the help is not ours: the key that closes it is pressed for the picture
        void HideHelp() { if (Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Keys.H)); Invoke(nameof(Release), 0.2f); }
        void Release() { if (Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); }

        void OnDestroy() { paint?.Dispose(); ground?.Dispose(); }

        /// <summary> A new market, recorded for a while at once, so that there is a past to look into. Null: the first time, find one that shows all three bugs </summary>
        void Record(Market with)
        {
            if (with == null) { session = Cases.Find(Cases.Seed, out seed); market = (Market)session.Game; }
            else { market = with; session = Cases.Play(market, seed); }
            // what a tick costs, game and recording, over a short run of its own
            var watch = Stopwatch.StartNew();
            Cases.Play(new Market(seed), seed, 600);
            recordMicros = (float)watch.Elapsed.TotalMilliseconds * 1000f / 600f;
            track = new Track(session.Recorder); ghost = new Track(session.Recorder);
            track.Update(session.Tape);
            viewFrom = track.First; viewTo = track.Last;
            search = null; complaint = null; checkSays = compareSays = proof = null; matchAt = -1;
            direction = 0;
            if (picked <= 0 || picked >= session.Recorder.Objects.Count) Pick(market.People[0].Id);
            else Pick(picked);
            if (!still) direction = 1;
        }

        void Say(string what) { told = what; toldUntil = Time.unscaledTime + 5f; }

        // ───────────────────────────── Time ─────────────────────────────

        bool AtHead => session.Now == session.Tape.Last;

        /// <summary> One new tick at the head, with the orders of whoever is in charge </summary>
        void Play1(int command)
        {
            inputs.Clear();
            if (session.BranchedAt < 0) Market.Mayor(mayor, session.Tape.Last + 1, market, inputs);
            if (command != 0) inputs.Add(command);
            session.Advance(inputs);
            track.Update(session.Tape);
        }

        void Seek(int tick)
        {
            var watch = Stopwatch.StartNew();
            session.Go(tick);
            seekMillis = (float)watch.Elapsed.TotalMilliseconds;
        }

        void Step(int by) { direction = 0; Seek(session.Now + by); Show(session.Now); }

        void Branch()
        {
            session.Branch(session.Now);
            ghost.Update(session.Ghost); track.Update(session.Tape);
            direction = 0; order = -1; search = null;
            Say("Branched on tick " + session.BranchedAt + ": the old future is the ghost. Press Space, then steer with W A S D or right click.");
        }

        /// <summary> Keeps the tick in sight on the timeline </summary>
        void Show(int tick)
        {
            float wide = viewTo - viewFrom;
            if (tick > viewTo) { viewTo = tick + wide * 0.1f; viewFrom = viewTo - wide; }
            else if (tick < viewFrom) { viewFrom = tick - wide * 0.1f; viewTo = viewFrom + wide; }
            Clamp();
        }

        void Clamp()
        {
            float all = Mathf.Max(30, track.Last - track.First), wide = Mathf.Clamp(viewTo - viewFrom, 30f, all);
            viewFrom = Mathf.Clamp(viewFrom, track.First, Mathf.Max(track.First, track.Last - wide));
            viewTo = viewFrom + wide;
        }

        // ───────────────────────────── Looking ─────────────────────────────

        void Pick(int obj)
        {
            if (obj < 0 || obj >= session.Recorder.Objects.Count) return;
            picked = obj; field = -1;
            lanes.Clear();
            var r = session.Recorder;
            string name = r.Objects[obj].Name;
            foreach (var f in new[] { "coins", "mood", "cart", "till", "serving", "target", "loot", "minted", "sales", "x", "y" })
                if (r.Find(name, f) >= 0 && lanes.Count < 3) lanes.Add(r.Find(name, f));
        }

        void Lane(int channel)
        {
            field = channel;
            if (!lanes.Contains(channel)) { lanes.Add(channel); if (lanes.Count > MostLanes) lanes.RemoveAt(0); }
        }

        void Ask()
        {
            matchAt = -1; search = null; complaint = null; proof = null;
            try
            {
                search = new Search(session.Recorder, new Query(session.Recorder, question, Market.InWall));
                search.Update(session.Tape);
            }
            catch (QueryError e) { complaint = e.Message + " (at " + (e.At + 1) + ")"; }
        }

        void Jump(int way)
        {
            if (search == null) Ask();
            if (search == null) return;
            search.Update(session.Tape);
            if (search.Matches.Count == 0) { Say("No tick matches."); return; }
            // from the match stood on, by number: two objects may match on one tick
            int i = matchAt >= 0 && matchAt < search.Matches.Count && search.Matches[matchAt].Tick == session.Now ? matchAt + way : search.Next(session.Now, way);
            if (i < 0 || i >= search.Matches.Count) i = way > 0 ? 0 : search.Matches.Count - 1;
            matchAt = i;
            var m = search.Matches[i];
            direction = 0;
            if (m.Object >= 0) Pick(m.Object);
            Seek(m.Tick); Show(m.Tick);
        }

        void Hunt(int which)
        {
            investigating = which;
            question = Cases.Questions[which];
            Ask(); matchAt = -1;
            direction = 0;
            Seek(session.Tape.First);
            if (search == null || search.Matches.Count == 0) { proof = "Asked over " + session.Tape.Count + " ticks: it never happens" + (broken[which] ? "." : " in the fixed build."); Seek(session.Tape.Last); return; }
            Jump(1);
            var r = session.Recorder;
            var at = search.Matches[matchAt];
            session.View.At(session.Tape, at.Tick);
            string Writer(int channel) { foreach (var c in session.View.Changes) if (c.Channel == channel) return r.Writers[c.Writer]; return "nothing"; }
            if (which == 0)
            {
                var w = market.Of(at.Object);
                proof = "Proved on tick " + at.Tick + ": " + w.Name + " stands inside " + Market.WallAt(w.X, w.Y) + " at (" + w.X.ToString("0.00") + ", " + w.Y.ToString("0.00") + "). Put there by " + Writer(r.Find(w.Name, "x")) + ".";
            }
            else if (which == 1)
            {
                foreach (var s in market.Stalls)
                {
                    int till = r.Find(s.Name, "till");
                    double rose = session.View.Values[till] - session.View.Before[till];
                    if (rose <= 0) continue;
                    Pick(r.FindObject(s.Name));
                    int paid = 0;
                    foreach (var e in session.View.Events) if (r.Events[e.Kind] == "sale") paid = e.Value;
                    proof = "Proved on tick " + at.Tick + ": a sale of " + paid + " raised " + s.Name + ".till by " + rose + ". Written by " + Writer(till) + ".";
                    Lane(till);
                }
                Lane(r.Find("Market", "minted"));
            }
            else
            {
                var name = r.Objects[at.Object].Name;
                proof = "Proved on tick " + at.Tick + ": " + name + ".target fell to none with the thief still loose. Written by " + Writer(r.Find(name, "target")) + ".";
                Lane(r.Find(name, "target"));
            }
        }

        /// <summary> Records again with the bug of a case fixed, or put back </summary>
        void Fix(int which)
        {
            broken[which] = !broken[which];
            var m = new Market(seed) { PushThroughWalls = broken[0], CountTwice = broken[1], ForgetTarget = broken[2] };
            Record(m);
            Hunt(which);
        }

        void Plant(int cause)
        {
            var m = new Market(seed) { PushThroughWalls = broken[0], CountTwice = broken[1], ForgetTarget = broken[2], OutsideDice = cause == 1, LooseOrder = cause == 2 };
            investigating = -1;
            Record(m);
            checkSays = cause == 0 ? "No cause planted." : cause == 1 ? "Planted: a stall is chosen with dice from outside the state." : "Planted: a queue is served in the order a set happens to have.";
        }

        void Check()
        {
            direction = 0;
            var watch = Stopwatch.StartNew();
            var d = session.Check();
            var r = session.Recorder;
            string cost = d.Probes + (d.Probes == 1 ? " run" : " runs") + ", " + d.TicksRun.ToString("N0") + " ticks in " + watch.Elapsed.TotalMilliseconds.ToString("0") + " ms";
            if (!d.Found) { checkSays = "It repeats: run again from tick " + d.From + ", every field agrees. " + cost + "."; Seek(session.Tape.Last); return; }
            int c = d.Channels[0];
            if (d.Elsewhere != null)
            {
                checkSays = "Recorded on " + d.Elsewhere + ", run again on " + r.Platform + ": on tick " + d.Tick + " " + r.Title(c) + " differs. Fractions need not come out the same on two platforms, so this is no proof of a desync. Record here to check that.";
                Seek(d.Tick); Show(d.Tick); return;
            }
            checkSays = "They part on tick " + d.Tick + ": " + r.Title(c) + " was " + Value(c, d.Recorded) + ", run again " + Value(c, d.Again) + ". Written by " + d.Writer + "."
                        + (d.Channels.Count > 1 ? " " + (d.Channels.Count - 1) + " more fields differ." : "") + " Found by halving: " + cost + ".";
            Pick(r.Channels[c].Object); Lane(c);
            Seek(d.Tick); Show(d.Tick);
        }

        void CompareWays()
        {
            if (session.Foreign) { compareSays = "Recorded on " + session.Tape.Origin + ": here it can only be restored, not compared with running again."; return; }
            var (error, wrong) = session.Compare(session.Now);
            compareSays = "Restore against run again, here: " + (wrong == 0 ? "exact fields agree" : wrong + " exact fields differ") + ", rounded ones are off by " + error.ToString("0.0000") + " at most.";
        }

        // ───────────────────────────── Keeping ─────────────────────────────

        string SavePath => Path.Combine(Application.persistentDataPath, "rewind.txt");

        void Open(string text)
        {
            try
            {
                var tape = Archive.FromText(session.Recorder, text, session.Recorder.Budget);
                session.Open(tape);
                broken[0] = market.PushThroughWalls; broken[1] = market.CountTwice; broken[2] = market.ForgetTarget;
                track = new Track(session.Recorder); track.Update(session.Tape);
                viewFrom = track.First; viewTo = track.Last; search = null; proof = null; direction = 0;
                Say("Loaded " + tape.Count + " ticks recorded on " + tape.Origin + ", checksum good.");
            }
            catch (FormatException e) { Say("Not loaded: " + e.Message + "."); }
        }

        // ───────────────────────────── Each frame ─────────────────────────────

        void Update()
        {
            Keys_();
            if (direction != 0)
            {
                owed += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * Market.Rate * Speeds[speed];
                int command = 0;
                if (session.BranchedAt >= 0 && AtHead && direction > 0 && market.Of(picked) != null)
                {
                    int dx = (LabInput.KeyHeld(Keys.D) ? 1 : 0) - (LabInput.KeyHeld(Keys.A) ? 1 : 0), dy = (LabInput.KeyHeld(Keys.W) ? 1 : 0) - (LabInput.KeyHeld(Keys.S) ? 1 : 0);
                    if (dx != 0 || dy != 0) command = Market.Steer(picked, dx, dy);
                }
                for (; owed >= 1f; owed--)
                {
                    if (direction < 0) { if (session.Now <= session.Tape.First) direction = 0; else Seek(session.Now - 1); }
                    else if (AtHead) { Play1(order >= 0 ? order : command); order = -1; }
                    else Seek(session.Now + 1);
                }
                if (follow) Show(session.Now);
            }
            track.Update(session.Tape);
            if (search != null && session.Tape.Last % 15 == 0) search.Update(session.Tape);
            Frame();
            Clicks();
            Draw();
        }

        void Keys_()
        {
            if (LabInput.KeyDown(Keys.Space)) { direction = direction == 1 ? 0 : 1; owed = 0f; }
            if (LabInput.KeyDown(Keys.J)) { direction = -1; owed = 0f; }
            if (LabInput.KeyDown(Keys.K)) direction = 0;
            if (LabInput.KeyDown(Keys.L)) { direction = 1; owed = 0f; }
            if (LabInput.KeyDown(Keys.LeftArrow)) Step(LabInput.Shift ? -30 : -1);
            if (LabInput.KeyDown(Keys.RightArrow)) Step(LabInput.Shift ? 30 : 1);
            if (LabInput.KeyDown(Keys.Home)) Step(-1000000);
            if (LabInput.KeyDown(Keys.End)) Step(1000000);
            if (LabInput.KeyDown(Keys.M)) speed = (speed + 1) % Speeds.Length;
            if (LabInput.KeyDown(Keys.B)) Branch();
            if (LabInput.KeyDown(Keys.N)) Jump(1);
            if (LabInput.KeyDown(Keys.P)) Jump(-1);
            if (LabInput.KeyDown(Keys.T)) trails = !trails;
            if (LabInput.KeyDown(Keys.F)) { viewFrom = track.First; viewTo = track.Last; }
        }

        /// <summary> Fits the market in the part of the screen the tool leaves free </summary>
        void Frame()
        {
            if (cam == null) return;
            var r = World;
            float each = Mathf.Max(29.6f / Mathf.Max(1f, r.width), 17.6f / Mathf.Max(1f, r.height));
            cam.orthographicSize = Screen.height * each * 0.5f;
            cam.transform.SetPositionAndRotation(new Vector3(-(r.center.x - Screen.width * 0.5f) * each, (r.center.y - Screen.height * 0.5f) * each, -10f), Quaternion.identity);
        }

        void Clicks()
        {
            if (cam == null) return;
            var mouse = LabInput.MousePosition;
            var gui = new Vector2(mouse.x, Screen.height - mouse.y);
            if (!World.Contains(gui) || Covered(gui)) return;
            Vector2 at = cam.ScreenToWorldPoint(mouse);
            if (LabInput.LeftDown)
            {
                GUIUtility.keyboardControl = 0;
                int best = -1;
                float near = 0.8f;
                foreach (var w in market.Walkers) { float d = Vector2.Distance(at, new Vector2(w.X, w.Y + 0.1f)); if (d < near) { near = d; best = w.Id; } }
                for (int k = 0; k < market.Stalls.Length && best < 0; k++) if (Mathf.Abs(at.x - market.Stalls[k].X) < 1.7f && Mathf.Abs(at.y - market.Stalls[k].Y) < 1f) best = 1 + k;
                if (best >= 0) Pick(best);
            }
            if (LabInput.RightDown && market.Of(picked) is Guard g)
            {
                if (session.BranchedAt < 0 || !AtHead) Say("Branch first (B): then the guard takes your orders.");
                else { order = Market.Order(g.Id, at.x, at.y); if (direction == 0) { Play1(order); order = -1; } }
            }
        }

        // ───────────────────────────── The world ─────────────────────────────

        readonly List<Walker> sorted = new List<Walker>();

        void Draw()
        {
            paint.Clear();
            ground.Draw();
            MarketView.Walls(paint, session.Now / (float)Market.Rate);
            MarketView.Stalls(paint, market);
            int now = session.Now;
            var shown = market.Of(picked);
            if (trails && shown != null) Trail(shown, now);
            if (track.Last >= now && now >= track.First)
            {
                session.View.At(session.Tape, now);
                foreach (var m in session.View.Marks)
                {
                    var c = m.Colour == 1 ? new Color(0.13f, 0.35f, 0.8f, 0.75f) : new Color(0.55f, 0.2f, 0.65f, 0.7f);
                    if (m.Ring) paint.Ring(m.X, m.Y, m.X2, 0.07f, c);
                    else paint.Dashed(m.X, m.Y, m.X2, m.Y2, 0.09f, c, 0.22f, now * 0.04f);
                }
            }
            sorted.Clear();
            foreach (var w in market.Walkers)
                if (!(w is Shopper s && s.Doing == Doing.Home) && !(w is Thief t && t.Hidden)) sorted.Add(w);
            sorted.Sort((a, b) => b.Y.CompareTo(a.Y));
            if (shown != null) { paint.Ring(shown.X, shown.Y - 0.1f, 0.56f + Mathf.Sin(Time.unscaledTime * 4f) * 0.03f, 0.09f, Color.white); }
            var old = session.GhostAt(now);
            foreach (var w in sorted)
            {
                if (Market.InWall(w.X, w.Y)) { paint.Disc(w.X, w.Y + 0.1f, 0.75f, new Color(1f, 0.2f, 0.15f, 0.45f)); paint.Ring(w.X, w.Y + 0.1f, 0.75f, 0.1f, new Color(0.9f, 0.1f, 0.1f)); }
                MarketView.Person(paint, w, w.Id);
            }
            if (market.Magpie.Jailed) for (int i = 0; i < 5; i++) paint.Box(Market.Jail.X - 0.6f + i * 0.28f, Market.Jail.Y - 0.6f, 0.07f, 1.3f, new Color(0.2f, 0.18f, 0.22f));
            if (old != null)
            {
                var r = session.Recorder;
                foreach (var w in market.Walkers)
                {
                    string name = w.Name;
                    int x = r.Find(name, "x"), y = r.Find(name, "y");
                    float gx = (float)old.Values[x], gy = (float)old.Values[y];
                    if (Mathf.Abs(gx - w.X) + Mathf.Abs(gy - w.Y) < 0.15f) continue;
                    paint.Dashed(w.X, w.Y, gx, gy, 0.05f, new Color(0.25f, 0.2f, 0.35f, 0.5f), 0.14f, 0f);
                    paint.Disc(gx, gy + 0.27f, 0.22f, new Color(1f, 1f, 1f, 0.45f));
                    paint.Oval(gx, gy - 0.02f, 0.29f, 0.27f, new Color(1f, 1f, 1f, 0.4f));
                    paint.Ring(gx, gy + 0.05f, 0.45f, 0.06f, MarketView.Of(w, w.Id));
                }
            }
            paint.Render();
        }

        /// <summary> Where the chosen one came from and where it is going: solid behind, beads ahead </summary>
        void Trail(Walker w, int now)
        {
            var r = session.Recorder;
            int x = r.Find(w.Name, "x"), y = r.Find(w.Name, "y");
            var c = MarketView.Of(w, w.Id);
            c = Color.Lerp(c, Color.black, 0.25f);
            bool Jumped(int a, int b) => Mathf.Abs(track.Value(x, a) - track.Value(x, b)) + Mathf.Abs(track.Value(y, a) - track.Value(y, b)) > 3f;
            for (int t = Mathf.Max(track.First + 1, now - 150); t <= Mathf.Min(track.Last, now); t++)
            {
                if (Jumped(t - 1, t)) continue;
                c.a = 0.9f * (1f - (now - t) / 160f);
                paint.Line(track.Value(x, t - 1), track.Value(y, t - 1), track.Value(x, t), track.Value(y, t), 0.11f, c);
            }
            for (int t = now + 6; t <= Mathf.Min(track.Last, now + 150); t += 6)
            {
                paint.Disc(track.Value(x, t), track.Value(y, t), 0.1f, new Color(1f, 1f, 1f, 0.9f * (1f - (t - now) / 170f)));
                paint.Disc(track.Value(x, t), track.Value(y, t), 0.06f, new Color(c.r, c.g, c.b, 1f - (t - now) / 170f));
            }
        }
    }
}
