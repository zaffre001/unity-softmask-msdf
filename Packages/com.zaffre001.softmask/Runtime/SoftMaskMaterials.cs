using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Zaffre.UI
{
    /// <summary>
    /// Lends out soft mask materials, one for each (original material, mask slots, mask pictures). Graphics under the same mask get the same
    /// material, so they still batch. A material is destroyed when everyone has returned it.
    /// If the original is UI/Default, its shader becomes Zaffre/UI/SoftMask (stencil values and keywords stay). A shader that already
    /// takes soft masks (SoftMask.cginc) is copied as it is. Any other shader is not cut, and a warning says so once.
    /// </summary>
    static class SoftMaskMaterials
    {
        const string NestedKeyword = "_SOFTMASK_NESTED";

        static readonly int SlotsId = Shader.PropertyToID("_SoftMaskSlots");
        static readonly int Tex0Id = Shader.PropertyToID("_SoftMaskTex0"), Tex1Id = Shader.PropertyToID("_SoftMaskTex1");

        static readonly Dictionary<Key, Entry> ByKey = new();
        static readonly Dictionary<Material, Entry> ByMaterial = new(new ByReference<Material>());
        static readonly HashSet<string> Warned = new();
        static Shader _shader;

        sealed class Entry
        {
            public Key Key;
            public Material Material;
            public int Refs;
        }

        public static Material Acquire(Material baseMaterial, SoftMask inner, SoftMask outer)
        {
            if (baseMaterial == null)
                return null;
            var shader = ShaderFor(baseMaterial);
            if (shader == null)
                return null;

            var key = new Key(baseMaterial, inner.Slot, outer != null ? outer.Slot : -1, inner.ShownTexture,
                outer != null ? outer.ShownTexture : null);
            if (ByKey.TryGetValue(key, out var entry))
            {
                entry.Refs++;
                return entry.Material;
            }

            var m = new Material(baseMaterial)
            {
                name = $"{baseMaterial.name} (SoftMask {inner.Slot}{(outer != null ? $"+{outer.Slot}" : "")})",
                hideFlags = HideFlags.HideAndDontSave,
            };
            if (m.shader != shader)
            {
                var keywords = baseMaterial.shaderKeywords;
                m.shader = shader;
                m.shaderKeywords = keywords;
            }
            m.SetVector(SlotsId, new Vector4(inner.Slot, outer != null ? outer.Slot : 0f));
            m.SetTexture(Tex0Id, inner.ShownTexture != null ? inner.ShownTexture : Texture2D.whiteTexture);
            m.SetTexture(Tex1Id, outer != null && outer.ShownTexture != null ? outer.ShownTexture : Texture2D.whiteTexture);
            if (outer != null)
                m.EnableKeyword(NestedKeyword);
            else
                m.DisableKeyword(NestedKeyword);

            entry = new Entry { Key = key, Material = m, Refs = 1 };
            ByKey.Add(key, entry);
            ByMaterial.Add(m, entry);
            return m;
        }

        public static void Release(Material material)
        {
            if (ReferenceEquals(material, null) || !ByMaterial.TryGetValue(material, out var entry))
                return;
            if (--entry.Refs > 0)
                return;
            ByMaterial.Remove(material);
            ByKey.Remove(entry.Key);
            if (material == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(material);
            else
                Object.DestroyImmediate(material);
        }

        static Shader ShaderFor(Material material)
        {
            var shader = material.shader;
            if (shader == null)
                return null;
            if (material.HasProperty(SlotsId))
                return shader;
            if (shader == Canvas.GetDefaultCanvasMaterial().shader || shader.name is "UI/Default" or "UI/Default Font")
            {
                if (_shader == null)
                    _shader = Resources.Load<Shader>("ZaffreSoftMask");
                if (_shader == null)
                    Debug.LogError("[SoftMask] The shader Zaffre/UI/SoftMask is missing.");
                return _shader;
            }
            if (Warned.Add(shader.name))
                Debug.LogWarning($"[SoftMask] The shader '{shader.name}' does not take soft masks, so it is not cut. " +
                                 "Include SoftMask.cginc in it to have it cut as well.");
            return null;
        }

        readonly struct Key : IEquatable<Key>
        {
            readonly Material _base;
            readonly int _inner, _outer;
            readonly Texture _tex0, _tex1;

            public Key(Material baseMaterial, int inner, int outer, Texture tex0, Texture tex1)
            {
                _base = baseMaterial;
                _inner = inner;
                _outer = outer;
                _tex0 = tex0;
                _tex1 = tex1;
            }

            public bool Equals(Key other) =>
                ReferenceEquals(_base, other._base) && _inner == other._inner && _outer == other._outer &&
                ReferenceEquals(_tex0, other._tex0) && ReferenceEquals(_tex1, other._tex1);

            public override bool Equals(object obj) => obj is Key other && Equals(other);

            public override int GetHashCode() =>
                HashCode.Combine(RuntimeHelpers.GetHashCode(_base), _inner, _outer,
                    _tex0 is null ? 0 : RuntimeHelpers.GetHashCode(_tex0), _tex1 is null ? 0 : RuntimeHelpers.GetHashCode(_tex1));
        }

        /// <summary>Compares by reference only, so that two destroyed Unity objects do not count as equal.</summary>
        sealed class ByReference<T> : IEqualityComparer<T> where T : class
        {
            public bool Equals(T a, T b) => ReferenceEquals(a, b);
            public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
