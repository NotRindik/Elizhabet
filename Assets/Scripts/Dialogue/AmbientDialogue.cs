using DIALOGUE;
using UnityEngine;

public class AmbientDialogue : MonoBehaviour
{
    [SerializeField] private DialogueSpeaker source;
    [SerializeField] private TextAsset[] dialogues = { };
    [SerializeField] private float radius = 6f;
    [SerializeField] private Vector2 cooldown = new(8f, 15f);
    [SerializeField] private bool once;

    private float _nextTime;
    private bool _playing;
    private bool _done;
    private DialogueService _service;

    private void Awake()
    {
        if (!source) source = GetComponent<DialogueSpeaker>();
    }

    private void OnDisable()
    {
        if (_playing && _service) _service.StopAmbient(source);
        _playing = false;
    }

    private void Update()
    {
        if (_playing || _done || Time.time < _nextTime || dialogues.Length == 0) return;
        if (!PlayerInRange()) return;

        if (!_service)
        {
            var system = DialogueSystem.instance;
            if (system) _service = system.GetComponent<DialogueService>();
            if (!_service) return;
        }

        var dialogue = dialogues[Random.Range(0, dialogues.Length)];
        _playing = true;
        if (_service.PlayAmbient(dialogue, source, OnEnd)) return;

        _playing = false;
        _nextTime = Time.time + 1f;
    }

    private void OnEnd()
    {
        _playing = false;
        _done = once;
        _nextTime = Time.time + Random.Range(cooldown.x, cooldown.y);
    }

    private bool PlayerInRange()
    {
        var context = ContextManager.Instance;
        if (context == null || context.player == null) return false;
        return (context.player.transform.position - transform.position).sqrMagnitude <= radius * radius;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
