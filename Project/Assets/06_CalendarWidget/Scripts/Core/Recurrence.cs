// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevTools.CalendarWidget
{
    public enum Frequency { Once, Daily, Weekly, Monthly, Yearly }

    /// <summary>
    ///     When an event repeats, in the spirit of iCalendar's RRULE: every <see cref="Interval"/> days, weeks,
    ///     months or years from the start; weekly on chosen weekdays; monthly on the start's day of the month (months
    ///     without it are skipped, not moved) or on its "nth weekday" (the second Tuesday, the last Friday); up to a
    ///     date and/or a number of times. Single days can be cancelled
    /// </summary>
    public sealed class Recurrence
    {
        public Frequency Frequency = Frequency.Once;
        public int Interval = 1;
        /// <summary> Weekly only; bit 0 is Monday. Zero means the start's weekday </summary>
        public int Weekdays;
        /// <summary> Monthly only: repeat on the start's nth weekday instead of its day of the month </summary>
        public bool ByWeekdayOfMonth;
        /// <summary> With <see cref="ByWeekdayOfMonth"/>: count from the end of the month (the last Friday) </summary>
        public bool FromEnd;
        public Date? Until;
        public int? Count;

        public static int Mask(params Weekday[] days)
        {
            int m = 0;
            foreach (var d in days) m |= 1 << (int)d;
            return m;
        }
    }

    public sealed class CalendarEvent
    {
        public string Title;
        public Date Start;
        public Color Color = Color.white;
        public Recurrence Repeat = new Recurrence();
        public readonly HashSet<Date> Cancelled = new HashSet<Date>();

        /// <summary> Every occurrence on or between <paramref name="from"/> and <paramref name="to"/>, in order </summary>
        public IEnumerable<Date> Occurrences(Date from, Date to)
        {
            int counted = 0;
            foreach (var d in Candidates(to))
            {
                if (Repeat.Until.HasValue && d > Repeat.Until.Value) yield break;
                counted++;
                if (Repeat.Count.HasValue && counted > Repeat.Count.Value) yield break;
                if (d >= from && !Cancelled.Contains(d)) yield return d;
            }
        }

        /// <summary>
        ///     Every day the rule produces from the start up to <paramref name="to"/>, before limits and cancellations
        ///     (the count includes cancelled days, as in iCalendar). It jumps from one occurrence to the next rather
        ///     than testing each day
        /// </summary>
        IEnumerable<Date> Candidates(Date to)
        {
            var r = Repeat;
            int step = Math.Max(1, r.Interval);
            switch (r.Frequency)
            {
                case Frequency.Once:
                    if (Start <= to) yield return Start;
                    yield break;

                case Frequency.Daily:
                    for (var d = Start; d <= to; d = d.AddDays(step)) yield return d;
                    yield break;

                case Frequency.Weekly:
                {
                    int mask = r.Weekdays != 0 ? r.Weekdays : 1 << (int)Start.Weekday;
                    var monday = Start.AddDays(-(int)Start.Weekday);
                    for (var week = monday; week <= to; week = week.AddDays(7 * step))
                        for (int w = 0; w < 7; w++)
                        {
                            if ((mask & (1 << w)) == 0) continue;
                            var d = week.AddDays(w);
                            if (d < Start) continue;
                            if (d > to) yield break;
                            yield return d;
                        }
                    yield break;
                }

                case Frequency.Monthly:
                {
                    var (nth, last) = Start.WeekdayIndex;
                    for (int k = 0;; k += step)
                    {
                        var month = Start.FirstOfMonth.AddMonths(k);
                        if (month > to) yield break;
                        Date? d;
                        if (r.ByWeekdayOfMonth) d = Date.NthWeekday(month.Year, month.Month, Start.Weekday, r.FromEnd ? last : nth);
                        else d = Start.Day <= Date.DaysInMonth(month.Year, month.Month) ? new Date(month.Year, month.Month, Start.Day) : (Date?)null;
                        if (d.HasValue && d.Value <= to) yield return d.Value;
                    }
                }

                case Frequency.Yearly:
                    for (int k = 0;; k += step)
                    {
                        int year = Start.Year + k;
                        if (new Date(year, 1, 1) > to) yield break;
                        // 29 February only comes back in leap years
                        if (Start.Day > Date.DaysInMonth(year, Start.Month)) continue;
                        var d = new Date(year, Start.Month, Start.Day);
                        if (d <= to) yield return d;
                    }
            }
        }

        /// <summary>
        ///     Whether the rule's pattern alone (no limits) lands on <paramref name="d"/>, tested directly. It is
        ///     slow for ranges but independent of <see cref="Occurrences"/>, which the tests check against it
        /// </summary>
        public bool PatternMatches(Date d)
        {
            if (d < Start) return false;
            var r = Repeat;
            int step = Math.Max(1, r.Interval);
            switch (r.Frequency)
            {
                case Frequency.Once: return d == Start;
                case Frequency.Daily: return (d - Start) % step == 0;
                case Frequency.Weekly:
                {
                    int mask = r.Weekdays != 0 ? r.Weekdays : 1 << (int)Start.Weekday;
                    int weeks = (d.AddDays(-(int)d.Weekday) - Start.AddDays(-(int)Start.Weekday)) / 7;
                    return (mask & (1 << (int)d.Weekday)) != 0 && weeks % step == 0;
                }
                case Frequency.Monthly:
                {
                    int months = (d.Year - Start.Year) * 12 + d.Month - Start.Month;
                    if (months % step != 0) return false;
                    if (!r.ByWeekdayOfMonth) return d.Day == Start.Day;
                    if (d.Weekday != Start.Weekday) return false;
                    return r.FromEnd ? d.WeekdayIndex.fromEnd == Start.WeekdayIndex.fromEnd : d.WeekdayIndex.fromStart == Start.WeekdayIndex.fromStart;
                }
                case Frequency.Yearly: return (d.Year - Start.Year) % step == 0 && d.Month == Start.Month && d.Day == Start.Day;
            }
            return false;
        }

        /// <summary> A plain-language summary of the rule, for the agenda </summary>
        public string Describe(Func<Weekday, string> weekdayName)
        {
            var r = Repeat;
            string every(string unit, string units) => r.Interval <= 1 ? "every " + unit : $"every {r.Interval} {units}";
            string text;
            switch (r.Frequency)
            {
                case Frequency.Daily: text = every("day", "days"); break;
                case Frequency.Weekly:
                {
                    var names = new List<string>();
                    int mask = r.Weekdays != 0 ? r.Weekdays : 1 << (int)Start.Weekday;
                    for (int w = 0; w < 7; w++)
                        if ((mask & (1 << w)) != 0) names.Add(weekdayName((Weekday)w));
                    text = every("week", "weeks") + " on " + string.Join(", ", names);
                    break;
                }
                case Frequency.Monthly:
                    if (!r.ByWeekdayOfMonth) text = every("month", "months") + $" on day {Start.Day}";
                    else
                    {
                        var (nth, _) = Start.WeekdayIndex;
                        string[] ordinals = { "", "first", "second", "third", "fourth", "fifth" };
                        text = every("month", "months") + $" on the {(r.FromEnd ? "last" : ordinals[nth])} {weekdayName(Start.Weekday)}";
                    }
                    break;
                case Frequency.Yearly: text = every("year", "years"); break;
                default: return "once";
            }
            if (r.Count.HasValue) text += $", {r.Count} times";
            if (r.Until.HasValue) text += $", until {r.Until}";
            return text;
        }
    }
}
