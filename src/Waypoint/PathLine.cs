using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Waypoint
{
    // Draws the route on the floor: a solid line for the walkable part and a faint straight
    // line across any gap where the NavMesh stops short (modded moons, broken links).
    internal class PathLine
    {
        private const float Step = 1f;         // re-sample the line every metre so it follows slopes
        private const float Lift = 0.12f;      // how far above the floor it floats
        private const int MaxPoints = 600;     // longer routes are sampled more coarsely rather than cut off

        private GameObject _root;
        private LineRenderer _solid;
        private LineRenderer _gap;
        private readonly List<Vector3> _buffer = new List<Vector3>();
        private Vector3[] _positions = new Vector3[0];

        private void Ensure()
        {
            if (_root != null) return;
            _root = new GameObject("WaypointLine") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(_root);
            _solid = MakeRenderer("Solid");
            _gap = MakeRenderer("Gap");
        }

        private LineRenderer MakeRenderer(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(_root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCornerVertices = 2;
            lr.numCapVertices = 2;
            lr.material = MakeMaterial();
            lr.enabled = false;
            return lr;
        }

        // The game uses HDRP, so try its unlit shader first. Shader.Find only sees shaders
        // that ship in the build; the fallbacks cover the case where HDRP/Unlit isn't one of them.
        private static Material MakeMaterial()
        {
            foreach (var name in new[] { "HDRP/Unlit", "Unlit/Color", "Sprites/Default", "Hidden/Internal-Colored" })
            {
                var s = Shader.Find(name);
                if (s != null) return new Material(s) { hideFlags = HideFlags.HideAndDontSave };
            }
            Plugin.Log.LogWarning("No usable shader found for the path line.");
            return null;
        }

        private static void Paint(LineRenderer lr, Color c, float width)
        {
            lr.startColor = lr.endColor = c;
            lr.startWidth = lr.endWidth = width;
            var m = lr.sharedMaterial;
            if (m == null) return;
            if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }

        public void Show(List<Vector3> corners, Vector3? gapEnd, Color color, float width)
        {
            Ensure();
            if (corners == null || corners.Count == 0) { Hide(); return; }

            // Sample every metre, or more coarsely on very long routes, so the whole route fits in MaxPoints.
            float total = 0f;
            for (int i = 1; i < corners.Count; i++) total += Vector3.Distance(corners[i - 1], corners[i]);
            float step = Mathf.Max(Step, total / Mathf.Max(1, MaxPoints - corners.Count));

            _buffer.Clear();
            for (int i = 0; i < corners.Count; i++)
            {
                if (i == 0) { _buffer.Add(Snap(corners[0])); continue; }
                Vector3 a = corners[i - 1], b = corners[i];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / step));
                for (int s = 1; s <= steps; s++)
                    _buffer.Add(Snap(Vector3.Lerp(a, b, s / (float)steps)));
            }

            Paint(_solid, color, width);
            if (_positions.Length < _buffer.Count) _positions = new Vector3[Mathf.NextPowerOfTwo(_buffer.Count)];
            _buffer.CopyTo(_positions);
            _solid.positionCount = _buffer.Count;
            _solid.SetPositions(_positions);
            _solid.enabled = _buffer.Count >= 2;

            if (gapEnd.HasValue)
            {
                var faint = color;
                faint.a *= 0.35f;
                Paint(_gap, faint, width * 0.6f);
                _gap.positionCount = 2;
                _gap.SetPosition(0, _buffer[_buffer.Count - 1]);
                _gap.SetPosition(1, gapEnd.Value + Vector3.up * Lift);
                _gap.enabled = true;
            }
            else
            {
                _gap.enabled = false;
            }
        }

        public void Hide()
        {
            if (_solid != null) _solid.enabled = false;
            if (_gap != null) _gap.enabled = false;
        }

        // Destroys the line's objects and materials. Call it whenever a line is turned off for good,
        // or they would pile up for the rest of the session.
        public void Dispose()
        {
            if (_root == null) return;
            foreach (var lr in new[] { _solid, _gap })
                if (lr != null && lr.sharedMaterial != null) Object.Destroy(lr.sharedMaterial);
            Object.Destroy(_root);
            _root = null;
            _solid = _gap = null;
        }

        // On hills the NavMesh can float up to a metre above the ground, so drop each point onto the real floor.
        private static Vector3 Snap(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var hit, 3f, GroundMask(), QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * Lift;
            return p + Vector3.up * Lift;
        }

        private static int _mask;
        private static int GroundMask()
        {
            if (_mask != 0) return _mask;
            var sor = StartOfRound.Instance;
            _mask = sor != null && sor.collidersAndRoomMaskAndDefault != 0
                ? sor.collidersAndRoomMaskAndDefault
                : LayerMask.GetMask("Default", "Room", "Colliders", "Terrain");
            return _mask;
        }
    }
}
