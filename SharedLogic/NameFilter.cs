using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SharedLogic
{
    /// <summary>
    /// Keeps slurs and swearing off the leaderboards. It only has to stop the obvious ones: short words count only when
    /// they stand alone, so names people really have get through.
    /// </summary>
    public static class NameFilter
    {
        // Encoded so nobody has to read them here: words that count anywhere in a name, and words that must stand alone.
        private const string Anywhere = "ZnVjayBuaWdnZXIgbmlnZ2EgZmFnZ290IGN1bnQgYml0Y2ggaGl0bGVyIGNvY2tzdWNrIGFzc2hvbGUgYmxvd2pvYiBwb3JuaHVi"
            + "IGRpY2toZWFkIG1vdGhlcmZ1Y2sgd2V0YmFjayBqaXp6IHBlZG9waGlsZSBraWxseW91cnNlbGYgdmFnaW5hIGJ1bGxzaGl0";
        private const string Alone = "c2hpdCBzaGl0dHkgZmFnIGZ1ayBmY2sga3lzIG5hemkga2lrZSBzcGljIGNoaW5rIGdvb2sgY29vbiBwYWtpIHJldGFyZCByZXRh"
            + "cmRlZCB0cmFubnkgcmFwZSByYXBpc3QgcGVkbyB3aG9yZSBwZW5pcyBwdXNzeSBkaWNrIGNvY2sgY3VtIHRpdCBhbmFsIGJvb2Ig"
            + "Ym9vYnMgYXNzIHBvcm4gcG9ybm8gaW5jZWwgc2x1dA==";

        private static readonly Regex AnywherePattern = Pattern(Anywhere, "", "");
        private static readonly Regex AlonePattern = Pattern(Alone, "^", "s?$");

        public static bool IsAllowed(string name)
        {
            string plain = Plain(name ?? "");
            foreach (string text in new[] { plain, Unmasked(plain) })
            {
                string joined = Letters(text).ToLowerInvariant();
                if (AnywherePattern.IsMatch(joined.Replace("scunthorpe", "")) || AlonePattern.IsMatch(joined))
                    return false;
                foreach (string word in Words(text))
                    if (AlonePattern.IsMatch(word))
                        return false;
            }
            return true;
        }

        // Stretched letters count too, but a double letter needs at least two: a country isn't a slur.
        private static Regex Pattern(string encoded, string before, string after)
        {
            var words = new List<string>();
            foreach (string word in Encoding.UTF8.GetString(Convert.FromBase64String(encoded)).Split(' '))
            {
                var pattern = new StringBuilder();
                foreach (char letter in word)
                    pattern.Append(letter).Append('+');
                words.Add(pattern.ToString());
            }
            return new Regex(before + "(?:" + string.Join("|", words) + ")" + after, RegexOptions.CultureInvariant);
        }

        // Without accents, and full-width letters as normal ones.
        private static string Plain(string name)
        {
            try
            {
                name = name.Normalize(NormalizationForm.FormKD);
            }
            catch (ArgumentException)
            {
                // Half an emoji, cut at the length limit: checked as it is.
            }
            var plain = new StringBuilder();
            foreach (char c in name)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    plain.Append(c);
            return plain.ToString();
        }

        private static string Unmasked(string name)
        {
            const string masks = "013457@$!", letters = "oieastasi";
            var unmasked = new StringBuilder(name);
            for (int i = 0; i < unmasked.Length; i++)
            {
                int mask = masks.IndexOf(unmasked[i]);
                if (mask >= 0)
                    unmasked[i] = letters[mask];
            }
            return unmasked.ToString();
        }

        private static string Letters(string text)
        {
            var letters = new StringBuilder();
            foreach (char c in text)
                if (char.IsLetter(c))
                    letters.Append(c);
            return letters.ToString();
        }

        // "BoldFox_99" is bold and fox.
        private static IEnumerable<string> Words(string text)
        {
            var word = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                bool letter = char.IsLetter(text[i]);
                if (word.Length > 0 && (!letter || char.IsUpper(text[i]) && char.IsLower(text[i - 1])))
                {
                    yield return word.ToString().ToLowerInvariant();
                    word.Clear();
                }
                if (letter)
                    word.Append(text[i]);
            }
            if (word.Length > 0)
                yield return word.ToString().ToLowerInvariant();
        }
    }
}
