using DIALOGUE;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(1000)]
public class DialogueService : MonoBehaviour, IGameService
{
    [SerializeField] private DialogueSystem dialogueSystem;

    [Header("Bubbles")]
    [SerializeField] private float bubbleGap = 8f;
    [SerializeField] private float stackSmoothTime = 0.08f;
    [SerializeField] private float fadeIn = 0.2f;
    [SerializeField] private float fadeOut = 0.15f;

    private bool _inited;
    private int _conversationStartFrame = -1;

    public DialogueSystem Dialogue => dialogueSystem;
    public WorldDialogueView View { get; private set; }
    public DialogueBubbleStack BubbleStack { get; private set; }

    private void Awake() => Init();

    public void Init()
    {
        if (_inited) return;
        _inited = true;

        if (!dialogueSystem)
            dialogueSystem = GetComponent<DialogueSystem>();

        BubbleStack = new DialogueBubbleStack(bubbleGap, stackSmoothTime);
        View = new WorldDialogueView(BubbleStack, fadeIn, fadeOut);
        dialogueSystem.SetDialogueView(View);

        dialogueSystem.onConversationStarted += OnConversationStarted;
        dialogueSystem.onConversationEnded += OnConversationEnded;

        if (InputManager.inputActions != null)
            InputManager.inputActions.Dialogue.Next.performed += OnNext;
    }

    private void OnDestroy()
    {
        if (dialogueSystem)
        {
            dialogueSystem.onConversationStarted -= OnConversationStarted;
            dialogueSystem.onConversationEnded -= OnConversationEnded;
        }

        if (InputManager.inputActions != null)
            InputManager.inputActions.Dialogue.Next.performed -= OnNext;
    }

    private void OnConversationStarted()
    {
        _conversationStartFrame = Time.frameCount;
        SetGameplayInput(false);
    }

    private void OnConversationEnded()
    {
        SetGameplayInput(true);
    }

    private void OnNext(InputAction.CallbackContext ctx)
    {
        if (!dialogueSystem.isRunningConversation) return;
        if (Time.frameCount <= _conversationStartFrame) return;

        dialogueSystem.OnUserPrompt_Next();
    }

    private static void SetGameplayInput(bool enabled)
    {
        var input = InputManager.inputActions;
        if (input == null) return;

        if (enabled)
        {
            input.Player.Enable();
            input.UI.BookOpen.Enable();
            input.UI.QuickInventory.Enable();
            input.Dialogue.Disable();
        }
        else
        {
            input.Player.Disable();
            input.UI.BookOpen.Disable();
            input.UI.QuickInventory.Disable();
            input.Dialogue.Enable();
        }
    }

    private void LateUpdate()
    {
        BubbleStack?.Update(Time.deltaTime);
    }
}
