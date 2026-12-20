// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;

namespace DevTools.CalendarWidget.Tests
{
    public class CalendarWidgetTests
    {
        [Test]
        public void DayNumbersWeekdaysAndIsoWeeksMatchTheSystemCalendarForEightCenturies()
        {
            var day = new DateTime(1600, 1, 1);
            var end = new DateTime(2400, 12, 31);
            var epoch = new DateTime(1970, 1, 1);
            int checkedDays = 0;
            for (; day <= end; day = day.AddDays(1))
            {
                var d = Date.FromSystem(day);
                int number = (int)(day - epoch).TotalDays;
                if (d.DayNumber != number) Assert.Fail($"{d}: day number {d.DayNumber}, expected {number}");
                if (Date.FromDayNumber(number) != d) Assert.Fail($"{number} came back as {Date.FromDayNumber(number)}");
                if ((int)d.Weekday != ((int)day.DayOfWeek + 6) % 7) Assert.Fail($"{d}: {d.Weekday}");
                var (y, w) = d.IsoWeek;
                if (w != ISOWeek.GetWeekOfYear(day) || y != ISOWeek.GetYear(day)) Assert.Fail($"{d}: ISO week {y}-W{w}");
                checkedDays++;
            }
            Debug.Log($"{checkedDays} days checked against System.DateTime");
            Assert.AreEqual(new Date(1, 1, 1), Date.FromDayNumber(new Date(1, 1, 1).DayNumber));
            Assert.AreEqual(Weekday.Monday, new Date(1, 1, 1).Weekday, "the proleptic calendar starts on a Monday");
        }

        [Test]
        public void LeapYearsAndMonthArithmetic()
        {
            Assert.IsTrue(Date.IsLeap(2000));
            Assert.IsFalse(Date.IsLeap(1900));
            Assert.IsTrue(Date.IsLeap(2024));
            Assert.IsFalse(Date.IsLeap(2026));
            Assert.AreEqual(new Date(2027, 2, 28), new Date(2027, 1, 31).AddMonths(1), "the 31st falls back to the month's last day");
            Assert.AreEqual(new Date(2028, 2, 29), new Date(2028, 1, 31).AddMonths(1));
            Assert.AreEqual(new Date(2025, 12, 15), new Date(2026, 1, 15).AddMonths(-1));
            Assert.AreEqual(new Date(2024, 3, 10), new Date(2026, 3, 10).AddMonths(-24));
            Assert.AreEqual(366, new Date(2028, 12, 31).DayOfYear);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Date(2027, 2, 29));
            Assert.IsTrue(Date.TryParse("2027-03", out var month) && month == new Date(2027, 3, 1));
            Assert.IsFalse(Date.TryParse("2027-02-30", out _));
        }

        [Test]
        public void NthWeekdaysOfAMonth()
        {
            Assert.AreEqual(new Date(2026, 11, 26), Date.NthWeekday(2026, 11, Weekday.Thursday, 4), "US Thanksgiving 2026");
            Assert.AreEqual(new Date(2027, 5, 31), Date.NthWeekday(2027, 5, Weekday.Monday, -1), "last Monday of May 2027");
            Assert.IsNull(Date.NthWeekday(2027, 2, Weekday.Monday, 5), "February 2027 has four Mondays");
            for (int month = 1; month <= 12; month++)
            for (int w = 0; w < 7; w++)
            {
                var first = Date.NthWeekday(2027, month, (Weekday)w, 1).Value;
                var last = Date.NthWeekday(2027, month, (Weekday)w, -1).Value;
                Assert.AreEqual((Weekday)w, first.Weekday);
                Assert.LessOrEqual(first.Day, 7);
                Assert.Greater(last.Day + 7, Date.DaysInMonth(2027, month));
                Assert.AreEqual((1, first.WeekdayIndex.fromStart), (1, 1));
                Assert.AreEqual(-1, last.WeekdayIndex.fromEnd);
            }
        }

        [Test]
        public void EasterMatchesPublishedDates()
        {
            var known = new Dictionary<int, (int m, int d)>
            {
                { 1818, (3, 22) }, { 1943, (4, 25) }, { 2000, (4, 23) }, { 2008, (3, 23) }, { 2011, (4, 24) },
                { 2019, (4, 21) }, { 2024, (3, 31) }, { 2025, (4, 20) }, { 2026, (4, 5) }, { 2027, (3, 28) },
                { 2038, (4, 25) }, { 2285, (3, 22) }
            };
            foreach (var (year, (m, d)) in known) Assert.AreEqual(new Date(year, m, d), Date.Easter(year), year.ToString());
            // Always a Sunday between 22 March and 25 April
            for (int year = 1583; year <= 4099; year++)
            {
                var e = Date.Easter(year);
                Assert.AreEqual(Weekday.Sunday, e.Weekday);
                Assert.IsTrue(e >= new Date(year, 3, 22) && e <= new Date(year, 4, 25), year.ToString());
            }
        }

        static CalendarEvent RandomEvent(System.Random random)
        {
            var e = new CalendarEvent { Title = "e", Start = new Date(2024, 1, 1).AddDays(random.Next(800)) };
            var r = e.Repeat;
            r.Frequency = (Frequency)random.Next(5);
            r.Interval = 1 + random.Next(3);
            if (r.Frequency == Frequency.Weekly && random.Next(2) == 0) r.Weekdays = 1 + random.Next(127);
            if (r.Frequency == Frequency.Monthly)
            {
                r.ByWeekdayOfMonth = random.Next(2) == 0;
                r.FromEnd = random.Next(2) == 0;
                // Make some start on the 29th to 31st, where whole months get skipped
                if (random.Next(3) == 0) e.Start = new Date(2024, new[] { 1, 3, 5, 7, 8, 10, 12 }[random.Next(7)], 29 + random.Next(3));
            }
            if (r.Frequency == Frequency.Yearly && random.Next(3) == 0) e.Start = new Date(2024, 2, 29);
            if (random.Next(3) == 0) r.Count = 1 + random.Next(40);
            if (random.Next(3) == 0) r.Until = e.Start.AddDays(random.Next(2000));
            if (random.Next(2) == 0) e.Cancelled.Add(e.Start.AddDays(random.Next(60)));
            return e;
        }

        [Test]
        public void OccurrencesMatchADayByDayCheckForRandomRules()
        {
            var random = new System.Random(12);
            var from = new Date(2025, 3, 1);
            var to = new Date(2031, 12, 31);
            for (int n = 0; n < 400; n++)
            {
                var e = RandomEvent(random);
                // Day by day: the pattern, then the count (cancelled days count too), the end date and the cancellations
                var expected = new List<Date>();
                int counted = 0;
                for (var d = e.Start; d <= to; d = d.AddDays(1))
                {
                    if (!e.PatternMatches(d)) continue;
                    if (e.Repeat.Until.HasValue && d > e.Repeat.Until.Value) break;
                    if (e.Repeat.Count.HasValue && ++counted > e.Repeat.Count.Value) break;
                    if (d >= from && !e.Cancelled.Contains(d)) expected.Add(d);
                }
                var actual = new List<Date>(e.Occurrences(from, to));
                CollectionAssert.AreEqual(expected, actual, $"rule {n}: {e.Describe(w => w.ToString())} from {e.Start}");
            }
        }

        [Test]
        public void RulesAreDescribedInWords()
        {
            var e = new CalendarEvent { Start = new Date(2027, 1, 26) };
            e.Repeat.Frequency = Frequency.Monthly;
            e.Repeat.ByWeekdayOfMonth = true;
            Assert.AreEqual("every month on the fourth Tuesday", e.Describe(w => w.ToString()));
            e.Repeat.FromEnd = true;
            e.Repeat.Count = 6;
            Assert.AreEqual("every month on the last Tuesday, 6 times", e.Describe(w => w.ToString()));
            var weekly = new CalendarEvent { Start = new Date(2027, 1, 4) };
            weekly.Repeat.Frequency = Frequency.Weekly;
            weekly.Repeat.Interval = 2;
            weekly.Repeat.Weekdays = Recurrence.Mask(Weekday.Tuesday, Weekday.Thursday);
            Assert.AreEqual("every 2 weeks on Tue, Thu", weekly.Describe(w => w.ToString().Substring(0, 3)));
        }

        [Test]
        public void RangeSelectionClicksShiftClicksAndPreview()
        {
            var s = new RangeSelector();
            var a = new Date(2027, 3, 10);
            var b = new Date(2027, 3, 4);
            s.Click(a);
            Assert.IsTrue(s.Open);
            Assert.AreEqual(new DateRange(a, new Date(2027, 3, 12)).ToString(), s.Shown(new Date(2027, 3, 12)).ToString(), "hover previews");
            s.Click(b);
            Assert.AreEqual(b, s.Range.Value.Start, "picked backwards, stored in order");
            Assert.AreEqual(a, s.Range.Value.End);
            Assert.AreEqual(7, s.Range.Value.Days);
            s.Click(new Date(2027, 3, 20), extend: true);
            Assert.AreEqual(b, s.Range.Value.Start, "shift-click moves the nearer end");
            Assert.AreEqual(new Date(2027, 3, 20), s.Range.Value.End);
            s.Click(new Date(2027, 3, 1));
            Assert.IsTrue(s.Open, "a third click starts again");
        }

        [Test]
        public void MonthGridsAlwaysHaveSixWeeksAndStartOnTheChosenDay()
        {
            foreach (var first in new[] { Weekday.Monday, Weekday.Sunday, Weekday.Saturday })
                for (var m = new Date(2026, 1, 1); m < new Date(2029, 1, 1); m = m.AddMonths(1))
                {
                    var grid = MonthGrid.Days(m, first);
                    Assert.AreEqual(42, grid.Length);
                    Assert.AreEqual(first, grid[0].Weekday);
                    for (int i = 1; i < 42; i++) Assert.AreEqual(1, grid[i] - grid[i - 1]);
                    Assert.IsTrue(grid[0] <= m);
                    Assert.IsTrue(grid[0].AddDays(7) > m, "the first row holds the 1st");
                    Assert.IsTrue(grid[41] >= new Date(m.Year, m.Month, Date.DaysInMonth(m.Year, m.Month)));
                }
        }

        [Test]
        public void WorkingDaysSkipWeekendsAndHolidays()
        {
            var holidays = new HashSet<Date> { new Date(2027, 3, 26), new Date(2027, 3, 29) };
            var range = new DateRange(new Date(2027, 3, 22), new Date(2027, 4, 4));
            Assert.AreEqual(8, MonthGrid.WorkingDays(range, d => holidays.Contains(d)));
        }
    }
}
