namespace DialogueSystem
{
    public interface IDialogueSystem
    {
        DialogueHandle StartLine(DialogueLine line);
        DialogueHandle StartDialogue(Dialogue dialogue);
        void Submit();
        void Cancel();
        void EndDialogue();
    }
}
