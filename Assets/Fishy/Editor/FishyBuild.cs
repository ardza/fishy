using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Fishy.EditorTools
{
    /// <summary>
    /// Fishy > Build Windows: builds the game for Windows and zips it, ready to send to friends.
    /// Every build gets a new version stamp, so co-op refuses to mix different builds.
    /// Output: Builds/Fishy-&lt;version&gt;.zip next to the Assets folder.
    /// </summary>
    public static class FishyBuild
    {
        const string ScenePath = "Assets/Fishy/Scenes/Fishy.unity";

        [MenuItem("Fishy/Build Windows (zip for friends)")]
        public static void BuildWindows()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Fishy", "Stop playing first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string scene = EnsureScene();
            EnsureBossTemplates();
            string version = DateTime.Now.ToString("yyyy.MM.dd.HHmm");
            PlayerSettings.bundleVersion = version;
            PlayerSettings.productName = "Fishy";
            PlayerSettings.companyName = "Fishy";
            // Co-op testing often runs two copies on one PC: keep both running in the background.
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;

            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds"));
            string folder = Path.Combine(root, "Fishy-" + version);
            Directory.CreateDirectory(folder);

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scene },
                locationPathName = Path.Combine(folder, "Fishy.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                EditorUtility.DisplayDialog("Fishy", $"The build failed ({report.summary.result}). Check the Console for errors.", "OK");
                return;
            }

            // Two shortcuts for testing co-op on one PC.
            File.WriteAllText(Path.Combine(folder, "Host co-op test.bat"), "start \"\" \"%~dp0Fishy.exe\" -host\r\n");
            File.WriteAllText(Path.Combine(folder, "Join co-op test.bat"), "start \"\" \"%~dp0Fishy.exe\" -join\r\n");

            string zip = folder + ".zip";
            if (File.Exists(zip)) File.Delete(zip);
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(folder.Length + 1).Replace('\\', '/');
                    if (rel.Contains("DoNotShip")) continue;   // Burst debug info: not needed to play
                    archive.CreateEntryFromFile(file, "Fishy/" + rel, System.IO.Compression.CompressionLevel.Optimal);
                }
            }
            Debug.Log($"[Fishy] Built version {version}: {zip}");
            EditorUtility.RevealInFinder(zip);
        }

        /// <summary>The game builds itself in code, so the build only needs one empty scene.</summary>
        /// <summary>
        /// Saves a URP Lit material with normal maps and emission turned on next to each boss's textures, so a build
        /// keeps those shader features (materials made only in code would lose them).
        /// </summary>
        static void EnsureBossTemplates()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return;
            // Each boss has a folder of textures under Resources/Fish, named after it.
            foreach (string dir in AssetDatabase.GetSubFolders("Assets/Fishy/Resources/Fish"))
            {
                string name = Path.GetFileName(dir);
                string path = dir + "/" + name + "_Template.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) continue;
                var m = new Material(shader);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_EMISSION");
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + name + "_Body_Normal.png"));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                AssetDatabase.CreateAsset(m, path);
            }
            AssetDatabase.SaveAssets();
        }

        static string EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var s = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                EditorSceneManager.SaveScene(s, ScenePath);
                AssetDatabase.Refresh();
            }
            return ScenePath;
        }
    }
}
