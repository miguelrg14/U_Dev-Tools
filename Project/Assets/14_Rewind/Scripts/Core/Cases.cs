// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;

namespace DevTools.Rewind
{
    /// <summary> The three reports from the testers, and the recording they are about </summary>
    public static class Cases
    {
        public const int Seed = 27, History = 2400;

        public static readonly string[] Reports =
        {
            "\"I saw somebody walk into a wall. Only for an instant.\"",
            "\"There are more coins in the tills than were ever brought.\"",
            "\"A guard was after the thief and simply stopped caring.\"",
        };
        public static readonly string[] Questions =
        {
            "wall(*)",
            "changed(sum(coins) + sum(till) + sum(loot) - Market.minted)",
            "prev(*.target) != none and *.target = none and not Magpie.hidden and not Magpie.jailed",
        };

        /// <summary> A market recorded for a while at once, with somebody giving orders now and then </summary>
        public static Session Play(Market market, int seed, int ticks = History)
        {
            var session = new Session(market);
            var mayor = new Random(seed);
            var inputs = new List<int>();
            for (int t = 1; t < ticks; t++) { Market.Mayor(mayor, t, market, inputs); session.Advance(inputs); }
            return session;
        }

        public static int Times(Session session, int which)
        {
            var search = new Search(session.Recorder, new Query(session.Recorder, Questions[which], Market.InWall));
            search.Update(session.Tape);
            return search.Matches.Count;
        }

        /// <summary> The first seed, from this one on, whose recording shows every bug at least twice </summary>
        public static Session Find(int from, out int seed)
        {
            for (seed = from; ; seed++)
            {
                var session = Play(new Market(seed), seed);
                if (Times(session, 0) >= 2 && Times(session, 1) >= 2 && Times(session, 2) >= 2 || seed >= from + 8) return session;
            }
        }
    }
}
