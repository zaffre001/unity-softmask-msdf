using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Zaffre.UI
{
    /// <summary>
    /// One slot for every soft mask that is on. Position, size and shape go into global shader arrays, and SoftMask.cginc reads them by slot number.
    /// Materials hold only the slot number and the picture, so a mask can move or change shape without a new material.
    /// Only what changed is uploaded, right before the canvases render (after layout).
    /// </summary>
    static class SoftMaskSlots
    {
        /// <summary>Must equal SOFTMASK_MAX in SoftMask.cginc.</summary>
        public const int Max = 64;

        static readonly SoftMask[] Owners = new SoftMask[Max];
        static readonly Matrix4x4[] Matrices = new Matrix4x4[Max];
        static readonly Vector4[] Rects = new Vector4[Max], Radii = new Vector4[Max], Params = new Vector4[Max],
            TexST = new Vector4[Max], TexClamp = new Vector4[Max], Channels = new Vector4[Max];

        static readonly int MatricesId = Shader.PropertyToID("_SoftMaskMatrices"), RectsId = Shader.PropertyToID("_SoftMaskRects"),
            RadiiId = Shader.PropertyToID("_SoftMaskRadii"), ParamsId = Shader.PropertyToID("_SoftMaskParams"),
            TexSTId = Shader.PropertyToID("_SoftMaskTexST"), TexClampId = Shader.PropertyToID("_SoftMaskTexClamp"),
            ChannelsId = Shader.PropertyToID("_SoftMaskChannels");

        static readonly List<(RenderTexture texture, int at)> Retired = new();
        static bool _dirty = true, _hooked;
        static int _renders;

        /// <summary>
        /// Slot 0 is kept empty and means "no mask" (all values 0, so the shader returns alpha 1). Graphics outside any mask may use a shader with
        /// SoftMask.cginc too, and _SoftMaskSlots defaults to 0 in their material. A real mask in slot 0 would cut them.
        /// </summary>
        public const int None = 0;

        /// <summary>How many masks can be on at once (without slot 0).</summary>
        public const int Usable = Max - 1;

        public static int Acquire(SoftMask mask)
        {
            Hook();
            for (var i = None + 1; i < Max; i++)
            {
                if (Owners[i] != null)
                    continue;
                Owners[i] = mask;
                return i;
            }
            return -1;
        }

        public static void Release(int slot)
        {
            if (slot >= 0 && slot < Max)
                Owners[slot] = null;
        }

        public static void Write(int slot, Matrix4x4 toMask, Vector4 rect, Vector4 radii, Vector4 prm, Vector4 texST, Vector4 texClamp,
            Vector4 channel)
        {
            if (slot < 0 || slot >= Max)
                return;
            if (!Matrices[slot].Equals(toMask))
            {
                Matrices[slot] = toMask;
                _dirty = true;
            }
            Set(Rects, slot, rect);
            Set(Radii, slot, radii);
            Set(Params, slot, prm);
            Set(TexST, slot, texST);
            Set(TexClamp, slot, texClamp);
            Set(Channels, slot, channel);
        }

        /// <summary>
        /// Puts a mask picture in line to be destroyed, once the materials that hold it have been replaced (at the next "before render" step).
        /// One let go before the graphics update is destroyed this frame, one let go after it in the next frame.
        /// </summary>
        public static void Retire(RenderTexture texture)
        {
            if (texture == null)
                return;
            Hook();
            Retired.Add((texture, _renders));
        }

        static void DestroyRetired()
        {
            for (var i = Retired.Count - 1; i >= 0; i--)
            {
                var (texture, at) = Retired[i];
                if (_renders <= at)
                    continue;
                Retired.RemoveAt(i);
                if (texture == null)
                    continue;
                texture.Release();
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(texture);
                else
                    UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        static void Set(Vector4[] array, int slot, Vector4 value)
        {
            if (array[slot].Equals(value))
                return;
            array[slot] = value;
            _dirty = true;
        }

        static void Hook()
        {
            if (_hooked)
                return;
            _hooked = true;
            // Layout and graphic updates (CanvasUpdateRegistry) have to run first, so that this frame's size is read
            _ = CanvasUpdateRegistry.instance;
            Canvas.preWillRenderCanvases += BeforeCanvasUpdate;
            Canvas.willRenderCanvases += BeforeRender;
        }

        /// <summary>Before the graphics update: if a mask picture has changed, the materials are swapped this frame.</summary>
        static void BeforeCanvasUpdate()
        {
            foreach (var owner in Owners)
                if (owner != null)
                    owner.SyncTexture();
        }

        /// <summary>After layout, right before rendering: uploads position, size and shape.</summary>
        static void BeforeRender()
        {
            _renders++;
            DestroyRetired();
            foreach (var owner in Owners)
            {
                if (owner == null)
                    continue;
                owner.SyncTexture();
                owner.SyncParams();
            }
            if (!_dirty)
                return;
            _dirty = false;
            Shader.SetGlobalMatrixArray(MatricesId, Matrices);
            Shader.SetGlobalVectorArray(RectsId, Rects);
            Shader.SetGlobalVectorArray(RadiiId, Radii);
            Shader.SetGlobalVectorArray(ParamsId, Params);
            Shader.SetGlobalVectorArray(TexSTId, TexST);
            Shader.SetGlobalVectorArray(TexClampId, TexClamp);
            Shader.SetGlobalVectorArray(ChannelsId, Channels);
        }
    }
}
