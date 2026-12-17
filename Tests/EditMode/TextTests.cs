using System.Linq;
using DialogueSystem.Text;
using NUnit.Framework;
using UnityEditor;

namespace DialogueSystem.Tests
{
    public class TextTests
    {
        [TestCase(null, "")]
        [TestCase(" \t one   two\t ", "one two")]
        [TestCase("A \r\n  B\rC", "A\nB\nC")]
        [TestCase("A\n\nB", "A\n\nB")]
        [TestCase("a  [effect=wave  size=2]  b[/effect]", "a [effect=wave  size=2]b[/effect]")]
        public void NormalizePreservesParagraphsAndTagArguments(string input, string expected)
        {
            var normalized = TextWhitespaceNormalizer.Normalize(input);
            Assert.That(normalized, Is.EqualTo(expected));
            Assert.That(TextWhitespaceNormalizer.Normalize(normalized), Is.EqualTo(normalized));
        }

        [TestCase("a[unfinished")]
        [TestCase("x[]y")]
        [TestCase("a[ ]b")]
        public void LiteralBracketsSurviveParsing(string text)
        {
            var token = TextTokenParser.Parse(text).Single();
            Assert.That(token.Type, Is.EqualTo(TextTokenType.Text));
            Assert.That(token.Text, Is.EqualTo(text));
        }

        [Test]
        public void TagNamesIgnoreCaseButValuesKeepIt()
        {
            var tokens = TextTokenParser.Parse("[FORMAT=Color HEX=AbCd]Hi[/FoRmAt]");
            Assert.That(tokens.Count, Is.EqualTo(3));
            Assert.That(tokens[0].Name, Is.EqualTo("format"));
            Assert.That(tokens[0].Value, Is.EqualTo("Color"));
            Assert.That(tokens[0].Parameters["hex"], Is.EqualTo("AbCd"));
            Assert.That(tokens[1].Text, Is.EqualTo("Hi"));
            Assert.That(tokens[2].IsClosing, Is.True);
            Assert.That(tokens[2].Name, Is.EqualTo(tokens[0].Name));
        }

        [TestCase("[unknown]", "Unknown tag")]
        [TestCase("[effect=wave]a", "not closed")]
        [TestCase("[/instant]", "no matching")]
        [TestCase("[/wait]", "cannot be closed")]
        [TestCase("[format=b][style=x]a[/format]", "Invalid tag nesting")]
        [TestCase("[speed=0]a[/speed]", "greater than 0")]
        [TestCase("[speed=abc]a[/speed]", "Invalid speed")]
        [TestCase("[pause=-1]", "negative")]
        [TestCase("[pause=bad]", "Invalid pause")]
        [TestCase("[event]", "requires a value")]
        [TestCase("[wait=1]", "does not accept a value")]
        [TestCase("[page foo=1]", "additional parameters")]
        public void MalformedMarkupReportsOneSpecificProblem(string text, string reason)
        {
            var problems = TextMarkupValidator.Validate(TextTokenParser.Parse(text));
            Assert.That(problems, Has.Count.EqualTo(1));
            Assert.That(problems[0], Does.Contain(reason));
        }

        [Test]
        public void CommandsKeepOrderAndValuesWithoutFormattingTokens()
        {
            var source = TextTokenParser.Parse("[format=b][speed=12.5]A[/speed][/format][pause=0.25][wait][instant][event=DoorOpen][/instant]");
            Assert.That(TextMarkupValidator.Validate(source), Is.Empty);
            var commands = TextTypewriterTokenParser.Parse(source);
            Assert.That(commands.Select(c => c.GetType()), Is.EqualTo(new[] {
                typeof(PushSpeedTextCommand), typeof(TextTypewriterTextToken), typeof(PopSpeedTextCommand),
                typeof(PauseTextCommand), typeof(WaitTextCommand), typeof(PushInstantTextCommand),
                typeof(EventTextCommand), typeof(PopInstantTextCommand)
            }));
            Assert.That(((PushSpeedTextCommand)commands[0]).Speed, Is.EqualTo(12.5f));
            Assert.That(((TextTypewriterTextToken)commands[1]).Text, Is.EqualTo("A"));
            Assert.That(((PauseTextCommand)commands[3]).Duration, Is.EqualTo(.25f));
            Assert.That(((EventTextCommand)commands[6]).EventId, Is.EqualTo("DoorOpen"));
        }

        [TestCase("wave")]
        [TestCase("bounce")]
        [TestCase("rainbow")]
        [TestCase("shake")]
        public void RichTextScopesAreIndependentSnapshots(string effect)
        {
            var parser = new TextRichTokenParser(TextRichEffectRegistry.Default);
            var spans = parser.Parse(TextTokenParser.Parse(
                $"[style=warning][format=b][effect={effect}]A[/effect]B[/format]C[/style]D"));
            Assert.That(spans.Select(s => s.Text), Is.EqualTo(new[] {"A","B","C","D"}));
            Assert.That(spans.Select(s => s.Effects.Count), Is.EqualTo(new[] {1,0,0,0}));
            Assert.That(spans.Select(s => s.Formats.Count), Is.EqualTo(new[] {1,1,0,0}));
            Assert.That(spans.Select(s => s.Styles.Count), Is.EqualTo(new[] {1,1,1,0}));
            Assert.That(parser.Parse(TextTokenParser.Parse("E")).Single().HasEffects, Is.False);
        }

        [Test]
        public void CadenceDelaysOnlyTheLastPunctuationInACluster()
        {
            var settings = AssetDatabase.LoadAssetAtPath<TextTypewriterTimingSettings>(
                "Packages/com.ra1ngo.dialogue-system/Runtime/Text/Settings/DefaultTypewriterTiming.asset");
            var cadence = new TextTypewriterCadence(settings);
            Assert.That(cadence.GetDelayMultiplier("?!", 0), Is.EqualTo(1));
            Assert.That(cadence.GetDelayMultiplier("?!", 1), Is.EqualTo(settings.SentenceMultiplier));
            Assert.That(cadence.GetDelayMultiplier("\n", 0), Is.EqualTo(settings.LineBreakMultiplier));
            Assert.That(cadence.GetDelayMultiplier(" ", 0), Is.EqualTo(settings.WhitespaceMultiplier));
        }
    }
}
