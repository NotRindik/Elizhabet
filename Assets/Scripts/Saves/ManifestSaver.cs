using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ManifestSaver : MonoBehaviour, IGameService
{
    public static ManifestSaver Instance;

    public float playtime;  

    public GameModeManager gameModeManager => GameModeManager.Instance;

    public Coroutine saveProcess;

    private Coroutine _screenshotProcess;

    public void Init()
    {
        if (Instance == null)
            Instance = this;
        RestorePlaytime();

        GameModeManager.Instance.OnGameModeChange += OnGameModeChange;
        SaveService.Instance.BeforeSave += RefreshData;
    }

    public void RestorePlaytime() => playtime = SaveManager.Instance.GetModule<SaveManifest>().Data.currPlaySec;

    public void OnGameModeChange(IGameMode mode)
    {
        if(mode is not StoryMode)
        {
            return;
        }

        SaveFirstTimeOnStart();
    }
    public void SaveFirstTimeOnStart()
    {
        if (saveProcess != null)
            StopCoroutine(saveProcess);

        saveProcess = StartCoroutine(SaveProcess());
    }

    public IEnumerator SaveProcess()
    {
        yield return new WaitUntil(() => GameModeManager.Instance.CurrMode is StoryMode);
        yield return new WaitUntil(() => !TransitionEffect.Instance.IsBlending);
        yield return new WaitForSeconds(1);

        var global = SaveManager.Instance.GetModule<GlobalSaves>();
        if (!global.Exist("FirstTime"))
        {
            Debug.Log("Save ManifestFirstTime");
            Save();
            global.SetData("FirstTime", "1");
            SaveManager.Instance.SaveModule<GlobalSaves>();
        }
        saveProcess = null;
    }

    public void Update()
    {
        if (gameModeManager.CurrMode is StoryMode)
        {
            playtime += Time.unscaledDeltaTime;
        }
    }
    private void TakeScreenshot()
    {
        if (_screenshotProcess != null)
            StopCoroutine(_screenshotProcess);
        _screenshotProcess = StartCoroutine(CaptureScreenshot($"{SaveManager.Instance.SlotRoot}Screen.jpg"));
    }

    IEnumerator CaptureScreenshot(string path)
    {
        yield return new WaitWhile(() => Time.timeScale <= 0f || TransitionEffect.Instance.IsBlending || TransitionEffect.Instance.IsCovered);
        yield return new WaitForEndOfFrame();
        _screenshotProcess = null;

        if (gameModeManager.CurrMode is not StoryMode)
            yield break;

        if (!Camera.main || !Camera.main.TryGetComponent(out PixelPerfectRenderer pixelRenderer))
            yield break;

        Texture2D tex = pixelRenderer.CaptureWorld();
        if (tex == null)
            yield break;

        byte[] jpg = tex.EncodeToJPG(95);
        Destroy(tex);

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, jpg);
    }
    private void OnDestroy()
    {
        if(GameModeManager.Instance)
            GameModeManager.Instance.OnGameModeChange -= OnGameModeChange;
        SaveService.Instance.BeforeSave -= RefreshData;
        Instance = null;
    }

    public void PrepareData() => PrepareData(ContextManager.Instance ? ContextManager.Instance.LevelName : SceneLoader.SceneFlow.CurrentScene.name);

    private void RefreshData()
    {
        PrepareData();
        TakeScreenshot();
    }

    public void PrepareData(string sceneName)
    {
        var data = new SaveManifestData()
        {
            saveFormatVersion = 1,
            gameVersion = Application.version,
            dateTime = DateTime.UtcNow,
            currPlaySec = playtime,
            sceneName = sceneName,
            saveName = DateTime.UtcNow.ToString("f"),
            screenshotName = "Screen.jpg"
        };

        SaveManager.Instance.GetModule<SaveManifest>().SetData(data);
    }
    public void Save()
    {
        TakeScreenshot();
        PrepareData();
        SaveManager.Instance.SaveModule<SaveManifest>();
    }
}