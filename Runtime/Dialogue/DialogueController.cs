namespace DialogueSystem
{
    using DialogueSystem.Text;

    using System;
    using UnityEngine;

    public sealed class DialogueController :
        IDialogueSystem,
        IDisposable
    {
        private readonly DialogueView dialogueView;

        private DialogueLine[] lines;
        private int currentLineIndex;
        private DialogueHandle active;
        private bool disposed;

        private string[] currentPages;
        private int currentPageIndex;
        private DialoguePresentation currentPresentation;
        private readonly IDialogueLocalization localization;

        private readonly DialoguePresentationResolver presentationResolver;


        public DialogueController(
            DialogueView dialogueView,
            IDialogueLocalization localization,
            DialoguePresentationResolver presentationResolver
        )
        {
            this.dialogueView =
                dialogueView;

            this.localization =
                localization;

            this.presentationResolver =
                presentationResolver;


            dialogueView.PlaybackInterrupted += Interrupt;
            dialogueView.TextEventTriggered +=
                OnTextEventTriggered;
        }


        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            dialogueView.PlaybackInterrupted -= Interrupt;
            Finish(DialogueResult.Interrupted);
            dialogueView.TextEventTriggered -=
                OnTextEventTriggered;
        }


        private void OnTextEventTriggered(
            string eventId
        )
        {
            // Позже здесь будет нормальная обработка
            // text events.
            UnityEngine.Debug.Log(
                $"Text event: {eventId}"
            );
        }


        public void Submit()
        {
            if (active == null)
                return;

            if (dialogueView.IsWaiting)
            {
                dialogueView.ContinueText();
                return;
            }

            if (dialogueView.IsTyping)
            {
                dialogueView.CompleteText();
                return;
            }

            if (HasNextPage())
            {
                ShowNextPage();
                return;
            }

            Next();
        }

        private bool HasNextPage()
        {
            return
                currentPages != null &&
                currentPageIndex + 1 <
                    currentPages.Length;
        }

        private void ShowNextPage()
        {
            if (!HasNextPage())
                return;

            currentPageIndex++;

            ShowCurrentPage();
        }


        public void Cancel() => Finish(DialogueResult.Cancelled);

        public void EndDialogue() => Cancel();

        private void Interrupt() => Finish(DialogueResult.Interrupted, hide: false);

        private void Finish(DialogueResult result, bool hide = true)
        {
            if (active == null) return;
            active.Finish(result);
            active = null;
            lines = null;
            currentPages = null;
            if (hide && dialogueView && dialogueView.IsBootstrapped)
                dialogueView.Hide();
        }

        public DialogueHandle StartLine(DialogueLine line) =>
            Begin(line, null);

        public DialogueHandle StartDialogue(Dialogue newDialogue)
        {
            if (disposed) throw new ObjectDisposedException(nameof(DialogueController));
            if (newDialogue == null) return new DialogueHandle(DialogueResult.Interrupted);
            var sequence = newDialogue.lines;
            if (sequence == null || sequence.Length == 0)
            {
                Finish(DialogueResult.Replaced);
                return new DialogueHandle(DialogueResult.Completed);
            }
            return Begin(sequence[0], sequence);
        }

        private DialogueHandle Begin(DialogueLine first, DialogueLine[] sequence)
        {
            if (disposed) throw new ObjectDisposedException(nameof(DialogueController));
            if (first == null || !dialogueView || !dialogueView.IsBootstrapped)
                return new DialogueHandle(DialogueResult.Interrupted);

            Finish(DialogueResult.Replaced);
            var handle = new DialogueHandle(Cancel);
            active = handle;
            lines = sequence;
            currentLineIndex = 0;
            dialogueView.Show();
            ShowLine(first);
            return handle;
        }

        public void Next()
        {
            if (active == null) return;
            if (lines == null || ++currentLineIndex >= lines.Length)
            {
                Finish(DialogueResult.Completed);
                return;
            }
            ShowLine(lines[currentLineIndex]);
        }

        private void ShowLine(DialogueLine line)
        {
            if (line == null)
            {
                Finish(DialogueResult.Interrupted);
                return;
            }
            try { PresentLine(line); }
            catch
            {
                Finish(DialogueResult.Interrupted);
                throw;
            }
        }

        private void PresentLine(DialogueLine line)
        {
            currentPresentation =
                presentationResolver.Resolve(
                    line.presentation
                );

            dialogueView.ApplyPresentation(
                currentPresentation
            );



            string speaker =
                ResolveSpeaker(
                    line
                );

            dialogueView.SetSpeaker(
                speaker,
                currentPresentation.ShowSpeaker
            );

            string text =
                 ResolveText(
                     line
                 );


            TextMarkupDiagnostics.ValidateAndLog(
                text,
                $"Dialogue: {line.textKey}"
            );

            currentPages =
                DialoguePaginator.Paginate(
                    text,
                    dialogueView.CanFitText
                );

            currentPageIndex =
                0;

            ShowCurrentPage();
        }

        private void ShowCurrentPage()
        {
            if (
                currentPages == null ||
                currentPageIndex < 0 ||
                currentPageIndex >= currentPages.Length
            )
            {
                return;
            }

            string text =
                currentPages[
                    currentPageIndex
                ];

            switch (currentPresentation.Typing)
            {
                case DialogueTypingMode.Typewriter:

                    dialogueView.ShowText(
                        text
                    );

                    break;


                case DialogueTypingMode.Instant:

                    dialogueView.ShowTextInstant(
                        text
                    );

                    break;
            }
        }

        private string ResolveText(
            DialogueLine line
        )
        {
            return localization.Get(
                line.textKey
            );
        }


        private string ResolveSpeaker(
            DialogueLine line
        )
        {
            if (
                string.IsNullOrWhiteSpace(
                    line.speakerKey
                )
            )
            {
                return string.Empty;
            }

            return localization.Get(
                line.speakerKey
            );
        }
    }
}
