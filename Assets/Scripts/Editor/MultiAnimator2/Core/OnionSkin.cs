using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MultiAnimator2
{
    public sealed class OnionSkin : IDisposable
    {
        private struct Ghost
        {
            public Mesh Mesh;
            public Texture Texture;
            public Matrix4x4 Matrix;
            public Color Color;
            public int Offset;
            public int Layer;
            public int Order;
        }

        private static readonly Color Past = new(1f, 0.35f, 0.35f, 0.35f);
        private static readonly Color Future = new(0.35f, 1f, 0.5f, 0.35f);

        private readonly MultiAnimatorSession _session;
        private readonly List<Ghost> _ghosts = new();
        private readonly Dictionary<Sprite, Mesh> _meshes = new();
        private Material _material;

        public bool Enabled;
        public int Frames = 1;

        public OnionSkin(MultiAnimatorSession session)
        {
            _session = session;
            SceneView.duringSceneGui += OnSceneGui;
        }

        public void Dispose()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            Clear();
            foreach (var mesh in _meshes.Values)
                if (mesh != null)
                    UnityEngine.Object.DestroyImmediate(mesh);
            _meshes.Clear();
            if (_material != null)
                UnityEngine.Object.DestroyImmediate(_material);
        }

        public void Clear() => _ghosts.Clear();

        public void Capture(int offset)
        {
            if (_session.Root == null)
                return;

            float fade = 1f - (Mathf.Abs(offset) - 1) / (float)Mathf.Max(1, Frames + 1);
            var baseColor = offset < 0 ? Past : Future;
            var color = new Color(baseColor.r, baseColor.g, baseColor.b, baseColor.a * fade);

            foreach (var r in _session.Root.GetComponentsInChildren<SpriteRenderer>())
            {
                if (!r.enabled || r.sprite == null || r.color.a <= 0.01f)
                    continue;
                var flip = Matrix4x4.Scale(new Vector3(r.flipX ? -1f : 1f, r.flipY ? -1f : 1f, 1f));
                _ghosts.Add(new Ghost
                {
                    Mesh = MeshOf(r.sprite),
                    Texture = r.sprite.texture,
                    Matrix = r.transform.localToWorldMatrix * flip,
                    Color = color,
                    Offset = offset,
                    Layer = SortingLayer.GetLayerValueFromID(r.sortingLayerID),
                    Order = r.sortingOrder
                });
            }
        }

        private Mesh MeshOf(Sprite sprite)
        {
            if (_meshes.TryGetValue(sprite, out var mesh) && mesh != null)
                return mesh;

            var verts = sprite.vertices;
            var positions = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
                positions[i] = verts[i];
            var tris = sprite.triangles;
            var indices = new int[tris.Length];
            for (int i = 0; i < tris.Length; i++)
                indices[i] = tris[i];

            mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = positions;
            mesh.uv = sprite.uv;
            mesh.triangles = indices;
            _meshes[sprite] = mesh;
            return mesh;
        }

        private void OnSceneGui(SceneView view)
        {
            if (!Enabled || _ghosts.Count == 0 || Event.current.type != EventType.Repaint)
                return;

            if (_material == null)
            {
                var shader = Shader.Find("Hidden/MultiAnimator2/Onion");
                if (shader == null)
                    return;
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }

            _ghosts.Sort((a, b) =>
            {
                int c = Mathf.Abs(b.Offset).CompareTo(Mathf.Abs(a.Offset));
                if (c != 0) return c;
                c = a.Layer.CompareTo(b.Layer);
                return c != 0 ? c : a.Order.CompareTo(b.Order);
            });

            foreach (var g in _ghosts)
            {
                if (g.Mesh == null)
                    continue;
                _material.mainTexture = g.Texture;
                _material.color = g.Color;
                _material.SetPass(0);
                Graphics.DrawMeshNow(g.Mesh, g.Matrix);
            }
        }
    }
}
