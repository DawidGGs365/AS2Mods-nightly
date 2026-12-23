using System;
using System.Collections.Generic;
using I2.Loc;

namespace UnofficialUpdate
{
    /// <summary>
    /// The plugin's texts in the game's current language: one table merged from every module's Strings.cs.
    /// Modules call <c>Loc.T("English text")</c>; to add a module's texts, add its Strings.Build() below.
    /// </summary>
    internal static class Loc
    {
        private static readonly Translations Table = new(Merge(
            WorkerExt.Strings.Build(),
            RealisticBank.Strings.Build(),
            PetDispensers.Strings.Build(),
            AutosaveTools.Strings.Build()));

        private static Dictionary<string, string[]> Merge(params Dictionary<string, string[]>[] tables)
        {
            var all = new Dictionary<string, string[]>();
            foreach (var t in tables)
                foreach (var kv in t)
                    all[kv.Key] = kv.Value;   // English keys are unique across modules (same text = same translation)
            return all;
        }

        /// <summary>Text in the game's current language (English if there's no translation).</summary>
        public static string T(string english) => Table.T(english);

        /// <summary>Translated format string with arguments: T("Rent paid: {0}", "$50").</summary>
        public static string T(string english, params object[] args) => Table.T(english, args);

        /// <summary>Fills an I2 term with the translation for every language of the source.</summary>
        public static bool FillTerm(LanguageSourceData src, string term, string english) => Table.FillTerm(src, term, english);

        /// <summary>Same, for a format string: <paramref name="argFor"/>(i) gives {0} for the source's language column i.</summary>
        public static bool FillTerm(LanguageSourceData src, string term, string english, Func<int, string>? argFor)
            => Table.FillTerm(src, term, english, argFor);
    }
}
