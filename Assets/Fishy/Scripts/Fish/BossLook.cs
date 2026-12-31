using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Gives a boss model its realistic materials: URP Lit with the painted textures from Resources/Fish/&lt;Name&gt;/,
    /// so it stands out against the low-poly toon world (that contrast is the joke).
    /// Materials come from the model by name (Boss_Body, Boss_Fin, Boss_Eye...).
    /// </summary>
    public static class BossLook
    {
        /// <summary>Sets up the materials. Returns the body material (used for the hit flash).</summary>
        public static Material Apply(GameObject model, string name)
        {
            Material body = null;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    mats[i] = Make(n, name);
                    if (n.Contains("Boss_Body")) body = mats[i];
                }
                r.sharedMaterials = mats;
            }
            return body;
        }

        static Material eye;

        static Material Make(string matName, string fish)
        {
            // A material saved in the project (made by the build menu) keeps its shader features in a build.
            var template = Resources.Load<Material>($"Fish/{fish}/{fish}_Template");
            var m = template != null ? new Material(template) : new Material(Toon.RealLit);
            if (matName.Contains("Boss_Body")) Textured(m, fish, "Body", 0.62f);
            else if (matName.Contains("Boss_Fin")) Textured(m, fish, "Fin", 0.5f);
            else if (matName.Contains("Boss_Eye")) { Flat(m, new Color(1f, 0.53f, 0.15f), 0.9f); eye = m; }
            else if (matName.Contains("Boss_Bone")) Flat(m, new Color(0.54f, 0.51f, 0.44f), 0.35f);
            else if (matName.Contains("Boss_Steel")) { Flat(m, new Color(0.54f, 0.54f, 0.55f), 0.6f); Set(m, "_Metallic", 0.9f); }
            else if (matName.Contains("Boss_Weed")) Flat(m, new Color(0.19f, 0.27f, 0.13f), 0.55f);
            else if (matName.Contains("Boss_Pupil")) Flat(m, new Color(0.02f, 0.02f, 0.02f), 0.95f);
            else if (matName.Contains("Boss_Teeth")) Flat(m, new Color(0.82f, 0.78f, 0.69f), 0.6f);
            else if (matName.Contains("Boss_Mouth")) Flat(m, new Color(0.53f, 0.25f, 0.25f), 0.55f);
            else if (matName.Contains("Boss_Barnacle")) Flat(m, new Color(0.71f, 0.7f, 0.66f), 0.15f);
            else if (matName.Contains("Boss_Rust")) { Flat(m, new Color(0.5f, 0.3f, 0.19f), 0.25f); Set(m, "_Metallic", 0.4f); }
            else if (matName.Contains("Boss_Line")) Flat(m, new Color(0.89f, 0.89f, 0.86f), 0.5f);
            else Flat(m, Color.grey, 0.4f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            Glow(m, m == eye ? new Color(1f, 0.3f, 0.03f) * 6f : Color.black);   // the eyes burn
            eye = null;
            return m;
        }

        static void Textured(Material m, string fish, string part, float smooth)
        {
            var albedo = Resources.Load<Texture2D>($"Fish/{fish}/{fish}_{part}_Albedo");
            var normal = Resources.Load<Texture2D>($"Fish/{fish}/{fish}_{part}_Normal");
            Flat(m, Color.white, smooth);
            if (albedo != null) { m.mainTexture = albedo; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", albedo); }
            else if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
        }

        static void Flat(Material m, Color c, float smooth)
        {
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            Set(m, "_Smoothness", smooth);
            Set(m, "_Glossiness", smooth);
            Set(m, "_Metallic", 0f);
        }

        static void Set(Material m, string prop, float v) { if (m.HasProperty(prop)) m.SetFloat(prop, v); }

        /// <summary>The hit flash and attack tell: a glow on top of the textures.</summary>
        public static void Glow(Material m, Color c)
        {
            if (m != null && m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c);
        }
    }
}
