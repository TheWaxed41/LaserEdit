using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LaserEdit
{
    /// <summary>
    /// Invisible uGUI panels under LaserEdit's IMGUI windows. The editor's part picking in the move and rotate modes
    /// (EditorLogic's on_offsetSelect / on_rotateSelect) ignores input locks and only asks
    /// EventSystem.IsPointerOverGameObject, so without these a click on a window could pick the part behind it.
    /// </summary>
    internal sealed class ClickBlocker
    {
        GameObject root;
        readonly List<RectTransform> panels = new List<RectTransform>();

        void Create()
        {
            root = new GameObject("LaserEdit_ClickBlocker");
            Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<UnityEngine.Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -100; // under KSP's own UI; only there to be hit
            root.AddComponent<GraphicRaycaster>();
        }

        RectTransform Panel(int i)
        {
            if (root == null) { panels.Clear(); Create(); }
            while (panels.Count <= i)
            {
                var go = new GameObject("Panel" + panels.Count, typeof(RectTransform));
                go.transform.SetParent(root.transform, false);
                var img = go.AddComponent<Image>();
                img.color = new Color(0, 0, 0, 0);
                img.raycastTarget = true;
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
                panels.Add(rt);
            }
            return panels[i];
        }

        /// <summary>Covers a window: rect in GUI units (top-left origin) times the UI scale; inactive when hidden.</summary>
        public void Cover(int i, Rect guiRect, float scale, bool visible)
        {
            var rt = Panel(i);
            bool on = visible && guiRect.width > 0 && guiRect.height > 0;
            if (rt.gameObject.activeSelf != on) rt.gameObject.SetActive(on);
            if (!on) return;
            rt.sizeDelta = new Vector2(guiRect.width * scale, guiRect.height * scale);
            rt.anchoredPosition = new Vector2(guiRect.x * scale, Screen.height - (guiRect.y + guiRect.height) * scale);
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            panels.Clear();
        }
    }
}
