using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Builds the whole prototype from code when you press Play: beach, sea, props, the player,
    /// camera, fish and HUD. No prefabs or scene setup needed. Press Play in any scene.
    /// To stop it building in a scene, put a GameObject with "FishyOff" as its name in that scene.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (GameObject.Find("FishyOff") != null) return;
            if (FindFirstObjectByType<GameBootstrap>() != null) return;
            new GameObject("Fishy Game").AddComponent<GameBootstrap>();
        }

        void Awake()
        {
            GameState.Reset();
            Progression.Load();
            BuildWorld();
            var player = BuildPlayer(new Vector3(0f, 0.1f, -3f));
            var cam = SetUpCamera(player);
            player.Cam = cam;

            new GameObject("Fish Spawner").AddComponent<FishSpawner>();
            var hud = new GameObject("HUD").AddComponent<HUD>();
            hud.Player = player;

            var shop = new GameObject("Bait Shack Shop").AddComponent<Shop>();
            shop.Player = player;
            shop.Counter = ShackPosition + new Vector3(0f, 0f, 2.2f);

            LostCoins.SpawnIfAny();
        }

        static readonly Vector3 ShackPosition = new Vector3(-3f, 0f, -12f);

        void OnDisable() => GameInput.StopRumble();

        // ---------- world ----------

        void BuildWorld()
        {
            var world = new GameObject("World").transform;

            // Sand: top surface at y = 0, from the shore back inland.
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -0.5f, World.ShoreZ - 25f), new Vector3(90f, 1f, 50f), Toon.Sand, default, true, "Sand");
            // Wet sand strip
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -0.49f, World.ShoreZ - 0.8f), new Vector3(90f, 1f, 1.6f), Toon.Hex("F2CF7E"), default, false, "Wet Sand");
            // Sloped beach into the water so yanked fish skid onto the sand
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -1.2f, World.ShoreZ + 1.6f), new Vector3(90f, 1f, 4f), Toon.Hex("E8C46F"), new Vector3(22f, 0f, 0f), true, "Beach Slope");
            // Sea floor and water surface
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, World.SeabedY - 0.5f, 30f), new Vector3(90f, 1f, 60f), Toon.DeepSea, default, true, "Seabed");
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, World.WaterSurfaceY - 0.05f, 31f), new Vector3(140f, 0.1f, 62f), Toon.Sea, default, false, "Water");
            // White foam line
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, World.WaterSurfaceY + 0.01f, World.ShoreZ + 0.4f), new Vector3(90f, 0.04f, 0.5f), Color.white, default, false, "Foam");

            // Invisible walls: keep fishers on the beach. Bobbers and fish ignore the shore wall.
            var wall = new GameObject("Shore Wall");
            wall.transform.SetParent(world, false);
            wall.transform.position = new Vector3(0f, 1.5f, World.ShoreZ + 0.5f);
            var box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(90f, 4f, 1f);
            World.ShoreWall = box;
            Wall(world, new Vector3(-30f, 1.5f, -10f), new Vector3(1f, 4f, 30f));
            Wall(world, new Vector3(30f, 1.5f, -10f), new Vector3(1f, 4f, 30f));
            Wall(world, new Vector3(0f, 1.5f, -24f), new Vector3(60f, 4f, 1f));

            // Props
            Palm(world, new Vector3(-9f, 0f, -8f), 1.1f);
            Palm(world, new Vector3(-12f, 0f, -12f), 0.9f);
            Palm(world, new Vector3(11f, 0f, -10f), 1.2f);
            Palm(world, new Vector3(17f, 0f, -6f), 0.85f);
            Rock(world, new Vector3(7f, 0f, -3f), 1.2f);
            Rock(world, new Vector3(-6f, 0f, -2.5f), 0.8f);
            Rock(world, new Vector3(22f, 0f, -1f), 1.8f);
            Rock(world, new Vector3(-20f, 0f, -4f), 1.5f);
            Hut(world, ShackPosition);
            Crate(world, new Vector3(3.5f, 0f, -6f));
            Crate(world, new Vector3(4.3f, 0f, -6.5f));
            Crate(world, new Vector3(3.9f, 0.8f, -6.2f));

            // Sky
            var cam = Camera.main;
            RenderSettings.fog = true;
            RenderSettings.fogColor = Toon.Sky;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 90f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.72f, 0.74f, 0.8f);

            // Sun
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
        }

        static void Wall(Transform parent, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<BoxCollider>().size = size;
        }

        static void Palm(Transform parent, Vector3 pos, float s)
        {
            var root = Toon.Empty("Palm", parent, pos);
            root.localScale = Vector3.one * s;
            for (int i = 0; i < 5; i++)
            {
                float lean = i * 0.18f;
                Toon.Part(PrimitiveType.Cylinder, root, new Vector3(lean, 0.5f + i * 0.9f, 0f), new Vector3(0.45f - i * 0.04f, 0.45f, 0.45f - i * 0.04f),
                    i % 2 == 0 ? Toon.Hex("B5814B") : Toon.Hex("9C6B3A"), new Vector3(0f, 0f, -6f), i == 0);
            }
            Vector3 top = new Vector3(0.9f, 4.6f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f;
                var leaf = Toon.Empty("Leaf", root, top, new Vector3(0f, a, 0f));
                Toon.Part(PrimitiveType.Sphere, leaf, new Vector3(0f, -0.15f, 1.1f), new Vector3(0.7f, 0.12f, 2.2f), Toon.Leaf, new Vector3(18f, 0f, 0f));
            }
            Toon.Part(PrimitiveType.Sphere, root, top + new Vector3(0.2f, -0.35f, 0.15f), Vector3.one * 0.35f, Toon.Hex("6B4A2B"));
            Toon.Part(PrimitiveType.Sphere, root, top + new Vector3(-0.15f, -0.4f, -0.1f), Vector3.one * 0.35f, Toon.Hex("6B4A2B"));
        }

        static void Rock(Transform parent, Vector3 pos, float s)
        {
            Toon.Part(PrimitiveType.Sphere, parent, pos + Vector3.up * 0.25f * s, new Vector3(1.4f, 0.9f, 1.1f) * s, Toon.Hex("A7A2B5"),
                new Vector3(0f, Random.Range(0f, 360f), 0f), true, "Rock");
        }

        static void Hut(Transform parent, Vector3 pos)
        {
            var root = Toon.Empty("Bait Shack", parent, pos);
            Toon.Part(PrimitiveType.Cube, root, new Vector3(0f, 1.2f, 0f), new Vector3(4f, 2.4f, 3f), Toon.Hex("FF9E6B"), default, true);
            Toon.Part(PrimitiveType.Cube, root, new Vector3(0f, 2.7f, 0f), new Vector3(4.8f, 0.3f, 3.8f), Toon.Hex("E05A6A"), new Vector3(0f, 0f, 0f));
            Toon.Part(PrimitiveType.Cube, root, new Vector3(0f, 1f, 1.52f), new Vector3(1f, 2f, 0.05f), Toon.Hex("7A4B2E"));
            Toon.Part(PrimitiveType.Cube, root, new Vector3(1.3f, 1.5f, 1.52f), new Vector3(0.8f, 0.6f, 0.05f), Toon.Sky);
            // Sign with a fish on it
            Toon.Part(PrimitiveType.Cube, root, new Vector3(0f, 3.3f, 1.2f), new Vector3(2.4f, 0.8f, 0.1f), Color.white);
            Toon.Part(PrimitiveType.Sphere, root, new Vector3(0f, 3.3f, 1.26f), new Vector3(1f, 0.45f, 0.05f), Toon.Orange);
        }

        static void Crate(Transform parent, Vector3 pos)
        {
            Toon.Part(PrimitiveType.Cube, parent, pos + Vector3.up * 0.4f, Vector3.one * 0.8f, Toon.Hex("C48A4F"),
                new Vector3(0f, Random.Range(-15f, 15f), 0f), true, "Crate");
        }

        // ---------- player and camera ----------

        static PlayerController BuildPlayer(Vector3 pos)
        {
            var go = new GameObject("Player");
            go.SetActive(false); // add everything, then wake up together
            go.transform.position = pos;

            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.6f;
            cc.radius = 0.38f;
            cc.center = new Vector3(0f, 0.8f, 0f);
            cc.stepOffset = 0.2f; // lower than the smallest fish, so you don't stand on them

            go.AddComponent<PlayerStats>();
            go.AddComponent<FishingRod>();
            go.AddComponent<PlayerCombat>();
            var pc = go.AddComponent<PlayerController>();
            go.SetActive(true);
            return pc;
        }

        static ThirdPersonCamera SetUpCamera(PlayerController player)
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Toon.Sky;
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.transform.position = player.transform.position + new Vector3(0f, 3f, -6f);

            var tpc = cam.GetComponent<ThirdPersonCamera>();
            if (tpc == null) tpc = cam.gameObject.AddComponent<ThirdPersonCamera>();
            tpc.Target = player.transform;
            return tpc;
        }
    }
}
