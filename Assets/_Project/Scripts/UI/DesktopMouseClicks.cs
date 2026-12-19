using System.Collections.Generic;
using BasketArcade.XR;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace BasketArcade.UI
{
    /// <summary>
    /// Lets the mouse click the world-space menus (title screen, mode select, settings, results) when no headset is
    /// running, e.g. pressing Play in the Editor without Quest Link. The XR rays only answer to (simulated)
    /// controllers, so without this a desktop test cannot press PLAY. With a headset running it does nothing.
    /// </summary>
    public sealed class DesktopMouseClicks : MonoBehaviour
    {
        static readonly List<Canvas> s_Canvases = new List<Canvas>();
        static readonly List<Graphic> s_Graphics = new List<Graphic>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode || FindAnyObjectByType<DesktopMouseClicks>() != null)
                return;
            var go = new GameObject(nameof(DesktopMouseClicks)) { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            go.AddComponent<DesktopMouseClicks>();
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame || DeviceSimulatorBootstrap.IsHeadsetRunning())
                return;
            var camera = Camera.main;
            if (camera == null)
                return;
            var button = ButtonAt(mouse.position.ReadValue(), camera);
            if (button != null && button.IsInteractable())
                button.onClick.Invoke();
        }

        /// <summary>The button under a screen point: the top-most raycast-target graphic there, as a UI raycast would pick.</summary>
        public static Button ButtonAt(Vector2 screenPoint, Camera camera)
        {
            Graphic top = null;
            var topOrder = int.MinValue;
            s_Canvases.Clear();
            s_Canvases.AddRange(FindObjectsByType<Canvas>(FindObjectsSortMode.None));
            foreach (var canvas in s_Canvases)
            {
                if (!canvas.isActiveAndEnabled || !canvas.isRootCanvas)
                    continue;
                var eye = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : camera;
                s_Graphics.Clear();
                canvas.GetComponentsInChildren(false, s_Graphics);
                foreach (var graphic in s_Graphics)
                {
                    if (!graphic.raycastTarget || !graphic.isActiveAndEnabled || graphic.canvasRenderer.cull || graphic.depth < 0)
                        continue;
                    if (!RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform, screenPoint, eye))
                        continue;
                    if (eye != null && Vector3.Dot(graphic.transform.position - eye.transform.position, eye.transform.forward) <= 0f)
                        continue;
                    var order = canvas.sortingOrder * 100000 + graphic.depth;
                    if (order > topOrder)
                    {
                        topOrder = order;
                        top = graphic;
                    }
                }
            }
            return top != null ? top.GetComponentInParent<Button>() : null;
        }
    }
}
