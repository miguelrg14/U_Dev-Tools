// Miguel Rodríguez Gallego
using System;

namespace DevTools.CalendarWidget
{
    public static class MonthGrid
    {
        /// <summary>
        ///     The 42 days shown for a month: six full weeks starting on <paramref name="firstDay"/>, with the 1st in
        ///     the first row. Always six rows, so the widget keeps its height from month to month
        /// </summary>
        public static Date[] Days(Date month, Weekday firstDay)
        {
            var first = month.FirstOfMonth;
            int back = Date.Mod((int)first.Weekday - (int)firstDay, 7);
            var start = first.AddDays(-back);
            var days = new Date[42];
            for (int i = 0; i < 42; i++) days[i] = start.AddDays(i);
            return days;
        }

        public static bool IsWeekend(Date d) => d.Weekday >= Weekday.Saturday;

        /// <summary> Days in the range that are neither Saturday, Sunday nor a holiday </summary>
        public static int WorkingDays(DateRange range, Func<Date, bool> isHoliday)
        {
            int n = 0;
            for (var d = range.Start; d <= range.End; d = d.AddDays(1))
                if (!IsWeekend(d) && !(isHoliday?.Invoke(d) ?? false)) n++;
            return n;
        }
    }
}
