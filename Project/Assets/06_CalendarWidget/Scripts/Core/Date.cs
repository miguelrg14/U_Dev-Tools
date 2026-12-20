// Miguel Rodríguez Gallego
using System;

namespace DevTools.CalendarWidget
{
    /// <summary> Monday is 0, as in ISO 8601 </summary>
    public enum Weekday { Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday }

    /// <summary>
    ///     A day in the proleptic Gregorian calendar, worked out from scratch: every date is a count of days since
    ///     1 January 1970, and converting to and from year, month and day goes through 400-year eras (each exactly
    ///     146097 days) with March as the first month, so the leap day falls at the end of the year
    /// </summary>
    public readonly struct Date : IEquatable<Date>, IComparable<Date>
    {
        public readonly int Year, Month, Day;

        public Date(int year, int month, int day)
        {
            if (month < 1 || month > 12) throw new ArgumentOutOfRangeException(nameof(month));
            if (day < 1 || day > DaysInMonth(year, month)) throw new ArgumentOutOfRangeException(nameof(day), $"{year}-{month:00} has no day {day}");
            Year = year;
            Month = month;
            Day = day;
        }

        public static bool IsLeap(int year) => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

        public static int DaysInMonth(int year, int month) =>
            month == 2 ? (IsLeap(year) ? 29 : 28) : month == 4 || month == 6 || month == 9 || month == 11 ? 30 : 31;

        /// <summary> Days since 1970-01-01 (negative before) </summary>
        public int DayNumber
        {
            get
            {
                int y = Month <= 2 ? Year - 1 : Year;
                int era = (y >= 0 ? y : y - 399) / 400;
                int yearOfEra = y - era * 400;                                        // 0..399
                int dayOfYear = (153 * (Month + (Month > 2 ? -3 : 9)) + 2) / 5 + Day - 1; // 0..365, from 1 March
                int dayOfEra = yearOfEra * 365 + yearOfEra / 4 - yearOfEra / 100 + dayOfYear;
                return era * 146097 + dayOfEra - 719468;
            }
        }

        public static Date FromDayNumber(int days)
        {
            days += 719468;
            int era = (days >= 0 ? days : days - 146096) / 146097;
            int dayOfEra = days - era * 146097;
            int yearOfEra = (dayOfEra - dayOfEra / 1460 + dayOfEra / 36524 - dayOfEra / 146096) / 365;
            int dayOfYear = dayOfEra - (365 * yearOfEra + yearOfEra / 4 - yearOfEra / 100);
            int mp = (5 * dayOfYear + 2) / 153;
            int day = dayOfYear - (153 * mp + 2) / 5 + 1;
            int month = mp < 10 ? mp + 3 : mp - 9;
            int year = yearOfEra + era * 400 + (month <= 2 ? 1 : 0);
            return new Date(year, month, day);
        }

        /// <summary> 1970-01-01 was a Thursday </summary>
        public Weekday Weekday => (Weekday)Mod(DayNumber + 3, 7);

        public Date AddDays(int days) => FromDayNumber(DayNumber + days);

        /// <summary> Moves whole months; the 31st becomes the last day of a shorter month </summary>
        public Date AddMonths(int months)
        {
            int index = Year * 12 + Month - 1 + months;
            int year = FloorDiv(index, 12), month = Mod(index, 12) + 1;
            return new Date(year, month, Math.Min(Day, DaysInMonth(year, month)));
        }

        public Date FirstOfMonth => new Date(Year, Month, 1);
        public int DayOfYear => DayNumber - new Date(Year, 1, 1).DayNumber + 1;

        /// <summary>
        ///     ISO 8601 week: weeks start on Monday and week 1 is the one with the year's first Thursday, so the
        ///     last days of December can be week 1 of next year and the first days of January week 52 or 53
        /// </summary>
        public (int year, int week) IsoWeek
        {
            get
            {
                var thursday = AddDays(3 - (int)Weekday);
                return (thursday.Year, (thursday.DayOfYear - 1) / 7 + 1);
            }
        }

        /// <summary> The <paramref name="nth"/> given weekday of a month (1 = first); negative counts from the end (-1 = last) </summary>
        public static Date? NthWeekday(int year, int month, Weekday weekday, int nth)
        {
            if (nth > 0)
            {
                var first = new Date(year, month, 1);
                int day = 1 + Mod((int)weekday - (int)first.Weekday, 7) + (nth - 1) * 7;
                return day <= DaysInMonth(year, month) ? new Date(year, month, day) : (Date?)null;
            }
            if (nth < 0)
            {
                var last = new Date(year, month, DaysInMonth(year, month));
                int day = last.Day - Mod((int)last.Weekday - (int)weekday, 7) + (nth + 1) * 7;
                return day >= 1 ? new Date(year, month, day) : (Date?)null;
            }
            return null;
        }

        /// <summary> Which occurrence of its weekday this is in its month, from the start (1..5) and from the end (-1..-5) </summary>
        public (int fromStart, int fromEnd) WeekdayIndex => ((Day - 1) / 7 + 1, -((DaysInMonth(Year, Month) - Day) / 7 + 1));

        /// <summary>
        ///     Easter Sunday in the Gregorian calendar (the anonymous algorithm of 1876): the first Sunday after the
        ///     ecclesiastical full moon on or after 21 March
        /// </summary>
        public static Date Easter(int year)
        {
            int a = year % 19, b = year / 100, c = year % 100;
            int d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
            int h = (19 * a + b - d - g + 15) % 30;
            int i = c / 4, k = c % 4;
            int l = (32 + 2 * e + 2 * i - h - k) % 7;
            int m = (a + 11 * h + 22 * l) / 451;
            int month = (h + l - 7 * m + 114) / 31;
            int day = (h + l - 7 * m + 114) % 31 + 1;
            return new Date(year, month, day);
        }

        public static int Mod(int a, int m) => ((a % m) + m) % m;
        static int FloorDiv(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;

        public static Date FromSystem(DateTime d) => new Date(d.Year, d.Month, d.Day);
        public static bool TryParse(string text, out Date date)
        {
            date = default;
            var parts = text.Split('-');
            if (parts.Length < 2 || !int.TryParse(parts[0], out int y) || !int.TryParse(parts[1], out int m)) return false;
            int d = 1;
            if (parts.Length > 2 && !int.TryParse(parts[2], out d)) return false;
            if (m < 1 || m > 12 || d < 1 || d > DaysInMonth(y, m)) return false;
            date = new Date(y, m, d);
            return true;
        }

        public bool Equals(Date other) => Year == other.Year && Month == other.Month && Day == other.Day;
        public override bool Equals(object obj) => obj is Date d && Equals(d);
        public override int GetHashCode() => DayNumber;
        public int CompareTo(Date other) => DayNumber.CompareTo(other.DayNumber);
        public static bool operator ==(Date a, Date b) => a.Equals(b);
        public static bool operator !=(Date a, Date b) => !a.Equals(b);
        public static bool operator <(Date a, Date b) => a.DayNumber < b.DayNumber;
        public static bool operator >(Date a, Date b) => a.DayNumber > b.DayNumber;
        public static bool operator <=(Date a, Date b) => a.DayNumber <= b.DayNumber;
        public static bool operator >=(Date a, Date b) => a.DayNumber >= b.DayNumber;
        public static int operator -(Date a, Date b) => a.DayNumber - b.DayNumber;
        public override string ToString() => $"{Year:0000}-{Month:00}-{Day:00}";
    }

    /// <summary> Inclusive range of days, always with <see cref="Start"/> on or before <see cref="End"/> </summary>
    public readonly struct DateRange
    {
        public readonly Date Start, End;

        public DateRange(Date a, Date b)
        {
            Start = a <= b ? a : b;
            End = a <= b ? b : a;
        }

        public int Days => End - Start + 1;
        public bool Contains(Date d) => d >= Start && d <= End;
        public override string ToString() => Start == End ? Start.ToString() : $"{Start} – {End}";
    }

    /// <summary>
    ///     Range picking as calendars do it: a click starts a range, a second click ends it (in either order), a third
    ///     starts again. Shift-click moves the end of the current range. While a range is open, hovering previews it
    /// </summary>
    public sealed class RangeSelector
    {
        public Date? Anchor { get; private set; }
        public DateRange? Range { get; private set; }
        public bool Open => Anchor.HasValue && !Range.HasValue;

        public void Click(Date day, bool extend = false)
        {
            if (extend && Range.HasValue)
            {
                var r = Range.Value;
                // Keep the end that was not clicked nearest
                Range = Math.Abs(day - r.Start) < Math.Abs(day - r.End) ? new DateRange(r.End, day) : new DateRange(r.Start, day);
                return;
            }
            if (Open)
            {
                Range = new DateRange(Anchor.Value, day);
                return;
            }
            Anchor = day;
            Range = null;
        }

        /// <summary> The range to draw: the chosen one, or the one that would be chosen by clicking <paramref name="hover"/> </summary>
        public DateRange? Shown(Date? hover)
        {
            if (Range.HasValue) return Range;
            if (Anchor.HasValue) return new DateRange(Anchor.Value, hover ?? Anchor.Value);
            return null;
        }

        public void Set(DateRange range)
        {
            Anchor = range.Start;
            Range = range;
        }

        public void Clear()
        {
            Anchor = null;
            Range = null;
        }
    }
}
