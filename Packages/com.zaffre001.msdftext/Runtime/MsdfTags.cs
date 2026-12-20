using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Zaffre.UI
{
    /// <summary>How a character looks, as the tags before it say.</summary>
    struct MsdfStyle
    {
        /// <summary>Canvas pixels.</summary>
        public float Size;
        /// <summary>Counts only with HasColor. Otherwise the color of the component is used.</summary>
        public Color32 Color;
        public bool HasColor, Bold, Italic;
        /// <summary>0 to 1, for everything that is drawn of the character.</summary>
        public float Alpha;
        /// <summary>Number of the underlined or struck part, so that two of them in a row are not joined. 0 for none.</summary>
        public int Underline, Strike;
    }

    /// <summary>
    /// Reads the rich text tags of <see cref="MsdfText"/>: b, i, u, s, color, alpha, size, br and noparse. Anything else in angle brackets is plain text.
    /// Holds the open tags of the one text that is being laid out (main thread only).
    /// </summary>
    static class MsdfTags
    {
        const int LongestTag = 64;

        static readonly Stack<(bool has, Color32 color)> Colors = new();
        static readonly Stack<float> Sizes = new();
        static int _bold, _italic, _underline, _strike, _parts;
        static bool _plain;

        public static MsdfStyle Begin(float size)
        {
            Colors.Clear();
            Sizes.Clear();
            _bold = _italic = _underline = _strike = _parts = 0;
            _plain = false;
            return new MsdfStyle { Size = size, Alpha = 1f };
        }

        /// <summary>Reads the tag that starts at text[at]. False if there is none. end is its last character, and br is true for a line break.</summary>
        public static bool TryRead(string text, int at, float baseSize, ref MsdfStyle style, out int end, out bool br)
        {
            br = false;
            end = text.IndexOf('>', at, Math.Min(LongestTag, text.Length - at));
            if (end < at + 2)
                return false;
            var tag = text.AsSpan(at + 1, end - at - 1);
            var close = tag[0] == '/';
            if (close)
                tag = tag[1..];
            if (_plain)
            {
                if (!close || !Is(tag, "noparse"))
                    return false;
                _plain = false;
                return true;
            }

            var value = ReadOnlySpan<char>.Empty;
            var equals = tag.IndexOf('=');
            if (equals >= 0)
            {
                value = tag[(equals + 1)..].Trim().Trim('"');
                tag = tag[..equals].TrimEnd();
            }
            else if (!close && tag.Length > 0 && tag[0] == '#')
            {
                // <#ff8000> is short for <color=#ff8000>
                value = tag;
                tag = "color";
            }
            if (close != value.IsEmpty && !IsSwitch(tag) || IsSwitch(tag) && !value.IsEmpty)
                return false;

            if (Is(tag, "b"))
                style.Bold = Count(ref _bold, close) > 0;
            else if (Is(tag, "i"))
                style.Italic = Count(ref _italic, close) > 0;
            else if (Is(tag, "u"))
                style.Underline = Part(ref _underline, close, style.Underline);
            else if (Is(tag, "s"))
                style.Strike = Part(ref _strike, close, style.Strike);
            else if (Is(tag, "br") && !close)
                br = true;
            else if (Is(tag, "noparse"))
                _plain = !close;
            else if (Is(tag, "color"))
                return close ? CloseColor(ref style) : OpenColor(value, ref style);
            else if (Is(tag, "size"))
                return close ? CloseSize(ref style) : OpenSize(value, baseSize, ref style);
            else if (Is(tag, "alpha"))
                return SetAlpha(close, value, ref style);
            else
                return false;
            return true;
        }

        static bool Is(ReadOnlySpan<char> tag, string name) => tag.Equals(name.AsSpan(), StringComparison.OrdinalIgnoreCase);

        /// <summary>Tags that take no value.</summary>
        static bool IsSwitch(ReadOnlySpan<char> tag) => Is(tag, "b") || Is(tag, "i") || Is(tag, "u") || Is(tag, "s") || Is(tag, "br") || Is(tag, "noparse");

        static int Count(ref int open, bool close) => open = Math.Max(0, open + (close ? -1 : 1));

        static int Part(ref int open, bool close, int part)
        {
            var before = open;
            return Count(ref open, close) == 0 ? 0 : before == 0 ? ++_parts : part;
        }

        static bool OpenColor(ReadOnlySpan<char> value, ref MsdfStyle style)
        {
            if (!TryColor(value, out var color))
                return false;
            Colors.Push((style.HasColor, style.Color));
            (style.HasColor, style.Color) = (true, color);
            return true;
        }

        static bool CloseColor(ref MsdfStyle style)
        {
            if (Colors.Count > 0)
                (style.HasColor, style.Color) = Colors.Pop();
            return true;
        }

        /// <summary>A size in canvas pixels (40), a change (+10, -10) or a part of the size of the component (150%).</summary>
        static bool OpenSize(ReadOnlySpan<char> value, float baseSize, ref MsdfStyle style)
        {
            var percent = value[^1] == '%';
            if (!float.TryParse(percent ? value[..^1] : value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                return false;
            Sizes.Push(style.Size);
            style.Size = Mathf.Max(1f, percent ? baseSize * number * 0.01f : value[0] is '+' or '-' ? baseSize + number : number);
            return true;
        }

        static bool CloseSize(ref MsdfStyle style)
        {
            if (Sizes.Count > 0)
                style.Size = Sizes.Pop();
            return true;
        }

        static bool SetAlpha(bool close, ReadOnlySpan<char> value, ref MsdfStyle style)
        {
            if (close)
                style.Alpha = 1f;
            else if (value.Length == 3 && value[0] == '#' && Hex(value[1]) is >= 0 and var high && Hex(value[2]) is >= 0 and var low)
                style.Alpha = (high * 16 + low) / 255f;
            else
                return false;
            return true;
        }

        /// <summary>#RGB, #RGBA, #RRGGBB, #RRGGBBAA, or a name that Unity knows (red, orange ...).</summary>
        static bool TryColor(ReadOnlySpan<char> value, out Color32 color)
        {
            color = default;
            if (value[0] != '#')
            {
                // Unity would also take hexadecimal digits without the # sign
                foreach (var c in value)
                    if (!char.IsLetter(c))
                        return false;
                if (!ColorUtility.TryParseHtmlString(value.ToString(), out var named))
                    return false;
                color = named;
                return true;
            }
            var digits = value[1..];
            if (digits.Length is not (3 or 4 or 6 or 8))
                return false;
            var wide = digits.Length >= 6;
            Span<byte> parts = stackalloc byte[4] { 0, 0, 0, 255 };
            for (var i = 0; i < digits.Length / (wide ? 2 : 1); i++)
            {
                int high = Hex(digits[wide ? i * 2 : i]), low = Hex(digits[wide ? i * 2 + 1 : i]);
                if (high < 0 || low < 0)
                    return false;
                parts[i] = (byte)(high * 16 + low);
            }
            color = new Color32(parts[0], parts[1], parts[2], parts[3]);
            return true;
        }

        static int Hex(char c) => c switch
        {
            >= '0' and <= '9' => c - '0',
            >= 'a' and <= 'f' => c - 'a' + 10,
            >= 'A' and <= 'F' => c - 'A' + 10,
            _ => -1,
        };
    }
}
