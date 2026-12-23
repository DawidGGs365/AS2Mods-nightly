// Localization engine behind the shared Loc (Shared/Loc.cs), which merges every module's Strings.cs table:
//     internal static class Strings { internal static Dictionary<string, string[]> Build() => new() { ["English"] = new[] { pl, de, ... } }; }
// Array order = Translations.Languages (12 entries, English is the key itself).
using System;
using System.Collections.Generic;
using I2.Loc;

namespace UnofficialUpdate
{
    internal sealed class Translations
    {
        /// <summary>Translation columns, in the order every Strings.cs entry uses. English is the key.</summary>
        public static readonly string[] Languages = { "pl", "de", "fr", "it", "es", "pt", "ru", "tr", "ja", "ko", "zh-CN", "zh-TW" };

        private readonly Dictionary<string, string[]> _table;
        private string _cachedLanguage = "\0";
        private int _cachedIndex = -1;

        /// <param name="table">English text -> translations in <see cref="Languages"/> order (a module's Strings.Build()).</param>
        public Translations(Dictionary<string, string[]> table) => _table = table;

        /// <summary>
        /// Column for an I2 language entry. Works with both games' names and codes:
        /// AS2 "Spanish - Spain" / "Portuguese - Brazil" have empty codes, AS1 uses names like "Chinese Traditional (zh-TW)".
        /// -1 = English or unknown (falls back to English).
        /// </summary>
        public static int IndexOf(string? name, string? code)
        {
            string n = (name ?? "").ToLowerInvariant();
            string c = (code ?? "").ToLowerInvariant();
            if (c.StartsWith("zh-tw") || c.StartsWith("zh-hant") || n.Contains("traditional") || n.Contains("zh-tw")) return 11;
            if (c.StartsWith("zh") || n.Contains("chinese")) return 10;
            if (c.StartsWith("pl") || n.Contains("polish") || n.Contains("polski")) return 0;
            if (c.StartsWith("de") || n.Contains("german") || n.Contains("deutsch")) return 1;
            if (c.StartsWith("fr") || n.Contains("french") || n.Contains("fran")) return 2;
            if (c.StartsWith("it") || n.Contains("italian")) return 3;
            if (c.StartsWith("es") || n.Contains("spanish") || n.Contains("espa")) return 4;
            if (c.StartsWith("pt") || n.Contains("portug")) return 5;
            if (c.StartsWith("ru") || n.Contains("russian")) return 6;
            if (c.StartsWith("tr") || n.Contains("turkish")) return 7;
            if (c.StartsWith("ja") || c.StartsWith("jp") || n.Contains("japanese")) return 8;
            if (c.StartsWith("ko") || n.Contains("korean")) return 9;
            return -1;
        }

        private int Current
        {
            get
            {
                string lang;
                try { lang = LocalizationManager.CurrentLanguage ?? ""; }
                catch { return -1; }
                if (lang != _cachedLanguage)
                {
                    string code;
                    try { code = LocalizationManager.CurrentLanguageCode ?? ""; } catch { code = ""; }
                    _cachedLanguage = lang;
                    _cachedIndex = IndexOf(lang, code);
                }
                return _cachedIndex;
            }
        }

        private string Pick(string english, int index)
        {
            if (index < 0 || !_table.TryGetValue(english, out var row) || index >= row.Length) return english;
            var t = row[index];
            return string.IsNullOrEmpty(t) ? english : t;
        }

        /// <summary>Text in the game's current language (English if there's no translation).</summary>
        public string T(string english) => Pick(english, Current);

        /// <summary>Translated format string with arguments: T("Rent paid: {0}", "$50").</summary>
        public string T(string english, params object[] args)
        {
            try { return string.Format(Pick(english, Current), args); }
            catch (FormatException) { return string.Format(english, args); }
        }

        /// <summary>
        /// Fills an I2 term with the translation for every language of the source, so the game shows the right one
        /// by itself (also after switching language). Returns false if the source has no languages.
        /// </summary>
        public bool FillTerm(LanguageSourceData src, string term, string english) => FillTerm(src, term, english, null);

        /// <summary>
        /// Same, for a format string: <paramref name="argFor"/>(i) gives {0} for the source's language column i
        /// (e.g. a game text read from another term in that same column).
        /// </summary>
        public bool FillTerm(LanguageSourceData src, string term, string english, Func<int, string>? argFor)
        {
            var langs = src.mLanguages;
            int count = langs?.Count ?? 0;
            if (count == 0) return false;
            var td = src.GetTermData(term) ?? src.AddTerm(term, eTermType.Text, false);
            if (td.Languages == null || td.Languages.Length < count) td.Languages = new string[count];
            for (int i = 0; i < count; i++)
            {
                var l = langs![i];
                string text = Pick(english, l == null ? -1 : IndexOf(l.Name, l.Code));
                if (argFor != null)
                {
                    string arg = argFor(i);
                    try { text = string.Format(text, arg); }
                    catch (FormatException) { text = string.Format(english, arg); }
                }
                td.Languages[i] = text;
            }
            return true;
        }
    }
}
