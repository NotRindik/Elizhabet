using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public class RoomCard : VisualElement
{
    private const string NoiseShader = "Eliza/FX Noise";

    private List<GameObject> _units = new();

    public RoomCard()
    {
        AddToClassList("rp-card");
        Rebuild();
    }

    public void Rebuild()
    {
        Clear();
        style.display = DisplayStyle.Flex;
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            if (RoomPaintTool.HasDecal) BuildDecal();
            else style.display = DisplayStyle.None;
            return;
        }
        bool cables = RoomPaint.Tab == RoomTab.Cables;
        _units = RoomPaint.IsObjects || cables ? RoomEdit.Selected() : new List<GameObject>();
        if (_units.Count == 0)
        {
            style.display = DisplayStyle.None;
            return;
        }

        Title(_units.Count == 1 ? _units[0].name : "Выбрано: " + _units.Count);
        var bar = PixelUI.Row(
            PixelUI.IconButton("mirror_x", "Отразить (X)", () => Each(RoomEdit.Flip)),
            PixelUI.IconButton("duplicate", "Копия рядом (Ctrl+D)", () => RoomEdit.Duplicate(_units)),
            PixelUI.IconButton("target", "Взять в кисть (I)", () =>
            {
                if (_units[0].TryGetComponent<WireRope>(out var cable)) RoomEdit.PickUp(cable);
                else RoomEdit.PickUp(_units[0]);
            }),
            Danger(PixelUI.IconButton("trash", "Удалить (Delete)", () => RoomEdit.Delete(_units))),
            PixelUI.Separator(),
            PixelUI.TextButton("Ближе", "Выше остальных предметов", () => Each(unit => RoomEdit.Order(unit, 1))),
            PixelUI.TextButton("Дальше", "Под остальные предметы", () => Each(unit => RoomEdit.Order(unit, -1))),
            PixelUI.TextButton("На пол", "Опустить на пол под предметом (G)", () => Each(unit => RoomStamp.Drop(unit))));
        Add(bar);
        Add(PixelUI.Row(PixelUI.TextButton("Открыть в инспекторе", "Выделить объект в Unity, чтобы увидеть все его компоненты. Сам Room Painter этого не делает, чтобы не тормозить", () => Selection.objects = _units.Where(unit => unit).ToArray<Object>())));
        if (cables)
        {
            bar[0].style.display = DisplayStyle.None;
            bar[bar.childCount - 1].style.display = DisplayStyle.None;
            BuildCable();
            return;
        }

        BuildTint();
        BuildLights();
        BuildBeam();
        BuildParticles();
    }

    private void BuildDecal()
    {
        var decal = RoomPaintTool.DecalOwner.Decals[RoomPaintTool.DecalIndex];
        Title((decal.sprite ? decal.sprite.name : "Рисунок") + " — " + RoomPaintTool.DecalOwner.Title);
        Add(PixelUI.Row(
            PixelUI.IconButton("mirror_x", "Отразить (X)", () => RoomPaintTool.FlipDecal(false)),
            PixelUI.IconButton("mirror_y", "Перевернуть (Shift+X)", () => RoomPaintTool.FlipDecal(true)),
            PixelUI.IconButton("target", "Взять в кисть (I)", () => RoomEdit.PickUp(decal)),
            Danger(PixelUI.IconButton("trash", "Удалить (Delete)", RoomPaintTool.DeleteDecal))));
    }

    private void BuildTint()
    {
        var sprites = _units.Select(unit => unit.GetComponent<SpriteRenderer>()).Where(r => r).ToArray();
        if (sprites.Length != _units.Count) return;
        var field = new ColorField("Оттенок") { value = sprites[0].color };
        field.RegisterValueChangedCallback(e => Change(sprites, "Tint", sprite => sprite.color = e.newValue));
        Add(field);
    }

    private void BuildLights()
    {
        var lights = _units.SelectMany(unit => unit.GetComponentsInChildren<Light2D>(true)).Where(l => l.lightType != Light2D.LightType.Global).ToArray();
        if (lights.Length == 0) return;
        var first = lights[0];
        var color = new ColorField("Цвет света") { value = first.color, showAlpha = false };
        color.RegisterValueChangedCallback(e => Change(lights, "Light Color", light => light.color = e.newValue));
        Add(color);

        var drivers = _units.SelectMany(unit => unit.GetComponentsInChildren<GlobalElectroLight>(true)).ToArray();
        if (drivers.Length > 0)
            Slide("Яркость", 0f, 3f, 1f - drivers[0].intencityDelta, value => Change(drivers, "Light Power", driver => driver.intencityDelta = 1f - value));
        else
            Slide("Яркость", 0f, 3f, first.intensity, value => Change(lights, "Light Power", light => light.intensity = value));

        var points = lights.Where(l => l.lightType == Light2D.LightType.Point).ToArray();
        if (points.Length == 0) return;
        float ratio = points[0].pointLightOuterRadius > 0f ? points[0].pointLightInnerRadius / points[0].pointLightOuterRadius : 0f;
        Slide("Радиус", 0.2f, 15f, points[0].pointLightOuterRadius, value => Change(points, "Light Radius", light =>
        {
            light.pointLightOuterRadius = value;
            light.pointLightInnerRadius = value * ratio;
        }));
    }

    private void BuildBeam()
    {
        var beams = _units.Select(unit => unit.GetComponent<LightBeam>()).Where(b => b).ToArray();
        if (beams.Length == 0) return;
        var first = beams[0];
        var color = new ColorField("Цвет луча") { value = first.color, showAlpha = false };
        color.RegisterValueChangedCallback(e => Beam(beams, beam => beam.color = e.newValue));
        Add(color);
        Slide("Яркость", 0f, 1f, first.strength, value => Beam(beams, beam => beam.strength = value));
        Slide("Подсветка", 0f, 3f, first.glow, value => Beam(beams, beam => beam.glow = value));
        Slide("Ширина окна", 0.1f, 12f, first.width, value => Beam(beams, beam => beam.width = value));
        Slide("Длина", 0.5f, 30f, first.distance, value => Beam(beams, beam => beam.distance = value));
        Slide("Мягкий край", 0.01f, 1f, first.softness, value => Beam(beams, beam => beam.softness = value));
        Add(PixelUI.Label("Точки на луче в сцене: жёлтые — края окна, голубая — куда светит", "pd-hint"));
    }

    private void BuildCable()
    {
        var cables = _units.Select(unit => unit.GetComponent<WireRope>()).ToArray();
        var pinned = cables.Where(cable => cable.end).ToArray();
        var hanging = cables.Where(cable => !cable.end).ToArray();
        if (pinned.Length > 0) Slide("Провисание", 1f, 3f, pinned[0].slack, value => Cable(pinned, cable => cable.slack = value));
        if (hanging.Length > 0) Slide("Длина", 0.25f, 12f, Mathf.Max(0.25f, hanging[0].freeLength), value => Cable(hanging, cable => cable.freeLength = value));
        Slide("Качание", 0f, 2f, cables[0].wind, value => Cable(cables, cable => cable.wind = value));
        Slide("От ударов", 0f, 50f, cables[0].reaction, value => Cable(cables, cable => cable.reaction = value));
    }

    private static void Cable(WireRope[] cables, Action<WireRope> change)
    {
        Change(cables, "Cable", cable =>
        {
            change(cable);
            cable.Build();
        });
    }

    private void BuildParticles()
    {
        var systems = _units.SelectMany(RoomParticles.Roots).ToArray();
        if (systems.Length == 0) return;
        var first = systems[0];
        var tint = first.main.startColor;
        if (tint.mode is ParticleSystemGradientMode.Color or ParticleSystemGradientMode.TwoColors)
        {
            var color = new ColorField("Цвет") { value = tint.mode == ParticleSystemGradientMode.Color ? tint.color : tint.colorMax };
            color.RegisterValueChangedCallback(e => Change(systems, "Particles", system =>
            {
                var main = system.main;
                var start = main.startColor;
                var dark = Color.Lerp(e.newValue, Color.black, 0.3f);
                dark.a = e.newValue.a;
                if (start.mode == ParticleSystemGradientMode.TwoColors) main.startColor = new ParticleSystem.MinMaxGradient(dark, e.newValue);
                else if (start.mode == ParticleSystemGradientMode.Color) main.startColor = e.newValue;
            }));
            Add(color);
        }

        float rate = first.emission.rateOverTimeMultiplier;
        if (rate > 0f) Slide("Количество", 0.1f, Mathf.Max(20f, rate * 4f), rate, value => Change(systems, "Particles", system =>
        {
            var emission = system.emission;
            if (emission.rateOverTimeMultiplier > 0f) emission.rateOverTimeMultiplier = value;
        }));
        else if (first.emission.burstCount > 0) Slide("Количество", 1f, 60f, first.emission.GetBurst(0).count.constantMax, value => Change(systems, "Particles", system =>
        {
            var emission = system.emission;
            if (emission.burstCount == 0) return;
            var burst = emission.GetBurst(0);
            burst.count = new ParticleSystem.MinMaxCurve(Mathf.Ceil(value * 0.4f), value);
            emission.SetBurst(0, burst);
        }));
        float size = first.main.startSizeMultiplier;
        Slide("Размер", 1f / 32f, Mathf.Max(1f, size * 4f), size, value => Change(systems, "Particles", system =>
        {
            var main = system.main;
            main.startSizeMultiplier = value;
        }));
        Slide("Скорость", 0.1f, 3f, first.main.simulationSpeed, value => Change(systems, "Particles", system =>
        {
            var main = system.main;
            main.simulationSpeed = value;
        }));
        if (first.shape.enabled && first.shape.shapeType == ParticleSystemShapeType.Box)
        {
            var area = new Vector2Field("Область") { value = first.shape.scale, tooltip = "Рамка в сцене: где появляются частицы" };
            area.RegisterValueChangedCallback(e => Change(systems, "Particles", system =>
            {
                var shape = system.shape;
                if (shape.shapeType == ParticleSystemShapeType.Box) shape.scale = new Vector3(Mathf.Max(0f, e.newValue.x), Mathf.Max(0f, e.newValue.y), shape.scale.z);
            }));
            Add(area);
        }
        BuildParticleSprite(systems);
        if (_units.Count == 1) BuildSaveEffect();
    }

    private void BuildParticleSprite(ParticleSystem[] systems)
    {
        var material = systems[0].GetComponent<ParticleSystemRenderer>().sharedMaterial;
        if (!material || material.shader.name == NoiseShader) return;
        var sheet = systems[0].textureSheetAnimation;
        bool custom = sheet.enabled && sheet.mode == ParticleSystemAnimationMode.Sprites && sheet.spriteCount > 0;
        var field = new ObjectField("Картинка") { objectType = typeof(Sprite), allowSceneObjects = false, value = custom ? sheet.GetSprite(0) : null, tooltip = "Свой спрайт вместо точки. Пусто — точка" };
        field.RegisterValueChangedCallback(e => Change(systems, "Particles", system =>
        {
            var animation = system.textureSheetAnimation;
            var sprite = e.newValue as Sprite;
            animation.enabled = sprite;
            if (!sprite) return;
            animation.mode = ParticleSystemAnimationMode.Sprites;
            if (animation.spriteCount == 0) animation.AddSprite(sprite);
            else animation.SetSprite(0, sprite);
            var main = system.main;
            main.startSize = Mathf.Max(sprite.rect.width, sprite.rect.height) / PropScatter.PixelsPerUnit;
        }));
        Add(field);
    }

    private void BuildSaveEffect()
    {
        var name = new TextField { value = "Мой эффект" };
        name.style.flexGrow = 1;
        var unit = _units[0];
        Add(PixelUI.Row(name, PixelUI.TextButton("Сохранить в набор", "Добавить этот настроенный эффект отдельной кнопкой во вкладку «Эффекты»", () =>
        {
            if (unit && RoomArt.SaveEffect(unit, name.value)) RoomPaint.Notify();
        })));
    }

    private static void Beam(LightBeam[] beams, Action<LightBeam> change)
    {
        Change(beams, "Light Beam", beam =>
        {
            change(beam);
            beam.Rebuild();
        });
    }

    private void Slide(string label, float from, float to, float value, Action<float> change)
    {
        var slider = new Slider(label, from, to) { value = value, showInputField = true };
        slider.RegisterValueChangedCallback(e => change(e.newValue));
        Add(slider);
    }

    private static void Change<T>(T[] targets, string name, Action<T> change) where T : Object
    {
        foreach (var target in targets)
        {
            if (!target) continue;
            Undo.RecordObject(target, name);
            change(target);
            RoomEdit.Keep(target);
        }
        SceneView.RepaintAll();
    }

    private void Each(Action<GameObject> action)
    {
        foreach (var unit in _units)
            if (unit)
                action(unit);
    }

    private void Title(string text) => Add(PixelUI.Label(text, "rp-card__title"));

    private static Button Danger(Button button)
    {
        button.AddToClassList("pd-danger");
        return button;
    }
}
