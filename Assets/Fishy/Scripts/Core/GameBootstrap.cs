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
            if (FindAnyObjectByType<GameBootstrap>() != null) return;
            new GameObject("Fishy Game").AddComponent<GameBootstrap>();
        }

        void Awake()
        {
            GameState.Reset();
            Progression.Load();
            Look.ApplyGlobals();
            Settings.Load();
            Sfx.Init();
            Music.Begin();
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
            var menu = new GameObject("Menus").AddComponent<GameMenu>();
            menu.Player = player;
            menu.Shop = shop;
            menu.Cam = cam;
            Net.Ensure();

            LostCoins.SpawnIfAny();
        }

        static readonly Vector3 ShackPosition = new Vector3(-3f, 0f, -12f);

        void OnDisable() => GameInput.StopRumble();

        // ---------- world ----------

        void BuildWorld()
        {
            var world = new GameObject("World").transform;

            // The modelled shore (Tools/Blender/shore_map.py). Without it, fall back to the shapes below.
            bool modelled = BuildShoreModel(world);
            if (!modelled)
                BuildGreyBoxGround(world);
            Look.BuildSea(world);
            Look.BuildClouds(world);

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

            if (!modelled)
                BuildGreyBoxProps(world);
        }

        /// <summary>
        /// Loads Resources/World/World_Shore (made by Tools/Blender/shore_map.py, which puts the Bait Shack at
        /// ShackPosition: change both together). Adds colliders by object name: "Ground" gets a MeshCollider,
        /// "Col_###" boxes become invisible BoxColliders, everything else is scenery. Returns false if it's missing.
        /// </summary>
        static bool BuildShoreModel(Transform world)
        {
            var prefab = Resources.Load<GameObject>("World/World_Shore");
            if (prefab == null) return false;
            var map = Instantiate(prefab, world);
            map.name = "Shore Map";
            FisherModel.ApplyToon(map);
            foreach (var mf in map.GetComponentsInChildren<MeshFilter>(true))
            {
                var go = mf.gameObject;
                var mr = go.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null) continue;
                if (go.name.StartsWith("Col_"))
                {
                    var b = mf.sharedMesh.bounds;
                    var col = go.AddComponent<BoxCollider>();
                    col.center = b.center;
                    col.size = b.size;
                    if (mr != null) mr.enabled = false;
                }
                else if (go.name == "Ground")
                {
                    go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
                else if (mr != null && (go.name == "Decor" || go.name.EndsWith("_Far") || go.name == "Far"))
                {
                    // Grass, pebbles and the far side of the bay: no shadows to draw.
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            return true;
        }

        /// <summary>The old grey-box beach, used when the shore model isn't there.</summary>
        static void BuildGreyBoxGround(Transform world)
        {
            // Sand: top surface at y = 0, from the shore back inland.
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -0.5f, World.ShoreZ - 25f), new Vector3(90f, 1f, 50f), Toon.Hex("6F8F4E"), default, true, "Grass");
            // Pebbly shore between the grass and the water
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -0.495f, World.ShoreZ - 3f), new Vector3(90f, 1f, 5f), Toon.Sand, default, false, "Shore");
            // Wet sand strip
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -0.49f, World.ShoreZ - 0.8f), new Vector3(90f, 1f, 1.6f), Toon.Hex("A99E82"), default, false, "Wet Shore");
            // Sloped beach into the water so yanked fish skid onto the sand
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, -1.2f, World.ShoreZ + 1.6f), new Vector3(90f, 1f, 4f), Toon.Hex("8F8670"), new Vector3(22f, 0f, 0f), true, "Beach Slope");
            // Sea floor and water surface
            Toon.Part(PrimitiveType.Cube, world, new Vector3(0f, World.SeabedY - 0.5f, 30f), new Vector3(90f, 1f, 60f), Toon.DeepSea, default, true, "Seabed");
        }

        /// <summary>The old grey-box props (trees, rocks, hut, crates), used when the shore model isn't there.</summary>
        static void BuildGreyBoxProps(Transform world)
        {
            // Pine woods behind the shore and along the sides
            var rng = new System.Random(7);
            foreach (var p in new[] { new Vector2(-9f, -8f), new Vector2(-12f, -12f), new Vector2(11f, -10f), new Vector2(17f, -6f), new Vector2(-16f, -7f), new Vector2(14f, -14f) })
                Pine(world, new Vector3(p.x, 0f, p.y), 0.9f + (float)rng.NextDouble() * 0.5f, rng);
            for (int i = 0; i < 46; i++)
            {
                float x = -42f + i * 1.9f + (float)rng.NextDouble() * 1.2f;
                float z = -19f - (float)rng.NextDouble() * 8f;
                Pine(world, new Vector3(x, 0f, z), 1.1f + (float)rng.NextDouble() * 0.9f, rng);
            }
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 11; i++)   // stops before the shore slope
                    Pine(world, new Vector3(side * (31f + (float)rng.NextDouble() * 8f), 0f, -18f + i * 1.8f), 1f + (float)rng.NextDouble() * 0.8f, rng);
            Rock(world, new Vector3(7f, 0f, -3f), 1.2f);
            Rock(world, new Vector3(-6f, 0f, -2.5f), 0.8f);
            Rock(world, new Vector3(22f, 0f, -1f), 1.8f);
            Rock(world, new Vector3(-20f, 0f, -4f), 1.5f);
            Hut(world, ShackPosition);
            Crate(world, new Vector3(3.5f, 0f, -6f));
            Crate(world, new Vector3(4.3f, 0f, -6.5f));
            Crate(world, new Vector3(3.9f, 0.8f, -6.2f));
        }

        static void Wall(Transform parent, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>A low-poly pine: a faceted trunk and three stacked cone layers.</summary>
        static void Pine(Transform parent, Vector3 pos, float s, System.Random rng)
        {
            var root = Toon.Empty("Pine", parent, pos, new Vector3(0f, (float)rng.NextDouble() * 360f, 0f));
            root.localScale = Vector3.one * s;
            Color leaf = Color.Lerp(Toon.Hex("2F4F35"), Toon.Hex("446B45"), (float)rng.NextDouble());
            Look.Facets(root, "Trunk", 6, 0.22f, 0.16f, 0f, 1.4f, Toon.Hex("5C4433"));
            Look.Facets(root, "Leaves1", 7, 1.5f, 0f, 1.0f, 3.2f, leaf);
            Look.Facets(root, "Leaves2", 7, 1.15f, 0f, 2.3f, 4.6f, leaf * 1.06f);
            Look.Facets(root, "Leaves3", 6, 0.8f, 0f, 3.5f, 5.8f, leaf * 1.12f);
            // Every tree inside the walls is solid; the far woods don't need colliders.
            if (Mathf.Abs(pos.x) < 31f && pos.z > -24f)
            {
                var col = root.gameObject.AddComponent<CapsuleCollider>();
                col.radius = 0.3f; col.height = 3f; col.center = new Vector3(0f, 1.5f, 0f);
            }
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
            go.AddComponent<CoopRevive>();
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
            Look.SetUpSkyAndSun(cam);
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
