using CHARACTERS;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DialogueSpeaker : MonoBehaviour
{
    [SerializeField] private CharacterSO character;
    [SerializeField] private Transform headAnchor;
    [SerializeField] private Vector3 anchorOffset = new(0f, 1.5f, 0f);
    [SerializeField] private bool isPlayer;
    [SerializeField] private string nameConcept;

    private bool _registered;
    private bool _isEcho;

    public CharacterSO Character => character;
    public string CharacterName => character ? character.CharacterName : null;
    public Transform HeadAnchor => headAnchor ? headAnchor : transform;
    public Vector3 AnchorOffset => headAnchor ? Vector3.zero : anchorOffset;
    public Vector3 AnchorPosition => HeadAnchor.position + AnchorOffset;
    public bool IsPlayer => isPlayer;
    public string NameConcept => nameConcept;

    public DialogueSpeaker CreateEcho()
    {
        var echoObject = new GameObject($"{name} Echo");
        SceneManager.MoveGameObjectToScene(echoObject, gameObject.scene);
        echoObject.transform.position = AnchorPosition;

        var echo = echoObject.AddComponent<DialogueSpeaker>();
        echo._isEcho = true;
        echo.character = character;
        echo.nameConcept = nameConcept;
        echo.anchorOffset = Vector3.zero;
        return echo;
    }

    private void Start()
    {
        if (!character || _isEcho) return;
        ContextManager.Instance.dialogueSpeakers.Register(this);
        _registered = true;
    }

    private void OnDestroy()
    {
        if (_registered && ContextManager.Instance)
            ContextManager.Instance.dialogueSpeakers.Unregister(this);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(AnchorPosition, 0.1f);
    }
}
