using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SailingGame.UI.Toolkit
{
    /// <summary>
    /// A window to be read, made of titled blocks (#416): the career's port and quests are made of it, so they look alike.
    /// Its contents are made anew when something has changed (<see cref="Begin"/>), and laid out by UI Toolkit from the top
    /// down. Sizes are in pixels of 1080p.
    /// </summary>
    internal sealed class UiBlocks
    {
        sealed class Btn
        {
            public VisualElement box;
            public Action act;
        }

        readonly List<Btn> buttons = new List<Btn>();
        Btn pressed;
        float u;

        /// <summary>The window in the middle of the screen, over a shade; what was in <paramref name="root"/> is gone.</summary>
        public VisualElement Begin(VisualElement root, float scale, float wide, float high)
        {
            Clear();
            u = scale;
            root.Clear();
            root.Place(0f, 0f, Screen.width, Screen.height);
            var panel = UiKit.Panel();
            panel.style.position = Position.Absolute;
            panel.style.backgroundColor = UiTheme.Reading;
            UiKit.Padding(panel, 0f);
            root.Add(panel);
            panel.Place(Mathf.Round((Screen.width - wide * u) * 0.5f), Mathf.Round((Screen.height - high * u) * 0.5f), Mathf.Round(wide * u), Mathf.Round(high * u));
            return panel;
        }

        public void Clear()
        {
            buttons.Clear();
            pressed = null;
        }

        /// <summary>A part of the window at its own place, filled from the top down, or from the left.</summary>
        public VisualElement Part(VisualElement to, float x, float y, float w, float h, Color? fill = null, bool across = false)
        {
            var c = Ui.Box(to, fill);
            c.Place(Mathf.Round(x * u), Mathf.Round(y * u), Mathf.Round(w * u), Mathf.Round(h * u));
            c.style.overflow = Overflow.Hidden;
            if (across) { c.style.flexDirection = FlexDirection.Row; c.style.alignItems = Align.Center; }
            return c;
        }

        public Label Line(VisualElement to, string text, int size, Color color, bool bold = false, float gap = 0f)
        {
            var l = Ui.Text(to, Mathf.RoundToInt(size * u), bold).InRow();
            l.style.unityFontDefinition = UiTheme.Font;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginTop = gap * u;
            l.style.flexShrink = 0f;
            l.enableRichText = false;
            l.Set(text, color);
            return l;
        }

        /// <summary>A titled block; returns where its contents go. <paramref name="edge"/>: what the player is to look at first.</summary>
        public VisualElement Block(VisualElement to, string title, Color color, string note = "", Color? edge = null)
        {
            var b = Flow(to, UiTheme.Block);
            b.style.marginTop = 14f * u;
            b.Frame(UiTheme.BorderWidth, edge ?? UiTheme.BlockEdge);
            var head = Flow(b, UiTheme.BlockHead);
            head.style.flexDirection = FlexDirection.Row;
            head.style.justifyContent = Justify.SpaceBetween;
            head.style.alignItems = Align.Center;
            Pad(head, 18f, 6f);
            Line(head, title, 20, color, true);
            if (note != "") Line(head, note, 17, UiTheme.Muted);
            return b;
        }

        /// <summary>A row of cells in a block.</summary>
        public VisualElement Row(VisualElement to, float high, bool line = true, bool lit = false)
        {
            var r = Flow(to, lit ? UiTheme.BlockLit : (Color?)null);
            r.style.flexDirection = FlexDirection.Row;
            r.style.alignItems = Align.Center;
            r.style.minHeight = high * u;
            Pad(r, 18f, 0f);
            if (line) { r.style.borderTopWidth = UiTheme.BorderWidth; r.style.borderTopColor = UiTheme.BlockEdge; }
            return r;
        }

        /// <summary>A text so wide in a row; numbers stand to the right.</summary>
        public Label Cell(VisualElement row, string text, float wide, Color color, bool right = true, int size = 20)
        {
            var l = Line(row, text, size, color);
            l.style.width = wide * u;
            if (right) { l.style.paddingRight = 18f * u; l.Anchor(TextAnchor.MiddleRight); }
            return l;
        }

        /// <summary>What follows in a row goes to its right end.</summary>
        public void Gap(VisualElement row)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexGrow = 1f;
            row.Add(e);
        }

        public float Scaled(float size) => size * u;

        /// <summary>A plain container in its parent's flow.</summary>
        public VisualElement Flow(VisualElement to, Color? fill = null)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexShrink = 0f;
            if (fill.HasValue) e.Fill(fill.Value);
            to.Add(e);
            return e;
        }

        public void Pad(VisualElement e, float across, float down)
        {
            e.style.paddingLeft = e.style.paddingRight = across * u;
            e.style.paddingTop = e.style.paddingBottom = down * u;
        }

        /// <param name="act">null: it cannot be pressed now, and is dim</param>
        /// <param name="wide">0: as wide as its place</param>
        /// <param name="edge">of the chosen one, of the main one</param>
        public VisualElement Button(VisualElement to, string text, Action act, float wide = 0f, float gap = 0f, Color? color = null, Color? edge = null,
            int size = 20, float down = 8f, bool centred = false, float left = 0f)
        {
            var box = Flow(to, act != null ? UiTheme.ButtonFill(enabled: true, pressed: false, hovered: false) : (Color?)null);
            Pad(box, centred ? 4f : 14f, down);
            box.style.marginTop = gap * u;
            box.style.marginLeft = left * u;
            if (wide > 0f) box.style.width = wide * u;
            box.Frame(UiTheme.BorderWidth, edge ?? (act != null ? UiTheme.Border : UiTheme.BlockEdge));
            var l = Line(box, text, size, act != null ? color ?? UiTheme.Text : UiTheme.AdjustSurface(UiTheme.DisabledText, 1f, 0.5f));
            if (centred) l.Anchor(TextAnchor.MiddleCenter);
            if (act != null) buttons.Add(new Btn { box = box, act = act });
            return box;
        }

        /// <summary>Once a frame, in LateUpdate, after PadNav.Layer: the looks of the buttons, and what the one pressed does (null: none).</summary>
        public Action Tick(bool byMouse, bool byPad)
        {
            var mouse = Mouse.current;
            byMouse &= mouse != null;
            Vector2 at = byMouse ? mouse.position.ReadValue() : default;
            at.y = Screen.height - at.y;
            Btn fired = null;
            foreach (var b in buttons)
            {
                var r = b.box.worldBound;
                if (!(r.width > 0f)) continue;   // not laid out yet
                bool over = byMouse && r.Contains(at), focused = false;
                if (byPad)
                {
                    if (PadNav.Element(r)) fired = b;
                    focused = PadNav.LastFocused;
                }
                if (over && mouse.leftButton.wasPressedThisFrame) pressed = b;
                if (over && mouse.leftButton.wasReleasedThisFrame && pressed == b) fired = b;
                b.box.Fill(UiTheme.ButtonFill(enabled: true, pressed: pressed == b, hovered: over || focused));
            }
            if (byMouse && mouse.leftButton.wasReleasedThisFrame) pressed = null;
            return fired?.act;
        }
    }
}
