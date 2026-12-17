#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;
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

        [UnityTest]
        public IEnumerator FirstActivationStartsAPendingSequenceExactlyOnce()
        {
            var holder = new GameObject("Inactive dialogue owner");
            holder.transform.SetParent(Host.transform);
            holder.SetActive(false);
            var instance = Object.Instantiate(Load<GameObject>("Dialogue/UI/DialogueUI.prefab"), holder.transform);
            var view = instance.GetComponent<DialogueView>();
            Assert.That(view.IsBootstrapped, Is.False);
            using var early = new DialogueController(view, new Localization(), new DialoguePresentationResolver(
                Load<DialoguePresentationSettings>("Dialogue/Settings/DialoguePresentations.asset")));
            var received = new List<string>();
            view.TextEventTriggered += received.Add;
            var run = early.StartDialogue(new Dialogue {
                lines = new[] { Line("[event=started]First"), Line("Second", "system") }
            });
            early.Submit();
            Assert.That(run.IsCompleted, Is.False);
            Assert.That(received, Is.Empty);
            holder.SetActive(true);
            yield return Until(() => view.IsBootstrapped && received.Count > 0, "first layout");
            if (view.IsTyping) early.Submit();
            early.Submit();
            Assert.That(run.Result, Is.Null);
            early.Submit();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
            Assert.That(received, Is.EqualTo(new[] { "started" }));
            view.TextEventTriggered -= received.Add;
        }

        [UnityTest]
        public IEnumerator PendingRunCanBeReplacedAndCancelledBeforeLayout()
        {
            View.enabled = false;
            var first = controller.StartLine(Line("First[event=stale]"));
            var second = controller.StartDialogue(new Dialogue { lines = new[] { Line("Second") } });
            Assert.That(first.Result, Is.EqualTo(DialogueResult.Replaced));
            first.Cancel();
            Assert.That(second.IsCompleted, Is.False);
            second.Cancel();
            Assert.That(second.Result, Is.EqualTo(DialogueResult.Cancelled));
            View.enabled = true;
            yield return Until(() => View.IsBootstrapped, "panel restored");
            Assert.That(Root.Q("dialogue-root").visible, Is.False);
            Assert.That(events, Is.Empty);
        }

        [UnityTest]
        public IEnumerator DestroyDisabledViewInterruptsPendingRun()
        {
            View.enabled = false;
            var pending = controller.StartLine(Line("Pending"));
            Object.Destroy(Host);
            yield return null;
            Assert.That(pending.Result, Is.EqualTo(DialogueResult.Interrupted));
        }

        [UnityTest]
        public IEnumerator SceneUnloadOnlyInterruptsTheViewOwnedByThatScene()
        {
            var scene = SceneManager.CreateScene("Temporary Dialogue Scene");
            var other = Object.Instantiate(Load<GameObject>("Dialogue/UI/DialogueUI.prefab"));
            SceneManager.MoveGameObjectToScene(other, scene);
            var otherView = other.GetComponent<DialogueView>();
            using var local = new DialogueController(otherView, new Localization(), new DialoguePresentationResolver(
                Load<DialoguePresentationSettings>("Dialogue/Settings/DialoguePresentations.asset")));
            var survivor = controller.StartLine(Line("Keep", "system"));
            var transient = local.StartLine(Line("Unload", "system"));
            yield return Until(() => otherView.IsBootstrapped, "second panel");
            Assert.That(transient.Result, Is.Null);
            Assert.That(survivor.Result, Is.Null);
            yield return SceneManager.UnloadSceneAsync(scene);
            Assert.That(transient.Result, Is.EqualTo(DialogueResult.Interrupted));
            Assert.That(survivor.Result, Is.Null);
            controller.Submit();
            Assert.That(survivor.Result, Is.EqualTo(DialogueResult.Completed));
        }

        private IEnumerator Resize(int width, int height)
        {
            var viewport = Root.Q("dialogue-text-viewport");
            viewport.style.width = width;
            viewport.style.height = height;
            yield return Until(() => Mathf.Abs(viewport.contentRect.width - width) < 1 &&
                Mathf.Abs(viewport.contentRect.height - height) < 1, "viewport resize");
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReflowKeepsWaitAndEventsAcrossSoftAndHardPageBreaks()
        {
            yield return Resize(650, 150);
            var words = Enumerable.Range(0, 24).Select(i => $"w{i:D2}").ToArray();
            var run = controller.StartLine(Line("A[event=before][wait] " + string.Join(" ", words) +
                "[event=after][page]End[event=end]"));
            controller.Submit();
            Assert.That(View.IsWaiting, Is.True);
            yield return Resize(190, 70);
            yield return Resize(260, 80);
            Assert.That(View.IsWaiting, Is.True);
            Assert.That(text.text.Trim(), Is.EqualTo("A"));
            Assert.That(events, Is.EqualTo(new[] { "before" }));
            controller.Submit();
            var seen = new List<string>();
            for (int i = 0; i < 40 && !run.IsCompleted; i++)
            {
                if (View.IsTyping) controller.Submit();
                Assert.That(View.IsWaiting, Is.False);
                Assert.That(View.CanFitText(text.text), Is.True);
                seen.AddRange(text.text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries));
                if (i == 0) yield return Resize(530, 90);
                controller.Submit();
            }
            Assert.That(seen, Is.EqualTo(new[] { "A" }.Concat(words).Append("End")));
            Assert.That(events, Is.EqualTo(new[] { "before", "after", "end" }));
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [UnityTest]
        public IEnumerator ReflowDoesNotRestartTimedPauseOrDuplicateEvents()
        {
            var run = controller.StartLine(Line("[event=first][pause=0.7]Done[event=second]"));
            Assert.That(events, Is.EqualTo(new[] { "first" }));
            yield return Resize(310, 100);
            yield return Resize(410, 100);
            yield return Until(() => !View.IsTyping, "pause and typing");
            Assert.That(events, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(text.text, Is.EqualTo("Done"));
            controller.Submit();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [UnityTest]
        public IEnumerator InFlightResizePreservesPrintedPrefixAndRichText()
        {
            var run = controller.StartLine(Line("[event=once][format=b][speed=1]Alphabet[/speed][/format] tail"));
            yield return Until(() => text.text.Contains("A"), "first glyph");
            yield return Resize(280, 90);
            Assert.That(View.IsTyping, Is.True);
            Assert.That(text.text, Does.Contain("<b>A"));
            controller.Submit();
            Assert.That(text.text, Does.Contain("Alphabet").And.Contain("tail"));
            Assert.That(events, Is.EqualTo(new[] { "once" }));
            controller.Submit();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [UnityTest]
        public IEnumerator CompletedPageDoesNotAdvanceOrReplayCommandsOnResize()
        {
            var run = controller.StartLine(Line("Read[event=one][page]Next[event=two]"));
            controller.Submit();
            yield return Resize(240, 80);
            yield return Resize(540, 140);
            Assert.That(text.text, Is.EqualTo("Read"));
            Assert.That(events, Is.EqualTo(new[] { "one" }));
            Assert.That(View.IsTyping || run.IsCompleted, Is.False);
            controller.Submit();
            controller.Submit();
            Assert.That(text.text, Is.EqualTo("Next"));
            Assert.That(events, Is.EqualTo(new[] { "one", "two" }));
        }

        [UnityTest]
        public IEnumerator NarrowingARevealedPageKeepsEveryWordWithoutReplayingEvents()
        {
            yield return Resize(700, 180);
            var words = Enumerable.Range(0, 18).Select(i => $"word{i:D2}").ToArray();
            var run = controller.StartLine(Line("[event=show]" + string.Join(" ", words) +
                "[event=shown][page]End[event=close]"));
            controller.Submit();
            Assert.That(events, Is.EqualTo(new[] { "show", "shown" }));
            yield return Resize(220, 75);
            var seen = new List<string>();
            int fragments = 0;
            while (!View.IsTyping && !run.IsCompleted && fragments < 24)
            {
                Assert.That(View.CanFitText(text.text), Is.True);
                seen.AddRange(text.text.Split(' ', System.StringSplitOptions.RemoveEmptyEntries));
                controller.Submit();
                if (++fragments == 1) yield return Resize(410, 110);
            }
            Assert.That(fragments, Is.GreaterThan(1));
            Assert.That(seen, Is.EqualTo(words));
            Assert.That(View.IsTyping, Is.True);
            controller.Submit();
            controller.Submit();
            Assert.That(events, Is.EqualTo(new[] { "show", "shown", "close" }));
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [UnityTest]
        public IEnumerator WideningRestoresSoftWrapSeparatorsAndRetainsHardBreaks()
        {
            yield return Resize(165, 44);
            var run = controller.StartLine(Line("A[wait] Longword[event=join] Moretext\nLast[page]End"));
            controller.Submit();
            Assert.That(View.IsWaiting, Is.True);
            yield return Resize(670, 160);
            controller.Submit();
            if (View.IsTyping) controller.Submit();
            Assert.That(text.text, Is.EqualTo("A Longword Moretext\nLast"));
            Assert.That(events, Is.EqualTo(new[] { "join" }));
            controller.Submit();
            controller.Submit();
            Assert.That(text.text, Is.EqualTo("End"));
            controller.Submit();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [Test]
        public void LineWaitAndPagesKeepTheSamePendingResultUntilLastSubmit()
        {
            IDialogueSystem api = controller;
            var run = api.StartLine(Line("A[wait]B[page]C"));
            Assert.That(run.Result, Is.Null);
            Assert.That(run.keepWaiting, Is.True);
            api.Submit();
            Assert.That(View.IsWaiting, Is.True);
            api.Submit();
            api.Submit();
            Assert.That(text.text, Is.EqualTo("AB"));
            api.Submit();
            api.Submit();
            Assert.That(text.text, Is.EqualTo("C"));
            Assert.That(run.IsCompleted, Is.False);
            api.Submit();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
            Assert.That(run.keepWaiting, Is.False);
            run.Cancel();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [Test]
        public void SequenceCompletesOnlyAfterLastLine()
        {
            var run = controller.StartDialogue(new Dialogue {
                lines = new[] { Line("One", "system"), Line("Two", "system") }
            });
            controller.Submit();
            Assert.That(text.text, Is.EqualTo("Two"));
            Assert.That(run.Result, Is.Null);
            controller.Submit();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [Test]
        public void ReplacedSequenceCannotCancelNextLine()
        {
            var old = controller.StartDialogue(new Dialogue { lines = new[] { Line("First"), Line("Last") } });
            var current = controller.StartLine(Line("New", "system"));
            Assert.That(old.Result, Is.EqualTo(DialogueResult.Replaced));
            old.Cancel();
            Assert.That(current.Result, Is.Null);
            Assert.That(Visible, Is.True);
            current.Cancel();
            current.Cancel();
            Assert.That(current.Result, Is.EqualTo(DialogueResult.Cancelled));
            Assert.That(Visible, Is.False);
            Assert.That(old.Result, Is.EqualTo(DialogueResult.Replaced));
        }

        [Test]
        public void ExplicitCloseDuringWaitIsCancellation()
        {
            var first = controller.StartLine(Line("A[wait]B"));
            controller.Submit();
            controller.Cancel();
            Assert.That(first.Result, Is.EqualTo(DialogueResult.Cancelled));
            var second = controller.StartLine(Line("Second"));
            controller.EndDialogue();
            Assert.That(second.Result, Is.EqualTo(DialogueResult.Cancelled));
        }

        [Test]
        public void DisposalInterruptsAndCannotBeReused()
        {
            var run = controller.StartLine(Line("Pending"));
            controller.Dispose();
            controller.Dispose();
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Interrupted));
            Assert.That(Visible, Is.False);
            Assert.Throws<System.ObjectDisposedException>(() => controller.StartLine(Line("Again")));
        }

        [Test]
        public void EmptySequenceCompletesWithoutLeavingThePreviousRunPending()
        {
            var old = controller.StartLine(Line("One"));
            var empty = controller.StartDialogue(new Dialogue { lines = new DialogueLine[0] });
            Assert.That(old.Result, Is.EqualTo(DialogueResult.Replaced));
            Assert.That(empty.Result, Is.EqualTo(DialogueResult.Completed));
            Assert.That(Visible, Is.False);
        }

        [UnityTest]
        public IEnumerator DisablingViewInterruptsAndReenableAllowsFreshPlayback()
        {
            var old = controller.StartLine(Line("Old"));
            View.enabled = false;
            Assert.That(old.Result, Is.EqualTo(DialogueResult.Interrupted));
            var current = controller.StartLine(Line("New", "system"));
            Assert.That(current.Result, Is.Null);
            controller.Submit();
            controller.Next();
            View.enabled = true;
            yield return Until(() => View.IsBootstrapped, "re-enabled view");
            Assert.That(Root.Q<Label>("dialogue-text").text, Is.EqualTo("New"));
            old.Cancel();
            controller.Submit();
            Assert.That(current.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [UnityTest]
        public IEnumerator DestroyViewInterruptsWithoutControllerDisposal()
        {
            var run = controller.StartLine(Line("Active"));
            Object.Destroy(Host);
            yield return null;
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Interrupted));
        }

        [UnityTest]
        public IEnumerator YieldResumesExactlyOnceAfterSubmit()
        {
            var run = controller.StartLine(Line("Ready", "system"));
            int resumes = 0;
            IEnumerator Wait()
            {
                yield return run;
                resumes++;
            }
            View.StartCoroutine(Wait());
            yield return null;
            Assert.That(resumes, Is.Zero);
            controller.Submit();
            yield return Until(() => resumes > 0, "coroutine completion");
            run.Cancel();
            yield return null;
            Assert.That(resumes, Is.EqualTo(1));
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [Test]
        public void CancelFromTextEventStopsSkipBeforeLaterEvents()
        {
            var run = controller.StartLine(Line("A[event=stop]B[event=stale]"));
            void Stop(string id) => run.Cancel();
            View.TextEventTriggered += Stop;
            try { controller.Submit(); }
            finally { View.TextEventTriggered -= Stop; }
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Cancelled));
            Assert.That(events, Is.EqualTo(new[] { "stop" }));
            Assert.That(Visible, Is.False);
        }

        [UnityTest]
        public IEnumerator ImmediateEventCanReplaceRunningLineWithoutOverwritingNewCoroutine()
        {
            DialogueHandle replacement = null;
            void Replace(string id) => replacement = controller.StartLine(Line("Fresh"));
            View.TextEventTriggered += Replace;
            DialogueHandle old;
            try { old = controller.StartLine(Line("[event=replace]Old[event=stale]")); }
            finally { View.TextEventTriggered -= Replace; }
            Assert.That(old.Result, Is.EqualTo(DialogueResult.Replaced));
            yield return Until(() => !View.IsTyping, "replacement typing");
            Assert.That(text.text, Is.EqualTo("Fresh"));
            Assert.That(events, Is.EqualTo(new[] { "replace" }));
            controller.Submit();
            Assert.That(replacement.Result, Is.EqualTo(DialogueResult.Completed));
        }

        [UnityTest]
        public IEnumerator PanelLossInterruptsPendingWait()
        {
            var run = controller.StartLine(Line("One[wait]Two"));
            controller.Submit();
            Panel.enabled = false;
            yield return Until(() => run.IsCompleted, "disabled panel");
            Assert.That(run.Result, Is.EqualTo(DialogueResult.Interrupted));
        }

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
