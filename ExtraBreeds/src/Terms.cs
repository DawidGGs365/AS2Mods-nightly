using System;
using System.Collections.Generic;
using I2.Loc;

namespace ExtraBreeds
{
    /// <summary>Adds the breed names/descriptions straight into the game's I2 language source (translations: Strings.cs).</summary>
    internal static class Terms
    {
        internal static void Register(IEnumerable<BreedDef> defs)
        {
            try
            {
                if (LocalizationManager.Sources == null || LocalizationManager.Sources.Count == 0) LocalizationManager.UpdateSources();
                var sources = LocalizationManager.Sources;
                if (sources == null || sources.Count == 0) { Plugin.Log.LogWarning("No I2 language source found; breed names will show as terms."); return; }
                var src = sources[0];
                foreach (var d in defs)
                {
                    Loc.FillTerm(src, d.NameTerm, d.NameEn);
                    Loc.FillTerm(src, d.DescTerm, d.DescEn);
                }
                src.UpdateDictionary(true);
            }
            catch (Exception e) { Plugin.Log.LogError("Adding I2 terms failed: " + e); }
        }
    }
}
