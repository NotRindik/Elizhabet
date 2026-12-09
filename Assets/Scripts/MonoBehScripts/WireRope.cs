using System.Collections.Generic;
using UnityEngine;

public class WireRope : MonoBehaviour
{
    [Header("Anchors")]
    public Transform start;
    public Transform end;
    [Min(1f)] public float slack = 1.08f;

    [Header("Sprites")]
    public Sprite mount;
    public Sprite bareWires;
    [Min(0)] public int bareCount = 1;
    public Sprite sleeve;
    public Sprite body;
    public Sprite endMount;
    public Sprite tornWires;

    [Header("Render")]
    public Material material;
    public string sortingLayer = "Default";
    public int sortingOrder;
    public float overlap = 0.02f;

    [Header("Simulation")]
    public float gravity = 9f;
    [Range(0f, 1f)] public float damping = 0.02f;
    [Min(1)] public int iterations = 16;
    public float wind = 0.15f;
    public float windSpeed = 0.7f;

    [Header("Break")]
    [Range(0f, 1f)] public float defaultBreak = 0.6f;

    private readonly List<Vector2> _pos = new();
    private readonly List<Vector2> _prev = new();
    private readonly List<SpriteRenderer> _links = new();
    private float _segment;
    private int _broken = -1;
    private Transform _root;

    public bool IsBroken => _broken >= 0;

    private float SegmentLength
    {
        get
        {
            var s = body ? body : mount;
            return s ? s.rect.height / s.pixelsPerUnit : 0.25f;
        }
    }

    private void Start()
    {
        Build();
    }

    private void OnEnable()
    {
        if (_root) _root.gameObject.SetActive(true);
    }

    private void OnDisable()
    {
        if (_root) _root.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_root) Destroy(_root.gameObject);
        _root = null;
        _links.Clear();
    }

    private int InitPoints()
    {
        _segment = SegmentLength;
        Vector2 a = start.position;
        Vector2 b = end ? (Vector2)end.position : a + Vector2.down * _segment * 8f;
        int count = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a, b) * slack / _segment));

        _pos.Clear();
        _prev.Clear();
        for (int i = 0; i <= count; i++)
        {
            var p = Vector2.Lerp(a, b, i / (float)count);
            _pos.Add(p);
            _prev.Add(p);
        }
        return count;
    }

    public void Build()
    {
        if (!start || !Application.isPlaying) return;
        int count = InitPoints();

        if (_root) Destroy(_root.gameObject);
        _links.Clear();
        var go = new GameObject(name + "_Links");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        _root = go.transform;
        for (int i = 0; i < count; i++)
        {
            var link = new GameObject("Link");
            link.transform.SetParent(_root, false);
            var sr = link.AddComponent<SpriteRenderer>();
            if (material) sr.sharedMaterial = material;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            _links.Add(sr);
        }

        if (_broken >= count - 1) _broken = -1;
        for (int i = 0; i < iterations * 4; i++) Step(1f / 60f, 0f);
        AssignSprites();
        Render();
    }

    private void Update()
    {
        if (!_root || _pos.Count == 0) return;
        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
        Step(dt, Time.time);
        Render();
    }

    private void Step(float dt, float time)
    {
        int last = _pos.Count - 1;
        var g = new Vector2(Mathf.Sin(time * windSpeed) * wind, -gravity) * (dt * dt);
        for (int i = 0; i <= last; i++)
        {
            var p = _pos[i];
            var v = (p - _prev[i]) * (1f - damping);
            _prev[i] = p;
            _pos[i] = p + v + g;
        }

        for (int k = 0; k < iterations; k++)
        {
            _pos[0] = start.position;
            if (end) _pos[last] = end.position;
            for (int i = 0; i < last; i++)
            {
                if (i == _broken) continue;
                var d = _pos[i + 1] - _pos[i];
                float len = d.magnitude;
                if (len < 1e-5f) continue;
                var fix = d * ((len - _segment) / len * 0.5f);
                bool pinA = i == 0;
                bool pinB = i + 1 == last && end;
                if (pinA && pinB) continue;
                if (pinA) _pos[i + 1] -= fix * 2f;
                else if (pinB) _pos[i] += fix * 2f;
                else
                {
                    _pos[i] += fix;
                    _pos[i + 1] -= fix;
                }
            }
        }

        _pos[0] = start.position;
        if (end) _pos[last] = end.position;
    }

    private void Render()
    {
        if (!_root) return;
        for (int i = 0; i < _links.Count; i++)
        {
            var sr = _links[i];
            if (!sr.enabled) continue;
            var a = _pos[i];
            var b = _pos[i + 1];
            var up = a - b;
            float len = up.magnitude;
            if (len < 1e-5f) up = Vector2.up;
            var t = sr.transform;
            t.position = new Vector3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, transform.position.z);
            t.rotation = Quaternion.FromToRotation(Vector3.up, up);
            float h = sr.sprite ? sr.sprite.rect.height / sr.sprite.pixelsPerUnit : _segment;
            t.localScale = new Vector3(1f, (len + overlap) / h, 1f);
        }
    }

    private void AssignSprites()
    {
        int n = _links.Count;
        for (int i = 0; i < n; i++)
        {
            var sr = _links[i];
            sr.enabled = true;
            sr.flipY = false;
            sr.sprite = SpriteFor(i, n);
        }

        if (!IsBroken) return;
        _links[_broken].enabled = false;
        SetTorn(_broken - 1, _broken - 2, true);
        SetTorn(_broken + 1, _broken + 2, false);
    }

    private void SetTorn(int tip, int next, bool hangsDown)
    {
        if (tip >= 0 && tip < _links.Count && tornWires)
        {
            _links[tip].sprite = tornWires;
            _links[tip].flipY = hangsDown;
        }
        if (next >= 0 && next < _links.Count && sleeve && _links[next].sprite == body)
        {
            _links[next].sprite = sleeve;
            _links[next].flipY = hangsDown;
        }
    }

    private Sprite SpriteFor(int i, int n)
    {
        if (i == 0 && mount) return mount;
        if (i == n - 1 && end && endMount) return endMount;
        int offset = mount ? 1 : 0;
        if (i - offset < bareCount && bareWires) return bareWires;
        if (i - offset == bareCount && sleeve) return sleeve;
        return body;
    }

    public void Break() => BreakLink(Mathf.Clamp(Mathf.RoundToInt(defaultBreak * (_links.Count - 1)), 1, _links.Count - 2));

    public void BreakAt(Vector2 worldPoint)
    {
        int best = 1;
        float bestD = float.MaxValue;
        for (int i = 1; i < _links.Count - 1; i++)
        {
            float d = ((_pos[i] + _pos[i + 1]) * 0.5f - worldPoint).sqrMagnitude;
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }
        BreakLink(best);
    }

    public void BreakLink(int index)
    {
        if (IsBroken || index < 1 || index >= _links.Count - 1) return;
        _broken = index;
        AssignSprites();
        Kick(_pos[index], Vector2.down * 2f, 1f);
    }

    public void Kick(Vector2 worldPoint, Vector2 velocity, float radius)
    {
        float dt = 1f / 60f;
        for (int i = 1; i < _pos.Count; i++)
        {
            float d = Vector2.Distance(_pos[i], worldPoint);
            if (d > radius) continue;
            _prev[i] -= velocity * (dt * (1f - d / radius));
        }
    }

    private void OnDrawGizmos()
    {
        if (!start || Application.isPlaying) return;
        InitPoints();
        for (int i = 0; i < iterations * 4; i++) Step(1f / 60f, 0f);
        Gizmos.color = new Color(0.9f, 0.6f, 0.2f);
        for (int i = 0; i < _pos.Count - 1; i++) Gizmos.DrawLine(_pos[i], _pos[i + 1]);
    }

    private void OnDrawGizmosSelected()
    {
        if (!start) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(start.position, 0.08f);
        if (end) Gizmos.DrawWireSphere(end.position, 0.08f);
    }
}
