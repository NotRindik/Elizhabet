using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SessionLog : MonoBehaviour
{
    [SerializeField] private bool writeInEditor;
    [SerializeField] private bool includeWarnings;
    [SerializeField] private int keepFiles = 30;

    private readonly object _lock = new();
    private StreamWriter _writer;
    private string _lastMessage;
    private int _repeats;

    public string FilePath { get; private set; }

    private void Awake()
    {
        if (Application.isEditor && !writeInEditor)
            return;

        try
        {
            var dir = Path.Combine(Application.persistentDataPath, "logs");
            Directory.CreateDirectory(dir);
            Cleanup(dir);
            FilePath = Path.Combine(dir, $"session_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.txt");
            _writer = new StreamWriter(FilePath, false) { AutoFlush = true };
        }
        catch (Exception e)
        {
            Debug.LogWarning($"SessionLog: {e.Message}");
            _writer = null;
            return;
        }

        WriteHeader();
        Application.logMessageReceivedThreaded += OnLog;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private void OnDestroy()
    {
        if (_writer == null)
            return;

        Application.logMessageReceivedThreaded -= OnLog;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;

        lock (_lock)
        {
            FlushRepeats();
            _writer.WriteLine($"[{Time.realtimeSinceStartup:0.0}s] session end");
            _writer.Dispose();
            _writer = null;
        }
    }

    private void WriteHeader()
    {
        lock (_lock)
        {
            _writer.WriteLine($"{Application.productName} {Application.version}");
            _writer.WriteLine($"Started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            _writer.WriteLine($"Unity: {Application.unityVersion}");
            _writer.WriteLine($"OS: {SystemInfo.operatingSystem}");
            _writer.WriteLine($"CPU: {SystemInfo.processorType}, RAM {SystemInfo.systemMemorySize} MB");
            _writer.WriteLine($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), VRAM {SystemInfo.graphicsMemorySize} MB");
            _writer.WriteLine($"Screen: {Screen.width}x{Screen.height} @ {Screen.currentResolution.refreshRateRatio.value:0}Hz, fullscreen {Screen.fullScreenMode}");
            _writer.WriteLine(new string('-', 60));
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => WriteLine($"scene loaded: {scene.name} ({mode})");

    private void OnSceneUnloaded(Scene scene) => WriteLine($"scene unloaded: {scene.name}");

    private void OnLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Log)
            return;
        if (type == LogType.Warning && !includeWarnings)
            return;

        lock (_lock)
        {
            if (_writer == null)
                return;

            var key = message + stackTrace;
            if (key == _lastMessage)
            {
                _repeats++;
                return;
            }

            FlushRepeats();
            _lastMessage = key;
            _writer.WriteLine($"[{DateTime.Now:HH:mm:ss}] {type}: {message}");
            if (!string.IsNullOrEmpty(stackTrace))
                _writer.WriteLine(stackTrace.TrimEnd());
        }
    }

    private void WriteLine(string text)
    {
        lock (_lock)
        {
            if (_writer == null)
                return;
            FlushRepeats();
            _lastMessage = null;
            _writer.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
        }
    }

    private void FlushRepeats()
    {
        if (_repeats > 0)
            _writer.WriteLine($"    (repeated {_repeats} more times)");
        _repeats = 0;
    }

    private void Cleanup(string dir)
    {
        var old = new DirectoryInfo(dir).GetFiles("session_*.txt")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Skip(Mathf.Max(0, keepFiles - 1));
        foreach (var file in old)
        {
            try { file.Delete(); }
            catch (IOException) { }
        }
    }
}
