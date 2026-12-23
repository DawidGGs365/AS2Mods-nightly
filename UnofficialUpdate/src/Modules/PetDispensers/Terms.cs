using System;
using System.Collections.Generic;
using I2.Loc;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>
    /// Adds the dispenser name/description terms straight into the game's I2 language source
    /// (translated per language, see Strings.cs). No translation hooks, so no per-call overhead in the UI.
    /// </summary>
    internal static class Terms
    {
        internal static void Register(IEnumerable<DispenserDef> defs)
        {
            try
            {
                if (LocalizationManager.Sources == null || LocalizationManager.Sources.Count == 0) LocalizationManager.UpdateSources();
                var sources = LocalizationManager.Sources;
                if (sources == null || sources.Count == 0) { Module.Log.LogWarning("No I2 language source found; dispenser names will show as terms."); return; }
                var src = sources[0];
                foreach (var d in defs)
                {
                    Loc.FillTerm(src, d.NameTerm, d.NameEn);   // translations: Strings.cs
                    Loc.FillTerm(src, d.DescTerm, d.DescEn);
                }
                src.UpdateDictionary(true);
            }
            catch (Exception e) { Module.Log.LogError("Adding I2 terms failed: " + e); }
        }
    }
}
