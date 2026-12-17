namespace DialogueSystem.Text
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using UnityEngine;

    public sealed class TextTypewriter
    {
        private readonly MonoBehaviour coroutineOwner;
        private readonly TextRichRenderer renderer;
        private readonly TextTypewriterCadence cadence;

        private readonly float defaultCharactersPerSecond;

        private IReadOnlyList<TextTypewriterToken>
            tokens;

        private Coroutine coroutine;
        // A text event may synchronously cancel or replace the current playback.
        private int generation;

        private int currentTokenIndex;
        private int currentCharacterIndex;
        private int visibleCharacters;
        private float pauseUntil;
        internal int VisibleCharacters => visibleCharacters;
        internal float PauseUntil => pauseUntil;

        // Wait is consumed here too: the restored state itself holds that barrier.
        internal int ConsumedCommands
        {
            get
            {
                int count = IsWaiting && !restoredWait ? 1 : 0;
                for (int i = 0; i < currentTokenIndex; i++)
                    if (tokens[i] is PauseTextCommand or EventTextCommand or WaitTextCommand) count++;
                return count;
            }
        }

        private float currentSpeed;

        private readonly Stack<float>
            speedStack = new();

        private int instantDepth;


        public TextTypewriterState State
        {
            get;
            private set;
        } = TextTypewriterState.Idle;


        public bool IsTyping =>
            State == TextTypewriterState.Typing;

        public bool IsWaiting =>
            State == TextTypewriterState.Waiting;


        public event Action<string>
            EventTriggered;

        public event Action<TextTypewriterState>
            StateChanged;


        public TextTypewriter(
            MonoBehaviour coroutineOwner,
            TextRichRenderer renderer,
            float defaultCharactersPerSecond,
            TextTypewriterCadence cadence
        )
        {
            this.coroutineOwner =
                coroutineOwner;

            this.renderer =
                renderer;

            this.defaultCharactersPerSecond =
                defaultCharactersPerSecond;

            this.cadence =
                cadence;

            currentSpeed =
                defaultCharactersPerSecond;
        }


        private void SetState(
            TextTypewriterState state
        )
        {
            if (State == state)
                return;

            State =
                state;

            StateChanged?.Invoke(
                state
            );
        }


        public void Start(
            IReadOnlyList<TextTypewriterToken> newTokens
        )
        {
            Stop();

            tokens = newTokens;

            ResetRuntimeState();

            renderer.RenderVisible(0);

            SetState(
                TextTypewriterState.Typing
            );

            ResumeTyping();
        }


        // The paginator removed executed one-shot commands. Rebuild only formatting
        // state before the cursor, without running callbacks or typing old text.
        internal void Restore(IReadOnlyList<TextTypewriterToken> page, int revealed, bool waiting, float deadline)
        {
            Stop();
            tokens = page;
            while (revealed > 0 && currentTokenIndex < page.Count)
            {
                var token = page[currentTokenIndex];
                if (token is TextTypewriterTextToken text)
                {
                    int take = Mathf.Min(revealed, text.Text.Length);
                    visibleCharacters += take;
                    revealed -= take;
                    if (take < text.Text.Length)
                    {
                        currentCharacterIndex = take;
                        break;
                    }
                }
                else if (token is PushSpeedTextCommand or PopSpeedTextCommand or
                         PushInstantTextCommand or PopInstantTextCommand)
                    ApplyCommand(token);
                else break;
                currentTokenIndex++;
            }
            renderer.RenderVisible(visibleCharacters);
            if (waiting)
            {
                // Continue advances past the wait, which was removed from the page.
                restoredWait = true;
                SetState(TextTypewriterState.Waiting);
                return;
            }
            pauseUntil = deadline;
            SetState(TextTypewriterState.Typing);
            ResumeTyping();
        }

        private bool restoredWait;

        private void ResumeTyping()
        {
            int run = generation;
            var started = coroutineOwner.StartCoroutine(TypeFromCurrentPosition());
            // StartCoroutine executes through the first yield before returning.
            if (generation == run && IsTyping) coroutine = started;
        }

        public void Complete()
        {
            if (
                State !=
                TextTypewriterState.Typing
            )
            {
                return;
            }

            StopCoroutine();
            pauseUntil = 0;
            int run = generation;

            for (
                int i = currentTokenIndex;
                i < tokens.Count;
                i++
            )
            {
                TextTypewriterToken token =
                    tokens[i];

                if (token is WaitTextCommand)
                {
                    currentTokenIndex = i;
                    currentCharacterIndex = 0;

                    renderer.RenderVisible(
                        visibleCharacters
                    );

                    SetState(
                        TextTypewriterState.Waiting
                    );

                    return;
                }

                if (
                    token is TextTypewriterTextToken
                        textToken
                )
                {
                    if (i == currentTokenIndex)
                    {
                        visibleCharacters +=
                            textToken.Text.Length -
                            currentCharacterIndex;
                    }
                    else
                    {
                        visibleCharacters +=
                            textToken.Text.Length;
                    }

                    continue;
                }

                ApplyCommandWhileSkipping(token);
                if (generation != run) return;
            }

            currentTokenIndex =
                tokens.Count;

            currentCharacterIndex = 0;

            renderer.RenderVisible(
                visibleCharacters
            );

            SetState(
                TextTypewriterState.Completed
            );
        }


        public void Continue()
        {
            if (
                State !=
                TextTypewriterState.Waiting
            )
            {
                return;
            }

            if (!restoredWait)
            {
                currentTokenIndex++;
                currentCharacterIndex = 0;
            }
            restoredWait = false;

            SetState(
                TextTypewriterState.Typing
            );

            ResumeTyping();
        }


        public void Stop()
        {
            generation++;
            StopCoroutine();

            tokens = null;

            ResetRuntimeState();

            SetState(
                TextTypewriterState.Idle
            );
        }


        private IEnumerator TypeFromCurrentPosition()
        {
            int run = generation;
            if (pauseUntil > Time.unscaledTime)
                yield return new WaitForSecondsRealtime(pauseUntil - Time.unscaledTime);
            pauseUntil = 0;
            while (
                currentTokenIndex <
                tokens.Count
            )
            {
                TextTypewriterToken token =
                    tokens[currentTokenIndex];


                if (
                    token is TextTypewriterTextToken
                        textToken
                )
                {
                    yield return TypeTextToken(
                        textToken
                    );

                    currentTokenIndex++;
                    currentCharacterIndex = 0;

                    continue;
                }


                if (
                    token is PauseTextCommand pause
                )
                {
                    currentTokenIndex++;

                    if (pause.Duration > 0f)
                    {
                        pauseUntil = Time.unscaledTime + pause.Duration;
                        yield return new WaitForSecondsRealtime(pause.Duration);
                        pauseUntil = 0;
                    }

                    continue;
                }


                if (token is WaitTextCommand)
                {
                    SetState(
                        TextTypewriterState.Waiting
                    );

                    coroutine = null;

                    yield break;
                }


                ApplyCommand(token);
                if (generation != run) yield break;
                currentTokenIndex++;
            }


            coroutine = null;

            SetState(
                TextTypewriterState.Completed
            );
        }

        //private void ShowNextCharacter(
        //    TextTypewriterTextToken token
        //)
        //{
        //    if (
        //        currentCharacterIndex >=
        //        token.Text.Length
        //    )
        //    {
        //        return;
        //    }


        //    currentCharacterIndex++;
        //    visibleCharacters++;


        //    renderer.RenderVisible(
        //        visibleCharacters
        //    );
        //}
        private void ShowNextCharacter(
            TextTypewriterTextToken token
        )
        {
            currentCharacterIndex++;
            visibleCharacters++;


            renderer.RenderVisible(
                visibleCharacters
            );
        }

        private IEnumerator TypeTextToken(
            TextTypewriterTextToken token
        )
        {
            if (instantDepth > 0)
            {
                visibleCharacters +=
                    token.Text.Length -
                    currentCharacterIndex;

                currentCharacterIndex =
                    token.Text.Length;

                renderer.RenderVisible(
                    visibleCharacters
                );

                yield break;
            }


            while (
                currentCharacterIndex <
                token.Text.Length
            )
            {
                int characterIndex =
                    currentCharacterIndex;


                ShowNextCharacter(
                    token
                );


                if (currentSpeed <= 0f)
                {
                    yield return null;

                    continue;
                }


                float multiplier =
                    cadence.GetDelayMultiplier(
                        token.Text,
                        characterIndex
                    );


                float delay =
                    (1f / currentSpeed) *
                    multiplier;


                if (delay <= 0f)
                    continue;


                float elapsed =
                    0f;


                while (elapsed < delay)
                {
                    elapsed +=
                        Time.unscaledDeltaTime;

                    yield return null;
                }
            }
        }

        private void ApplyCommand(
            TextTypewriterToken token
        )
        {
            switch (token)
            {
                case EventTextCommand textEvent:
                    EventTriggered?.Invoke(
                        textEvent.EventId
                    );
                    break;


                case PushSpeedTextCommand pushSpeed:
                    speedStack.Push(
                        currentSpeed
                    );

                    currentSpeed =
                        pushSpeed.Speed;
                    break;


                case PopSpeedTextCommand:
                    currentSpeed =
                        speedStack.Count > 0
                            ? speedStack.Pop()
                            : defaultCharactersPerSecond;
                    break;


                case PushInstantTextCommand:
                    instantDepth++;
                    break;


                case PopInstantTextCommand:
                    if (instantDepth > 0)
                        instantDepth--;
                    break;
            }
        }


        private void ApplyCommandWhileSkipping(
            TextTypewriterToken token
        )
        {
            /*
             * Pause intentionally skipped
             * during Complete().
             */
            if (token is PauseTextCommand)
                return;

            ApplyCommand(
                token
            );
        }


        private void ResetRuntimeState()
        {
            currentTokenIndex = 0;
            currentCharacterIndex = 0;
            visibleCharacters = 0;
            restoredWait = false;
            pauseUntil = 0;

            currentSpeed =
                defaultCharactersPerSecond;

            speedStack.Clear();

            instantDepth = 0;
        }


        private void StopCoroutine()
        {
            if (coroutine == null)
                return;

            coroutineOwner.StopCoroutine(
                coroutine
            );

            coroutine = null;
        }
    }
}
