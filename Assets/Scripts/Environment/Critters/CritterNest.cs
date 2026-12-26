using System.Collections.Generic;
using UnityEngine;

public class CritterNest : MonoBehaviour
{
    [SerializeField] private Sprite[] walkFrames = { };
    [SerializeField] private Material material;
    [SerializeField] private int sortingOrder = 1;
    [SerializeField, Range(1, 12)] private int count = 4;
    [Tooltip("Половина ширины участка в юнитах. Пол под ним должен быть ровным, на краях жучки прячутся")]
    [SerializeField, Min(0.5f)] private float halfWidth = 2f;
    [SerializeField, Min(0f)] private float walkSpeed = 0.35f;
    [SerializeField, Min(0f)] private float fleeSpeed = 3.2f;
    [SerializeField, Min(0f)] private float fleeDistance = 1.8f;
    [Tooltip("Сколько секунд сидят в укрытии, от и до")]
    [SerializeField] private Vector2 hideTime = new(4f, 9f);
    [SerializeField, Min(1f)] private float stepsPerUnit = 10f;

    private const float PixelsPerUnit = 32f;

    private enum State
    {
        Idle,
        Walk,
        Flee,
        Hidden
    }

    private class Critter
    {
        public SpriteRenderer renderer;
        public State state;
        public float x;
        public int direction;
        public float speed;
        public float until;
        public float walked;
    }

    private readonly List<Critter> _critters = new();

    private void Start()
    {
        if (walkFrames.Length == 0)
        {
            enabled = false;
            return;
        }

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Critter") { layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            var body = go.AddComponent<SpriteRenderer>();
            body.sprite = walkFrames[0];
            body.sortingOrder = sortingOrder;
            if (material) body.sharedMaterial = material;
            var critter = new Critter
            {
                renderer = body,
                x = Random.Range(-halfWidth, halfWidth),
                speed = Random.Range(0.75f, 1.25f)
            };
            Rest(critter);
            _critters.Add(critter);
            Show(critter);
        }
    }

    private void Update()
    {
        bool hasPlayer = TryPlayer(out var player);
        foreach (var critter in _critters)
        {
            bool near = hasPlayer && Vector2.Distance(player, new Vector2(critter.x, 0f)) < fleeDistance;
            Tick(critter, near, player.x);
            Show(critter);
        }
    }

    private bool TryPlayer(out Vector2 local)
    {
        local = default;
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (!player) return false;
        local = transform.InverseTransformPoint(player.transform.position);
        return true;
    }

    private void Tick(Critter critter, bool near, float playerX)
    {
        if (critter.state == State.Hidden)
        {
            if (near) critter.until = Mathf.Max(critter.until, Time.time + hideTime.x);
            else if (Time.time >= critter.until) Walk(critter, -Side(critter.x));
            return;
        }

        if (near && critter.state != State.Flee)
        {
            critter.state = State.Flee;
            critter.direction = Side(critter.x - playerX);
        }

        if (critter.state == State.Idle)
        {
            if (Time.time >= critter.until) Walk(critter, Random.value < 0.5f ? -1 : 1);
            return;
        }

        float step = (critter.state == State.Flee ? fleeSpeed : walkSpeed) * critter.speed * Time.deltaTime;
        critter.x += critter.direction * step;
        critter.walked += step;

        if (Mathf.Abs(critter.x) >= halfWidth)
        {
            critter.x = Mathf.Clamp(critter.x, -halfWidth, halfWidth);
            if (critter.state == State.Flee) Hide(critter);
            else Walk(critter, -Side(critter.x));
            return;
        }

        if (critter.state == State.Walk && Time.time >= critter.until) Rest(critter);
    }

    private static int Side(float value) => value < 0f ? -1 : 1;

    private static void Rest(Critter critter)
    {
        critter.state = State.Idle;
        critter.until = Time.time + Random.Range(0.6f, 3.5f);
    }

    private static void Walk(Critter critter, int direction)
    {
        critter.state = State.Walk;
        critter.direction = direction;
        critter.until = Time.time + Random.Range(0.8f, 3f);
    }

    private void Hide(Critter critter)
    {
        critter.state = State.Hidden;
        critter.until = Time.time + Random.Range(hideTime.x, hideTime.y);
    }

    private void Show(Critter critter)
    {
        critter.renderer.enabled = critter.state != State.Hidden;
        critter.renderer.flipX = critter.direction < 0;
        int frame = critter.state == State.Idle ? 0 : (int)(critter.walked * stepsPerUnit) % walkFrames.Length;
        critter.renderer.sprite = walkFrames[frame];
        critter.renderer.transform.localPosition = new Vector3(Mathf.Round(critter.x * PixelsPerUnit) / PixelsPerUnit, 0f, 0f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(new Vector3(-halfWidth, 0f), new Vector3(halfWidth, 0f));
        Gizmos.DrawWireSphere(new Vector3(-halfWidth, 0f), 0.08f);
        Gizmos.DrawWireSphere(new Vector3(halfWidth, 0f), 0.08f);
    }
}
