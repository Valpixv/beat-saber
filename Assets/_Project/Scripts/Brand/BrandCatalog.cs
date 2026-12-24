using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// The brands inside this build. It is the only brand asset in Resources, so a build contains exactly the brands
    /// listed here and nothing of any other company. BrandBuilder sets it per build; in the editor it lists every brand.
    /// </summary>
    public class BrandCatalog : ScriptableObject
    {
        public const string ResourceName = "BrandCatalog";
        public List<BrandPack> brands = new List<BrandPack>();

        public static List<BrandPack> LoadBrands()
        {
            var list = new List<BrandPack>();
            var c = Resources.Load<BrandCatalog>(ResourceName);
            if (c != null) foreach (var b in c.brands) if (b) list.Add(b);
            if (list.Count == 0)
            {
                Debug.LogWarning("[Brand] BrandCatalog is empty; using the built-in look.");
                list.Add(BrandPack.CreateDefault());
            }
            return list;
        }
    }
}
