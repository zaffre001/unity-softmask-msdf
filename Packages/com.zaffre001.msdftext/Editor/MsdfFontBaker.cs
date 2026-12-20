using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Zaffre.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Zaffre.UI.EditorTools
{
    /// <summary>
    /// Bakes a font file into a distance field font (<see cref="MsdfFont"/>). Runs inside Unity, without any other tool.
    /// The atlas is a PNG with the same name beside the asset. The material is inside the asset.
    /// <code>
    /// Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine
    ///       -font "Assets/.../Font.otf[;...]" [-em 52] [-range 10] [-charset Ascii,Hangul2350|None] [-extra characters] [-uncompressed] [-fallback Assets/.../Font.otf]
    /// </code>
    /// </summary>
    public static class MsdfFontBaker
    {
        const string MenuPath = "Assets/Create/MSDF Font";
        const int MaxAtlas = 8192;

        sealed class Cell
        {
            public int Glyph, W, H, X, Y;
            public V2 Translate;
            public float[] Field;
        }

        [MenuItem(MenuPath, true)]
        static bool CanCreate() => Selection.activeObject is Font;

        [MenuItem(MenuPath)]
        static void CreateFromSelection()
        {
            foreach (var font in Selection.GetFiltered<Font>(SelectionMode.Assets))
                Selection.activeObject = CreateAndBake(AssetDatabase.GetAssetPath(font), null);
        }

        public static void RunFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string key)
            {
                var at = Array.IndexOf(args, key);
                return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
            }
            foreach (var path in (Arg("-font") ?? throw new ArgumentException("-font needs the path of a font file.")).Split(';'))
                CreateAndBake(path, (asset, settings) =>
                {
                    if (Arg("-em") is { } em) settings.emSize = int.Parse(em);
                    if (Arg("-range") is { } range) settings.range = int.Parse(range);
                    if (Arg("-charset") is { } charset) settings.charset = charset == "None" ? 0 : Enum.Parse<MsdfCharset>(charset);
                    if (Arg("-extra") is { } extra) settings.extra = extra;
                    if (args.Contains("-uncompressed")) settings.compress = false;
                    if (Arg("-fallback") is { } fallback) asset.Fallback = AssetDatabase.LoadAssetAtPath<Font>(fallback);
                });
        }

        /// <summary>Makes 'Name MSDF.asset' beside the font file (or takes the one that is there) and bakes it.</summary>
        public static MsdfFont CreateAndBake(string fontPath, Action<MsdfFont, MsdfFont.BakeSettings> configure)
        {
            var path = $"{Path.GetDirectoryName(fontPath)}/{Path.GetFileNameWithoutExtension(fontPath)} MSDF.asset".Replace('\\', '/');
            var asset = AssetDatabase.LoadAssetAtPath<MsdfFont>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<MsdfFont>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.Bake.fontGuid = AssetDatabase.AssetPathToGUID(fontPath);
            if (asset.Fallback == null)
                asset.Fallback = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            configure?.Invoke(asset, asset.Bake);
            Bake(asset);
            return asset;
        }

        public static void Bake(MsdfFont asset)
        {
            var settings = asset.Bake;
            var fontPath = AssetDatabase.GUIDToAssetPath(settings.fontGuid);
            if (string.IsNullOrEmpty(fontPath) || !File.Exists(fontPath))
                throw new FileNotFoundException($"[MsdfFont] The font file for '{asset.name}' was not found.");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var font = new SfntFont(File.ReadAllBytes(fontPath));
                float em = settings.emSize, range = settings.range;
                var scale = (double)em / font.UnitsPerEm;

                // Characters to glyphs. Characters that share a glyph share a cell
                var chars = new List<(int unicode, int glyph)>();
                var missing = new List<int>();
                foreach (var c in MsdfCharsets.Collect(settings.charset, settings.extra))
                {
                    var g = font.GlyphIndex(c);
                    if (g != 0)
                        chars.Add((c, g));
                    else
                        missing.Add(c);
                }
                // Glyphs that the layout tables make of these (ligatures, forms of Arabic letters, alternates) are baked too
                byte[] gsub = font.Table("GSUB"), gpos = font.Table("GPOS"), gdef = font.Table("GDEF");
                var layout = gsub != null || gpos != null || gdef != null ? new OtLayout(gsub, gpos, gdef, font.UnitsPerEm) : null;
                var ids = chars.Select(c => c.glyph).ToHashSet();
                var made = ids.Count;
                layout?.Close(ids);
                made = ids.Count - made;
                var cells = ids.Where(g => g > 0 && g < font.GlyphCount).OrderBy(g => g).Select(g => new Cell { Glyph = g }).ToArray();

                const int chunk = 256;
                for (var from = 0; from < cells.Length; from += chunk)
                {
                    EditorUtility.DisplayProgressBar("Baking MSDF font", $"{asset.name}: {from} / {cells.Length}", (float)from / cells.Length);
                    Parallel.For(from, Math.Min(from + chunk, cells.Length), i => Draw(font, cells[i], scale, range, !settings.compress));
                }

                // A character with an empty picture (common in unfinished Korean fonts) counts as missing, so that the fallback draws it
                var blank = cells.Where(c => c.Field == null).Select(c => c.Glyph).ToHashSet();
                missing.AddRange(chars.Where(c => blank.Contains(c.glyph) && !IsEmptyByRight(c.unicode)).Select(c => c.unicode));
                chars.RemoveAll(c => blank.Contains(c.glyph) && !IsEmptyByRight(c.unicode));
                // Empty glyphs stay if a character that is empty by right has them, or the layout tables may make them
                var kept = chars.Select(c => c.glyph).ToHashSet();
                var dropped = missing.Select(font.GlyphIndex).Where(g => g != 0 && !kept.Contains(g)).ToHashSet();
                var records = cells.Where(c => !(c.Field == null && dropped.Contains(c.Glyph))).ToArray();

                var drawn = cells.Where(c => c.Field != null).ToArray();
                var (w, h) = Pack(drawn);
                var atlas = SaveAtlas(asset, drawn, w, h);
                var material = ReplaceMaterial(asset, atlas, range, settings.compress);
                var unit = 1.0 / font.UnitsPerEm;
                var recordOf = records.Select((c, i) => (c.Glyph, i)).ToDictionary(r => r.Glyph, r => r.i);
                var glyphIds = records.Select(c => c.Glyph).ToArray();
                // Fonts with a kern feature in GPOS are kerned by it while text is shaped. The others get a table of pairs
                var legacy = layout == null || !layout.Has(true, OtLayout.Kern);
                asset.SetBaked(atlas, material, em, range, (float)(font.Ascender * unit), (float)(font.Descender * unit),
                    (float)((font.Ascender - font.Descender + font.LineGap) * unit),
                    records.Select(c => ToGlyph(c.Glyph, font.Advance(c.Glyph) * unit, c, scale, em, w, h)).ToArray(),
                    legacy ? Kerning(font, glyphIds) : new MsdfFont.KerningTable(),
                    chars.Select(c => c.unicode).ToArray(), chars.Select(c => recordOf[c.glyph]).ToArray(), font.UnitsPerEm, gsub, gpos, gdef);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                foreach (var text in Object.FindObjectsByType<MsdfText>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (text.Font == asset)
                        text.SetAllDirty();

                Debug.Log($"[MsdfFont] {asset.name}: {chars.Count} characters, {records.Length} glyphs ({made} made by the font from others), atlas {Describe(atlas)}, {(asset.HasKerning ? "kerning" : "no kerning")}, {watch.Elapsed.TotalSeconds:0.0} s" +
                          (missing.Count > 0 ? $"\n{missing.Count} characters are missing or empty in the font and left to the fallback: {string.Concat(missing.Take(60).Select(char.ConvertFromUtf32))}" : ""),
                    asset);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void Draw(SfntFont font, Cell cell, double scale, double range, bool corners)
        {
            var shape = font.Outline(cell.Glyph);
            if (shape.IsEmpty)
                return;
            shape.Normalize();
            shape.FixWinding();
            shape.ColorEdges();
            var b = shape.GetBounds();
            cell.W = (int)Math.Ceiling((b.R - b.L) * scale + range) + 1;
            cell.H = (int)Math.Ceiling((b.T - b.B) * scale + range) + 1;
            cell.Translate = new V2(cell.W * .5 / scale - (b.L + b.R) * .5, cell.H * .5 / scale - (b.B + b.T) * .5);
            cell.Field = MsdfGenerator.Generate(shape, cell.W, cell.H, scale, cell.Translate, range);
            Merge(cell, corners ? shape : null, scale);
        }

        /// <summary>
        /// Merges the three channels into the true distance (A). With corners, the texels around the corners of that shape keep their channels
        /// (the only place where they need to differ). Away from corners it is the true distance, so outlines get round corners.
        /// For compressed atlases the corners are merged too: channels that differ ruin each other in block compression, and for the same size
        /// a single distance gives a more exact outline (with ASTC 5x5, 0.38% of the area is wrong instead of 0.53%; a different character per channel is worse still).
        /// </summary>
        static void Merge(Cell cell, Shape corners, double scale)
        {
            var keep = new bool[cell.W * cell.H];
            foreach (var contour in corners?.Contours ?? new List<Contour>())
                for (var i = 0; i < contour.Edges.Count; i++)
                {
                    var edge = contour.Edges[i];
                    if (edge.Color == contour.Edges[(i + contour.Edges.Count - 1) % contour.Edges.Count].Color)
                        continue;
                    // Texels whose center is within 1 texel of the corner in x and y
                    double cx = (edge.P0.X + cell.Translate.X) * scale - .5, cy = (edge.P0.Y + cell.Translate.Y) * scale - .5;
                    for (var y = Math.Max(0, (int)Math.Ceiling(cy - 1)); y <= Math.Min(cell.H - 1, (int)Math.Floor(cy + 1)); y++)
                    for (var x = Math.Max(0, (int)Math.Ceiling(cx - 1)); x <= Math.Min(cell.W - 1, (int)Math.Floor(cx + 1)); x++)
                        keep[y * cell.W + x] = true;
                }
            for (var i = 0; i < keep.Length; i++)
                if (!keep[i])
                    cell.Field[i * 4] = cell.Field[i * 4 + 1] = cell.Field[i * 4 + 2] = cell.Field[i * 4 + 3];
        }

        /// <summary>
        /// Kerning between all baked glyphs, with those that kern alike put in one class. A table of pairs would get huge for Korean and Chinese.
        /// </summary>
        static MsdfFont.KerningTable Kerning(SfntFont font, int[] glyphs)
        {
            var (first, second) = font.KernedGlyphs();
            first.IntersectWith(glyphs);
            second.IntersectWith(glyphs);
            int[] rows = first.ToArray(), columns = second.ToArray();

            // Glyphs with the same values against all others get the same class. Strings stand in for arrays of shorts, to compare them by content
            var lines = new string[rows.Length];
            Parallel.For(0, rows.Length, i => lines[i] = string.Create(columns.Length, rows[i], (line, glyph) =>
            {
                for (var k = 0; k < line.Length; k++)
                    line[k] = (char)(short)Math.Clamp(font.Kerning(glyph, columns[k]), short.MinValue, short.MaxValue);
            }));
            var byRow = Group(rows, lines, out var kept);
            var byColumn = Group(columns, columns.Select((_, k) => string.Create(kept.Count, k, (line, at) =>
            {
                for (var i = 0; i < line.Length; i++)
                    line[i] = kept[i][at];
            })).ToArray(), out var values);

            var table = new MsdfFont.KerningTable { Columns = values.Count, Unit = 1f / font.UnitsPerEm };
            if (values.Count == 0)
                return table;
            table.First = glyphs.Select(g => byRow.GetValueOrDefault(g)).ToArray();
            table.Second = glyphs.Select(g => byColumn.GetValueOrDefault(g)).ToArray();
            table.Values = new short[kept.Count * values.Count];
            for (var i = 0; i < table.Values.Length; i++)
                table.Values[i] = (short)values[i % values.Count][i / values.Count];
            return table;
        }

        /// <summary>Numbers the different lines from 1. Lines of only zeros are 0 and not kept.</summary>
        static Dictionary<int, ushort> Group(int[] glyphs, string[] lines, out List<string> kept)
        {
            kept = new List<string>();
            var classes = new Dictionary<string, ushort>(StringComparer.Ordinal);
            var byGlyph = new Dictionary<int, ushort>();
            for (var i = 0; i < glyphs.Length; i++)
            {
                if (lines[i].All(c => c == 0))
                    continue;
                if (!classes.TryGetValue(lines[i], out var number))
                {
                    kept.Add(lines[i]);
                    classes[lines[i]] = number = checked((ushort)kept.Count);
                }
                byGlyph[glyphs[i]] = number;
            }
            return byGlyph;
        }

        /// <summary>Characters that have nothing to draw by right: spaces, joiners, marks of direction.</summary>
        static bool IsEmptyByRight(int c) => MsdfFallback.IsSpace(c) || MsdfScripts.IsIgnorable(c);

        /// <summary>The outer half texel of a cell is not used, so that texels of neighbors do not mix in.</summary>
        static MsdfFont.Glyph ToGlyph(int id, double advance, Cell cell, double scale, float em, int w, int h)
        {
            var glyph = new MsdfFont.Glyph { Id = id, Advance = (float)advance };
            if (cell.Field == null)
                return glyph;
            // Where the origin of the font units is in the cell (texels)
            double ox = cell.Translate.X * scale, oy = cell.Translate.Y * scale;
            glyph.Plane = new Rect((float)((.5 - ox) / em), (float)((.5 - oy) / em), (cell.W - 1) / em, (cell.H - 1) / em);
            glyph.Uv = new Rect((cell.X + .5f) / w, (cell.Y + .5f) / h, (cell.W - 1f) / w, (cell.H - 1f) / h);
            return glyph;
        }

        /// <summary>Fills rows from the tallest cell down. Takes the first width for which the height does not exceed it (multiples of 4, for block compression).</summary>
        static (int w, int h) Pack(Cell[] cells)
        {
            var order = cells.OrderByDescending(c => c.H).ThenByDescending(c => c.W).ThenBy(c => c.Glyph).ToArray();
            for (var w = 128; w <= MaxAtlas; w += 64)
            {
                var h = Shelve(order, w);
                if (h <= w)
                    return (w, Math.Max(4, (h + 3) / 4 * 4));
            }
            throw new InvalidOperationException($"The characters do not fit in a {MaxAtlas}x{MaxAtlas} atlas. Use a smaller em size or fewer characters.");
        }

        /// <summary>Height when filled at width w (the maximum value if a cell is wider than that).</summary>
        static int Shelve(Cell[] order, int w)
        {
            int x = 0, y = 0, shelf = 0;
            foreach (var cell in order)
            {
                if (cell.W > w)
                    return int.MaxValue;
                if (x + cell.W > w)
                {
                    x = 0;
                    y += shelf;
                    shelf = 0;
                }
                cell.X = x;
                cell.Y = y;
                x += cell.W;
                shelf = Math.Max(shelf, cell.H);
            }
            return y + shelf;
        }

        static Texture2D SaveAtlas(MsdfFont asset, Cell[] cells, int w, int h)
        {
            var pixels = new byte[w * h * 3];
            Parallel.ForEach(cells, cell =>
            {
                for (var y = 0; y < cell.H; y++)
                for (var x = 0; x < cell.W; x++)
                for (var k = 0; k < 3; k++)
                    pixels[((cell.Y + y) * w + cell.X + x) * 3 + k] =
                        (byte)Math.Clamp((int)Math.Round(cell.Field[(y * cell.W + x) * 4 + k] * 255f), 0, 255);
            });
            var texture = new Texture2D(w, h, TextureFormat.RGB24, false, true);
            texture.LoadRawTextureData(pixels);
            var png = texture.EncodeToPNG();
            Object.DestroyImmediate(texture);

            var path = Path.ChangeExtension(AssetDatabase.GetAssetPath(asset), ".png");
            File.WriteAllBytes(path, png);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(path);
                importer = (TextureImporter)AssetImporter.GetAtPath(path);
            }
            // These are distances, not colors: sRGB decoding or resizing would break the text
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 0;
            // On the GPU only, without a copy in main memory (readable would double the memory)
            importer.isReadable = false;

            var compress = asset.Bake.compress;
            void Platform(TextureImporterPlatformSettings settings, TextureImporterFormat format, bool overridden)
            {
                settings.overridden = overridden;
                settings.maxTextureSize = MaxAtlas;
                settings.format = compress ? format : TextureImporterFormat.RGBA32;
                settings.textureCompression = compress ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
                settings.compressionQuality = 100;
                importer.SetPlatformTextureSettings(settings);
            }
            Platform(importer.GetDefaultPlatformTextureSettings(), TextureImporterFormat.Automatic, false);
            Platform(importer.GetPlatformTextureSettings("Standalone"), TextureImporterFormat.BC4, true);
            Platform(importer.GetPlatformTextureSettings("Android"), TextureImporterFormat.ASTC_6x6, true);
            Platform(importer.GetPlatformTextureSettings("iPhone"), TextureImporterFormat.ASTC_6x6, true);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// Swaps in a new material. Soft masks keep copies per original material, so changing values in place would leave the copies in open scenes with those of the old atlas.
        /// </summary>
        static Material ReplaceMaterial(MsdfFont asset, Texture2D atlas, float range, bool single)
        {
            var shader = Shader.Find("Zaffre/UI/MsdfText");
            if (shader == null)
                throw new FileNotFoundException("[MsdfFont] The shader Zaffre/UI/MsdfText is missing.");
            if (asset.Material != null)
            {
                var old = asset.Material;
                AssetDatabase.RemoveObjectFromAsset(old);
                Object.DestroyImmediate(old, true);
            }
            var material = new Material(shader) { name = asset.name };
            material.mainTexture = atlas;
            material.SetVector("_MsdfInfo", new Vector4(atlas.width, atlas.height, range, single ? 1f : 0f));
            AssetDatabase.AddObjectToAsset(material, asset);
            return material;
        }

        /// <summary>Size on the platform that is selected now.</summary>
        public static string Describe(Texture2D atlas) =>
            $"{atlas.width}×{atlas.height} {atlas.format} {GraphicsFormatUtility.ComputeMipmapSize(atlas.width, atlas.height, atlas.graphicsFormat) / 1048576f:0.0}MB";
    }

    [CustomEditor(typeof(MsdfFont))]
    sealed class MsdfFontEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var asset = (MsdfFont)target;
            serializedObject.Update();
            var bake = serializedObject.FindProperty("bake");
            var guid = bake.FindPropertyRelative("fontGuid");
            var font = AssetDatabase.LoadAssetAtPath<Font>(AssetDatabase.GUIDToAssetPath(guid.stringValue));
            var picked = (Font)EditorGUILayout.ObjectField("Font file", font, typeof(Font), false);
            if (picked != font)
                guid.stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(picked));
            EditorGUILayout.PropertyField(bake.FindPropertyRelative("emSize"), new GUIContent("Em size (texels)"));
            EditorGUILayout.PropertyField(bake.FindPropertyRelative("range"), new GUIContent("Distance range (texels)"));
            EditorGUILayout.PropertyField(bake.FindPropertyRelative("charset"), new GUIContent("Character sets"));
            EditorGUILayout.PropertyField(bake.FindPropertyRelative("extra"), new GUIContent("More characters"));
            EditorGUILayout.PropertyField(bake.FindPropertyRelative("compress"), new GUIContent("Compress"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("fallback"), new GUIContent("Fallback font"));
            serializedObject.ApplyModifiedProperties();

            var settings = asset.Bake;
            EditorGUILayout.HelpBox($"Outlines can reach {50f * settings.range / settings.emSize:0.#}% of the font size.", MessageType.None);
            using (new EditorGUI.DisabledScope(picked == null))
                if (GUILayout.Button("Bake", GUILayout.Height(28)))
                {
                    MsdfFontBaker.Bake(asset);
                    GUIUtility.ExitGUI();
                }
            if (asset.Atlas == null)
                return;
            EditorGUILayout.LabelField("Baked", $"{asset.CharacterCount} characters, {asset.GlyphCount} glyphs, atlas {MsdfFontBaker.Describe(asset.Atlas)}");
            EditorGUILayout.LabelField("Kerning", asset.HasKerning ? "Yes" : "None in the font file, or baked before it was supported");
            EditorGUILayout.LabelField("Shaping", asset.CanShape ? "Ligatures, joined letters and marks, as the font says" : "None: bake again to shape text");
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Atlas", asset.Atlas, typeof(Texture2D), false);
        }
    }
}
