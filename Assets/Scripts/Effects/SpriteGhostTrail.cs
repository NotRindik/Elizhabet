using System;
using System.Collections;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

public unsafe class SpriteGhostTrail : MonoBehaviour
{
    public SpriteRenderer[] spriteRenderers;
    public float ghostLifetime = 0.3f;
    public float spawnInterval = 0.01f;
    public bool useUnscaledTime;

    private bool isActive = false;
    private int capacity = 24;
    private Coroutine trailHandler;

    private WaitForSeconds spawnIntervalTimer;
    private WaitForEndOfFrame _endOfFrame = new WaitForEndOfFrame();

    private FullObjectParts* pool;
    private GameObject SpriteGhostRoot;
    private void Start()
    {
        SpriteGhostRoot = new GameObject("SpriteGhostRoot");
        pool = (FullObjectParts*)UnsafeUtility.Malloc(
            sizeof(FullObjectParts) * capacity,
            8,
            Unity.Collections.Allocator.Persistent
        );

        spawnIntervalTimer = new WaitForSeconds(spawnInterval);

        for (int i = 0; i < capacity; i++)
        {
            pool[i] = new FullObjectParts(spriteRenderers.Length);
            pool[i].GetParentObj().transform.SetParent(SpriteGhostRoot.transform);
        }
        DontDestroyOnLoad(SpriteGhostRoot);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        isActive = false;
        trailHandler = null;

        if (!SpriteGhostRoot)
            return;

        for (int i = 0; i < capacity; i++)
            pool[i].SetActive(false);
    }

    public void StartTrail()
    {
        if (trailHandler == null && SpriteGhostRoot && isActiveAndEnabled)
            trailHandler = StartCoroutine(SpawnTrail());
    }

    IEnumerator SpawnTrail()
    {
        isActive = true;

        while (isActive)
        {
            yield return _endOfFrame;
            CreateGhost();
            yield return useUnscaledTime ? new WaitForSecondsRealtime(spawnInterval) : (object)spawnIntervalTimer;
        }

        trailHandler = null;
    }

    public void StopTrail()
    {
        isActive = false;
    }

    void CreateGhost()
    {
        for (int i = 0; i < capacity; i++)
        {
            if (pool[i].isActive)
                continue;

            pool[i].SetActive(true);

            for (int j = 0; j < spriteRenderers.Length; j++)
            {
                var objectSpritePair = pool[i].pool[j];
                var sr = spriteRenderers[j];
                var poolSr = objectSpritePair.GetSpriteRenderer();
                var pooledObject = objectSpritePair.GetObj();

                pooledObject.SetActive(true);

                poolSr.sprite = sr.sprite;
                poolSr.material = sr.sharedMaterial;
                poolSr.color = new Color(sr.color.r, sr.color.g, sr.color.b, 0.5f);

                poolSr.flipX = sr.flipX;
                poolSr.transform.position = sr.transform.position;
                poolSr.transform.rotation = sr.transform.rotation;
                poolSr.transform.localScale = sr.transform.lossyScale;
                poolSr.sortingLayerID = sr.sortingLayerID;
                poolSr.sortingOrder = sr.sortingOrder - 10;
            }

            StartCoroutine(TimeToDeactive(pool[i]));
            break;
        }
    }

    private void OnDestroy()
    {
        if (SpriteGhostRoot)
            Destroy(SpriteGhostRoot);

        if (pool != null)
        {
            for (int i = 0; i < capacity; i++)
            {
                UnsafeUtility.Free(pool[i].pool, Unity.Collections.Allocator.Persistent);
            }

            UnsafeUtility.Free(pool, Unity.Collections.Allocator.Persistent);
        }
    }

    public IEnumerator TimeToDeactive(FullObjectParts @object)
    {
        float elapsed = 0f;
        while (elapsed < ghostLifetime)
        {
            @object.SetAlpha(spriteRenderers.Length, 0.5f * (1f - elapsed / ghostLifetime));
            yield return null;
            elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        }
        @object.SetActive(false);
    }

    public struct FullObjectParts
    {
        public ObjectPoolData* pool;
        public IntPtr parentObj;

        public bool isActive => GetParentObj().activeSelf;

        public FullObjectParts(int capacity)
        {
            pool = (ObjectPoolData*)UnsafeUtility.Malloc(
                sizeof(ObjectPoolData) * capacity,
                8,
                Unity.Collections.Allocator.Persistent
            );

            parentObj = (IntPtr)new GameObject("GhostSpriteCollection").GetInternalPointer();

            for (int i = 0; i < capacity; i++)
            {
                pool[i] = new ObjectPoolData("Ghost Sprite");
                pool[i].GetObj().transform.SetParent(GetParentObj().transform);
            }

            SetActive(false);
        }

        public void SetActive(bool isActive)
        {
            GetParentObj().SetActive(isActive);
        }

        public void SetAlpha(int length, float alpha)
        {
            for (int i = 0; i < length; i++)
            {
                var sr = pool[i].GetSpriteRenderer();
                sr.color = new Color(sr.color.r, sr.color.g, sr.color.b, alpha);
            }
        }

        public GameObject GetParentObj()
        {
            return Unsafe.As<GameObject>(parentObj);
        }
    }

    public struct ObjectPoolData
    {
        public IntPtr objects;
        public IntPtr renderers;

        public ObjectPoolData(string name)
        {
            objects = (IntPtr)new GameObject("GhostSprite").GetInternalPointer();

            renderers = (IntPtr)Unsafe.As<GameObject>(objects).AddComponent<SpriteRenderer>().GetInternalPointer();
        }

        public GameObject GetObj()
        {
            return Unsafe.As<GameObject>(objects);
        }

        public SpriteRenderer GetSpriteRenderer()
        {
            return Unsafe.As<SpriteRenderer>(renderers);
        }
    }
}
