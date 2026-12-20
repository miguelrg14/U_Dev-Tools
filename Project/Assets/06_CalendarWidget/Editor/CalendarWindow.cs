// Miguel Rodríguez Gallego
using System;
using UnityEditor;
using UnityEngine.UIElements;

namespace DevTools.CalendarWidget.Editor
{
    /// <summary> The same element in an editor window: nothing in it depends on running the game </summary>
    public class CalendarWindow : EditorWindow
    {
        [MenuItem("Window/Dev Tools/Calendar")]
        static void Open() => GetWindow<CalendarWindow>("Calendar");

        void CreateGUI()
        {
            var view = new CalendarView(Date.FromSystem(DateTime.Today)) { ShowAgenda = false };
            view.style.flexGrow = 1;
            rootVisualElement.Add(view);
        }
    }
}
