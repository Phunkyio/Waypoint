using System.Collections.Generic;
using UnityEngine;

namespace Waypoint
{
    // When a line heads off behind you or out of view, an arrow at the left or right
    // edge of the screen, in that line's colour, shows which way to turn.
    internal class OffScreenArrows
    {
        // How far along the path to look when deciding which way it heads from where you stand.
        private const float LookAhead = 5f;

        public struct Target
        {
            public Vector3 Point;
            public Color Colour;
            public string Label;
        }

        private Texture2D _arrow;
        private GUIStyle _label;

        // A point a few metres along the line: the direction you need to walk, not where the line ends.
        public static Vector3 AheadPoint(Route r)
        {
            var leg = r.Leg;
            if (leg == null || leg.Count == 0) return r.GapEnd ?? r.Goal;
            if (leg.Count == 1) return r.GapEnd ?? r.Goal;
            float left = LookAhead;
            for (int i = 1; i < leg.Count; i++)
            {
                float seg = Vector3.Distance(leg[i - 1], leg[i]);
                if (seg >= left) return Vector3.Lerp(leg[i - 1], leg[i], left / seg);
                left -= seg;
            }
            return r.GapEnd ?? leg[leg.Count - 1];
        }

        public void Draw(Camera cam, List<Target> targets)
        {
            if (cam == null || targets.Count == 0) return;
            Ensure();

            float s = Screen.height / 1080f;
            float size = 44f * s;
            float margin = 24f * s;
            float halfFov = HorizontalHalfFov(cam) * 0.85f;   // a little inside the edge counts as off-screen
            int leftCount = 0, rightCount = 0;
            _label.fontSize = Mathf.RoundToInt(16 * s);

            foreach (var t in targets)
            {
                Vector3 local = cam.transform.InverseTransformPoint(t.Point);
                float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;   // 0 = straight ahead, + = right
                if (Mathf.Abs(angle) <= halfFov) continue;                     // on screen: the line itself is enough

                bool right = angle > 0f;
                int slot = right ? rightCount++ : leftCount++;
                float y = Screen.height / 2f - size / 2f + slot * (size + 30f * s);
                float x = right ? Screen.width - margin - size : margin;
                var rect = new Rect(x, y, size, size);

                var old = GUI.color;
                GUI.color = t.Colour;
                // The texture points right; flip it for the left edge.
                GUI.DrawTextureWithTexCoords(rect, _arrow, right ? new Rect(0, 0, 1, 1) : new Rect(1, 0, -1, 1));
                GUI.color = old;

                _label.alignment = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                _label.normal.textColor = t.Colour;
                float w = 220f * s;
                var labelRect = new Rect(right ? Screen.width - margin - w : margin, y + size, w, 24f * s);
                GUI.Label(labelRect, t.Label, _label);
            }
        }

        private static float HorizontalHalfFov(Camera cam)
        {
            float v = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            return Mathf.Atan(Mathf.Tan(v) * cam.aspect) * Mathf.Rad2Deg;
        }

        private void Ensure()
        {
            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false };
                _label.fontStyle = FontStyle.Bold;
            }
            if (_arrow != null) return;

            // A right-pointing triangle drawn into a texture, so it doesn't depend on the game's font.
            const int n = 64;
            _arrow = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = (x + 0.5f) / n, fy = (y + 0.5f) / n;
                // Inside the triangle (0.15,0.1) (0.15,0.9) (0.9,0.5), with a soft edge.
                float halfHeight = 0.4f * (0.9f - fx) / 0.75f;
                float edge = Mathf.Min(fx - 0.15f, halfHeight - Mathf.Abs(fy - 0.5f));
                byte a = (byte)(Mathf.Clamp01(edge * n / 1.5f) * 255);
                px[y * n + x] = new Color32(255, 255, 255, a);
            }
            _arrow.SetPixels32(px);
            _arrow.Apply();
        }
    }
}
