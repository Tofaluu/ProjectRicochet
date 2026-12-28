using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SharedLogic
{
    /// <summary>The rules for a player's display name, the same on the server and in the client.</summary>
    public static class PlayerNames
    {
        public const int MaxLength = 20;
        private const int MaxAccents = 2;

        // Hangul fillers: letters to .NET, blank on screen.
        private const string BlankLetters = "\u115f\u1160\u3164\uffa0";

        // Cyrillic, Greek and other letters that look like Latin ones, in lower case.
        private const string Lookalikes = "\u0430\u0435\u043e\u0440\u0441\u0443\u0445\u0456\u0458\u0455\u0501\u051b\u051d\u04bb\u043a\u043c\u0442\u0432\u043d"
            + "\u03bf\u03b1\u03b5\u03c1\u03bd\u03c4\u03ba\u03b9\u03c5\u03c7\u03b7\u03c9\u03b2\u0261\u0251\u0131";
        private const string LooksLike = "aeopcyxijsdqwhkmtbh"
            + "oaepvtkiuxnwbgai";

        /// <summary>
        /// Letters of any alphabet, digits, single spaces and . _ - ' only, cut to the length limit (may be empty). Angle
        /// brackets must never get through: the client's labels read them as rich text, so a name could restyle other
        /// players' screens.
        /// </summary>
        public static string Clean(string name)
        {
            var clean = new StringBuilder();
            int accents = 0;
            bool gap = false;
            foreach (char c in name ?? "")
            {
                char kept = c == '\u2019' ? '\'' : c;
                if (IsAccent(c))
                {
                    if (clean.Length > 0 && !gap && char.IsLetter(clean[clean.Length - 1 - accents]) && accents < MaxAccents)
                    {
                        clean.Append(c);
                        accents++;
                    }
                    continue;
                }
                if (IsInvisible(c))
                    continue;
                if (!char.IsDigit(c) && !(char.IsLetter(c) && BlankLetters.IndexOf(c) < 0) && ". _-'".IndexOf(kept) < 0 || c == ' ')
                {
                    gap = true;
                    continue;
                }
                if (gap && clean.Length > 0)
                    clean.Append(' ');
                gap = false;
                accents = 0;
                clean.Append(kept);
            }
            return clean.Length > MaxLength ? clean.ToString(0, MaxLength).TrimEnd() : clean.ToString();
        }

        /// <summary>
        /// The same for names that look the same: capitals, accents, spaces and punctuation don't count, nor do letters of
        /// another alphabet or 0 / o, 1 / l / I. For comparing only.
        /// </summary>
        public static string Key(string name)
        {
            var key = new StringBuilder();
            foreach (char c in Latin(name))
                if (char.IsLetterOrDigit(c) && BlankLetters.IndexOf(c) < 0)
                    key.Append(c == '0' ? 'o' : c == '1' || c == 'i' || c == 'I' ? 'l' : char.ToLowerInvariant(c));
            return key.ToString();
        }

        /// <summary>Without accents, and with every letter that looks Latin as the Latin one. Keeps capitals.</summary>
        internal static string Latin(string name)
        {
            name = name ?? "";
            try
            {
                name = name.Normalize(NormalizationForm.FormKD);
            }
            catch (System.ArgumentException)
            {
                // Half an emoji, cut at the length limit: read as it is.
            }
            var latin = new StringBuilder();
            foreach (char c in name)
            {
                if (IsAccent(c) || IsInvisible(c))
                    continue;
                char lower = char.ToLowerInvariant(c);
                int i = Lookalikes.IndexOf(lower);
                latin.Append(i < 0 ? c : lower == c ? LooksLike[i] : char.ToUpperInvariant(LooksLike[i]));
            }
            return latin.ToString();
        }

        private static bool IsAccent(char c)
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
            return category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark
                || category == UnicodeCategory.EnclosingMark;
        }

        private static bool IsInvisible(char c) => c == '<' || c == '>' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format;
    }
}
