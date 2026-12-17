using System.Linq;
using DialogueSystem.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DialogueSystem.Tests
{
    public class DialogueTests
    {
        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void EmptyInputStillProducesOnePage(string text)
        {
            Assert.That(DialoguePaginator.Paginate(text, _ => true), Is.EqualTo(new[] { "" }));
        }

        [Test]
        public void PageBreakReopensNestedScopesInOrder()
        {
            var pages = DialoguePaginator.Paginate(
                "[format=b][effect=wave]A[PAGE]B[/effect][/format]", _ => true);
            Assert.That(pages, Is.EqualTo(new[] {
                "[format=b][effect=wave]A[/effect][/format]",
                "[format=b][effect=wave]B[/effect][/format]"
            }));
        }

        [Test]
        public void WaitBeforePageDoesNotRequireAnotherSubmit()
        {
            var pages = DialoguePaginator.Paginate("A[event=hit][wait][page]B[event=end]", _ => true);
            Assert.That(pages, Is.EqualTo(new[] { "A[event=hit]", "B[event=end]" }));
        }

        private static string Visible(string text) => string.Concat(TextTokenParser.Parse(text)
            .Where(t => t.Type == TextTokenType.Text).Select(t => t.Text));

        [TestCase("effect=wave", "effect")]
        [TestCase("format=i", "format")]
        [TestCase("speed=20", "speed")]
        [TestCase("style=warning", "style")]
        [TestCase("instant", "instant")]
        public void AutomaticBreaksKeepEachWordOnceInsideItsScope(string open, string close)
        {
            var pages = DialoguePaginator.Paginate($"[{open}]one two six[/{close}]", s => Visible(s).Trim().Length <= 3);
            Assert.That(pages.Select(p => Visible(p).Trim()), Is.EqualTo(new[] { "one", "two", "six" }));
            foreach (var page in pages)
            {
                Assert.That(page, Does.StartWith($"[{open}]").And.EndWith($"[/{close}]"));
                Assert.That(TextMarkupValidator.Validate(TextTokenParser.Parse(page)), Is.Empty);
            }
        }

        [Test]
        public void AutomaticWrapMovesOneShotCommandsExactlyOnceAndDropsRedundantWait()
        {
            var pages = DialoguePaginator.Paginate("one[event=door][wait][pause=1] two",
                s => Visible(s).Trim().Length <= 3);
            Assert.That(pages, Is.EqualTo(new[] { "one", "[event=door][pause=1]two" }));
        }

        [Test]
        public void OversizedWordMakesProgressWithoutTruncation()
        {
            var pages = DialoguePaginator.Paginate("oversized ok", s => s.Length <= 3);
            Assert.That(pages.Select(p => p.Trim()), Is.EqualTo(new[] { "oversized", "ok" }));
        }

        [Test]
        public void ConfiguredPresentationsResolveTrimmedIdsAndFallbackToStandard()
        {
            var settings = AssetDatabase.LoadAssetAtPath<DialoguePresentationSettings>(
                "Packages/com.ra1ngo.dialogue-system/Runtime/Dialogue/Settings/DialoguePresentations.asset");
            var resolver = new DialoguePresentationResolver(settings);
            var standard = resolver.Resolve("standard");
            Assert.That(standard.StyleClass, Is.EqualTo("dialogue-standard"));
            Assert.That(resolver.Resolve("unknown"), Is.SameAs(standard));
            Assert.That(resolver.Resolve(null), Is.SameAs(standard));
            var system = resolver.Resolve(" system ");
            Assert.That(system.Typing, Is.EqualTo(DialogueTypingMode.Instant));
            Assert.That(system.ShowSpeaker, Is.False);
        }

        [Test]
        public void EmptySettingsProvideBuiltInTypewriter()
        {
            var settings = ScriptableObject.CreateInstance<DialoguePresentationSettings>();
            try
            {
                var standard = new DialoguePresentationResolver(settings).Resolve("");
                Assert.That(standard.Typing, Is.EqualTo(DialogueTypingMode.Typewriter));
                Assert.That(standard.ShowSpeaker, Is.True);
            }
            finally { Object.DestroyImmediate(settings); }
        }
    }
}
