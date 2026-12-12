using Cinemachine;
using System;
using System.Collections;
using Systems;
using UnityEngine;
using UnityEngine.InputSystem;

public class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }

    [SerializeField] private float fadeIn = 0.3f;
    [SerializeField] private float fadeOut = 0.3f;
    [SerializeField] private float lookDistance = 1500f;
    [SerializeField] private float lookMinTime = 2.5f;

    private Coroutine _currentRoutine;
    private string _currentTutorial;
    private Input InputAction;

    private WorldUIElement _tip;
    private Func<string> _tipText;

    public AbstractEntity attackObject, itemToPick;
    public GameObject Musorka;
    public ItemContainer container;

    public CinemachineVirtualCamera LustraCam;
    public Lever throwLever;

    public bool isLustraDeth;

    public void SetLustraState(bool isLustra)
    {
        isLustraDeth = isLustra;
    }

    private void Awake()
    {
        Instance = this;
    }

    public void Start()
    {
        InputAction = InputManager.inputActions;
    }

    private void OnEnable() => InputHints.OnChanged += RefreshTip;

    private void OnDisable() => InputHints.OnChanged -= RefreshTip;

    private void RefreshTip()
    {
        if (_tip && _tipText != null)
            _tip.SetText(_tipText());
    }

    public void StartTutor(string name)
    {
        Debug.Log(name + " was Started");
        if (_currentRoutine != null)
        {
            StopCoroutine(_currentRoutine);
            HideTip();
        }

        _currentTutorial = name;

        IEnumerator routine = name switch
        {
            "movement" => Tutorial_Movement(),
            "attack" => Tutorial_Attack(),
            "pickItem" => PickItmeTuttorial(),
            "throw" => ThrowTuttorial(),
            "lustra" => Lustra(),
            _ => null
        };

        if (routine == null)
        {
            Debug.LogWarning($"[TutorialManager] Нет туториала с именем: {name}");
            return;
        }

        _currentRoutine = StartCoroutine(routine);
    }

    public void StopCurrent()
    {
        if (_currentRoutine != null)
        {
            StopCoroutine(_currentRoutine);
            _currentRoutine = null;
        }
        HideTip();
        _currentTutorial = null;
    }

    private IEnumerator Lustra()
    {
        LustraCam.Priority = 20;

        yield return new WaitForSeconds(1);

        if (!isLustraDeth)
        {
            bool takes = false;
            void OnTake()
            {
                takes = true;
            }

            container.onTake += OnTake;
            yield return ShowStage(
                () => "В мусорке можно пополнить запас оружия",
                Musorka.transform,
                () =>
                {
                    if (takes)
                    {
                        container.onTake -= OnTake;
                    }
                    return takes;
                }
            );
        }
        _currentRoutine = null;
    }


    private void ShowTip(Func<string> text, Transform target,Vector2 offset = default)
    {
        if (_tip) _tip.Kill();
        _tipText = text;
        _tip = WorldUIManager.Instance
            .Spawn("dialogueAmbient", target, text())
            .FadeIn(fadeIn)
            .Delay(0.2f)
            .MoveUp(-40)
            .FromAbove(200)
            .Keep()
            .Play()
            .SetScale(1);
    }


    private void HideTip()
    {
        _tipText = null;
        if (_tip) _tip.Hide(fadeOut, onComplete: () => _tip = null);
    }

    private IEnumerator ShowStage(Func<string> text, Transform target, Func<bool> condition)
    {
        ShowTip(text, target);
        yield return new WaitUntil(condition);
        HideTip();
    }

    // ==== Тесты ====

    private IEnumerator PickItmeTuttorial()
    {
        yield return ShowStage(
            () => $"<color=yellow>{InputHints.Label("Player/Interact")}</color>",
            itemToPick.transform,
            () => itemToPick.GetControllerComponent<ItemComponent>()._currentOwner == ContextManager.Instance.player);

        _currentRoutine = null;
        StartTutor("attack");
    }

    private IEnumerator ThrowTuttorial()
    {
        Transform player = ContextManager.Instance.player.transform;
        if (!throwLever) Debug.LogWarning("[TutorialManager] throwLever не назначен, подсказка броска не уберётся сама");
        yield return ShowStage(
            () => InputDevices.UsingGamepad ? $"<color=yellow>{InputHints.PadButton("leftTrigger")} + {InputHints.PadButton("rightTrigger")} </color>для броска" : "<color=yellow>Q + ЛКМ </color>для броска",
            player,
            () => throwLever && throwLever.Used);

        _currentRoutine = null;
    }

    private IEnumerator Tutorial_Movement()
    {
        Transform player = ContextManager.Instance.player.transform;

        yield return ShowStage(
            () => InputDevices.UsingGamepad ? "<color=yellow>Левый стик</color> для движения" : "<color=yellow>'A' 'D' </color> для движения",
            player,
            () => InputAction.Player.Move.ReadValue<Vector2>() != Vector2.zero);

        float mouseMoved = 0f;
        float lookStart = Time.unscaledTime;

        yield return ShowStage(
            () => InputDevices.UsingGamepad ? "<color=yellow>Правый стик</color> для осмотра" : "Поворачивайте мышь для осмотра",
            player,
            () =>
            {
                mouseMoved += Mouse.current != null ? Mouse.current.delta.ReadValue().magnitude : 0f;
                mouseMoved += GamepadAim.RightStick.magnitude * 1500f * Time.unscaledDeltaTime;
                return mouseMoved >= lookDistance && Time.unscaledTime - lookStart >= lookMinTime;
            });

        _currentRoutine = null;

        StartTutor("pickItem");
    }

    private IEnumerator Tutorial_Attack()
    {
        yield return ShowStage(
            () => InputDevices.UsingGamepad ? $"<color=yellow>{InputHints.PadButton("buttonWest")}</color> — <color=red>Атака</color>" : "<color=yellow>ЛКМ</color> — <color=red>Атака</color>",
            attackObject.transform,
            () => attackObject.GetControllerComponent<HealthComponent>().currHealth <= 0);

        _currentRoutine = null;
    }
}