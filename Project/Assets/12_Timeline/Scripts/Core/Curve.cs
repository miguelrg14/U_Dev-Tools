// Miguel Rodríguez Gallego
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.Timeline
{
    /// <summary> How the curve leaves a key </summary>
    public enum Leave { Smooth, Straight, Hold }

    public struct Key
    {
        public float Time, Value;
        public Leave Leave;
        public Key(float time, float value, Leave leave = Leave.Smooth) { Time = time; Value = value; Leave = leave; }
    }

    /// <summary>
    ///     A value over time. The slopes are worked out from the keys (Fritsch and Carlson), so the curve never goes
    ///     beyond them: a door that opens to 90° does not go to 93° on the way
    /// </summary>
    public sealed class Curve
    {
        public readonly List<Key> Keys = new List<Key>();

        public float At(float time)
        {
            int n = Keys.Count;
            if (n == 0) return 0f;
            if (time <= Keys[0].Time) return Keys[0].Value;
            if (time >= Keys[n - 1].Time) return Keys[n - 1].Value;
            int i = 0;
            while (Keys[i + 1].Time <= time) i++;
            Key a = Keys[i], b = Keys[i + 1];
            if (a.Leave == Leave.Hold) return a.Value;
            float h = b.Time - a.Time, t = (time - a.Time) / h;
            if (a.Leave == Leave.Straight) return Mathf.Lerp(a.Value, b.Value, t);
            float m0 = Slope(i) * h, m1 = Slope(i + 1) * h, t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * a.Value + (t3 - 2f * t2 + t) * m0 + (3f * t2 - 2f * t3) * b.Value + (t3 - t2) * m1;
        }

        float Slope(int i)
        {
            if (i == 0 || i == Keys.Count - 1) return 0f; // starts and stops softly
            float h0 = Keys[i].Time - Keys[i - 1].Time, h1 = Keys[i + 1].Time - Keys[i].Time;
            float d0 = (Keys[i].Value - Keys[i - 1].Value) / h0, d1 = (Keys[i + 1].Value - Keys[i].Value) / h1;
            if (d0 * d1 <= 0f) return 0f; // a peak
            float w0 = 2f * h1 + h0, w1 = h1 + 2f * h0;
            return (w0 + w1) / (w0 / d0 + w1 / d1);
        }

        /// <summary> Adds a key, or changes the one already there. Returns its place </summary>
        public int Set(Key key)
        {
            int i = 0;
            while (i < Keys.Count && Keys[i].Time < key.Time - 0.01f) i++;
            if (i < Keys.Count && Mathf.Abs(Keys[i].Time - key.Time) <= 0.01f) { key.Time = Keys[i].Time; Keys[i] = key; }
            else Keys.Insert(i, key);
            return i;
        }

        /// <summary> Moves a key without passing its neighbours </summary>
        public void Move(int i, float time, float value, float last)
        {
            var k = Keys[i];
            float lo = i > 0 ? Keys[i - 1].Time + 0.05f : 0f, hi = i + 1 < Keys.Count ? Keys[i + 1].Time - 0.05f : last;
            if (lo <= hi) k.Time = Mathf.Clamp(time, lo, hi); // between two that almost touch, only up and down
            k.Value = value;
            Keys[i] = k;
        }
    }
}
