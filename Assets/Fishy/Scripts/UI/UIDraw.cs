using UnityEngine;

namespace Fishy
{
    /// <summary>Chunky cartoon IMGUI drawing: ink outlines, drop shadows, bars.</summary>
    public static class UIDraw
    {
        public static float Scale => Mathf.Max(0.6f, Screen.height / 1080f);

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, c.a * old.a);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static void Box(Rect r, Color c, float border)
        {
            Fill(new Rect(r.x + border, r.y + border * 1.5f, r.width, r.height), Toon.Ink);
            Fill(r, Toon.Ink);
            Fill(new Rect(r.x + border, r.y + border, r.width - border * 2, r.height - border * 2), c);
        }

        public static GUIStyle Style(int size, bool bold = true, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            // Small text is bumped up and always bold, so menus and the shop read easily from the couch.
            // Text is never clipped: if it's longer than its spot it runs over rather than being cut off.
            if (size < 26) size = Mathf.Max(20, Mathf.RoundToInt(size * 1.2f));
            var s = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(size * Scale),
                fontStyle = size < 26 ? FontStyle.Bold : (bold ? FontStyle.Bold : FontStyle.Normal),
                alignment = anchor,
                wordWrap = false,
                clipping = TextClipping.Overflow
            };
            s.normal.textColor = Toon.Ink;
            return s;
        }
    }
}
