#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using DialogueSystem.SpeechBubble;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace DialogueSystem.Tests
{
    public class SpeechBubbleTests : PanelFixture
    {
        private Camera camera;
        private VisualTreeAsset template;
        private SpeechBubbleController bubble;
        private Label Label => Root.Q<Label>("speech-bubble-text");
        private VisualElement Box => Root.Q("speech-bubble-root");
        private VisualElement Container => Box.parent;

        protected override void Prepare()
        {
            template = Load<VisualTreeAsset>("SpeechBubble/SpeechBubbleView.uxml");
            var cameraObject = new GameObject("Projection camera");
            cameraObject.transform.SetParent(Host.transform);
            camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            bubble = Create(.3f);
        }

        private Vector3 World(float x, float y, float z = 10) =>
            camera.ViewportToWorldPoint(new Vector3(x, y, z));

        private SpeechBubbleController Create(float x)
        {
            var actor = new GameObject("Speaker");
            actor.transform.SetParent(Host.transform);
            actor.transform.position = World(x, .5f);
            var anchor = actor.AddComponent<SpeechBubbleAnchor>();
            var controller = actor.AddComponent<SpeechBubbleController>();
            controller.Configure(anchor, camera, Panel, template);
            return controller;
        }

        private IEnumerator Show(string message = "Hello")
        {
            bubble.Show(message, 30);
            yield return Until(() => Box?.layout.width > 0 && Container.visible, "bubble layout");
        }

        [UnityTest]
        public IEnumerator TimerCompletesAndReleasesCoroutine()
        {
            var run = bubble.Show("Short", .1f);
            Assert.That(run.Result, Is.Null);
            bool resumed = false;
            IEnumerator Wait()
            {
                yield return run;
                resumed = true;
            }
            View.StartCoroutine(Wait());
            yield return Until(() => resumed, "bubble expiry");
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
            run.Cancel();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [Test]
        public void ReplacementAndCancellationAreLocalToOneSpeaker()
        {
            var other = Create(.7f);
            var parallel = other.Show("Other", 30);
            var old = bubble.Show("Old", 30);
            var next = bubble.Show("Next", 30);
            old.Cancel();
            Assert.That(old.Result, Is.EqualTo(DialogueResult.Replaced));
            Assert.That(next.IsCompleted, Is.False);
            next.Cancel();
            Assert.That(next.Result, Is.EqualTo(DialogueResult.Cancelled));
            Assert.That(parallel.Result, Is.Null);
            other.Hide();
            Assert.That(parallel.Result, Is.EqualTo(DialogueResult.Cancelled));
        }

        [Test]
        public void DisableAndReconfigurationInterruptActiveBubble()
        {
            var run = bubble.Show("Old", 30);
            bubble.enabled = false;
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Interrupted));
            Assert.That(bubble.Show("Disabled").Result, Is.EqualTo(DialogueResult.Interrupted));
            bubble.enabled = true;
            var current = bubble.Show("Active", 30);
            bubble.Configure(bubble.GetComponent<SpeechBubbleAnchor>(), camera, Panel, template);
            Assert.That(current.Result, Is.EqualTo(DialogueResult.Interrupted));
        }

        [UnityTest]
        public IEnumerator DestroySpeakerInterruptsLongTimer()
        {
            var run = bubble.Show("Old", 30);
            Object.Destroy(bubble.gameObject);
            yield return null;
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Interrupted));
        }

        [UnityTest]
        public IEnumerator LosingCameraInterruptsRatherThanCompletes()
        {
            var run = bubble.Show("Old", 30);
            Object.Destroy(camera.gameObject);
            yield return Until(() => run.IsCompleted, "lost camera");
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Interrupted));
        }

        [UnityTest]
        public IEnumerator ConcurrentSpeakersAndDialogueDoNotReplaceOneAnother()
        {
            View.Show();
            View.ShowTextInstant("Narrator");
            yield return Show("First");
            var first = Container;
            var other = Create(.7f);
            other.Show("Second", 30);
            yield return Until(() => Root.Query<Label>("speech-bubble-text").ToList().Count == 2, "second speaker");
            bubble.Hide();
            yield return null;
            Assert.That(first.style.display.value, Is.EqualTo(DisplayStyle.None));
            var second = Root.Query<Label>("speech-bubble-text").ToList().Single(l => l.text == "Second");
            Assert.That(second.parent.parent.parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Root.Q<Label>("dialogue-text").text, Is.EqualTo("Narrator"));
            Assert.That(Root.Q("dialogue-root").visible, Is.True);
        }

        [UnityTest]
        public IEnumerator ReplacementReusesViewAndResetsTimer()
        {
            yield return Show();
            var original = Label;
            bubble.Show("Short", .05f);
            bubble.Show("Persistent", 30);
            yield return new WaitForSeconds(.15f);
            Assert.That(Label, Is.SameAs(original));
            Assert.That(Label.text, Is.EqualTo("Persistent"));
            Assert.That(Container.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Root.Query("speech-bubble-root").ToList().Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator LifetimeUsesScaledTimeEvenOffscreen()
        {
            yield return Show();
            var previous = Time.timeScale;
            try
            {
                Time.timeScale = 0;
                bubble.Show("Paused", .1f);
                yield return new WaitForSecondsRealtime(.2f);
                Assert.That(Container.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                bubble.transform.position = World(1.2f, .5f);
                yield return Until(() => !Container.visible, "offscreen");
                Time.timeScale = 1;
                yield return Until(() => Container.resolvedStyle.display == DisplayStyle.None, "timer expiry");
                bubble.transform.position = World(.5f, .5f);
                yield return null;
                Assert.That(Container.style.display.value, Is.EqualTo(DisplayStyle.None));
            }
            finally { Time.timeScale = previous; }
        }

        [UnityTest]
        public IEnumerator TracksAnchorAndCameraAndFlipsAtTopEdge()
        {
            yield return Show();
            float start = Box.worldBound.center.x;
            bubble.transform.position = World(.6f, .5f);
            yield return Until(() => Box.worldBound.center.x > start + 5, "anchor motion");
            camera.transform.position += Vector3.right * 50;
            yield return Until(() => !Container.visible, "camera pan");
            camera.transform.position = Vector3.zero;
            yield return Until(() => Container.visible, "camera return");
            var tail = Box.Q("speech-bubble-tail");
            bubble.transform.position = World(.01f, .99f);
            yield return Until(() => tail.resolvedStyle.display == DisplayStyle.None, "top edge");
            Assert.That(Box.layout.x, Is.GreaterThanOrEqualTo(7));
            bubble.transform.position = World(.99f, .5f);
            yield return Until(() => tail.resolvedStyle.display == DisplayStyle.Flex, "tail restored");
            Assert.That(Box.layout.xMax, Is.LessThanOrEqualTo(Root.contentRect.width - 7));
        }

        [UnityTest]
        public IEnumerator BehindCameraHidesWithoutLosingMessage()
        {
            yield return Show();
            bubble.transform.position = World(.5f, .5f, -1);
            yield return Until(() => !Container.visible, "behind camera");
            bubble.transform.position = World(.5f, .5f);
            yield return Until(() => Container.visible, "in front of camera");
            Assert.That(Label.text, Is.EqualTo("Hello"));
        }

        [UnityTest]
        public IEnumerator DisableAndDestroyDetachVisualTrees()
        {
            yield return Show();
            var original = Container;
            bubble.enabled = false;
            Assert.That(original.parent, Is.Null);
            bubble.enabled = true;
            yield return Show("Again");
            Assert.That(Container, Is.Not.SameAs(original));
            Object.Destroy(bubble.gameObject);
            yield return null;
            Assert.That(Box, Is.Null);
        }

        [UnityTest]
        public IEnumerator WaveAndRainbowModifyRenderedGlyphs()
        {
            yield return Show("[effect=wave]Wave[/effect] [effect=rainbow]Color[/effect]");
            var label = Label;
            string wave = null, color = null;
            bool moved = false, tinted = false;
            void Observe(TextElement.GlyphsEnumerable glyphs)
            {
                string first = null;
                foreach (var glyph in glyphs)
                {
                    if (string.IsNullOrEmpty(glyph.linkID)) continue;
                    var vertex = glyph.vertices[0];
                    if (first == null)
                    {
                        first = glyph.linkID;
                        var point = vertex.position.ToString("F3");
                        wave ??= point;
                        moved |= wave != point;
                    }
                    else if (first != glyph.linkID)
                    {
                        var tint = vertex.tint.ToString();
                        color ??= tint;
                        tinted |= color != tint;
                        break;
                    }
                }
            }
            label.PostProcessTextVertices += Observe;
            try { yield return Until(() => moved && tinted, "animated wave geometry and rainbow tint"); }
            finally { label.PostProcessTextVertices -= Observe; }
        }
    }
}
#endif
