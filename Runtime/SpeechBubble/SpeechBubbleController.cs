using UnityEngine;
using UnityEngine.UIElements;

namespace DialogueSystem.SpeechBubble
{
    public sealed class SpeechBubbleController : MonoBehaviour
    {
        [SerializeField] private SpeechBubbleAnchor anchor;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private PanelRenderer panelRenderer;
        [SerializeField] private VisualTreeAsset viewAsset;
        [SerializeField] private float defaultTime = 2.5f;

        private readonly SpeechBubbleModel model = new();
        private VisualElement parent;
        private SpeechBubbleView view;

        public void Configure(SpeechBubbleAnchor source, Camera camera, PanelRenderer panel, VisualTreeAsset template)
        {
            Detach();
            anchor = source;
            targetCamera = camera;
            panelRenderer = panel;
            viewAsset = template;
            if (isActiveAndEnabled) Attach();
        }

        private void OnEnable() => Attach();

        private void Attach()
        {
            if (!targetCamera) targetCamera = Camera.main;
            if (panelRenderer) panelRenderer.RegisterUIReloadCallback(OnPanelReady);
        }

        private void OnPanelReady(PanelRenderer renderer, VisualElement root)
        {
            view?.Dispose();
            view = null;
            parent = root;
            if (model.IsVisible) Present();
        }

        private void Detach()
        {
            if (panelRenderer) panelRenderer.UnregisterUIReloadCallback(OnPanelReady);
            view?.Dispose();
            view = null;
            parent = null;
        }

        private void OnDisable()
        {
            model.IsVisible = false;
            model.RemainingTime = 0f;
            Detach();
        }

        public void Show(string richText, float? time = null)
        {
            if (!anchor || !targetCamera || !panelRenderer || !viewAsset)
            {
                Debug.LogError("SpeechBubble requires an anchor, camera, PanelRenderer and view template.", this);
                return;
            }
            model.RichText = richText;
            model.RemainingTime = time ?? defaultTime;
            model.IsVisible = true;
            Present();
        }

        private void Present()
        {
            if (parent == null) return;
            view ??= new SpeechBubbleView(viewAsset, parent);
            view.SetText(model.RichText);
            UpdatePosition();
            view.Show();
        }

        public void Hide()
        {
            model.IsVisible = false;
            model.RemainingTime = 0f;
            view?.Hide();
        }

        private void LateUpdate()
        {
            if (!model.IsVisible || view == null) return;
            if (UpdatePosition()) view.UpdateEffects(Time.unscaledTime);
            model.RemainingTime -= Time.deltaTime;
            if (model.RemainingTime <= 0f) Hide();
        }

        private bool UpdatePosition()
        {
            if (!anchor || !targetCamera || parent.panel == null)
            {
                view.SetScreenVisible(false);
                return false;
            }
            Vector3 world = anchor.WorldPosition;
            Vector3 viewport = targetCamera.WorldToViewportPoint(world);
            bool visible = viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 &&
                           viewport.y >= 0 && viewport.y <= 1;
            view.SetScreenVisible(visible);
            if (visible)
            {
                Vector2 position = RuntimePanelUtils.CameraTransformWorldToPanel(parent.panel, world, targetCamera);
                view.SetPosition(parent.WorldToLocal(position));
            }
            return visible;
        }
    }
}
