using UnityEngine;
using UnityEngine.UI;

namespace Zaffre.UI
{
    /// <summary>
    /// Hidden helper that every object under a soft mask gets by itself (do not add it by hand; it is never saved in the scene).
    /// <list type="bullet">
    /// <item>If the object has a graphic, its material is swapped for a soft mask material. Graphics under the same mask share one material, so they still batch.</item>
    /// <item>Objects that are created or moved under it get the helper as well.</item>
    /// </list>
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class SoftMaskable : MonoBehaviour, IMaterialModifier
    {
        const HideFlags Flags = HideFlags.HideInInspector | HideFlags.DontSave;
        static bool _warnedDepth, _spreading;

        Material _material;

        /// <summary>Makes sure root and everything under it has this helper.</summary>
        internal static void Spread(Transform root)
        {
            if (_spreading)
                return;
            _spreading = true;
            var list = UnityEngine.Pool.ListPool<Transform>.Get();
            try
            {
                root.GetComponentsInChildren(true, list);
                foreach (var t in list)
                {
                    if (!t.TryGetComponent(out SoftMaskable _))
                        t.gameObject.AddComponent<SoftMaskable>().hideFlags = Flags;
                }
            }
            finally
            {
                UnityEngine.Pool.ListPool<Transform>.Release(list);
                _spreading = false;
            }
        }

        /// <summary>Makes the graphic pick its material again (when a mask turns on or off, or its picture changes).</summary>
        internal void Refresh()
        {
            if (TryGetComponent(out Graphic graphic))
                graphic.SetMaterialDirty();
        }

        void OnEnable()
        {
            // Also covers objects that came in while this one was off
            if (UnderActiveMask(transform))
                Spread(transform);
            Refresh();
        }

        void OnDisable()
        {
            SoftMaskMaterials.Release(_material);
            _material = null;
            Refresh();
        }

        void OnDestroy()
        {
            SoftMaskMaterials.Release(_material);
            _material = null;
        }

        void OnTransformChildrenChanged()
        {
            if (UnderActiveMask(transform))
                Spread(transform);
        }

        void OnTransformParentChanged() => Refresh();

        void OnCanvasHierarchyChanged() => Refresh();

        public Material GetModifiedMaterial(Material baseMaterial)
        {
            Material next = null;
            if (isActiveAndEnabled && FindMasks(out var inner, out var outer))
                next = SoftMaskMaterials.Acquire(baseMaterial, inner, outer);
            // Borrow the new one before returning the old one, so that the same material stays alive
            SoftMaskMaterials.Release(_material);
            _material = next;
            return next != null ? next : baseMaterial;
        }

        /// <summary>The masks that cut this graphic: the innermost and the one around it. The mask on this object counts only if it masks itself.</summary>
        bool FindMasks(out SoftMask inner, out SoftMask outer)
        {
            inner = outer = null;
            if (TryGetComponent(out MaskableGraphic maskable) && !maskable.maskable)
                return false;
            var count = 0;
            for (var t = transform; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out SoftMask mask) && mask.IsMasking && mask.isActiveAndEnabled &&
                    (t != transform || mask.MaskSelf))
                {
                    if (count == 0)
                        inner = mask;
                    else if (count == 1)
                        outer = mask;
                    else if (!_warnedDepth)
                    {
                        _warnedDepth = true;
                        Debug.LogWarning($"[SoftMask] Soft masks nest two deep. '{name}' is cut by the innermost two only.", this);
                    }
                    count++;
                }
                if (t.TryGetComponent(out Canvas canvas) && canvas.isRootCanvas)
                    break;
            }
            return count > 0;
        }

        static bool UnderActiveMask(Transform from)
        {
            for (var t = from; t != null; t = t.parent)
            {
                if (t.TryGetComponent(out SoftMask mask) && mask.IsMasking)
                    return true;
                if (t.TryGetComponent(out Canvas canvas) && canvas.isRootCanvas)
                    break;
            }
            return false;
        }
    }
}
