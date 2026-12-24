using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LocationTitle : MonoBehaviour, IStoryModeService
{
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField, Min(0f)] private float delay = 0.4f;
    [SerializeField, Min(0.01f)] private float fade = 0.8f;
    [SerializeField, Min(0f)] private float hold = 2.5f;

    private LocationCatalog _catalog;
    private string _last;
    private Coroutine _routine;

    public MonoBehaviour Mono => this;

    public void Init()
    {
        _catalog = LocationCatalog.Load();
        group.alpha = 0f;
        SceneLoader.SceneFlow.Changed += OnSceneChanged;
        OnSceneChanged(SceneLoader.SceneFlow.CurrentScene);
    }

    public void Cleanup()
    {
        SceneLoader.SceneFlow.Changed -= OnSceneChanged;
    }

    private void OnDestroy()
    {
        Cleanup();
    }

    private void OnSceneChanged(Scene scene)
    {
        var handle = scene.IsValid() && _catalog != null ? _catalog.Find(scene.name) : null;
        if (handle == null || string.IsNullOrEmpty(handle.Title) || handle.Title == _last)
            return;
        _last = handle.Title;
        if (_routine != null)
            StopCoroutine(_routine);
        _routine = StartCoroutine(Show(handle.Title));
    }

    private IEnumerator Show(string title)
    {
        group.alpha = 0f;
        yield return new WaitWhile(() => TransitionEffect.Instance != null && TransitionEffect.Instance.IsCovered);
        yield return new WaitForSecondsRealtime(delay);
        label.text = title;
        yield return Fade(1f);
        yield return new WaitForSecondsRealtime(hold);
        yield return Fade(0f);
        _routine = null;
    }

    private IEnumerator Fade(float target)
    {
        while (!Mathf.Approximately(group.alpha, target))
        {
            group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / fade);
            yield return null;
        }
    }
}
