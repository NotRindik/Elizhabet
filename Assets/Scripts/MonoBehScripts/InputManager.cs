using System;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-1000)]
public class InputManager : MonoBehaviour, IGameService
{
    public static InputManager Instance { get; private set; }
    public static Input inputActions { get; private set; }
    private InputActionRebindingExtensions.RebindingOperation rebindingOperation;
    public static event Action OnRebindComplete;
    public static event Action<Vector2> OnMouseSensivityChange;

    public EscapeStack Escape { get; } = new();


    private void OnDisable()
    {
        Cleanup();
    }

    private void OnDestroy()
    {
        if (Instance == this && inputActions != null)
            inputActions.UI.Settings.performed -= OnEscape;
    }

    private void OnEscape(InputAction.CallbackContext ctx) => Escape.Handle();

    public static void RebindAction(string actionName, int bindingIndex)
    {
        if (Instance == null || inputActions == null)
        {
            Debug.LogError("InputManager: Instance or InputActions is null! Ensure InputManager is initialized before calling RebindAction.");
            return;
        }

        InputAction action = inputActions.FindAction(actionName);
        if (action == null)
        {
            Debug.LogWarning($"InputManager: Action '{actionName}' не найден!");
            return;
        }

        action.Disable();
        Debug.Log($"InputManager: Начинается ребайндинг для {actionName} (bindingIndex: {bindingIndex})");

        if (Instance.rebindingOperation != null)
        {
            Debug.LogWarning("InputManager: Previous rebinding operation is still active. Cancelling it.");
            Instance.rebindingOperation.Dispose();
            Instance.rebindingOperation = null;
        }

        Instance.rebindingOperation = action.PerformInteractiveRebinding(bindingIndex)
            .WithCancelingThrough("<Keyboard>/escape")
            .WithControlsHavingToMatchPath("<Keyboard>")
            .OnMatchWaitForAnother(0.1f)
            .OnComplete(operation =>
            {
                action.Enable();
                operation.Dispose();
                Instance.rebindingOperation = null;
                Debug.Log($"InputManager: Rebind завершён! Новое значение: {action.bindings[bindingIndex].effectivePath}");
                Instance.SaveRebinds();
                Debug.Log($"InputManager: Rebind завершён! Вызов OnRebindComplete события");
                OnRebindComplete?.Invoke();
            })
            .OnCancel(operation =>
            {
                action.Enable();
                operation.Dispose();
                Instance.rebindingOperation = null;
                Debug.Log("InputManager: Rebinding cancelled");
            })
            .Start();
    }

    public static bool IsRebinding => Instance != null && Instance.rebindingOperation != null;

    public static void Rebind(InputAction action, int bindingIndex, bool gamepad, Action<bool> onDone)
    {
        if (Instance == null || action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
        {
            onDone?.Invoke(false);
            return;
        }

        Cleanup();
        bool wasEnabled = action.enabled;
        action.Disable();

        var op = action.PerformInteractiveRebinding(bindingIndex)
            .WithCancelingThrough(gamepad ? "<Gamepad>/start" : "<Keyboard>/escape")
            .WithControlsExcluding("<Mouse>/position")
            .WithControlsExcluding("<Mouse>/delta")
            .WithControlsExcluding("<Pointer>/position")
            .WithControlsExcluding("<Pointer>/delta")
            .OnMatchWaitForAnother(0.1f);

        if (gamepad)
            op.WithControlsHavingToMatchPath("<Gamepad>");
        else
        {
            op.WithControlsHavingToMatchPath("<Keyboard>");
            op.WithControlsHavingToMatchPath("<Mouse>");
        }

        Instance.rebindingOperation = op
            .OnComplete(o => Finish(o, true))
            .OnCancel(o => Finish(o, false))
            .Start();

        void Finish(InputActionRebindingExtensions.RebindingOperation o, bool ok)
        {
            if (wasEnabled)
                action.Enable();
            o.Dispose();
            if (Instance.rebindingOperation == o)
                Instance.rebindingOperation = null;
            if (ok)
            {
                Instance.SaveRebinds();
                OnRebindComplete?.Invoke();
            }
            onDone?.Invoke(ok);
        }
    }

    public static void ResetRebinds()
    {
        if (Instance == null || inputActions == null)
            return;
        Cleanup();
        inputActions.RemoveAllBindingOverrides();
        PlayerPrefs.DeleteKey("rebinds");
        PlayerPrefs.Save();
        OnRebindComplete?.Invoke();
    }

    private void SaveRebinds()
    {
        string rebinds = inputActions.SaveBindingOverridesAsJson();
        PlayerPrefs.SetString("rebinds", rebinds);
        PlayerPrefs.Save();
        Debug.Log("InputManager: Rebindings saved to PlayerPrefs");
    }

    private void LoadRebinds()
    {
        string savedRebinds = PlayerPrefs.GetString("rebinds", "");
        if (!string.IsNullOrEmpty(savedRebinds))
        {
            inputActions.LoadBindingOverridesFromJson(savedRebinds);
            Debug.Log("InputManager: Rebindings loaded from PlayerPrefs");
        }
    }

    public static void Cleanup()
    {
        if (Instance != null && Instance.rebindingOperation != null)
        {
            Instance.rebindingOperation.Dispose();
            Instance.rebindingOperation = null;
            Debug.Log("InputManager: Rebinding operation disposed");
        }
    }

    public static void TriggerMouseSensitivityChange(Vector2 newSensitivity)
    {
        OnMouseSensivityChange?.Invoke(newSensitivity);
    }

    public void Init()
    {
        if (Instance == null)
        {
            Instance = this;
            inputActions = new Input();
            inputActions.Player.Enable();
            inputActions.UI.Settings.performed += OnEscape;
            LoadRebinds();
            Debug.Log("InputManager: Initialized with MainController instance");
        }
        else
        {
            Destroy(gameObject);
        }
    }
}