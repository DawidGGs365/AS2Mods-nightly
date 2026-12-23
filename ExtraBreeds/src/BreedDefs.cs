using UnityEngine;

namespace ExtraBreeds
{
    internal sealed class BreedDef
    {
        public string Id = "";
        /// <summary>Stable breed GUIDs: save files store these. Never change them.</summary>
        public string AdultGuid = "", PuppyGuid = "";
        /// <summary>Vanilla breed the new one is cloned from.</summary>
        public string BaseAdultGuid = "", BasePuppyGuid = "";
        public string NameEn = "";
        public string DescEn = "";
        /// <summary>Coat letters of the base breed's texture sets to keep ("Border Collie E" -> 'E').</summary>
        public char[] Coats = System.Array.Empty<char>();
        /// <summary>Multiplier for the weight of blue eye materials.</summary>
        public float BlueEyeWeight = 1f;
        /// <summary>Multiplier for the chance of two different eye colours (capped at 50%).</summary>
        public float HeterochromiaMultiplier = 1f;
        /// <summary>Share of pets (picked from the pet's ID, so it never changes) with a natural bobtail.</summary>
        public float BobtailChance;
        /// <summary>Spawn weight relative to the most common breed in each spawn list (1 = as common as the most common one).</summary>
        public float Popularity = 1f;

        public PetBreed? BaseAdult, BasePuppy, Adult, Puppy;

        public string NameTerm => "ExtraBreeds/" + Id;
        public string DescTerm => "ExtraBreeds/" + Id + "/Description";
    }

    internal static class BreedDefs
    {
        internal static readonly BreedDef[] All =
        {
            new BreedDef
            {
                Id = "AustralianShepherd",
                AdultGuid = "dawidggs-extrabreeds-aussie-0001",
                PuppyGuid = "dawidggs-extrabreeds-aussie-puppy-0001",
                BaseAdultGuid = "d476e79edb7dbe24a886c9228833c985", // Border Collie
                BasePuppyGuid = "62845089358936f4d864254a61da0b75", // Puppy Border Collie
                NameEn = "Australian Shepherd",
                DescEn = "The Australian Shepherd, despite its name, was developed in the United States as a herding dog. Known for their striking merle coats and often blue or odd-coloured eyes, they are clever, energetic and eager to work, but need plenty of exercise and things to do.",
                Coats = new[] { 'E', 'F', 'G' }, // blue merle, blue merle tricolour, black tricolour
                // Eye odds: the Border Collie's eye materials are named "Eyes A-D", none matches "blue" yet.
                // Bobtail: disabled until the tail bones are identified on loaded pets (see Bobtail.cs).
                BobtailChance = 0f,
                Popularity = 1f, // one of the most popular breeds
            },
        };
    }
}
