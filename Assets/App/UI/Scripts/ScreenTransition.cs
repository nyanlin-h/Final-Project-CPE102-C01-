using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace KMUTT.App
{
    /// <summary>
    /// PLACEHOLDER screen transitions: the new screen slides in a little while fading in, the old one fades out.
    /// Every look-and-feel number is in the constants below, so a designer's version only has to change this file
    /// (AppUI.Go decides which <see cref="Kind"/> to use).
    /// Code-driven (not USS transitions) so it also works on the first frame a screen goes from display:none to visible.
    /// </summary>
    public static class ScreenTransition
    {
        public enum Kind
        {
            Forward,  // pushed a screen (Hub → Preview): comes in from the right
            Back,     // went back: comes in from the left
            Switch,   // tab bar, or a jump that clears history: rises slightly
            Fade,     // opacity only (the tab bar)
        }

        public const int EnterMs = 220;
        public const int ExitMs = 150;
        const float SlidePx = 36f;   // panel units (the panel is 393 wide)
        const float RisePx = 14f;

        // Each start bumps the element's generation; an older animation that is still running sees it is stale and does nothing.
        static readonly Dictionary<VisualElement, int> generation = new();

        static int Next(VisualElement e)
        {
            generation.TryGetValue(e, out int g);
            generation[e] = ++g;
            return g;
        }

        static bool Stale(VisualElement e, int g) => !generation.TryGetValue(e, out int cur) || cur != g;

        public static void In(VisualElement e, Kind kind)
        {
            if (e == null) return;
            int g = Next(e);
            bool wasVisible = e.style.display.value == DisplayStyle.Flex;   // still on screen, e.g. caught mid fade-out
            float fromOpacity = wasVisible ? e.resolvedStyle.opacity : 0f;
            Vector2 offset = kind switch
            {
                Kind.Forward => new Vector2(SlidePx, 0),
                Kind.Back => new Vector2(-SlidePx, 0),
                Kind.Switch => new Vector2(0, RisePx),
                _ => Vector2.zero,
            };
            if (wasVisible) offset = Vector2.zero;   // interrupted while leaving: just fade back

            e.style.display = DisplayStyle.Flex;
            Apply(e, fromOpacity, offset);
            e.experimental.animation.Start(0f, 1f, EnterMs, (el, t) =>
            {
                if (Stale(el, g)) return;
                Apply(el, Mathf.Lerp(fromOpacity, 1f, t), offset * (1f - t));
            }).Ease(Easing.OutCubic).OnCompleted(() =>
            {
                if (!Stale(e, g)) Clear(e);
            });
        }

        public static void Out(VisualElement e)
        {
            if (e == null || e.style.display.value == DisplayStyle.None) return;
            int g = Next(e);
            float fromOpacity = e.resolvedStyle.opacity;
            e.experimental.animation.Start(0f, 1f, ExitMs, (el, t) =>
            {
                if (Stale(el, g)) return;
                el.style.opacity = Mathf.Lerp(fromOpacity, 0f, t);
            }).Ease(Easing.InQuad).OnCompleted(() =>
            {
                if (Stale(e, g)) return;
                e.style.display = DisplayStyle.None;
                Clear(e);
            });
        }

        /// <summary>Hide at once, cancelling any running transition.</summary>
        public static void HideNow(VisualElement e)
        {
            if (e == null) return;
            Next(e);
            e.style.display = DisplayStyle.None;
            Clear(e);
        }

        static void Apply(VisualElement e, float opacity, Vector2 offset)
        {
            e.style.opacity = opacity;
            e.style.translate = new Translate(offset.x, offset.y);
        }

        static void Clear(VisualElement e)
        {
            e.style.opacity = StyleKeyword.Null;
            e.style.translate = StyleKeyword.Null;
        }
    }
}
