using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;
using Zaffre.UI;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Demo
{
    /// <summary>
    /// Compares the speed of UI Text, TextMeshPro and MSDF Text in a player. Writes its tables to the file after -out and closes the player.
    /// AccuracyBenchmark.BuildSpeedPlayer makes the player. The fastest round counts, because anything else on the computer only makes it slower.
    /// </summary>
    public sealed class SpeedBenchmark : MonoBehaviour
    {
        const int Labels = 100, Layers = 40, Repeats = 8, Rounds = 40, FillRounds = 16, WarmUp = 4;
        const string Paragraph = "전투가 시작되면 카드 다섯 장을 뽑습니다. 같은 속성을 세 번 이어서 내면 다음 공격의 피해가 두 배가 되고, 남은 기력은 다음 턴으로 넘어갑니다. 기력이 열을 넘으면 사라집니다. ";

        public Font Font;
        public MsdfFont Msdf;
        /// <summary>Fonts whose layout tables are used: Latin with kerning and contextual forms, and Arabic.</summary>
        public MsdfFont Latin, Arabic;
        /// <summary>The desktop shader of TextMeshPro, without and with its glow. New font assets use the mobile one, which has no glow.</summary>
        public Material TmpDesktop, TmpGlow;

        TMP_FontAsset _tmp;
        Camera _camera;
        RenderTexture _target;
        RectTransform _root;
        Texture2D _pixel;
        readonly StringBuilder _out = new();

        delegate Action<string> Maker(Transform parent, float size, Vector2 box, int style);

        IEnumerator Start()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            _tmp = TMP_FontAsset.CreateFontAsset(Font);
            _tmp.TryAddCharacters("Score 0123456789,M" + Paragraph);
            _pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _target = new RenderTexture(1920, 1080, 24);
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.orthographic = true;
            _camera.targetTexture = _target;
            var canvas = new GameObject("Canvas", typeof(RectTransform)).AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 10f;
            // What TextMeshPro asks for, the same for all
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 |
                                              AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            _root = (RectTransform)canvas.transform;
            yield return null;

            _out.AppendLine($"{SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, Unity {Application.unityVersion}, {(Debug.isDebugBuild ? "development" : "release")}\n");
            Rebuild();
            Save();
            Shaping();
            Save();
            yield return Batches();
            Save();
            Fill();
            Save();
            Debug.Log(_out);
            Application.Quit();
        }

        void Save()
        {
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, "-out");
            if (at >= 0)
                File.WriteAllText(args[at + 1], _out.ToString());
        }

        // ── Setting a new text ──────────────────────────────────

        void Rebuild()
        {
            _out.AppendLine($"Microseconds to set a new text and build its mesh ({Labels} labels at once, the fastest of {Rounds} rounds)\n");
            var makers = new (string name, Maker make)[] { ("UI Text", UiText), ("TextMeshPro", Tmp), ("MSDF Text", MsdfLabel) };
            _out.AppendLine("| | " + string.Join(" | ", makers.Select(m => m.name)) + " |\n|---|" + string.Concat(makers.Select(_ => "---|")));
            var shorts = Enumerable.Range(0, 400).Select(i => $"Score {10000 + i * 37 % 90000:#,0}").ToArray();
            var longs = Enumerable.Range(0, 400).Select(i => Paragraph + i).ToArray();
            foreach (var (name, texts, size, style) in new[]
                     {
                         ($"{shorts[0].Length} characters", shorts, new Vector2(400f, 60f), 0), ($"{longs[0].Length} characters, wrapped", longs, new Vector2(500f, 400f), 0),
                         ("The same with an outline", longs, new Vector2(500f, 400f), 1)
                     })
            {
                var sets = makers.Select(m => Enumerable.Range(0, Labels).Select(_ => m.make(Panel(m.name), 28f, size, style)).ToArray()).ToArray();
                var times = makers.Select(_ => new List<double>()).ToArray();
                Canvas.ForceUpdateCanvases();
                // All three in turns, so that heat and clock speed hit them alike
                for (var round = 0; round < WarmUp + Rounds; round++)
                for (var m = 0; m < makers.Length; m++)
                {
                    var watch = Stopwatch.StartNew();
                    for (var i = 0; i < Labels; i++)
                        sets[m][i](texts[(round * 7 + i) % texts.Length]);
                    Canvas.ForceUpdateCanvases();
                    if (round >= WarmUp)
                        times[m].Add(watch.Elapsed.TotalMilliseconds * 1000.0 / Labels);
                }
                _out.AppendLine($"| {name} | " + string.Join(" | ", times.Select(t => t.Min().ToString("0.0"))) + " |");
                Clear();
            }
            _out.AppendLine();
        }

        // ── Shaping ─────────────────────────────────────────────

        /// <summary>The same as <see cref="Rebuild"/> for MSDF Text alone, with fonts that have more to shape.</summary>
        void Shaping()
        {
            const string english = "Draw five cards when the battle starts. Playing three of one kind in a row doubles your next attack. ";
            const string arabic = "عندما تبدأ المعركة تسحب خمس بطاقات. إذا لعبت ثلاث بطاقات من النوع نفسه تتضاعف قوة هجومك التالي. ";
            _out.AppendLine("Microseconds to set a new text in MSDF Text and build its mesh, by font (wrapped)\n\n| | Characters | MSDF Text |\n|---|---|---|");
            foreach (var (name, font, text) in new[]
                     {
                         ("English, LevelUp: nothing to shape", Msdf, english), ("English, Inter: kerning and contextual forms", Latin, english),
                         ("Arabic, Noto Sans Arabic: joining, ligatures, right to left", Arabic, arabic)
                     })
            {
                if (font == null)
                    continue;
                var texts = Enumerable.Range(0, 400).Select(i => text + i).ToArray();
                var labels = Enumerable.Range(0, Labels).Select(_ =>
                {
                    var t = Add<MsdfText>(Panel(name), new Vector2(500f, 400f));
                    (t.Font, t.FontSize, t.Alignment) = (font, 28f, TextAnchor.MiddleLeft);
                    return t;
                }).ToArray();
                Canvas.ForceUpdateCanvases();
                var times = new List<double>();
                for (var round = 0; round < WarmUp + Rounds; round++)
                {
                    var watch = Stopwatch.StartNew();
                    for (var i = 0; i < Labels; i++)
                        labels[i].Text = texts[(round * 7 + i) % texts.Length];
                    Canvas.ForceUpdateCanvases();
                    if (round >= WarmUp)
                        times.Add(watch.Elapsed.TotalMilliseconds * 1000.0 / Labels);
                }
                _out.AppendLine($"| {name} | {texts[0].Length} | {times.Min():0.0} |");
                Clear();
            }
            _out.AppendLine();
        }

        // ── Draw calls ──────────────────────────────────────────

        IEnumerator Batches()
        {
            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            const int warm = 4;
            // Without a window the player draws nothing by itself
            for (var i = 0; i < warm; i++)
            {
                _camera.Render();
                yield return null;
            }
            (long setPass, long draws) empty = (setPass.LastValue, draws.LastValue);
            _out.AppendLine($"40 labels in 10 outline styles (an empty canvas is taken off)\n\n| | Draw calls | SetPass calls |\n|---|---|---|");
            foreach (var (name, make) in new (string, Maker)[] { ("UI Text", UiText), ("TextMeshPro, a preset for each style", Tmp), ("MSDF Text", MsdfLabel) })
            {
                for (var i = 0; i < 40; i++)
                {
                    var panel = Panel(name);
                    panel.anchoredPosition = new Vector2(-700f + i % 4 * 460f, 480f - i / 4 * 105f);
                    make(panel, 40f, new Vector2(400f, 80f), 1 + i % 10)("Score " + i);
                }
                for (var i = 0; i < warm; i++)
                {
                    _camera.Render();
                    yield return null;
                }
                _out.AppendLine($"| {name} | {draws.LastValue - empty.draws} | {setPass.LastValue - empty.setPass} |");
                Clear();
            }
            _out.AppendLine();
        }

        // ── Drawing on the GPU ──────────────────────────────────

        void Fill()
        {
            _out.AppendLine($"GPU milliseconds for {Layers} screens full of 28 px text at 1920 x 1080 (the fastest of {FillRounds} rounds, an empty canvas is taken off)\n\n| | ms | Screen covered |\n|---|---|---|");
            Maker With(MsdfEffect effect, float glow) => (parent, size, box, style) =>
            {
                var set = MsdfLabel(parent, size, box, style);
                var text = parent.GetComponentInChildren<MsdfText>();
                (text.Effect, text.GlowWidth) = (effect, glow);
                return set;
            };
            Maker Desktop(Material from, int key) => (parent, size, box, style) =>
            {
                var set = Tmp(parent, size, box, style);
                var text = parent.GetComponentInChildren<TextMeshProUGUI>();
                if (!_presets.TryGetValue(key + style, out var material))
                {
                    _presets[key + style] = material = new Material(text.fontSharedMaterial) { shader = from.shader };
                    if (from.IsKeywordEnabled(ShaderUtilities.Keyword_Glow))
                    {
                        material.EnableKeyword(ShaderUtilities.Keyword_Glow);
                        material.SetColor(ShaderUtilities.ID_GlowColor, Color.cyan);
                        material.SetFloat(ShaderUtilities.ID_GlowOuter, 1f);
                    }
                }
                text.fontSharedMaterial = material;
                return set;
            };
            Action<string> Glass(Transform parent, float size, Vector2 box, int style)
            {
                var picture = Add<RawImage>(parent, box);
                picture.enabled = false;
                picture.texture = Texture2D.whiteTexture;
                Add<LiquidGlass>(parent, box).Background = picture;
                return _ => { };
            }
            var cases = new (string name, Maker make, int style)[]
            {
                ("Empty", null, 0), ("UI Text", UiText, 0), ("TextMeshPro, Mobile shader", Tmp, 0), ("TextMeshPro, Distance Field shader", Desktop(TmpDesktop, 100), 0), ("MSDF Text", MsdfLabel, 0),
                ("UI Text, outline", UiText, 1), ("TextMeshPro, Mobile shader, outline", Tmp, 1), ("TextMeshPro, Distance Field shader, outline", Desktop(TmpDesktop, 100), 1),
                ("MSDF Text, outline", MsdfLabel, 1), ("TextMeshPro, Distance Field shader, its own glow", Desktop(TmpGlow, 200), 0), ("MSDF Text, aurora fill", With(MsdfEffect.Aurora, 0f), 0), ("MSDF Text, aurora glow", With(MsdfEffect.Aurora, 3f), 0),
                ("MSDF Text, hologram fill", With(MsdfEffect.Hologram, 0f), 0), ("MSDF Text, hologram glow", With(MsdfEffect.Hologram, 3f), 0), ("Liquid Glass, whole screen", Glass, 0)
            };
            var page = string.Concat(Enumerable.Repeat(Paragraph, 24));
            var groups = cases.Select(c =>
            {
                // A canvas of its own can be turned off and on without building the meshes again
                var group = Panel(c.name);
                var canvas = group.gameObject.AddComponent<Canvas>();
                canvas.additionalShaderChannels = _root.GetComponent<Canvas>().additionalShaderChannels;
                for (var i = 0; i < Layers && c.make != null; i++)
                    c.make(Panel("Layer", group), 28f, new Vector2(1900f, 1060f), c.style)(page);
                return canvas;
            }).ToArray();
            var times = cases.Select(_ => new List<double>()).ToArray();
            var covered = new double[cases.Length];
            for (var round = 0; round < WarmUp + FillRounds; round++)
            for (var i = 0; i < cases.Length; i++)
            {
                for (var k = 0; k < cases.Length; k++)
                    groups[k].enabled = k == i;
                Canvas.ForceUpdateCanvases();
                // The first picture builds the batches, and the others bring the GPU up to its clock speed
                Draw(Repeats);
                var watch = Stopwatch.StartNew();
                Draw(Repeats);
                if (round >= WarmUp)
                    times[i].Add(watch.Elapsed.TotalMilliseconds / Repeats);
                else if (round == 0)
                    covered[i] = Covered();
            }
            for (var i = 1; i < cases.Length; i++)
                _out.AppendLine($"| {cases[i].name} | {times[i].Min() - times[0].Min():0.00} | {covered[i]:0%} |");
        }

        /// <summary>The part of the screen that is not black, to see that all of them draw the same amount.</summary>
        double Covered()
        {
            var active = RenderTexture.active;
            RenderTexture.active = _target;
            var picture = new Texture2D(_target.width, _target.height, TextureFormat.RGBA32, false);
            picture.ReadPixels(new Rect(0f, 0f, _target.width, _target.height), 0, 0);
            RenderTexture.active = active;
            var part = picture.GetPixels32().Average(c => Mathf.Max(c.r, c.g, c.b) > 100 ? 1.0 : 0.0);
            Destroy(picture);
            return part;
        }

        /// <summary>Draws and waits for the GPU.</summary>
        void Draw(int repeats)
        {
            for (var i = 0; i < repeats; i++)
                _camera.Render();
            var active = RenderTexture.active;
            RenderTexture.active = _target;
            _pixel.ReadPixels(new Rect(0f, 0f, 1f, 1f), 0, 0);
            RenderTexture.active = active;
        }

        // ── The three texts ─────────────────────────────────────

        // Style 0 is plain. Every other number is an outline of another color and width

        static Color StyleColor(int style) => Color.HSVToRGB(style * 0.1f % 1f, 0.8f, 0.6f);

        Action<string> UiText(Transform parent, float size, Vector2 box, int style)
        {
            var t = Add<Text>(parent, box);
            t.font = Font;
            t.fontSize = (int)size;
            t.alignment = TextAnchor.MiddleLeft;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            if (style > 0)
            {
                var outline = t.gameObject.AddComponent<Outline>();
                outline.effectColor = StyleColor(style);
                outline.effectDistance = Vector2.one * (1f + style * 0.2f);
            }
            return s => t.text = s;
        }

        readonly Dictionary<int, Material> _presets = new();

        Action<string> Tmp(Transform parent, float size, Vector2 box, int style)
        {
            var t = Add<TextMeshProUGUI>(parent, box);
            t.font = _tmp;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            if (style > 0)
            {
                if (!_presets.TryGetValue(style, out var preset))
                {
                    _presets[style] = preset = new Material(_tmp.material);
                    preset.EnableKeyword(ShaderUtilities.Keyword_Outline);
                    preset.SetColor(ShaderUtilities.ID_OutlineColor, StyleColor(style));
                    preset.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.1f + style * 0.01f);
                }
                t.fontSharedMaterial = preset;
            }
            return s => t.text = s;
        }

        Action<string> MsdfLabel(Transform parent, float size, Vector2 box, int style)
        {
            var t = Add<MsdfText>(parent, box);
            t.Font = Msdf;
            t.FontSize = size;
            t.Alignment = TextAnchor.MiddleLeft;
            if (style > 0)
            {
                t.OutlineColor = StyleColor(style);
                t.OutlineWidth = 1f + style * 0.2f;
            }
            return s => t.Text = s;
        }

        static T Add<T>(Transform parent, Vector2 box) where T : Graphic
        {
            var graphic = new GameObject(typeof(T).Name, typeof(RectTransform)).AddComponent<T>();
            graphic.transform.SetParent(parent, false);
            graphic.rectTransform.sizeDelta = box;
            graphic.color = Color.white;
            return graphic;
        }

        RectTransform Panel(string title, Transform parent = null)
        {
            var panel = (RectTransform)new GameObject(title, typeof(RectTransform)).transform;
            panel.SetParent(parent != null ? parent : _root, false);
            return panel;
        }

        void Clear()
        {
            while (_root.childCount > 0)
                DestroyImmediate(_root.GetChild(0).gameObject);
        }
    }
}
