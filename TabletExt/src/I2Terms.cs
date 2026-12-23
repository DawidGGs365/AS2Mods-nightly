using System;
using I2.Loc;

namespace TabletExt
{
    /// <summary>
    /// Our texts as real I2 terms in the game's language source (same text for every language), so the game finds them
    /// with its normal lookup. Replaces a prefix on LocalizationManager.GetTranslation / TryGetTranslation, which the
    /// game calls for nearly every UI text: on IL2CPP each hooked call paid a native-to-managed transition plus a string
    /// copy, for every text in the game, just to catch our few terms.
    /// </summary>
    internal static class I2Terms
    {
        private static LanguageSourceData? Source()
        {
            if (LocalizationManager.Sources == null || LocalizationManager.Sources.Count == 0) LocalizationManager.UpdateSources();
            var sources = LocalizationManager.Sources;
            return sources != null && sources.Count > 0 ? sources[0] : null;
        }

        /// <summary>Adds or updates a term. Returns false if the game has no language source yet.</summary>
        public static bool Set(string term, string text)
        {
            try
            {
                var src = Source();
                if (src == null) return false;
                bool added = src.GetTermData(term) == null;
                var td = added ? src.AddTerm(term, eTermType.Text, false) : src.GetTermData(term);
                int langs = Math.Max(1, src.mLanguages?.Count ?? 1);
                if (td.Languages == null || td.Languages.Length < langs) td.Languages = new string[langs];
                for (int i = 0; i < td.Languages.Length; i++) td.Languages[i] = text;
                if (added) src.UpdateDictionary(true);
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Adding I2 term '{term}' failed: {e.Message}");
                return false;
            }
        }
    }
}
