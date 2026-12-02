using DIALOGUE;
using UnityEngine;

[System.Serializable]
public class StartDialogue : Interaction
{
    public TextAsset dialogue;
    public DialogueSpeaker speaker;

    public override void Interact(AbstractEntity interactor)
    {
        var system = DialogueSystem.instance;
        if (!system || !dialogue || system.isRunningConversation)
            return;

        var service = system.GetComponent<DialogueService>();
        if (service && service.View != null)
            service.View.Focus = speaker;

        system.Say(dialogue);
    }
}
