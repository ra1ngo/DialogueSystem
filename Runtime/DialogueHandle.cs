using System;
using UnityEngine;

namespace DialogueSystem
{
    public enum DialogueResult
    {
        Completed,
        Cancelled,
        Replaced,
        Interrupted
    }

    /// <summary>One run on the Unity main thread. Yielding waits for any terminal result.</summary>
    public sealed class DialogueHandle : CustomYieldInstruction
    {
        private Action cancel;

        internal DialogueHandle(Action cancel) => this.cancel = cancel;
        internal DialogueHandle(DialogueResult result) => Result = result;

        public DialogueResult? Result { get; private set; }
        public bool IsCompleted => Result.HasValue;
        public override bool keepWaiting => !IsCompleted;

        public void Cancel() => cancel?.Invoke();

        internal void Finish(DialogueResult result)
        {
            if (IsCompleted) return;
            Result = result;
            // Completed handles must not retain the controller or cancel its next run.
            cancel = null;
        }
    }
}
