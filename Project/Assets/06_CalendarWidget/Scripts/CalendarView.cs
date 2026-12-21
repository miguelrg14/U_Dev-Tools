// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace DevTools.CalendarWidget
{
    /// <summary>
    ///     A month calendar as a UI Toolkit element, usable in game UI and in editor windows alike: localised names
    ///     and first day of the week, ISO week numbers, today, holidays, event dots from recurring rules, range
    ///     selection by click, shift-click and keyboard, and an agenda of what falls in the selection
    /// </summary>
    public class CalendarView : VisualElement
    {
        public const string StyleSheetName = "DevTools-Calendar";

        public readonly List<CalendarEvent> Events = new List<CalendarEvent>();
        public readonly RangeSelector Selection = new RangeSelector();
        /// <summary> The holiday's name, or null on an ordinary day </summary>
        public Func<Date, string> HolidayName = _ => null;
        public event Action<DateRange?> SelectionChanged;
        public event Action<Date> MonthChanged;

        CultureInfo culture = CultureInfo.InvariantCulture;
        Weekday firstDay = Weekday.Monday;
        bool weekNumbers = true, agenda = true;
        Date month, today, focusDay;
        Date? hover;

        readonly Label title, footer, agendaTitle;
        readonly Label[] weekdayLabels = new Label[7];
        readonly Label[] weekLabels = new Label[6];
        readonly Cell[] cells = new Cell[42];
        readonly VisualElement weekdayRow, agendaBox, agendaRows;
        readonly VisualElement weekdayGap;
        Date[] grid;

        sealed class Cell
        {
            public VisualElement Root, Dots;
            public Label Number, Holiday, More;
            public readonly VisualElement[] Dot = new VisualElement[3];
        }

        public CalendarView() : this(Date.FromSystem(DateTime.Today)) { }

        public CalendarView(Date today)
        {
            this.today = today;
            month = today.FirstOfMonth;
            focusDay = today;
            var sheet = Resources.Load<StyleSheet>(StyleSheetName);
            if (sheet != null) styleSheets.Add(sheet);
            AddToClassList("cal");
            if (OwnFont() is { } font) style.unityFontDefinition = FontDefinition.FromSDFFont(font);
            focusable = true;

            var header = new VisualElement();
            header.AddToClassList("cal-header");
            title = new Label();
            title.AddToClassList("cal-title");
            header.Add(title);
            header.Add(MakeButton("‹", () => ShowMonth(month.AddMonths(-1))));
            header.Add(MakeButton("›", () => ShowMonth(month.AddMonths(1))));
            header.Add(MakeButton("Today", () => MoveFocus(this.today, false)));
            Add(header);

            weekdayRow = new VisualElement();
            weekdayRow.AddToClassList("cal-row");
            weekdayGap = new VisualElement();
            weekdayGap.AddToClassList("cal-weeknumber");
            weekdayRow.Add(weekdayGap);
            for (int i = 0; i < 7; i++)
            {
                weekdayLabels[i] = new Label();
                weekdayLabels[i].AddToClassList("cal-weekday");
                weekdayRow.Add(weekdayLabels[i]);
            }
            Add(weekdayRow);

            for (int row = 0; row < 6; row++)
            {
                var line = new VisualElement();
                line.AddToClassList("cal-row");
                weekLabels[row] = new Label();
                weekLabels[row].AddToClassList("cal-weeknumber");
                line.Add(weekLabels[row]);
                for (int col = 0; col < 7; col++)
                {
                    int index = row * 7 + col;
                    var cell = new Cell { Root = new VisualElement() };
                    cell.Root.AddToClassList("cal-day");
                    cell.Number = new Label();
                    cell.Number.AddToClassList("cal-number");
                    cell.Holiday = new Label();
                    cell.Holiday.AddToClassList("cal-holiday");
                    cell.Dots = new VisualElement();
                    cell.Dots.AddToClassList("cal-dots");
                    for (int d = 0; d < 3; d++)
                    {
                        cell.Dot[d] = new VisualElement();
                        cell.Dot[d].AddToClassList("cal-dot");
                        cell.Dots.Add(cell.Dot[d]);
                    }
                    cell.More = new Label();
                    cell.More.AddToClassList("cal-more");
                    cell.Dots.Add(cell.More);
                    cell.Root.Add(cell.Number);
                    cell.Root.Add(cell.Holiday);
                    cell.Root.Add(cell.Dots);
                    cell.Root.RegisterCallback<PointerEnterEvent>(_ => SetHover(grid[index]));
                    cell.Root.RegisterCallback<PointerLeaveEvent>(_ =>
                    {
                        if (hover == grid[index]) SetHover(null);
                    });
                    cell.Root.RegisterCallback<PointerDownEvent>(e =>
                    {
                        Focus();
                        Pick(grid[index], e.shiftKey);
                    });
                    line.Add(cell.Root);
                    cells[index] = cell;
                }
                Add(line);
            }

            footer = new Label();
            footer.AddToClassList("cal-footer");
            Add(footer);

            agendaBox = new VisualElement();
            agendaBox.AddToClassList("cal-agenda");
            agendaTitle = new Label();
            agendaTitle.AddToClassList("cal-agenda-title");
            agendaBox.Add(agendaTitle);
            agendaRows = new VisualElement();
            agendaBox.Add(agendaRows);
            Add(agendaBox);

            RegisterCallback<KeyDownEvent>(OnKey);
            RegisterCallback<FocusInEvent>(_ => Refresh());
            RegisterCallback<FocusOutEvent>(_ => Refresh());
            Refresh();
        }

        static UnityEngine.TextCore.Text.FontAsset font;

        /// <summary>
        ///     A font asset of its own, its atlas filled up front with every character the four languages need. With
        ///     the shared default font, glyphs added later by other UI (the IMGUI panel) could grow the atlas and leave
        ///     text built earlier pointing at the old one: some captures showed letters missing
        /// </summary>
        static UnityEngine.TextCore.Text.FontAsset OwnFont()
        {
            if (font != null) return font;
#if UNITY_WEBGL && !UNITY_EDITOR
            var source = Resources.Load<Font>("WebFont-Inter"); // the built-in font has no arrows or dashes there
#else
            var source = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#endif
            if (source == null) return null;
            font = UnityEngine.TextCore.Text.FontAsset.CreateFontAsset(source, 42, 5, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
            if (font == null) return null;
            font.hideFlags = HideFlags.DontSave;
            var characters = new System.Text.StringBuilder();
            for (char ch = (char)32; ch < 127; ch++) characters.Append(ch);
            for (char ch = (char)160; ch < 256; ch++) characters.Append(ch);
            characters.Append("–—‹›…·•’“”€");
            font.TryAddCharacters(characters.ToString());
            return font;
        }

        Button MakeButton(string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("cal-button");
            b.focusable = false;
            return b;
        }

        public CultureInfo Culture
        {
            get => culture;
            set
            {
                culture = value ?? CultureInfo.InvariantCulture;
                Refresh();
            }
        }

        public Weekday FirstDay
        {
            get => firstDay;
            set
            {
                firstDay = value;
                Refresh();
            }
        }

        public bool ShowWeekNumbers
        {
            get => weekNumbers;
            set
            {
                weekNumbers = value;
                Refresh();
            }
        }

        public bool ShowAgenda
        {
            get => agenda;
            set
            {
                agenda = value;
                Refresh();
            }
        }

        public Date Today
        {
            get => today;
            set
            {
                today = value;
                Refresh();
            }
        }

        public Date Month => month;
        public Date FocusDay => focusDay;

        /// <summary> The first day of the week a culture uses (Sunday in the United States, Monday in most of Europe) </summary>
        public static Weekday FirstDayOf(CultureInfo c) => (Weekday)(((int)c.DateTimeFormat.FirstDayOfWeek + 6) % 7);

        public string WeekdayName(Weekday w, bool abbreviated = true)
        {
            var names = abbreviated ? culture.DateTimeFormat.AbbreviatedDayNames : culture.DateTimeFormat.DayNames;
            return Capitalise(names[((int)w + 1) % 7]);
        }

        public string MonthName(int m) => Capitalise(culture.DateTimeFormat.MonthNames[m - 1]);

        public string Format(Date d) => new DateTime(d.Year, d.Month, d.Day).ToString("ddd d MMM", culture);

        string Capitalise(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0], culture) + s.Substring(1);

        public void ShowMonth(Date anyDay)
        {
            var m = anyDay.FirstOfMonth;
            if (m == month) return;
            month = m;
            MonthChanged?.Invoke(month);
            Refresh();
        }

        void SetHover(Date? d)
        {
            hover = d;
            if (Selection.Open) Refresh();
        }

        public void Pick(Date d, bool extend)
        {
            focusDay = d;
            Selection.Click(d, extend);
            if (d.FirstOfMonth != month) month = d.FirstOfMonth;
            SelectionChanged?.Invoke(Selection.Range);
            Refresh();
        }

        public void SetSelection(DateRange? range)
        {
            if (range.HasValue) Selection.Set(range.Value);
            else Selection.Clear();
            SelectionChanged?.Invoke(Selection.Range);
            Refresh();
        }

        void MoveFocus(Date d, bool extend)
        {
            focusDay = d;
            month = d.FirstOfMonth;
            if (extend && Selection.Range.HasValue) Pick(d, true);
            else Refresh();
        }

        void OnKey(KeyDownEvent e)
        {
            bool handled = true;
            switch (e.keyCode)
            {
                case KeyCode.LeftArrow: MoveFocus(focusDay.AddDays(-1), e.shiftKey); break;
                case KeyCode.RightArrow: MoveFocus(focusDay.AddDays(1), e.shiftKey); break;
                case KeyCode.UpArrow: MoveFocus(focusDay.AddDays(-7), e.shiftKey); break;
                case KeyCode.DownArrow: MoveFocus(focusDay.AddDays(7), e.shiftKey); break;
                case KeyCode.PageUp: MoveFocus(focusDay.AddMonths(-1), e.shiftKey); break;
                case KeyCode.PageDown: MoveFocus(focusDay.AddMonths(1), e.shiftKey); break;
                case KeyCode.Home: MoveFocus(focusDay.AddDays(-Date.Mod((int)focusDay.Weekday - (int)firstDay, 7)), e.shiftKey); break;
                case KeyCode.End: MoveFocus(focusDay.AddDays(6 - Date.Mod((int)focusDay.Weekday - (int)firstDay, 7)), e.shiftKey); break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Space: Pick(focusDay, e.shiftKey); break;
                case KeyCode.Escape: SetSelection(null); break;
                case KeyCode.T: MoveFocus(today, false); break;
                default: handled = false; break;
            }
            if (handled) e.StopPropagation();
        }

        /// <summary> Which events fall on each day shown </summary>
        public Dictionary<Date, List<CalendarEvent>> Occurrences(Date from, Date to)
        {
            var map = new Dictionary<Date, List<CalendarEvent>>();
            foreach (var ev in Events)
            foreach (var d in ev.Occurrences(from, to))
            {
                if (!map.TryGetValue(d, out var list)) map[d] = list = new List<CalendarEvent>();
                list.Add(ev);
            }
            return map;
        }

        public void Refresh()
        {
            title.text = $"{MonthName(month.Month)} {month.Year}";
            weekdayGap.style.display = weekNumbers ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < 7; i++) weekdayLabels[i].text = WeekdayName((Weekday)Date.Mod((int)firstDay + i, 7));

            grid = MonthGrid.Days(month, firstDay);
            var events = Occurrences(grid[0], grid[41]);
            var shown = Selection.Shown(hover);
            for (int row = 0; row < 6; row++)
            {
                weekLabels[row].style.display = weekNumbers ? DisplayStyle.Flex : DisplayStyle.None;
                // ISO weeks run Monday to Sunday: a row is labelled with the week its Monday belongs to
                var monday = grid[row * 7 + Date.Mod((int)Weekday.Monday - (int)firstDay, 7)];
                weekLabels[row].text = monday.IsoWeek.week.ToString();
            }

            for (int i = 0; i < 42; i++)
            {
                var d = grid[i];
                var c = cells[i];
                c.Number.text = d.Day.ToString();
                string holiday = HolidayName(d);
                c.Holiday.text = holiday ?? "";
                c.Root.EnableInClassList("cal-day--outside", d.Month != month.Month);
                c.Root.EnableInClassList("cal-day--weekend", MonthGrid.IsWeekend(d));
                c.Root.EnableInClassList("cal-day--today", d == today);
                c.Root.EnableInClassList("cal-day--holiday", holiday != null);
                c.Root.EnableInClassList("cal-day--focus", d == focusDay && focusController?.focusedElement == this);
                bool inRange = shown.HasValue && shown.Value.Contains(d);
                c.Root.EnableInClassList("cal-day--in-range", inRange);
                c.Root.EnableInClassList("cal-day--range-end", inRange && (d == shown.Value.Start || d == shown.Value.End));
                c.Root.tooltip = holiday;

                events.TryGetValue(d, out var list);
                int n = list?.Count ?? 0;
                for (int k = 0; k < 3; k++)
                {
                    c.Dot[k].style.display = k < n ? DisplayStyle.Flex : DisplayStyle.None;
                    if (k < n) c.Dot[k].style.backgroundColor = list[k].Color;
                }
                c.More.text = n > 3 ? $"+{n - 3}" : "";
            }

            var range = Selection.Range;
            footer.text = range.HasValue
                ? $"{Format(range.Value.Start)} – {Format(range.Value.End)} · {range.Value.Days} days, {MonthGrid.WorkingDays(range.Value, x => HolidayName(x) != null)} working"
                : Selection.Open ? "Click a second day to finish the range (shift-click to move an end)" : "Click a day to start a range · arrows, Page Up/Down, Enter, T for today";

            agendaBox.style.display = agenda ? DisplayStyle.Flex : DisplayStyle.None;
            if (agenda) FillAgenda(range ?? new DateRange(month, new Date(month.Year, month.Month, Date.DaysInMonth(month.Year, month.Month))));
        }

        void FillAgenda(DateRange range, int maxRows = 7)
        {
            agendaRows.Clear();
            var all = new List<(Date day, CalendarEvent ev)>();
            foreach (var ev in Events)
            foreach (var d in ev.Occurrences(range.Start, range.End))
                all.Add((d, ev));
            all.Sort((a, b) => a.day != b.day ? a.day.CompareTo(b.day) : string.CompareOrdinal(a.ev.Title, b.ev.Title));
            agendaTitle.text = all.Count == 0 ? "Nothing planned" : $"{all.Count} planned · {range}";
            for (int i = 0; i < all.Count && i < maxRows; i++)
            {
                var (day, ev) = all[i];
                var row = new VisualElement();
                row.AddToClassList("cal-agenda-row");
                var date = new Label(Format(day));
                date.AddToClassList("cal-agenda-date");
                var dot = new VisualElement();
                dot.AddToClassList("cal-dot");
                dot.style.backgroundColor = ev.Color;
                dot.style.marginRight = 8;
                var name = new Label(ev.Title);
                name.AddToClassList("cal-agenda-name");
                // Rules are described in English, like the rest of the interface; only names of days and months follow the culture
                var rule = new Label(ev.Describe(w => w.ToString()));
                rule.AddToClassList("cal-agenda-rule");
                row.Add(date);
                row.Add(dot);
                row.Add(name);
                row.Add(rule);
                agendaRows.Add(row);
            }
            if (all.Count > maxRows)
            {
                var more = new Label($"and {all.Count - maxRows} more");
                more.AddToClassList("cal-agenda-rule");
                agendaRows.Add(more);
            }
        }
    }
}
