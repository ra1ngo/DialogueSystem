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
        private DialogueHandle active;

        public void Configure(SpeechBubbleAnchor source, Camera camera, PanelRenderer panel, VisualTreeAsset template)
        {
            Finish(DialogueResult.Interrupted, hide: false);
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
            Finish(DialogueResult.Interrupted, hide: false);
            Detach();
        }

        public DialogueHandle Show(string richText, float? time = null)
        {
            if (!isActiveAndEnabled) return new DialogueHandle(DialogueResult.Interrupted);
            if (!anchor || !targetCamera || !panelRenderer || !viewAsset)
            {
                Debug.LogError("SpeechBubble requires an anchor, camera, PanelRenderer and view template.", this);
                return new DialogueHandle(DialogueResult.Interrupted);
            }
            Finish(DialogueResult.Replaced, hide: false);
            var handle = new DialogueHandle(Hide);
            active = handle;
            model.RichText = richText;
            model.RemainingTime = time ?? defaultTime;
            model.IsVisible = true;
            try { Present(); }
            catch
            {
                Finish(DialogueResult.Interrupted);
                throw;
            }
            return handle;
        }

        private void Present()
        {
            if (parent == null) return;
            view ??= new SpeechBubbleView(viewAsset, parent);
            view.SetText(model.RichText);
            UpdatePosition();
            view.Show();
        }

        public void Hide() => Finish(DialogueResult.Cancelled);

        private void Finish(DialogueResult result, bool hide = true)
        {
            if (active == null) return;
            active.Finish(result);
            active = null;
            model.IsVisible = false;
            model.RemainingTime = 0f;
            if (hide) view?.Hide();
        }

        private void LateUpdate()
        {
            if (active == null) return;
            if (!anchor || !targetCamera || !panelRenderer || !panelRenderer.enabled ||
                !panelRenderer.gameObject.activeInHierarchy ||
                (parent != null && parent.panel == null))
            {
                Finish(DialogueResult.Interrupted);
                return;
            }
            if (view == null) return;
            if (UpdatePosition()) view.UpdateEffects(Time.unscaledTime);
            model.RemainingTime -= Time.deltaTime;
            if (model.RemainingTime <= 0f) Finish(DialogueResult.Completed);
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
