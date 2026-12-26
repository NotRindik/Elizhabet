using Systems;
using TMPro;
using UnityEngine;

public class ManaFurnaceView : MonoBehaviour
{
    public TextMeshProUGUI rateText;
    public TextMeshProUGUI timeText;

    private float _lastRate = -1f;
    private int _lastSeconds = -1;

    private void Update()
    {
        var player = ContextManager.Instance.player;
        if (player == null)
            return;

        var furnace = player.GetControllerComponent<ManaFurnaceComponent>();
        var system = player.GetControllerSystem<ManaFurnaceSystem>();
        if (furnace == null || system == null)
            return;

        if (furnace.ManaPerSecond != _lastRate)
        {
            _lastRate = furnace.ManaPerSecond;
            rateText.text = $"+{_lastRate:0.#}/с";
        }

        var longest = 0f;
        foreach (var stack in furnace.burning.Raw)
            longest = Mathf.Max(longest, system.RemainingSeconds(stack));

        var seconds = Mathf.CeilToInt(longest);
        if (seconds == _lastSeconds)
            return;

        _lastSeconds = seconds;
        timeText.text = seconds > 0 ? $"{seconds / 60}:{seconds % 60:00}" : string.Empty;
    }
}
