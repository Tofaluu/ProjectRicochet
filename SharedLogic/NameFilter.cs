using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SharedLogic
{
    /// <summary>
    /// Keeps slurs, swearing, links and names that pass for the game's own staff off the leaderboards. It only has to stop
    /// the obvious ones (the stats page can block any other name): short words count only when they stand alone, so names
    /// people really have get through.
    /// </summary>
    public static class NameFilter
    {
        // Encoded so nobody has to read them here: words that count anywhere in a name, and words that must stand alone.
        private const string Anywhere = "ZnVjayBuaWdnZXIgbmlnZ2EgZmFnZ290IGN1bnQgYml0Y2ggaGl0bGVyIGNvY2tzdWNrIGFzc2hvbGUgYmxvd2pvYiBwb3JuaHVi"
            + "IGRpY2toZWFkIG1vdGhlcmZ1Y2sgd2V0YmFjayBqaXp6IHBlZG9waGlsZSBraWxseW91cnNlbGYgdmFnaW5hIGJ1bGxzaGl0IGZ2"
            + "Y2sgcGh1Y2sgc2hpdGhlYWQgZHVtYmFzcyB3YW5rZXIgamVya29mZiBjdW1zaG90IGRpbGRvIGhvbG9jYXVzdCBiaW5sYWRlbiBo"
            + "ZWlsaGl0bGVyIHdoaXRlcG93ZXIgcHV0YWluIHNjaGVpc3NlIHNjaGxhbXBlIGh1cmVuc29obiBhcnNjaGxvY2ggbWllcmRhIHBl"
            + "bmRlam8gaGlqb2RlcHV0YSBjb25uYXJkIHNhbG9wZSBzdHJvbnpvIHZhZmZhbmN1bG8gcHV0dGFuYSBjYXJhbGhvIGt1cndhIGJs"
            + "eWF0IGN5a2EgcGl6ZGE=";
        private const string Alone = "c2hpdCBzaGl0dHkgZmFnIGZ1ayBmY2sga3lzIG5hemkga2lrZSBzcGljIGNoaW5rIGdvb2sgY29vbiBwYWtpIHJldGFyZCByZXRh"
            + "cmRlZCB0cmFubnkgcmFwZSByYXBpc3QgcGVkbyB3aG9yZSBwZW5pcyBwdXNzeSBkaWNrIGNvY2sgY3VtIHRpdCBhbmFsIGJvb2Ig"
            + "Ym9vYnMgYXNzIHBvcm4gcG9ybm8gaW5jZWwgc2x1dCBmdWsgZnVxIGJpYXRjaCBra2sgaGFtYXMgdHdhdCBiYXN0YXJkIG1pbGYg"
            + "cHV0YSBwdXRvIHB1dGUgbWVyZGUgY3VsbyBjYXp6byBlbmN1bGUgbmlxdWUgam9kZXIgZm9kYSBjaHVqIHN1a2E=";

        private static readonly Regex AnywherePattern = Pattern(Anywhere, "", "");
        private static readonly Regex AlonePattern = Pattern(Alone, "^", "s?$");

        // The game's own names, as PlayerNames.Key writes them; the first ones count in any word of a name.
        private static readonly HashSet<string> Staff = Keys("admin", "admins", "administrator", "moderator", "moderators", "official", "staff",
            "support", "rocade", "ricochet");
        private static readonly HashSet<string> StaffAlone = Keys("mod", "mods", "dev", "devs", "developer", "system", "server", "host",
            "owner", "everyone", "null", "undefined");

        private static readonly Regex Link = new Regex(@"https?\b|\bwww\.|discord\.?gg|\bt\.me\b|\w\.(com|net|org|gg|io|xyz|tv|ly|ru|co\.uk)\b",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        public static bool IsAllowed(string name)
        {
            string plain = PlayerNames.Latin(name);
            if (Link.IsMatch(plain) || plain.Replace(" ", "").Contains("1488") || IsStaff(plain))
                return false;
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

        private static bool IsStaff(string plain)
        {
            string whole = PlayerNames.Key(plain);
            if (Staff.Contains(whole) || StaffAlone.Contains(whole))
                return true;
            foreach (string word in Words(Unmasked(plain)))
                if (Staff.Contains(PlayerNames.Key(word)))
                    return true;
            return false;
        }

        private static HashSet<string> Keys(params string[] names)
        {
            var keys = new HashSet<string>();
            foreach (string name in names)
                keys.Add(PlayerNames.Key(name));
            return keys;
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
