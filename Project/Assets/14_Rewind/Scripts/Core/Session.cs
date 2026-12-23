// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Rewind
{
    /// <summary> What a game has to offer to be debugged: register its objects, and run one tick from its state and its inputs alone </summary>
    public interface IGame
    {
        void Register(Recorder recorder);
        /// <summary> A second run is about to start: what the game takes from outside its state is as it is on the replaying side </summary>
        void Replaying();
        /// <summary> The settings it runs under that are not in its state: kept with the recording, and put back when it is opened </summary>
        string Rules { get; set; }
        /// <param name="recorder"> Told which part of the game has just run, and what happened. Null when nobody records </param>
        void Step(IReadOnlyList<int> inputs, Recorder recorder);
    }

    /// <summary> Where a second run first parts from the recording </summary>
    public class Desync
    {
        public int From, Tick = -1, Probes, TicksRun;
        public readonly List<int> Channels = new List<int>();
        public double Recorded, Again;
        public string Writer;
        /// <summary> Set when the recording comes from another platform: then a difference proves nothing </summary>
        public string Elsewhere;
        public bool Found => Tick >= 0;
    }

    /// <summary> A game and its recording: play it, go back by restoring or by running again, branch, and check that it repeats </summary>
    public class Session
    {
        public readonly Recorder Recorder;
        public readonly IGame Game;
        public readonly Reader View;
        /// <summary> The old future, after a branch </summary>
        public Tape Ghost;
        public int BranchedAt = -1;
        /// <summary> Go back by running again from the key frame, instead of restoring what was written down </summary>
        public bool RunAgain;
        /// <summary> Is the game standing on the last tick, ready to go on? </summary>
        public bool Live { get; private set; } = true;
        public int Now { get; private set; }
        public Tape Tape => Recorder.Tape;
        public bool Foreign => Tape.Origin != Recorder.Platform;
        double[] present;
        readonly Reader other;
        // listens to a second run, to know who writes what in it
        readonly Recorder probe = new Recorder(1 << 16);
        readonly List<int> none = new List<int>();

        public Session(IGame game, int budget = 4 << 20)
        {
            Game = game;
            Recorder = new Recorder(budget);
            game.Register(Recorder);
            game.Register(probe);
            View = new Reader(Recorder);
            other = new Reader(Recorder);
            Restart();
        }

        public void Restart()
        {
            Recorder.Start();
            Tape.Rules = Game.Rules;
            Ghost = null; BranchedAt = -1; Live = true;
            View.Forget(); other.Forget();
            Recorder.By("start");
            Recorder.Tick();
            Now = 0;
        }

        /// <summary> One tick of play at the head of the tape </summary>
        public void Advance(IReadOnlyList<int> inputs = null)
        {
            if (!Live) Resume();
            Game.Step(inputs ?? none, Recorder);
            Recorder.Tick(inputs);
            Now = Tape.Last;
        }

        /// <summary> Puts the game as it was on a tick, to be looked at </summary>
        public void Go(int tick)
        {
            tick = Math.Max(Tape.First, Math.Min(Tape.Last, tick));
            if (tick == Tape.Last) { Resume(); return; }
            Leave();
            View.At(Tape, tick);
            // what was recorded elsewhere is put back as written: running it here could drift
            if (RunAgain && !Foreign) Rerun(Tape.KeyBefore(tick), tick); else View.Restore();
            Now = tick;
        }

        void Leave()
        {
            if (!Live) return;
            present ??= new double[Recorder.Channels.Count];
            for (int i = 0; i < present.Length; i++) present[i] = Recorder.Channels[i].Get();
            Live = false;
        }

        /// <summary> Back to the head, bit for bit as it was left </summary>
        public void Resume()
        {
            if (!Live) { for (int i = 0; i < present.Length; i++) Recorder.Channels[i].Set(present[i]); Live = true; }
            Now = Tape.Last;
            View.At(Tape, Now);
        }

        /// <summary> Starts from a key frame, whose values are exact, and plays the recorded inputs </summary>
        public void Rerun(int key, int tick)
        {
            Game.Replaying();
            other.At(Tape, key);
            other.Restore();
            for (int t = key + 1; t <= tick; t++)
            {
                other.At(Tape, t);
                Game.Step(other.Inputs, null);
            }
        }

        /// <summary> Takes the controls on a past tick. The old future stays as a ghost, untouched </summary>
        public void Branch(int tick)
        {
            Leave();
            tick = Math.Max(Tape.First, Math.Min(Tape.Last, tick));
            var old = Tape;
            if (!Foreign) Rerun(old.KeyBefore(tick), tick); // exact, so the new future starts from the very same state
            View.At(old, tick);
            if (Foreign) View.Restore();
            Recorder.Resume(old.Until(tick, old.Budget), View);
            Ghost = old; BranchedAt = tick;
            Live = true; Now = tick;
            View.Forget(); View.At(Tape, tick);
        }

        /// <summary> Fields that differ on this tick between the two futures </summary>
        public void Differences(int tick, List<int> into)
        {
            into.Clear();
            if (Ghost == null || !Ghost.Has(tick) || !Tape.Has(tick)) return;
            other.At(Ghost, tick);
            View.At(Tape, tick);
            for (int i = 0; i < View.Codes.Length; i++) if (View.Codes[i] != other.Codes[i]) into.Add(i);
        }

        /// <summary> The ghost as it was on a tick </summary>
        public Reader GhostAt(int tick) => Ghost != null && other.At(Ghost, tick) ? other : null;

        /// <summary>
        ///     Runs the recording again and looks, by halving, for the first tick on which the two part.
        ///     Every try is a run from the same key frame, so it trusts that two runs that have parted stay apart.
        /// </summary>
        public Desync Check()
        {
            Leave();
            var d = new Desync { From = Tape.First };
            var found = new List<int>();
            bool Same(int tick)
            {
                d.Probes++; d.TicksRun += tick - d.From;
                Rerun(d.From, tick);
                View.At(Tape, tick);
                found.Clear();
                for (int i = 0; i < View.Codes.Length; i++)
                    if (Recorder.Channels[i].Code(Recorder.Channels[i].Get()) != View.Codes[i]) found.Add(i);
                return found.Count == 0;
            }
            int lo = d.From, hi = Tape.Last;
            if (!Same(hi))
            {
                while (hi - lo > 1) { int mid = (lo + hi) / 2; if (Same(mid)) lo = mid; else hi = mid; }
                Same(hi);
                d.Tick = hi;
                d.Channels.AddRange(found);
                int c = found[0];
                d.Recorded = View.Values[c];
                d.Again = Recorder.Channels[c].Get();
                string by = null;
                foreach (var change in View.Changes) if (change.Channel == c) by = Recorder.Writers[change.Writer];
                if (by == null) by = WriterInSecondRun(d.From, hi, c);
                d.Writer = by;
                if (Foreign) d.Elsewhere = Tape.Origin;
            }
            Go(Math.Min(Now, Tape.Last - 1));
            return d;
        }

        string WriterInSecondRun(int from, int tick, int channel)
        {
            Rerun(from, tick - 1);
            probe.Start();
            probe.By("the tick before");
            other.At(Tape, tick);
            Game.Step(other.Inputs, probe);
            return probe.WriterOf(channel);
        }

        /// <summary> How far restoring a tick is from running it again, at most, in the quantised fields; exact fields must agree </summary>
        public (float error, int wrong) Compare(int tick)
        {
            Leave();
            View.At(Tape, tick);
            Rerun(Tape.KeyBefore(tick), tick);
            float error = 0f; int wrong = 0;
            for (int i = 0; i < View.Values.Length; i++)
            {
                double again = Recorder.Channels[i].Get();
                if (Recorder.Channels[i].Kind == Kind.Quant) error = Math.Max(error, (float)Math.Abs(again - View.Values[i]));
                else if (again != View.Values[i]) wrong++;
            }
            Go(Now);
            return (error, wrong);
        }

        /// <summary> Puts a loaded tape in the place of this one </summary>
        public void Open(Tape tape)
        {
            Leave();
            Game.Rules = tape.Rules;
            View.Forget(); other.Forget();
            View.At(tape, tape.Last);
            // here: the exact state of the last tick, from its key frame and the inputs after. From elsewhere: as written
            Recorder.Tape = tape;
            if (Foreign) View.Restore(); else Rerun(tape.KeyBefore(tape.Last), tape.Last);
            Recorder.Resume(tape, View);
            Ghost = null; BranchedAt = -1;
            Live = true; Now = tape.Last;
        }
    }
}
