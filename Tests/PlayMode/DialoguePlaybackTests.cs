#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace DialogueSystem.Tests
{
    public class DialoguePlaybackTests : PanelFixture
    {
        private sealed class Localization : IDialogueLocalization
        {
            public string Get(string key) => key == "speaker" ? "Scout" : key;
        }

        private DialogueController controller;
        private readonly List<string> events = new();
        private VisualElement box;
        private Label text, speaker;
        private bool Visible => box.style.visibility.value == Visibility.Visible;

        protected override void Prepare()
        {
            events.Clear();
            box = Root.Q("dialogue-root");
            text = box.Q<Label>("dialogue-text");
            speaker = box.Q<Label>("dialogue-speaker");
            controller = new DialogueController(View, new Localization(), new DialoguePresentationResolver(
                Load<DialoguePresentationSettings>("Dialogue/Settings/DialoguePresentations.asset")));
            View.TextEventTriggered += events.Add;
        }

        protected override void Release()
        {
            if (View) View.TextEventTriggered -= events.Add;
            controller?.Dispose();
            controller = null;
        }

        private static DialogueLine Line(string source, string id = "standard") =>
            new() { speakerKey = "speaker", textKey = source, presentation = id };

        private void Start(params DialogueLine[] lines) =>
            controller.StartDialogue(new Dialogue { lines = lines });

        [Test]
        public void SubmitCompletesPageThenAdvancesPageThenLine()
        {
            Start(Line("First[page]Second"), Line("Third"));
            Assert.That(Visible, Is.True);
            Assert.That(speaker.text, Is.EqualTo("Scout"));
            foreach (var expected in new[] { "First", "Second", "Third" })
            {
                Assert.That(View.IsTyping, Is.True);
                controller.Submit();
                Assert.That(text.text, Is.EqualTo(expected));
                Assert.That(View.IsTyping, Is.False);
                controller.Submit();
            }
            Assert.That(Visible, Is.False);
            controller.Submit();
            controller.Cancel();
            Assert.That(Visible, Is.False);
        }

        [Test]
        public void SkipStopsAtWaitAndDeliversEventsExactlyOnce()
        {
            Start(Line("A[pause=60][event=first][wait]B[event=last]"));
            controller.Submit();
            Assert.That(View.IsWaiting, Is.True);
            Assert.That(text.text, Is.EqualTo("A"));
            Assert.That(events, Is.EqualTo(new[] { "first" }));
            controller.Submit();
            controller.Submit();
            Assert.That(text.text, Is.EqualTo("AB"));
            Assert.That(View.IsWaiting || View.IsTyping, Is.False);
            controller.Submit();
            Assert.That(events, Is.EqualTo(new[] { "first", "last" }));
        }

        [UnityTest]
        public IEnumerator NaturalPlaybackPausesUntilSubmit()
        {
            Start(Line("[instant]A[/instant][wait]B[event=done]"));
            yield return Until(() => View.IsWaiting, "wait command");
            Assert.That(text.text, Is.EqualTo("A"));
            Assert.That(events, Is.Empty);
            controller.Submit();
            yield return Until(() => !View.IsTyping, "natural completion");
            Assert.That(events, Is.EqualTo(new[] { "done" }));
            Assert.That(text.text, Is.EqualTo("AB"));
            Assert.That(Visible, Is.True);
        }

        [UnityTest]
        public IEnumerator TimedPauseResumesWithoutInput()
        {
            Start(Line("[event=start][pause=0.15][event=resume]B"));
            Assert.That(events, Is.EqualTo(new[] { "start" }));
            Assert.That(View.IsTyping, Is.True);
            yield return Until(() => !View.IsTyping, "timed pause");
            Assert.That(events, Is.EqualTo(new[] { "start", "resume" }));
            Assert.That(text.text, Is.EqualTo("B"));
        }

        [Test]
        public void CancelWhileWaitingClearsBarrierForNextDialogue()
        {
            Start(Line("A[wait]B[event=old]"));
            controller.Submit();
            Assert.That(View.IsWaiting, Is.True);
            controller.Cancel();
            Assert.That(Visible || View.IsWaiting, Is.False);
            Start(Line("New"));
            controller.Submit();
            Assert.That(text.text, Is.EqualTo("New"));
            Assert.That(events, Is.Empty);
        }

        [UnityTest]
        public IEnumerator CancelStopsPendingCommandsAndIgnoresFurtherInput()
        {
            Start(Line("A[pause=0.1][event=stale]B"));
            controller.Cancel();
            controller.Submit();
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(Visible || View.IsTyping || View.IsWaiting, Is.False);
            Assert.That(events, Is.Empty);
        }

        [UnityTest]
        public IEnumerator RestartReplacesPendingPlayback()
        {
            Start(Line("A[pause=0.1][event=old]B"));
            Start(Line("New[event=fresh]"));
            controller.Submit();
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(text.text, Is.EqualTo("New"));
            Assert.That(events, Is.EqualTo(new[] { "fresh" }));
        }

        [Test]
        public void SystemPresentationSkipsCommandsThenRestoresStandard()
        {
            Start(Line("A[wait][event=skip]B", "system"), Line("C", "unknown"));
            Assert.That(text.text, Is.EqualTo("AB"));
            Assert.That(View.IsWaiting || View.IsTyping, Is.False);
            Assert.That(events, Is.Empty);
            Assert.That(speaker.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(box.ClassListContains("dialogue-system"), Is.True);
            controller.Submit();
            Assert.That(speaker.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(box.ClassListContains("dialogue-system"), Is.False);
            Assert.That(box.ClassListContains("dialogue-standard"), Is.True);
            Assert.That(View.IsTyping, Is.True);
        }

        [Test]
        public void AutomaticPaginationDisplaysAllWordsInOrder()
        {
            var words = Enumerable.Range(0, 180).Select(i => $"word{i:D3}").ToArray();
            Start(Line(string.Join(" ", words), "system"));
            var seen = new List<string>();
            int pages = 0;
            while (Visible && pages < words.Length)
            {
                Assert.That(View.CanFitText(text.text), Is.True);
                seen.AddRange(text.text.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries));
                controller.Submit();
                pages++;
            }
            Assert.That(Visible, Is.False);
            Assert.That(pages, Is.GreaterThan(1));
            Assert.That(seen, Is.EqualTo(words));
        }

        [UnityTest]
        public IEnumerator DisposingControllerRemovesEventListener()
        {
            var received = new List<string>();
            void Observe(string message, string stack, LogType type)
            {
                if (message.StartsWith("Text event: ")) received.Add(message);
            }
            Application.logMessageReceived += Observe;
            try
            {
                Start(Line("A[event=attached]"));
                controller.Submit();
                controller.Dispose();
                controller = null;
                View.Show();
                View.ShowText("A[event=standalone]");
                View.CompleteText();
                Assert.That(events, Is.EqualTo(new[] { "attached", "standalone" }));
                Assert.That(received, Is.EqualTo(new[] { "Text event: attached" }));
            }
            finally { Application.logMessageReceived -= Observe; }

            yield return null;
        }

        [UnityTest]
        public IEnumerator DestroyDuringTypingStopsPlayback()
        {
            Start(Line("A[pause=0.1][event=stale]"));
            controller.Dispose();
            controller = null;
            Object.Destroy(Host);
            yield return null;
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(View == null, Is.True);
            Assert.That(events, Is.Empty);
        }
    }
}
#endif
