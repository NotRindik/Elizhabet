using System.Collections;
using DIALOGUE;
using UnityEngine;

[System.Serializable]
public class StartDialogue : Interaction
{
    public TextAsset dialogue;
    public DialogueSpeaker speaker;
    public InteractGlow glow;
    public float startDelay = 0.4f;
    public BetterEvent onCompleted = new BetterEvent();
    public BetterEvent onInterrupted = new BetterEvent();

    private bool _pending;

    public override void Interact(AbstractEntity interactor)
    {
        if (_pending) return;

        var system = DialogueSystem.instance;
        if (!system) return;

        var service = system.GetComponent<DialogueService>();
        if (!service) return;

        if (!glow)
        {
            service.Play(dialogue, speaker, OnEnd);
            return;
        }

        glow.GlowOn();
        if (startDelay <= 0f)
        {
            if (!service.Play(dialogue, speaker, OnEnd)) glow.GlowOff();
            return;
        }

        _pending = true;
        glow.StartCoroutine(PlayDelayed(service));
    }

    private IEnumerator PlayDelayed(DialogueService service)
    {
        yield return new WaitForSeconds(startDelay);
        _pending = false;
        if (!service || !service.Play(dialogue, speaker, OnEnd)) glow.GlowOff();
    }

    private void OnEnd(DialogueEndReason reason)
    {
        if (glow) glow.GlowOff();
        if (reason == DialogueEndReason.Interrupted) onInterrupted.Invoke();
        else onCompleted.Invoke();
    }
}
