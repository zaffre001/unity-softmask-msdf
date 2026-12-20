using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Zaffre.UI;
using Zaffre.UI.EditorTools;
using Object = UnityEngine.Object;

namespace Demo
{
    /// <summary>
    /// Compares what UI Text, TextMeshPro and MSDF Text draw with the outline in the font file, and builds the player of <see cref="SpeedBenchmark"/>.
    /// Needs Window > TextMeshPro > Import TMP Essential Resources.
    ///   Unity -batchmode -quit -projectPath . -executeMethod Demo.AccuracyBenchmark.Run
    ///   Unity -batchmode -quit -projectPath . -executeMethod Demo.AccuracyBenchmark.BuildSpeedPlayer
    /// </summary>
    public static class AccuracyBenchmark
    {
        const string FontFile = "Assets/Demo/Fonts/LevelUp-Bold.ttf", BodyAsset = "Assets/Demo/Fonts/LevelUp-Bold MSDF.asset", Folder = "Assets/Benchmark/Generated";
        /// <summary>Size of the picture, and how finely the true shape is sampled in each pixel.</summary>
        const int Size = 640, Sub = 8;

        static readonly int[] Sizes = { 16, 24, 48, 96, 192, 384 };
        static readonly string[] Characters = { "R", "g", "&", "8", "k", "한", "뷁" };

        static Camera _camera;
        static RenderTexture _target;
        static RectTransform _root;

        [MenuItem("Demo/Benchmark/Accuracy")]
        public static void Run()
        {
            NewScene(Size, Size);
            var file = AssetDatabase.LoadAssetAtPath<Font>(FontFile);
            var renderers = Renderers(file);
            var outlines = new SfntFont(File.ReadAllBytes(FontFile));
            var shapes = Sizes.SelectMany(size => Characters.Select(c => (size, c))).AsParallel()
                .ToDictionary(k => k, k => new TrueShape(outlines, char.ConvertToUtf32(k.c, 0), k.size));

            var table = new StringBuilder("Distance between the drawn edge and the true one, in hundredths of a pixel\n\n");
            table.AppendLine("| Font size (px) | " + string.Join(" | ", Sizes) + " |\n|---|" + string.Concat(Sizes.Select(_ => "---|")));
            foreach (var (name, add) in renderers)
            {
                table.Append($"| {name} |");
                foreach (var size in Sizes)
                {
                    double error = 0.0, length = 0.0;
                    foreach (var c in Characters)
                    {
                        var text = add(c, size);
                        var shape = shapes[(size, c)];
                        error += shape.Difference(Draw(size));
                        length += shape.EdgeLength;
                        Object.DestroyImmediate(text.gameObject);
                    }
                    table.Append($" {error / length * 100.0:0.0} |");
                }
                table.AppendLine();
            }

            table.AppendLine("\nAtlas for the characters of the demo font\n");
            var all = AssetDatabase.LoadAssetAtPath<MsdfFont>(BodyAsset);
            var characters = new string(Enumerable.Range(32, 0xD7A4 - 32).Where(c => all.TryGlyph(c, out var g) && !g.IsFallback).Select(c => (char)c).ToArray());
            table.AppendLine($"- MSDF Text, compressed: {all.GlyphCount} characters, {MsdfFontBaker.Describe(all.Atlas)}");
            var tmp = TMP_FontAsset.CreateFontAsset(file, 90, 9, GlyphRenderMode.SDFAA, 4096, 4096, AtlasPopulationMode.Dynamic);
            tmp.TryAddCharacters(characters, out var missing);
            var texels = tmp.glyphTable.Sum(g => (g.glyphRect.width + 18.0) * (g.glyphRect.height + 18.0));
            table.AppendLine($"- TextMeshPro 90 / 9: {tmp.characterTable.Count} characters ({missing?.Length ?? 0} missing), {tmp.atlasTextures.Length} atlases of 4096 x 4096 {tmp.atlasTexture.format}, " +
                             $"{texels / 1048576.0:0.0} MB covered by characters");
            Directory.CreateDirectory("Builds");
            File.WriteAllText("Builds/accuracy.md", table.ToString());
            Debug.Log("[Benchmark]\n" + table);
            Object.DestroyImmediate(_target);
            Picture();
        }

        /// <summary>The same letters, 340 px high, side by side.</summary>
        static void Picture()
        {
            const int width = 1600, height = 480;
            NewScene(width, height);
            _camera.backgroundColor = new Color32(0x15, 0x1A, 0x2E, 255);
            var file = AssetDatabase.LoadAssetAtPath<Font>(FontFile);
            var body = AssetDatabase.LoadAssetAtPath<MsdfFont>(BodyAsset);
            var names = new[] { "UI Text, 4x scale", "TextMeshPro", "MSDF Text, compressed", "MSDF Text" };
            var renderers = Renderers(file).ToDictionary(r => r.name, r => r.add);
            for (var i = 0; i < names.Length; i++)
            {
                var box = Add<Image>(new Vector2(370f, 370f));
                box.color = new Color32(0x22, 0x2A, 0x47, 255);
                box.rectTransform.anchoredPosition = new Vector2(-585f + i * 390f, 30f);
                box.gameObject.AddComponent<RectMask2D>();
                var text = renderers[names[i]]("Rk", 340f);
                text.transform.SetParent(box.transform, false);
                text.rectTransform.anchoredPosition = new Vector2(30f, -10f);
                var label = Add<MsdfText>(new Vector2(380f, 40f));
                (label.Font, label.Text, label.FontSize, label.Alignment) = (body, names[i], 26f, TextAnchor.MiddleCenter);
                label.rectTransform.anchoredPosition = new Vector2(-585f + i * 390f, -195f);
            }
            Render();
            var picture = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);
            Read(picture);
            var bytes = new Texture2D(width, height, TextureFormat.RGB24, false);
            bytes.SetPixels(picture.GetPixels().Select(c => c.gamma).ToArray());
            File.WriteAllBytes("docs/comparison.png", bytes.EncodeToPNG());
            Object.DestroyImmediate(picture);
            Object.DestroyImmediate(bytes);
            Object.DestroyImmediate(_target);
        }

        [MenuItem("Demo/Benchmark/Build Speed Player")]
        public static void BuildSpeedPlayer()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var benchmark = new GameObject("Benchmark").AddComponent<SpeedBenchmark>();
            benchmark.Font = AssetDatabase.LoadAssetAtPath<Font>(FontFile);
            benchmark.Msdf = AssetDatabase.LoadAssetAtPath<MsdfFont>(BodyAsset);
            benchmark.Latin = AssetDatabase.LoadAssetAtPath<MsdfFont>("Assets/Demo/Fonts/Inter World.asset");
            benchmark.Arabic = AssetDatabase.LoadAssetAtPath<MsdfFont>("Assets/Demo/Fonts/Noto Sans Arabic.asset");
            Directory.CreateDirectory(Folder);
            // Assets, so that the build keeps the shader with and without its glow
            Material Tmp(string name, bool glow)
            {
                var material = new Material(Shader.Find("TextMeshPro/Distance Field"));
                if (glow)
                    material.EnableKeyword("GLOW_ON");
                AssetDatabase.CreateAsset(material, $"{Folder}/{name}.mat");
                return material;
            }
            (benchmark.TmpDesktop, benchmark.TmpGlow) = (Tmp("TMP", false), Tmp("TMP Glow", true));
            const string scene = Folder + "/Speed.unity";
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scene);
            var report = BuildPipeline.BuildPlayer(new[] { scene }, "Builds/Speed.app", BuildTarget.StandaloneOSX, BuildOptions.None);
            Debug.Log($"[Benchmark] Build: {report.summary.result}, {report.summary.totalErrors} errors");
        }

        // ── Renderers ───────────────────────────────────────────

        static (string name, Func<string, float, Graphic> add)[] Renderers(Font file)
        {
            if (TMP_Settings.instance == null)
                throw new FileNotFoundException("Choose Window > TextMeshPro > Import TMP Essential Resources first.");
            Func<string, float, Graphic> UiText(int scale) => (text, size) =>
            {
                var t = Add<Text>(new Vector2(600f, 600f) / scale);
                (t.font, t.fontSize, t.text, t.alignment) = (file, (int)size / scale, text, TextAnchor.MiddleCenter);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.verticalOverflow = VerticalWrapMode.Overflow;
                t.transform.localScale = Vector3.one * scale;
                return t;
            };
            Func<string, float, Graphic> Tmp(GlyphRenderMode mode)
            {
                // Size and padding as Create > TextMeshPro > Font Asset > SDF makes them
                var font = TMP_FontAsset.CreateFontAsset(file, 90, 9, mode, 1024, 1024);
                return (text, size) =>
                {
                    var t = Add<TextMeshProUGUI>(new Vector2(600f, 600f));
                    (t.font, t.fontSize, t.text, t.alignment) = (font, size, text, TextAlignmentOptions.Center);
                    t.textWrappingMode = TextWrappingModes.NoWrap;
                    return t;
                };
            }
            Func<string, float, Graphic> Msdf(bool compress)
            {
                var path = $"{Folder}/{(compress ? "Compressed" : "Uncompressed")}.asset";
                var font = AssetDatabase.LoadAssetAtPath<MsdfFont>(path);
                if (font == null || font.Atlas == null)
                {
                    Directory.CreateDirectory(Folder);
                    AssetDatabase.Refresh();
                    font = ScriptableObject.CreateInstance<MsdfFont>();
                    font.Bake.fontGuid = AssetDatabase.AssetPathToGUID(FontFile);
                    font.Bake.charset = 0;
                    font.Bake.extra = string.Concat(Characters);
                    font.Bake.compress = compress;
                    AssetDatabase.CreateAsset(font, path);
                    MsdfFontBaker.Bake(font);
                }
                return (text, size) =>
                {
                    var t = Add<MsdfText>(new Vector2(600f, 600f));
                    (t.Font, t.FontSize, t.Text, t.Alignment, t.Wrap) = (font, size, text, TextAnchor.MiddleCenter, false);
                    return t;
                };
            }
            return new[]
            {
                ("UI Text", UiText(1)), ("UI Text, 4x scale", UiText(4)), ("TextMeshPro", Tmp(GlyphRenderMode.SDFAA)), ("TextMeshPro, SDF32", Tmp(GlyphRenderMode.SDF32)),
                ("MSDF Text, compressed", Msdf(true)), ("MSDF Text", Msdf(false))
            };
        }

        // ── Pictures ────────────────────────────────────────────

        static void NewScene(int width, int height)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.orthographic = true;
            _camera.targetTexture = _target;
            var canvas = new GameObject("Canvas", typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 10f;
            canvas.additionalShaderChannels = (AdditionalCanvasShaderChannels)~0;
            _root = (RectTransform)canvas.transform;
        }

        static T Add<T>(Vector2 size) where T : Graphic
        {
            var graphic = new GameObject(typeof(T).Name, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(_root, false);
            graphic.rectTransform.sizeDelta = size;
            graphic.color = Color.white;
            return graphic;
        }

        static void Render()
        {
            for (var i = 0; i < 2; i++)
            {
                Canvas.ForceUpdateCanvases();
                _camera.Render();
            }
        }

        static void Read(Texture2D to)
        {
            var active = RenderTexture.active;
            RenderTexture.active = _target;
            to.ReadPixels(new Rect(0, 0, to.width, to.height), 0, 0);
            RenderTexture.active = active;
        }

        /// <summary>The middle of the canvas, with room around a character of this size. White on black, so the values are coverage.</summary>
        static float[,] Draw(int size)
        {
            Render();
            var picture = new Texture2D(Size, Size, TextureFormat.RGBAFloat, false, true);
            Read(picture);
            var all = picture.GetPixels();
            Object.DestroyImmediate(picture);
            var side = Math.Min(Size, size * 2 + 16);
            var from = (Size - side) / 2;
            var values = new float[side, side];
            for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
                values[y, x] = all[(from + y) * Size + from + x].r;
            return values;
        }

        /// <summary>The outline of a character filled at Sub x Sub samples in a pixel.</summary>
        sealed class TrueShape
        {
            /// <summary>In pixels.</summary>
            public readonly double EdgeLength;
            readonly int _w, _h;
            /// <summary>Samples inside the shape, to the left of and below each sample.</summary>
            readonly int[] _sum;
            readonly double _centerX, _centerY;

            public TrueShape(SfntFont font, int character, int size)
            {
                const int steps = 24;
                var scale = (double)size / font.UnitsPerEm * Sub;
                var lines = font.Outline(font.GlyphIndex(character)).Contours.SelectMany(c => c.Edges)
                    .SelectMany(e => Enumerable.Range(0, steps).Select(i => (a: e.Point((double)i / steps), b: e.Point((i + 1.0) / steps))))
                    .Select(l => (x0: l.a.X * scale, y0: l.a.Y * scale, x1: l.b.X * scale, y1: l.b.Y * scale)).ToArray();
                EdgeLength = lines.Sum(l => Math.Sqrt((l.x1 - l.x0) * (l.x1 - l.x0) + (l.y1 - l.y0) * (l.y1 - l.y0))) / Sub;
                double left = lines.Min(l => l.x0), bottom = lines.Min(l => l.y0);
                _w = (int)Math.Ceiling(lines.Max(l => l.x0) - left) + 1;
                _h = (int)Math.Ceiling(lines.Max(l => l.y0) - bottom) + 1;
                _sum = new int[(_w + 1) * (_h + 1)];
                var crossings = new List<(double x, int direction)>();
                double count = 0.0, sumX = 0.0, sumY = 0.0;
                for (var y = 0; y < _h; y++)
                {
                    crossings.Clear();
                    var at = bottom + y + 0.5;
                    foreach (var l in lines)
                        if (l.y0 <= at != l.y1 <= at)
                            crossings.Add((l.x0 + (at - l.y0) / (l.y1 - l.y0) * (l.x1 - l.x0) - left, l.y1 > l.y0 ? 1 : -1));
                    crossings.Sort();
                    int winding = 0, next = 0, row = 0;
                    for (var x = 0; x < _w; x++)
                    {
                        for (; next < crossings.Count && crossings[next].x <= x + 0.5; next++)
                            winding += crossings[next].direction;
                        if (winding != 0)
                        {
                            row++;
                            count++;
                            sumX += x + 0.5;
                            sumY += y + 0.5;
                        }
                        _sum[(y + 1) * (_w + 1) + x + 1] = _sum[y * (_w + 1) + x + 1] + row;
                    }
                }
                (_centerX, _centerY) = (sumX / count, sumY / count);
            }

            /// <summary>Sum of the differences in coverage, at the place where it is smallest (in steps of 1 / Sub pixel).</summary>
            public double Difference(float[,] picture)
            {
                var side = picture.GetLength(0);
                double total = 0.0, sumX = 0.0, sumY = 0.0;
                for (var y = 0; y < side; y++)
                for (var x = 0; x < side; x++)
                {
                    total += picture[y, x];
                    sumX += picture[y, x] * (x + 0.5);
                    sumY += picture[y, x] * (y + 0.5);
                }
                if (total < 1.0)
                    throw new InvalidOperationException("Nothing was drawn.");
                int atX = (int)Math.Round(sumX / total * Sub - _centerX), atY = (int)Math.Round(sumY / total * Sub - _centerY);
                var best = double.MaxValue;
                for (var dy = -5; dy <= 5; dy++)
                for (var dx = -5; dx <= 5; dx++)
                {
                    var sum = 0.0;
                    for (var y = 0; y < side && sum < best; y++)
                    for (var x = 0; x < side; x++)
                        sum += Math.Abs(picture[y, x] - Coverage(x * Sub - atX - dx, y * Sub - atY - dy));
                    best = Math.Min(best, sum);
                }
                return best;
            }

            double Coverage(int x, int y)
            {
                int x0 = Math.Clamp(x, 0, _w), x1 = Math.Clamp(x + Sub, 0, _w), y0 = Math.Clamp(y, 0, _h), y1 = Math.Clamp(y + Sub, 0, _h), w = _w + 1;
                return (_sum[y1 * w + x1] - _sum[y0 * w + x1] - _sum[y1 * w + x0] + _sum[y0 * w + x0]) / (double)(Sub * Sub);
            }
        }
    }
}
