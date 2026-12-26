using UnityEngine;

[RequireComponent(typeof(Carryable), typeof(Rigidbody2D))]
public class Knockable : MonoBehaviour
{
    [Tooltip("Кто может уронить, проходя мимо")]
    public LayerMask knockers;
    [Tooltip("Медленнее этой скорости предмет не падает: можно пройти осторожно")]
    public float minSpeed = 1.5f;
    [Tooltip("Какая часть скорости прохожего передаётся предмету")]
    [Range(0f, 1f)] public float push = 0.2f;
    public float maxPush = 2f;
    [Tooltip("Скорость вращения при падении, градусов в секунду")]
    public float spin = 420f;
    public float cooldown = 0.5f;

    private Rigidbody2D _body;
    private Carryable _carryable;
    private float _nextKnock;

    private void Reset()
    {
        knockers = LayerMask.GetMask("Player", "Enemy");
    }

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
        _carryable = GetComponent<Carryable>();
        if (knockers.value == 0) knockers = LayerMask.GetMask("Player", "Enemy");
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_carryable.IsHeld || Time.time < _nextKnock || other.isTrigger) return;
        if ((knockers.value & (1 << other.gameObject.layer)) == 0) return;
        var walker = other.attachedRigidbody;
        if (!walker || Mathf.Abs(walker.linearVelocity.x) < minSpeed) return;

        _nextKnock = Time.time + cooldown;
        float direction = Mathf.Sign(walker.linearVelocity.x);
        float speed = Mathf.Min(Mathf.Abs(walker.linearVelocity.x) * push, maxPush);
        _body.linearVelocity += new Vector2(direction * speed, 0f);
        _body.angularVelocity = -direction * spin;
    }
}
