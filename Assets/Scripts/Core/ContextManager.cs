using System;
using System.Collections.Generic;
using Controllers;
using UnityEngine;
using UnityEngine.Rendering.Universal;

[DefaultExecutionOrder(-1000)]
public class ContextManager : MonoBehaviour
{
    public static ContextManager Instance;

    private PlayerController _player;
    
    public Light2D GlobalLight { get; private set; }

    public PlayerController player
    {
        get
        {
            return  _player;
        }
        set
        {
            _player = value;
            EventBus.OnPlayerChange?.Invoke(_player);
        }
    }

    public Dictionary<string, SaveCapsule> SaveCapsulesInLevel { get; private set; } = new Dictionary<string, SaveCapsule>();

    public string LevelName => gameObject.scene.name;

    public ExtraSpawnManager extraSpawnManager = new();

    public DialogueSpeakerRegistry dialogueSpeakers = new();

    public ImpactFrames impactFrames = new();

    public Action<Camera> OnCameraChange;

    public Camera temp;
    public Camera mainCamera { get 
        {
            if (temp == null)
            {
                temp = Camera.main;
                OnCameraChange?.Invoke(temp);
            }
            return temp;
        } }

    public void RegisterCapsule(SaveCapsule saveCapsule)
    {
        SaveCapsulesInLevel[saveCapsule.ID] = saveCapsule;
        SaveCapsulesInLevel.TryAdd(saveCapsule.LegacyID, saveCapsule);
    }
    public void RegisterGlobalLight(Light2D globalLight) => GlobalLight = globalLight;

    public FxForceManager FxForces { get; private set; }
    public void RegisterFxForces(FxForceManager forces) => FxForces = forces;

    public DustField DustField { get; private set; }
    public void RegisterDustField(DustField field) => DustField = field;

    private void Awake()
    {
        if(Instance == null) 
            Instance = this;
        else
        {
            Destroy(Instance);
            Instance = this;
        }
        impactFrames.Stop();
    }

    public void PlayImpactFrames(Vector2 worldPos) => impactFrames.Play(this, worldPos);

    private void OnDestroy()
    {
        impactFrames.Stop();
        extraSpawnManager.Dispose();
        dialogueSpeakers.Dispose();
    }
}
