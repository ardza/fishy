using UnityEngine;
using UnityEngine.Rendering;

namespace Fishy
{
    /// <summary>
    /// The cartoon look: shader colours, sky, sun, animated sea and drifting clouds.
    /// Every part falls back to the plain version if its shader can't load.
    /// </summary>
    public static class Look
    {
        /// <summary>false = the low-poly look (no ink outlines, soft shading). true = the old cartoon look.</summary>
        public static bool Outlines = false;

        public static readonly Color SkyTop = Toon.Hex("6F9FC6");
        public static readonly Color Horizon = Toon.Hex("BCD3DF");

        public static void ApplyGlobals()
        {
            // Low-poly look: soft faceted shading, cool shadows, no outlines or gloss.
            Shader.SetGlobalColor("_FishyShadowTint", new Color(0.5f, 0.56f, 0.7f, 1f));
            Shader.SetGlobalColor("_FishyOutlineColor", Toon.Ink);
            Shader.SetGlobalColor("_FishyRimColor", new Color(1f, 1f, 1f, 0.22f));
            Shader.SetGlobalFloat("_FishySoftness", Outlines ? 0f : 1f);
            Shader.SetGlobalFloat("_FishyGloss", Outlines ? 1f : 0.15f);
        }

        public static void SetUpSkyAndSun(Camera cam)
        {
            RenderSettings.fog = true;
            RenderSettings.fogColor = Horizon;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 110f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.78f, 0.86f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.85f, 0.85f, 0.85f);
            RenderSettings.ambientGroundColor = new Color(0.75f, 0.68f, 0.55f);

            var skyShader = Shader.Find("Fishy/Sky");
            if (cam != null)
            {
                if (skyShader != null && skyShader.isSupported)
                {
                    var sky = new Material(skyShader);
                    sky.SetColor("_TopColor", SkyTop);
                    sky.SetColor("_HorizonColor", Horizon);
                    sky.SetColor("_BottomColor", Toon.Sky);
                    RenderSettings.skybox = sky;
                    cam.clearFlags = CameraClearFlags.Skybox;
                }
                else
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Toon.Sky;
                }
            }

            Light sun = null;
            // (Resources.FindObjectsOfTypeAll also sees prefabs and hidden objects, so keep only live scene lights.)
            foreach (var l in Resources.FindObjectsOfTypeAll<Light>())
                if (l.type == LightType.Directional && l.gameObject.scene.IsValid() && l.gameObject.activeInHierarchy) { sun = l; break; }
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 1f;
            RenderSettings.sun = sun;
        }

        /// <summary>A grid mesh with the wave shader; a flat box if the shader is missing.</summary>
        public static void BuildSea(Transform parent)
        {
            var waterShader = Shader.Find("Fishy/ToonWater");
            var go = new GameObject("Water");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, World.WaterSurfaceY, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = Grid(-70f, 70f, World.ShoreZ - 1f, 62f, 1f);
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            if (waterShader != null && waterShader.isSupported)
            {
                var m = new Material(waterShader);
                m.SetColor("_ShallowColor", Toon.Hex("6FA9A6"));
                m.SetColor("_DeepColor", Toon.Hex("3C6C8C"));
                m.SetColor("_CrestColor", Toon.Hex("CFE3E4"));
                m.SetFloat("_ShoreZ", World.ShoreZ);
                mr.sharedMaterial = m;
            }
            else
            {
                mr.sharedMaterial = Toon.Mat(Toon.Sea);
                Toon.Part(PrimitiveType.Cube, parent, new Vector3(0f, World.WaterSurfaceY + 0.01f, World.ShoreZ + 0.4f),
                    new Vector3(90f, 0.04f, 0.5f), Color.white, default, false, "Foam");
            }
        }

        static Mesh Grid(float x0, float x1, float z0, float z1, float step)
        {
            int nx = Mathf.CeilToInt((x1 - x0) / step) + 1, nz = Mathf.CeilToInt((z1 - z0) / step) + 1;
            var v = new Vector3[nx * nz];
            var n = new Vector3[nx * nz];
            for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                v[j * nx + i] = new Vector3(x0 + i * step, 0f, z0 + j * step);
                n[j * nx + i] = Vector3.up;
            }
            var tris = new int[(nx - 1) * (nz - 1) * 6];
            int k = 0;
            for (int j = 0; j < nz - 1; j++)
            for (int i = 0; i < nx - 1; i++)
            {
                int a = j * nx + i;
                tris[k++] = a; tris[k++] = a + nx; tris[k++] = a + 1;
                tris[k++] = a + 1; tris[k++] = a + nx; tris[k++] = a + nx + 1;
            }
            var mesh = new Mesh { name = "Sea Grid" };
            if (v.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = v;
            mesh.normals = n;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(new Vector3((x0 + x1) / 2f, 0f, (z0 + z1) / 2f), new Vector3(x1 - x0, 2f, z1 - z0));
            return mesh;
        }

        public static void BuildClouds(Transform parent)
        {
            var root = new GameObject("Clouds").AddComponent<Clouds>().transform;
            root.SetParent(parent, false);
            for (int i = 0; i < 9; i++)
            {
                var c = Toon.Empty("Cloud", root, new Vector3(Random.Range(-70f, 70f), Random.Range(16f, 26f), Random.Range(30f, 75f)));
                float s = Random.Range(2.5f, 4.5f);
                int puffs = Random.Range(3, 6);
                for (int p = 0; p < puffs; p++)
                {
                    var pos = new Vector3((p - puffs / 2f) * s * 0.7f, Random.Range(0f, s * 0.4f), Random.Range(-0.5f, 0.5f) * s);
                    var puff = Toon.Part(PrimitiveType.Sphere, c, pos, Vector3.one * s * Random.Range(0.9f, 1.4f), Color.white);
                    puff.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }
            /// <summary>A flat-shaded cone or tapered cylinder (low-poly look) from y0 to y1.</summary>
        public static GameObject Facets(Transform parent, string name, int sides, float r0, float r1, float y0, float y1, Color c)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            void Tri(Vector3 a, Vector3 b, Vector3 d) { int n = verts.Count; verts.Add(a); verts.Add(b); verts.Add(d); tris.Add(n); tris.Add(n + 1); tris.Add(n + 2); }
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var b0 = new Vector3(Mathf.Cos(a0) * r0, y0, Mathf.Sin(a0) * r0);
                var b1 = new Vector3(Mathf.Cos(a1) * r0, y0, Mathf.Sin(a1) * r0);
                var t0 = new Vector3(Mathf.Cos(a0) * r1, y1, Mathf.Sin(a0) * r1);
                var t1 = new Vector3(Mathf.Cos(a1) * r1, y1, Mathf.Sin(a1) * r1);
                Tri(b0, t0, b1);
                if (r1 > 0.001f) Tri(b1, t0, t1);
                Tri(new Vector3(0f, y0, 0f), b0, b1);   // bottom cap
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();   // unshared vertices: every face is flat
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Toon.Mat(c);
            return go;
        }
    }

    /// <summary>Drifts the clouds sideways and wraps them around.</summary>
    public class Clouds : MonoBehaviour
    {
        void Update()
        {
            foreach (Transform c in transform)
            {
                var p = c.localPosition;
                p.x += Time.deltaTime * 1.2f;
                if (p.x > 80f) p.x = -80f;
                c.localPosition = p;
            }
        }
    
}
}
