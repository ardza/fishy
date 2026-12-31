using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Builds everything out of Unity's basic shapes with flat, cartoon colours.
    /// Works in the Built-in render pipeline and in URP.
    /// </summary>
    public static class Toon
    {
        // Palette from the concept boards.
        public static readonly Color Ink = Hex("23202E");
        public static readonly Color Skin = Hex("FFD7B0");
        public static readonly Color Navy = Hex("3D4A8A");
        public static readonly Color Boot = Hex("7A4B2E");
        public static readonly Color Yellow = Hex("FFD84A");
        public static readonly Color Teal = Hex("2EC4A6");
        public static readonly Color Pink = Hex("FF6FA8");
        public static readonly Color Steel = Hex("C9D3DA");
        public static readonly Color DarkSteel = Hex("8D97A0");
        public static readonly Color Wood = Hex("8A5A32");
        public static readonly Color Sand = Hex("D9C89C");
        public static readonly Color Sea = Hex("4F86A6");
        public static readonly Color DeepSea = Hex("1A6FA8");
        public static readonly Color Sky = Hex("9FC3DA");
        public static readonly Color Red = Hex("FF5D73");
        public static readonly Color Orange = Hex("FF9E3D");
        public static readonly Color Lime = Hex("8BE04E");
        public static readonly Color Leaf = Hex("5E8A4A");

        static Shader shader;
        static bool triedToon;
        static Shader toonShader;
        static readonly Dictionary<(Color, bool), Material> cache = new Dictionary<(Color, bool), Material>();

        /// <summary>The cartoon shader with ink outlines (Shaders/FishyToon.shader), or null if it can't run here.</summary>
        public static Shader ToonShader
        {
            get
            {
                if (!triedToon)
                {
                    triedToon = true;
                    var s = Shader.Find("Fishy/Toon");
                    if (s != null && s.isSupported) toonShader = s;
                    else Debug.LogWarning("Fishy: the toon shader didn't load, using URP/Lit instead.");
                }
                return toonShader;
            }
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }

        static Shader realLit;
        /// <summary>The real URP Lit shader (textures, normal maps, emission): used for the realistic bosses.</summary>
        public static Shader RealLit
        {
            get
            {
                if (realLit == null) realLit = Shader.Find("Universal Render Pipeline/Lit");
                if (realLit == null) realLit = Shader.Find("Standard");
                if (realLit == null) realLit = LitShader;
                return realLit;
            }
        }

        static Shader LitShader
        {
            get
            {
                if (shader == null)
                {
                    shader = ToonShader;
                    if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
                    if (shader == null) shader = Shader.Find("Standard");
                    if (shader == null) shader = Shader.Find("Diffuse");
                }
                return shader;
            }
        }

        /// <summary>A shared matte material for this colour.</summary>
        public static Material Mat(Color c, bool cube = false)
        {
            if (cache.TryGetValue((c, cube), out var m) && m != null) return m;
            m = NewMat(c, cube);
            cache[(c, cube)] = m;
            return m;
        }

        /// <summary>A material this object owns, for things that flash or change colour.</summary>
        public static Material NewMat(Color c, bool cube = false)
        {
            var m = new Material(LitShader) { color = c };
            // Cubes push their outline out from the centre so the corners don't split.
            if (m.HasProperty("_OutlineFromCenter")) m.SetFloat("_OutlineFromCenter", cube ? 1f : 0f);
            // The low-poly look has no ink outlines: switch the outline pass off.
            m.SetShaderPassEnabled("SRPDefaultUnlit", Look.Outlines);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }

        /// <summary>
        /// Makes a primitive as a child of parent. Its collider is removed unless keepCollider.
        /// </summary>
        public static GameObject Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale,
            Color color, Vector3 localEuler = default, bool keepCollider = false, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            if (!keepCollider)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = localEuler;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = Mat(color, type == PrimitiveType.Cube);
            return go;
        }

        public static Transform Empty(string name, Transform parent, Vector3 localPos, Vector3 localEuler = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localEulerAngles = localEuler;
            return t;
        }
    }
}
