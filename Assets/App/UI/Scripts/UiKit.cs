using System;
using UnityEngine.UIElements;

namespace KMUTT.App
{
    /// <summary>Small helpers so the screen classes stay short.</summary>
    public static class UiKit
    {
        /// <summary>Tap handler that works for any element (not only Button).</summary>
        public static void OnTap(this VisualElement e, Action action)
        {
            if (e == null) return;
            e.RegisterCallback<ClickEvent>(_ => action());
        }

        public static void Show(this VisualElement e, bool show)
        {
            if (e != null) e.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public static Label Text(string text, string classes, float size, string extraClass = null)
        {
            var l = new Label(text);
            foreach (var c in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) l.AddToClassList(c);
            if (extraClass != null) l.AddToClassList(extraClass);
            l.style.fontSize = size;
            return l;
        }

        public static VisualElement Box(params string[] classes)
        {
            var v = new VisualElement();
            foreach (var c in classes) v.AddToClassList(c);
            return v;
        }

        /// <summary>Shows the placeholder label only while the field is empty.</summary>
        public static void BindPlaceholder(TextField field, Label placeholder, Action<string> onChanged = null)
        {
            if (field == null) return;
            void Sync(string v) => placeholder?.Show(string.IsNullOrEmpty(v));
            field.RegisterValueChangedCallback(e => { Sync(e.newValue); onChanged?.Invoke(e.newValue); });
            Sync(field.value);
        }

        /// <summary>A ".switch" element: flips "switch--on" and reports the new value.</summary>
        public static void BindSwitch(VisualElement sw, Func<bool> get, Action<bool> set)
        {
            if (sw == null) return;
            sw.EnableInClassList("switch--on", get());
            sw.OnTap(() => { bool v = !get(); set(v); sw.EnableInClassList("switch--on", v); });
        }

        public static void SetSwitch(VisualElement sw, bool on) => sw?.EnableInClassList("switch--on", on);

        /// <summary>A place in a list (saved rooms, recommendations): pin, title, meta line and an optional chip on the right.</summary>
        public static VisualElement PlaceRow(string title, string meta, Action open, string chip = "AR →")
        {
            var row = Box("saved-row", "tap");
            var pin = Box("saved-pin"); pin.Add(Box("i-icon-saved-pin")); row.Add(pin);
            var text = Box("grow", "col"); text.style.marginLeft = 10;
            text.Add(Text(title, "w700 ellipsis", 12.5f));
            var m = Text(meta, "w400 c-muted ellipsis", 10.5f); m.style.marginTop = 3; text.Add(m);
            row.Add(text);
            if (chip != null)
            {
                var c = Box("ar-chip");
                c.Add(Text(chip, "w700 c-orange", 10.5f));
                row.Add(c);
            }
            row.OnTap(open);
            return row;
        }

        public static ScrollView Tidy(this ScrollView sv)
        {
            if (sv == null) return null;
            sv.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            if (sv.mode == ScrollViewMode.Horizontal) sv.contentContainer.style.flexDirection = FlexDirection.Row;
            return sv;
        }
    }
}
