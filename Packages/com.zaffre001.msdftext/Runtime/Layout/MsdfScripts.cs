using System.Globalization;

namespace Zaffre.UI
{
    /// <summary>
    /// What the shaper needs to know of characters: their script, how Arabic letters join, the presentation forms that stand in for the font's own
    /// forms when a letter comes from a device font, Thai SARA AM, and where lines may break.
    /// </summary>
    static class MsdfScripts
    {
        public const byte Common = 0, Inherited = 1, Latin = 2, Greek = 3, Cyrillic = 4, Hebrew = 5, Arabic = 6, Thai = 7, Lao = 8, Hangul = 9, Kana = 10,
            Han = 11, Other = 12;

        static readonly uint[] Tags = System.Array.ConvertAll(
            new[] { "DFLT", "DFLT", "latn", "grek", "cyrl", "hebr", "arab", "thai", "lao ", "hang", "kana", "hani", "DFLT" }, OtLayout.Tag);

        public static uint TagOf(byte script) => Tags[script];

        public static byte ScriptOf(int c)
        {
            if (c < 0x80)
                return c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' ? Latin : Common;
            var category = MsdfBidi.Category(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
                return Inherited;
            var letter = category is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or
                UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.DecimalDigitNumber;
            return c switch
            {
                >= 0x0590 and <= 0x05FF or >= 0xFB1D and <= 0xFB4F => Hebrew,
                >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0x0870 and <= 0x08FF or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF =>
                    letter ? Arabic : Common,
                >= 0x0E00 and <= 0x0E7F => letter ? Thai : Common,
                >= 0x0E80 and <= 0x0EFF => letter ? Lao : Common,
                _ when !letter => Common,
                <= 0x024F or >= 0x1E00 and <= 0x1EFF or >= 0x2C60 and <= 0x2C7F or >= 0xA720 and <= 0xA7FF or >= 0xFF21 and <= 0xFF5A => Latin,
                >= 0x0370 and <= 0x03FF or >= 0x1F00 and <= 0x1FFF => Greek,
                >= 0x0400 and <= 0x052F or >= 0x1C80 and <= 0x1C8F or >= 0x2DE0 and <= 0x2DFF or >= 0xA640 and <= 0xA69F => Cyrillic,
                >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F or >= 0xA960 and <= 0xA97F or >= 0xAC00 and <= 0xD7FF => Hangul,
                >= 0x3040 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9F => Kana,
                >= 0x2E80 and <= 0x2FDF or 0x3005 or 0x3007 or >= 0x3021 and <= 0x3029 or >= 0x3038 and <= 0x303B or >= 0x3400 and <= 0x4DBF or
                    >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x3FFFF => Han,
                _ => Other,
            };
        }

        // ── Arabic ──────────────────────────────────────────────────

        public const byte NoForm = 0, Isolated = 1, Final = 2, Medial = 3, Initial = 4;

        /// <summary>How a character joins its neighbors (ArabicShaping.txt): U none, R only the one before it, D both, C joins both and has no forms, T transparent.</summary>
        public static char Joining(int c)
        {
            switch (c)
            {
                case 0x200D or 0x0640 or 0x07FA:
                    return 'C';
                case 0x200C:
                    return 'U';
            }
            if (c >= 0x0300 && MsdfBidi.Category(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format)
                return 'T';
            return c switch
            {
                0x0622 or 0x0623 or 0x0624 or 0x0625 or 0x0627 or 0x0629 or >= 0x062F and <= 0x0632 or 0x0648 or >= 0x0671 and <= 0x0673 or
                    >= 0x0675 and <= 0x0677 or >= 0x0688 and <= 0x0699 or 0x06C0 or >= 0x06C3 and <= 0x06CB or 0x06CD or 0x06CF or 0x06D2 or 0x06D3 or
                    0x06D5 or 0x06EE or 0x06EF or >= 0x0759 and <= 0x075B or 0x076B or 0x076C or 0x0771 or 0x0773 or 0x0774 or 0x0778 or 0x0779 or
                    >= 0x08AA and <= 0x08AC or 0x08AE or 0x08B1 or 0x08B2 or 0x08B9 => 'R',
                0x0620 or 0x0626 or 0x0628 or >= 0x062A and <= 0x062E or >= 0x0633 and <= 0x063F or >= 0x0641 and <= 0x0647 or 0x0649 or 0x064A or
                    0x066E or 0x066F or >= 0x0678 and <= 0x0687 or >= 0x069A and <= 0x06BF or 0x06C1 or 0x06C2 or 0x06CC or 0x06CE or 0x06D0 or 0x06D1 or
                    >= 0x06FA and <= 0x06FC or 0x06FF or >= 0x0750 and <= 0x077F or >= 0x08A0 and <= 0x08C8 or >= 0x07CA and <= 0x07EA => 'D',
                _ => 'U',
            };
        }

        /// <summary>The isolated form of a letter in the presentation forms (the others follow it: final, initial, medial), else 0.</summary>
        static int Presentation(int c) => c switch
        {
            0x0621 => 0xFE80, 0x0622 => 0xFE81, 0x0623 => 0xFE83, 0x0624 => 0xFE85, 0x0625 => 0xFE87, 0x0626 => 0xFE89, 0x0627 => 0xFE8D, 0x0628 => 0xFE8F,
            0x0629 => 0xFE93, 0x062A => 0xFE95, 0x062B => 0xFE99, 0x062C => 0xFE9D, 0x062D => 0xFEA1, 0x062E => 0xFEA5, 0x062F => 0xFEA9, 0x0630 => 0xFEAB,
            0x0631 => 0xFEAD, 0x0632 => 0xFEAF, 0x0633 => 0xFEB1, 0x0634 => 0xFEB5, 0x0635 => 0xFEB9, 0x0636 => 0xFEBD, 0x0637 => 0xFEC1, 0x0638 => 0xFEC5,
            0x0639 => 0xFEC9, 0x063A => 0xFECD, 0x0641 => 0xFED1, 0x0642 => 0xFED5, 0x0643 => 0xFED9, 0x0644 => 0xFEDD, 0x0645 => 0xFEE1, 0x0646 => 0xFEE5,
            0x0647 => 0xFEE9, 0x0648 => 0xFEED, 0x064A => 0xFEF1,
            0x0671 => 0xFB50, 0x0679 => 0xFB66, 0x067E => 0xFB56, 0x0686 => 0xFB7A, 0x0688 => 0xFB88, 0x0691 => 0xFB8C, 0x0698 => 0xFB8A, 0x06A9 => 0xFB8E,
            0x06AF => 0xFB92, 0x06BE => 0xFBAA, 0x06C1 => 0xFBA6, 0x06CC => 0xFBFC, 0x06D2 => 0xFBAE, 0x06D3 => 0xFBB0,
            _ => 0,
        };

        /// <summary>The letter in its form, as a presentation form that device fonts have. The letter itself if there is none.</summary>
        public static int PresentationForm(int c, byte form)
        {
            if (form == NoForm)
                return c;
            // ALEF MAKSURA joins on both sides, but its initial and medial forms are elsewhere
            if (c == 0x0649)
                return form switch { Isolated => 0xFEEF, Final => 0xFEF0, Initial => 0xFBE8, _ => 0xFBE9 };
            var isolated = Presentation(c);
            if (isolated == 0)
                return c;
            var step = form switch { Final => 1, Initial => 2, Medial => 3, _ => 0 };
            // Letters that join only the one before them have two forms
            return Joining(c) == 'D' || step <= 1 ? isolated + step : isolated + 1;
        }

        /// <summary>LAM followed by an ALEF: the presentation form of both together (isolated when LAM starts the word, final when it does not), else 0.</summary>
        public static int LamAlef(int alef, byte lamForm)
        {
            var isolated = alef switch { 0x0622 => 0xFEF5, 0x0623 => 0xFEF7, 0x0625 => 0xFEF9, 0x0627 => 0xFEFB, _ => 0 };
            return isolated == 0 ? 0 : lamForm == Medial ? isolated + 1 : isolated;
        }

        // ── Thai and Lao ────────────────────────────────────────────

        /// <summary>SARA AM (and the same sign in Lao) is NIKHAHIT and SARA AA: the shaper splits it as HarfBuzz does.</summary>
        public static bool IsSaraAm(int c) => (c & ~0x80) == 0x0E33;

        public static int Nikhahit(int saraAm) => saraAm - 0x0E33 + 0x0E4D;

        /// <summary>Marks above a Thai or Lao letter that NIKHAHIT moves in front of.</summary>
        public static bool IsAboveMark(int c) => (c & ~0x80) is >= 0x0E34 and <= 0x0E37 or >= 0x0E47 and <= 0x0E4E or 0x0E31 or 0x0E3B;

        // ── Line breaks ─────────────────────────────────────────────

        // Signs that may not start a line, and signs that may not end one
        const string NoLineStart = ".,!?:;)]}>%~…·‼⁇⁈⁉°′″℃‰、。，．！？：；）］｝〉》」』】〕〗〙〟’”»›、・ー々〻ゝゞヽヾ゛゜" +
                                   "ぁぃぅぇぉっゃゅょゎゕゖァィゥェォッャュョヮヵヶㇰㇱㇲㇳㇴㇵㇶㇷㇸㇹㇺㇻㇼㇽㇾㇿ" + "ฯๆ" + "،؛؟";
        const string NoLineEnd = "([{<（［｛〈《「『【〔〖〘〝‘“«‹$£¥€₩" + "เแโใไ" + "ເແໂໃໄ";

        public static bool IsSpace(int c) => c is ' ' or '\t' or 0x3000 or 0x1680 or >= 0x2000 and <= 0x200A or 0x205F;

        /// <summary>Signs that belong to the one before them: no line breaks before them, not even inside a word that is too long.</summary>
        public static bool IsGlued(int c, int before)
        {
            if (before == 0x200D || c is 0x200D or >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF or >= 0x1F3FB and <= 0x1F3FF)
                return true;
            // Thai and Lao vowels that follow their consonant
            if (c is 0x0E30 or 0x0E32 or 0x0E33 or 0x0E45 or 0x0EB0 or 0x0EB2 or 0x0EB3)
                return true;
            // Hangul jamo that make up one syllable
            if (c is >= 0x1160 and <= 0x11FF)
                return true;
            return c >= 0x0300 && MsdfBidi.Category(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
        }

        // The same for ASCII, as bits
        static readonly ulong NoStartLow = Bits(NoLineStart, 0), NoStartHigh = Bits(NoLineStart, 64), NoEndLow = Bits(NoLineEnd, 0), NoEndHigh = Bits(NoLineEnd, 64);

        static ulong Bits(string list, int from)
        {
            var bits = 0UL;
            foreach (var c in list)
                if (c >= from && c < from + 64)
                    bits |= 1UL << (c - from);
            return bits;
        }

        /// <summary>Whether c is in the list. Letters of most scripts are not looked for.</summary>
        static bool In(string list, ulong low, ulong high, int c)
        {
            if (c < 0x80)
                return ((c < 64 ? low >> c : high >> (c - 64)) & 1) != 0;
            return c is < 0x0700 or >= 0x0E00 and < 0x0F00 or >= 0x2000 and < 0x2110 or >= 0x3000 and < 0x3200 or >= 0xFF00 and < 0xFF70 &&
                   list.IndexOf((char)c) >= 0;
        }

        public static bool CannotStartLine(int c) => In(NoLineStart, NoStartLow, NoStartHigh, c);

        public static bool CannotEndLine(int c) => In(NoLineEnd, NoEndLow, NoEndHigh, c);

        /// <summary>Chinese and Japanese, which have no spaces between words: lines may break between any two of them.</summary>
        static bool IsIdeographic(int c) => c is >= 0x2E80 and <= 0x2FFF or >= 0x3001 and <= 0x303F or >= 0x3040 and <= 0x31FF or >= 0x3400 and <= 0x4DBF or
            >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0xFF01 and <= 0xFF60 or >= 0xFF66 and <= 0xFF9F or >= 0x20000 and <= 0x3FFFF;

        static bool IsHangul(int c) => c is >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F or >= 0xAC00 and <= 0xD7AF;

        static bool IsLetter(int c) => c < 0x10000 && char.IsLetter((char)c);

        /// <summary>
        /// May a line break between before and c? beforeBefore is the one before that (0 at the start). Breaks come after spaces and U+200B, after a hyphen
        /// inside a word, and between Chinese and Japanese characters (with keepHangul false, between Korean ones too), but not where a sign may not
        /// start or end a line, and not inside a number.
        /// </summary>
        public static bool CanBreak(int beforeBefore, int before, int c, bool keepHangul)
        {
            if (IsGlued(c, before) || IsSpace(c) || c is 0x00A0 or 0x2060 or 0x202F || before is 0x00A0 or 0x2060 or 0x202F)
                return false;
            if (IsSpace(before) || before == 0x200B)
                return true;
            if (CannotStartLine(c) || CannotEndLine(before))
                return false;
            if (before is '-' or 0x2010 && IsLetter(beforeBefore) && IsLetter(c))
                return true;
            if (before is >= '0' and <= '9' || c is >= '0' and <= '9' && before is '.' or ',')
                return false;
            if (before == 0xFFFC || c == 0xFFFC)
                return true;
            if (IsIdeographic(before) || IsIdeographic(c))
                return true;
            return !keepHangul && (IsHangul(before) || IsHangul(c));
        }

        /// <summary>Characters that are not drawn and take no room (joiners, marks of direction, variation selectors). They still count for joining and breaking.</summary>
        public static bool IsIgnorable(int c) => c < 0x00AD ? c == '\r' : c is >= 0x200B and <= 0x200F or >= 0x202A and <= 0x202E or >= 0x2060 and <= 0x206F or 0x061C or 0xFEFF or 0x00AD or
            >= 0xFE00 and <= 0xFE0F or >= 0xE0000 and <= 0xE0FFF or '\r';
    }
}
