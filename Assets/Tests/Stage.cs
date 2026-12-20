using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Tests
{
    /// <summary>An empty scene with a 200 x 200 canvas, one canvas pixel per screen pixel, the origin in the middle.</summary>
    sealed class Stage : IDisposable
    {
        public const int Size = 200;

        readonly Camera _camera;
        readonly RenderTexture _target;
        Texture2D _picture;

        public RectTransform Root { get; }

        public Stage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.orthographic = true;
            _camera.targetTexture = _target;
            var canvas = new GameObject("Canvas", typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 10f;
            Root = (RectTransform)canvas.transform;
        }

        public T Add<T>(Transform parent, float width, float height) where T : Graphic
        {
            var graphic = new GameObject(typeof(T).Name, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(parent, false);
            graphic.rectTransform.sizeDelta = new Vector2(width, height);
            return graphic;
        }

        public void Render()
        {
            for (var i = 0; i < 2; i++)
            {
                Canvas.ForceUpdateCanvases();
                _camera.Render();
            }
            var active = RenderTexture.active;
            RenderTexture.active = _target;
            if (_picture == null)
                _picture = new Texture2D(Size, Size, TextureFormat.RGB24, false, true);
            _picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            RenderTexture.active = active;
        }

        /// <summary>The brightest channel at a point on the canvas, 0 to 1. With white graphics on black, this is how much of them is left.</summary>
        public float At(float x, float y) => _picture.GetPixel(Mathf.FloorToInt(x + Size * 0.5f), Mathf.FloorToInt(y + Size * 0.5f)).maxColorComponent;

        /// <summary>The color at a point on the canvas.</summary>
        public Color Pixel(float x, float y) => _picture.GetPixel(Mathf.FloorToInt(x + Size * 0.5f), Mathf.FloorToInt(y + Size * 0.5f));

        /// <summary>Sum over a rectangle of the canvas.</summary>
        public float Sum(Rect area)
        {
            var sum = 0f;
            for (var y = area.yMin + 0.5f; y < area.yMax; y++)
            for (var x = area.xMin + 0.5f; x < area.xMax; x++)
                sum += At(x, y);
            return sum;
        }

        public void Dispose()
        {
            _camera.targetTexture = null;
            Object.DestroyImmediate(_picture);
            Object.DestroyImmediate(_target);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
