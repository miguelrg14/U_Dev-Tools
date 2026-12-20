// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.UIElements;

namespace DevTools.CalendarWidget
{
    /// <summary>
    ///     The calendar element in a runtime UI Toolkit panel, created entirely from code, next to the usual settings
    ///     panel: language, week numbers, the agenda, the selection's numbers, and a form to add repeating events
    /// </summary>
    [DemoScene("CW_CalendarWidget")]
    public class CalendarWidgetDemo : MonoBehaviour
    {
        static readonly (string label, string name)[] Cultures = { ("EN-GB", "en-GB"), ("EN-US", "en-US"), ("ES", "es-ES"), ("DE", "de-DE") };
        static readonly string[] FrequencyNames = { "Once", "Daily", "Weekly", "Monthly", "Yearly" };
        static readonly Color[] Colours =
        {
            new Color(0.35f, 0.7f, 1f), new Color(0.45f, 0.85f, 0.5f), new Color(1f, 0.8f, 0.3f), new Color(0.7f, 0.55f, 1f),
            new Color(0.6f, 0.65f, 0.75f), new Color(1f, 0.5f, 0.75f), new Color(0.3f, 0.85f, 0.8f), new Color(1f, 0.55f, 0.35f)
        };

        PanelSettings settings;
        VisualElement frame;
        CalendarView view;
        int cultureIndex;
        bool weekNumbers = true, agenda = true;
        string newTitle = "Code review";
        int newFrequency = 2;
        bool newNth, newFromEnd;
        readonly Dictionary<int, Dictionary<Date, string>> holidays = new Dictionary<int, Dictionary<Date, string>>();

        void Awake()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color32(16, 18, 26, 255);
            }

            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("DevTools-RuntimeTheme");
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.clearColor = false;
            var host = new GameObject("Calendar UI");
            host.SetActive(false);
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            host.SetActive(true);

            frame = new VisualElement();
            frame.style.position = Position.Absolute;
            frame.style.alignItems = Align.Center;
            frame.style.justifyContent = Justify.Center;
            document.rootVisualElement.Add(frame);

            var today = Date.FromSystem(DateTime.Today);
            string[] args = Environment.GetCommandLineArgs();
            string Arg(string name)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            if (Arg("-cwToday") is { } t && Date.TryParse(t, out var forced)) today = forced;

            view = new CalendarView(today) { HolidayName = Holiday };
            view.style.width = Length.Percent(100);
            view.style.maxWidth = 860;
            frame.Add(view);
            AddSampleEvents();

            if (Arg("-cwCulture") is { } c)
                for (int i = 0; i < Cultures.Length; i++)
                    if (Cultures[i].name.StartsWith(c, StringComparison.OrdinalIgnoreCase))
                        cultureIndex = i;
            ApplyCulture();
            if (Arg("-cwRange") is { } r && r.Split(':') is { Length: 2 } ends && Date.TryParse(ends[0], out var a) && Date.TryParse(ends[1], out var b))
            {
                view.SetSelection(new DateRange(a, b));
                view.ShowMonth(a);
            }
        }

        void OnDestroy()
        {
            if (settings != null) Destroy(settings);
        }

        void AddSampleEvents()
        {
            CalendarEvent Add(string title, Date start, int colour, Action<Recurrence> rule)
            {
                var e = new CalendarEvent { Title = title, Start = start, Color = Colours[colour] };
                rule(e.Repeat);
                view.Events.Add(e);
                return e;
            }
            Add("Team sync", new Date(2026, 1, 6), 0, r =>
            {
                r.Frequency = Frequency.Weekly;
                r.Weekdays = Recurrence.Mask(Weekday.Tuesday, Weekday.Thursday);
            });
            Add("Sprint review", new Date(2026, 1, 9), 1, r =>
            {
                r.Frequency = Frequency.Weekly;
                r.Interval = 2;
            });
            Add("Rent", new Date(2026, 1, 1), 2, r => r.Frequency = Frequency.Monthly);
            Add("Board meeting", new Date(2026, 1, 29), 3, r =>
            {
                r.Frequency = Frequency.Monthly;
                r.ByWeekdayOfMonth = true;
                r.FromEnd = true;
            });
            Add("Backup check", new Date(2026, 1, 31), 4, r => r.Frequency = Frequency.Monthly);
            Add("Leap-day birthday", new Date(2024, 2, 29), 5, r => r.Frequency = Frequency.Yearly);
            var course = Add("Shader course", new Date(2027, 3, 8), 6, r =>
            {
                r.Frequency = Frequency.Weekly;
                r.Weekdays = Recurrence.Mask(Weekday.Monday, Weekday.Tuesday, Weekday.Wednesday, Weekday.Thursday, Weekday.Friday);
                r.Count = 10;
            });
            course.Cancelled.Add(new Date(2027, 3, 12));
            view.Refresh();
        }

        /// <summary> Fixed public holidays plus the ones that move with Easter </summary>
        string Holiday(Date d)
        {
            if (!holidays.TryGetValue(d.Year, out var year))
            {
                var easter = Date.Easter(d.Year);
                year = new Dictionary<Date, string>
                {
                    { new Date(d.Year, 1, 1), "New Year's Day" },
                    { easter.AddDays(-2), "Good Friday" },
                    { easter, "Easter Sunday" },
                    { easter.AddDays(1), "Easter Monday" },
                    { new Date(d.Year, 5, 1), "Labour Day" },
                    { new Date(d.Year, 12, 25), "Christmas Day" },
                    { new Date(d.Year, 12, 26), "Boxing Day" }
                };
                holidays[d.Year] = year;
            }
            return year.TryGetValue(d, out var name) ? name : null;
        }

        void ApplyCulture()
        {
            var culture = CultureInfo.GetCultureInfo(Cultures[cultureIndex].name);
            view.Culture = culture;
            view.FirstDay = CalendarView.FirstDayOf(culture);
        }

        void Update()
        {
            float scale = OverlayScale.Current;
            settings.scale = scale;
            frame.style.left = PanelGUI.LeftInset / scale + 16f;
            frame.style.right = PanelGUI.ScreenWidth / scale + 4f;
            frame.style.top = 16f;
            frame.style.bottom = 56f;
            // Typing in the settings panel must not drive the calendar's keyboard shortcuts
            if (GUIUtility.keyboardControl != 0 && view.focusController?.focusedElement == view) view.Blur();
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Calendar Widget", "A UI Toolkit element with its own date maths");

            PanelGUI.Header("Display");
            int c = PanelGUI.Toolbar(cultureIndex, Array.ConvertAll(Cultures, x => x.label));
            if (c != cultureIndex)
            {
                cultureIndex = c;
                ApplyCulture();
            }
            PanelGUI.Value("Week starts on", view.WeekdayName(view.FirstDay, false));
            bool w = PanelGUI.Toggle("ISO week numbers", weekNumbers);
            bool a = PanelGUI.Toggle("Agenda", agenda);
            if (w != weekNumbers || a != agenda)
            {
                weekNumbers = view.ShowWeekNumbers = w;
                agenda = view.ShowAgenda = a;
            }

            PanelGUI.Header("Selection");
            var range = view.Selection.Range;
            if (range.HasValue)
            {
                var r = range.Value;
                int planned = 0;
                foreach (var ev in view.Events)
                foreach (var _ in ev.Occurrences(r.Start, r.End))
                    planned++;
                PanelGUI.Value("Range", r.ToString());
                PanelGUI.Value("Days · working days", $"{r.Days} · {MonthGrid.WorkingDays(r, d => Holiday(d) != null)}");
                PanelGUI.Value("Events in it", planned.ToString());
                var (isoYear, week) = r.Start.IsoWeek;
                PanelGUI.Value("Starts in ISO week", $"{isoYear}-W{week:00}");
            }
            else PanelGUI.Muted("Click a day, then another; shift-click moves an end.");
            if (PanelGUI.Button("Select the focused day's week"))
            {
                var f = view.FocusDay;
                var start = f.AddDays(-Date.Mod((int)f.Weekday - (int)view.FirstDay, 7));
                view.SetSelection(new DateRange(start, start.AddDays(6)));
            }

            PanelGUI.Header("New event on the first selected day");
            newTitle = GUILayout.TextField(newTitle, 40);
            newFrequency = PanelGUI.Toolbar(newFrequency, FrequencyNames);
            if (newFrequency == (int)Frequency.Monthly)
            {
                newNth = PanelGUI.Toggle("On its weekday of the month (the 2nd Tuesday…)", newNth);
                if (newNth) newFromEnd = PanelGUI.Toggle("Counted from the end (the last Friday…)", newFromEnd);
            }
            var day = range?.Start ?? view.FocusDay;
            var draft = Draft(day);
            PanelGUI.Value("Starts", day.ToString());
            PanelGUI.Muted("Repeats " + draft.Describe(x => x.ToString()));
            if (PanelGUI.Button("Add event") && newTitle.Trim().Length > 0)
            {
                view.Events.Add(draft);
                view.Refresh();
            }
            PanelGUI.End();
        }

        CalendarEvent Draft(Date start)
        {
            var e = new CalendarEvent { Title = newTitle.Trim(), Start = start, Color = Colours[(view.Events.Count + 1) % Colours.Length] };
            e.Repeat.Frequency = (Frequency)newFrequency;
            e.Repeat.ByWeekdayOfMonth = newNth;
            e.Repeat.FromEnd = newFromEnd;
            return e;
        }
    }
}
