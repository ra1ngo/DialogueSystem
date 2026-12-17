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
        private DialogueLine pending;
        private readonly System.Collections.Generic.Dictionary<int, string> boundaries = new();
        private bool disposed;

        private string[] currentPages;
        private int currentPageIndex;
        private int revealedPages;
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


            dialogueView.Ready += StartPending;
            dialogueView.ViewportResized += Reflow;
            dialogueView.PlaybackInterrupted += Interrupt;
            dialogueView.TextEventTriggered +=
                OnTextEventTriggered;
        }


        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            dialogueView.Ready -= StartPending;
            dialogueView.ViewportResized -= Reflow;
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
            if (active == null || pending != null)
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
            pending = null;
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
            if (first == null || !dialogueView)
                return new DialogueHandle(DialogueResult.Interrupted);

            Finish(DialogueResult.Replaced);
            var handle = new DialogueHandle(Cancel);
            active = handle;
            lines = sequence;
            currentLineIndex = 0;
            pending = first;
            if (dialogueView.IsBootstrapped) StartPending();
            return handle;
        }

        private void StartPending()
        {
            if (pending == null) return;
            var first = pending;
            pending = null;
            dialogueView.Show();
            ShowLine(first);
        }

        public void Next()
        {
            if (active == null || pending != null) return;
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
                    dialogueView.CanFitText, boundaries
                );

            revealedPages = 0;
            currentPageIndex = 0;

            ShowCurrentPage();
        }

        private void Reflow()
        {
            if (active == null || pending != null || currentPages == null) return;

            var page = currentPages[currentPageIndex];
            if (!dialogueView.IsTyping && !dialogueView.IsWaiting)
            {
                // Split the fully displayed page without replaying its commands.
                // Already acknowledged pages are never reintroduced.
                currentPages = DialogueReflow.Revealed(currentPages, currentPageIndex,
                    Math.Max(currentPageIndex + 1, revealedPages), boundaries,
                    dialogueView.CanFitText, out revealedPages);
                currentPageIndex = 0;
                ShowCurrentPage();
                return;
            }

            revealedPages = 0;
            int cursor = DialogueReflow.CountRevealed(page, dialogueView.Revealed);
            currentPages = DialogueReflow.Remaining(currentPages, currentPageIndex,
                boundaries, dialogueView.CanFitText, dialogueView.ConsumedCommands);
            currentPageIndex = 0;
            while (HasNextPage() && DialogueReflow.CanMerge(boundaries, currentPageIndex))
            {
                int count = DialogueReflow.CountRevealed(currentPages[currentPageIndex], int.MaxValue);
                if (cursor <= count) break;
                cursor -= count;
                currentPageIndex++;
            }
            var resized = currentPages[currentPageIndex];
            dialogueView.RestorePage(resized, DialogueReflow.CharacterOffset(resized, cursor));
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

            if (currentPageIndex < revealedPages)
            {
                dialogueView.ShowTextInstant(text);
                return;
            }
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
