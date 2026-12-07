using DIALOGUE;
using UnityEngine;

[System.Serializable]
public class StartDialogue : Interaction
{
    public TextAsset dialogue;
    public DialogueSpeaker speaker;
    public BetterEvent onCompleted = new BetterEvent();
    public BetterEvent onInterrupted = new BetterEvent();

    public override void Interact(AbstractEntity interactor)
    {
        var system = DialogueSystem.instance;
        if (!system) return;

        var service = system.GetComponent<DialogueService>();
        if (!service) return;

        service.Play(dialogue, speaker, OnEnd);
    }

    private void OnEnd(DialogueEndReason reason)
    {
        if (reason == DialogueEndReason.Interrupted) onInterrupted.Invoke();
        else onCompleted.Invoke();
    }
}
