using Controllers;
using UnityEngine;
using UnityEngine.InputSystem;

public class DevNoclip : MonoBehaviour
{
    private const float Speed = 14f;
    private const float FastSpeed = 45f;

    private Rigidbody2D _body;

    private void OnEnable()
    {
        _body = GetComponent<PlayerController>().baseFields.rb;
        _body.linearVelocity = Vector2.zero;
        _body.simulated = false;
    }

    private void OnDisable()
    {
        if (!_body) return;
        _body.simulated = true;
        _body.linearVelocity = Vector2.zero;
    }

    private void LateUpdate()
    {
        bool fast = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
        Vector2 move = InputManager.inputActions.Player.Move.ReadValue<Vector2>();
        transform.position += (Vector3)(move * ((fast ? FastSpeed : Speed) * Time.unscaledDeltaTime));
    }
}
