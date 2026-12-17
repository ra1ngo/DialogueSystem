namespace DialogueSystem.SpeechBubble
{
    using DialogueSystem.Text;
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.UIElements;
    using System;

    public sealed class SpeechBubbleView : IDisposable
    {
        private const float PanelPadding = 8f;
        private const float TailEdgePadding = 12f;

        private readonly TemplateContainer template;
        private readonly VisualElement parent;

        private readonly VisualElement root;
        private readonly VisualElement tail;
        private readonly Label text;

        private readonly TextRichTokenParser richTokenParser;
        private readonly TextRichRenderer richRenderer;

        private Vector2 anchorPosition;
        private const float BubbleAnchorGap = 8f;

        private bool isScreenVisible = false;

        private bool isDisposed;

        public SpeechBubbleView(
            VisualTreeAsset viewAsset,
            VisualElement parent
        )
        {
            if (viewAsset == null)
            {
                throw new ArgumentNullException(
                    nameof(viewAsset)
                );
            }

            this.parent =
                parent ??
                throw new ArgumentNullException(
                    nameof(parent)
                );

            template =
                viewAsset.Instantiate();

            root =
                RequireElement<VisualElement>(
                    template,
                    "speech-bubble-root"
                );

            text =
                RequireElement<Label>(
                    template,
                    "speech-bubble-text"
                );

            tail =
                RequireElement<VisualElement>(
                    template,
                    "speech-bubble-tail"
                );

            template.StretchToParentSize();
            template.pickingMode = PickingMode.Ignore;
            parent.Add(
                template
            );

            TextRichEffectRegistry effectRegistry =
                TextRichEffectRegistry.Default;

            richTokenParser =
                new TextRichTokenParser(
                    effectRegistry
                );

            richRenderer =
                new TextRichRenderer(
                    text,
                    effectRegistry
                );

            root.RegisterCallback<
                GeometryChangedEvent
            >(
                OnGeometryChanged
            );

            parent.RegisterCallback<
                GeometryChangedEvent
            >(
                OnParentGeometryChanged
            );

            Hide();
        }

        private static T RequireElement<T>(
            VisualElement root,
            string name
        )
        where T : VisualElement
        {
            T element =
                root.Q<T>(
                    name
                );

            if (element != null)
                return element;

            throw new InvalidOperationException(
                $"SpeechBubbleView requires " +
                $"'{name}' ({typeof(T).Name})."
            );
        }

        public void SetScreenVisible(
            bool visible
        )
        {
            if (isScreenVisible == visible)
                return;

            isScreenVisible =
                visible;

            template.style.visibility =
                visible
                    ? Visibility.Visible
                    : Visibility.Hidden;
        }

        public void SetText(
            string source
        )
        {
            string normalizedText =
                TextWhitespaceNormalizer.Normalize(
                    source
                );

            TextMarkupDiagnostics.ValidateAndLog(
                normalizedText,
                "SpeechBubble"
            );

            IReadOnlyList<TextToken> tokens =
                TextTokenParser.Parse(
                    normalizedText
                );

            IReadOnlyList<TextRichToken> richTokens =
                richTokenParser.Parse(
                    tokens
                );

            richRenderer.SetTokens(
                richTokens
            );

            richRenderer.RenderFull();
        }

        public void SetPosition(
            Vector2 panelPosition
        )
        {
            anchorPosition =
                panelPosition;

            UpdatePosition();
        }

        public void Show()
        {
            template.style.display =
                DisplayStyle.Flex;

            template.style.visibility =
                isScreenVisible
                    ? Visibility.Visible
                    : Visibility.Hidden;

            UpdatePosition();
        }

        public void Hide()
        {
            template.style.display =
                DisplayStyle.None;
        }

        public void UpdateEffects(
            float time
        )
        {
            richRenderer.UpdateEffects(
                time
            );
        }

        private void OnGeometryChanged(
            GeometryChangedEvent evt
        )
        {
            UpdatePosition();
        }

        private void OnParentGeometryChanged(
            GeometryChangedEvent evt
        )
        {
            UpdatePosition();
        }

        private void UpdatePosition()
        {
            if (
                root == null ||
                parent == null
            )
            {
                return;
            }

            float width =
                root.resolvedStyle.width;

            float height =
                root.resolvedStyle.height;

            float parentWidth =
                parent.contentRect.width;

            if (
                !IsValidSize(width) ||
                !IsValidSize(height) ||
                !IsValidSize(parentWidth)
            )
            {
                return;
            }

            float desiredLeft =
                anchorPosition.x -
                width / 2f;

            float minLeft =
                PanelPadding;

            float maxLeft =
                parentWidth -
                width -
                PanelPadding;

            if (maxLeft < minLeft)
            {
                maxLeft =
                    minLeft;
            }

            float left =
                Mathf.Clamp(
                    desiredLeft,
                    minLeft,
                    maxLeft
                );

            float desiredTop =
                anchorPosition.y -
                height -
                BubbleAnchorGap;

            bool placeBelow =
                desiredTop < PanelPadding;

            float top =
                placeBelow
                    ? anchorPosition.y + BubbleAnchorGap
                    : desiredTop;

            root.style.left =
                left;

            root.style.top =
                top;

            if (tail != null)
            {
                tail.style.display =
                    placeBelow
                        ? DisplayStyle.None
                        : DisplayStyle.Flex;
            }

            if (!placeBelow)
            {
                UpdateTailPosition(
                    left,
                    width
                );
            }
        }

        private void UpdateTailPosition(
            float bubbleLeft,
            float bubbleWidth
        )
        {
            if (tail == null)
                return;

            float anchorLocalX =
                anchorPosition.x -
                bubbleLeft;

            float tailWidth =
                tail.resolvedStyle.width;

            if (
                float.IsNaN(tailWidth) ||
                float.IsInfinity(tailWidth)
            )
            {
                tailWidth =
                    0f;
            }

            float desiredTailLeft =
                anchorLocalX -
                tailWidth / 2f;

            float minTailLeft =
                TailEdgePadding;

            float maxTailLeft =
                bubbleWidth -
                tailWidth -
                TailEdgePadding;

            if (maxTailLeft < minTailLeft)
            {
                maxTailLeft =
                    minTailLeft;
            }

            tail.style.left =
                Mathf.Clamp(
                    desiredTailLeft,
                    minTailLeft,
                    maxTailLeft
                );
        }

        private static bool IsValidSize(
            float value
        )
        {
            return
                !float.IsNaN(value) &&
                !float.IsInfinity(value) &&
                value > 0f;
        }

        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;

            if (root != null)
            {
                root.UnregisterCallback<GeometryChangedEvent>(
                    OnGeometryChanged
                );
            }

            if (parent != null)
            {
                parent.UnregisterCallback<GeometryChangedEvent>(
                    OnParentGeometryChanged
                );
            }

            richRenderer?.Dispose();

            if (template != null)
            {
                template.RemoveFromHierarchy();
            }
        }
    }
}
