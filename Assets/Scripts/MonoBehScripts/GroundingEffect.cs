using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;
using UnityEngine.Tilemaps;

public class GroundingEffect : MonoBehaviour
{
    public ParticleSystem groundedParticle;
    private AbstractEntity entity;
    public EventSound audioEvent;

    private GroundingComponent groundingComponent;
    private TileDetectionComponent tdc;
    private Rigidbody2D rb;
    
    public AudioManagerWrapper audioWrapper;

    public bool isCrash;

    [Header("Surface chunks")]
    [Min(1)] public int chunkPixels = 3;
    [Min(1)] public int chunkCount = 6;
    [Range(0.05f, 1f)] public float topBand = 0.3f;
    public bool pixelSize = true;
    [Min(1)] public int minSizePixels = 2;

    private readonly Dictionary<Sprite, Sprite[]> _chunks = new();
    private Sprite _currentSource;

    private float lastVelocityY;
    private float minCrashVelocity = -0.6f;
    private float minVelocityY;

    public void Start()
    {
        entity = gameObject.GetComponent<AbstractEntity>();
        groundingComponent = entity.GetControllerComponent<GroundingComponent>();
        tdc = entity.GetControllerComponent<TileDetectionComponent>();
        groundingComponent.OnGround += OnGround;
        groundingComponent.OnUnGround += () => isCrash = false ;
        if (!audioWrapper) audioWrapper = GetComponent<AudioManagerWrapper>();
        rb = entity.GetControllerComponent<ControllersBaseFields>().rb;
        isCrash = true;
    }

    private void FixedUpdate()
    {
        if (!groundingComponent.IsReallyGrounded)
        {
            float vy = rb.linearVelocityY;

            if (vy < minVelocityY)
                minVelocityY = vy;
        }
    }

    private void OnGround()
    {
        if (isCrash || minVelocityY > minCrashVelocity)
        {
            minVelocityY = 0;
            return;
        }

        var surface = SurfaceSprite();
        if (surface && groundedParticle)
            ApplySurface(surface);

        if (groundedParticle)
        {
            groundedParticle.Emit(30);

            if (audioEvent)
            {
                audioWrapper.PlaySoundEvent(audioEvent);
            }
        }

        minVelocityY = 0;
        isCrash = true;
    }

    private Sprite SurfaceSprite()
    {
        int[] order = { 1, 0, 2 };
        foreach (int i in order)
        {
            if (!groundingComponent.rayHasHit[i])
                continue;
            var hit = groundingComponent.rayBest[i];
            if (!hit.collider)
                continue;

            var tilemap = hit.collider.GetComponentInParent<Tilemap>();
            if (tilemap)
            {
                var cell = tilemap.WorldToCell(hit.point + Vector2.down * 0.01f);
                var sprite = tilemap.GetSprite(cell);
                if (sprite)
                    return sprite;
                if (tdc != null && tdc.CurrTile && tdc.currTileData.sprite)
                    return tdc.currTileData.sprite;
                continue;
            }

            var renderer = hit.collider.GetComponent<SpriteRenderer>();
            if (!renderer)
                renderer = hit.collider.GetComponentInParent<SpriteRenderer>();
            if (!renderer)
                renderer = hit.collider.GetComponentInChildren<SpriteRenderer>();
            if (renderer && renderer.sprite)
                return renderer.sprite;
        }
        return null;
    }

    private void ApplySurface(Sprite source)
    {
        if (source == _currentSource)
            return;
        _currentSource = source;

        var chunks = Chunks(source);
        var sheet = groundedParticle.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Sprites;
        while (sheet.spriteCount > 0)
            sheet.RemoveSprite(0);
        foreach (var chunk in chunks)
            sheet.AddSprite(chunk);
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        sheet.startFrame = 0f;
        sheet.cycleCount = 1;

        if (pixelSize)
        {
            var main = groundedParticle.main;
            float ppu = source.pixelsPerUnit;
            main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Min(minSizePixels, chunkPixels) / ppu, chunkPixels / ppu);
        }
    }

    private Sprite[] Chunks(Sprite source)
    {
        if (_chunks.TryGetValue(source, out var cached))
            return cached;
        if (_chunks.Count > 32)
            ClearChunks();

        Rect rect;
        try { rect = source.textureRect; }
        catch { rect = source.rect; }

        int size = Mathf.Max(1, Mathf.Min(chunkPixels, (int)rect.width, (int)rect.height));
        float bandHeight = Mathf.Max(size, rect.height * topBand);
        var result = new Sprite[chunkCount];
        var random = new System.Random(source.GetInstanceID());
        for (int i = 0; i < chunkCount; i++)
        {
            float x = rect.x + (float)random.NextDouble() * Mathf.Max(0f, rect.width - size);
            float y = rect.yMax - size - (float)random.NextDouble() * Mathf.Max(0f, bandHeight - size);
            var r = new Rect(Mathf.Floor(x), Mathf.Floor(y), size, size);
            result[i] = Sprite.Create(source.texture, r, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            result[i].name = source.name + "_chunk" + i;
        }
        _chunks[source] = result;
        return result;
    }

    private void ClearChunks()
    {
        foreach (var list in _chunks.Values)
            foreach (var s in list)
                if (s)
                    Destroy(s);
        _chunks.Clear();
        _currentSource = null;
    }

    public void OnDestroy()
    {
        ClearChunks();
        if(groundingComponent != null)
            groundingComponent.OnGround -= OnGround;
    }
}
