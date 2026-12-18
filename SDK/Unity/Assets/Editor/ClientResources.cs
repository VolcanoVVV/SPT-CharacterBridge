using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace com.volcano.characterbridge.EditorTools
{
    public static class ClientResources
    {
        static AssetBundleBuild Job(string name, params string[] paths)
        {
            return new AssetBundleBuild {assetBundleName = "characterbridge-" + name + ".bundle", assetNames = paths};
        }

        [MenuItem("CharacterBridge/Build Client Resources")]
        public static void Build()
        {
            var jobs = new[] {
                Job("gear", "Assets/Editor/Equipment1.shader"),
                Job("edge", "Assets/EdgeResolve.shader"),
                Job("eyes", "Assets/EyeFilm.shader", "Assets/EyeIndex.txt"),
                Job("lens", "Assets/Editor/PreviewLens/Lens.shader", "Assets/Editor/PreviewLens/Hide.shader"),
                Job("scene", "Assets/SceneReceiver.shader"),
                Job("render", "Assets/Toon.shader", "Assets/Portrait.shader"),
                Job("library", "Assets/LibraryBlur.shader"),
                Job("preview", "Assets/ActionCard.shader")
            };
            var output = Path.GetFullPath("../Build/ClientResources");
            Directory.CreateDirectory(output);
            var manifest = BuildPipeline.BuildAssetBundles(output, jobs,
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            if (!manifest) throw new Exception("Client resource build failed");
            foreach (var job in jobs)
            {
                if (manifest.GetAllDependencies(job.assetBundleName).Length != 0)
                    throw new Exception("External bundle dependency: " + job.assetBundleName);
                var bundle = AssetBundle.LoadFromFile(Path.Combine(output, job.assetBundleName));
                if (!bundle) throw new IOException(job.assetBundleName);
                try
                {
                    foreach (var path in job.assetNames)
                    {
                        if (path.EndsWith(".shader", StringComparison.Ordinal))
                        {
                            var shader = bundle.LoadAsset<Shader>(path);
                            if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                                throw new Exception("Shader verification failed: " + path);
                            if (path == "Assets/Editor/Equipment1.shader" &&
                                (shader.name != "Hidden/CharacterBridge/Gear1" || shader.passCount != 3))
                                throw new Exception("Gear shader does not match the client contract.");
                        }
                        else if (!bundle.LoadAsset<TextAsset>(path))
                            throw new Exception("Missing text asset: " + path);
                    }
                }
                finally { bundle.Unload(true); }
            }
            var resources = Path.GetFullPath("../Client/Resources");
            var stage = Path.GetFullPath("../Stage/BepInEx/plugins/CharacterBridge");
            Directory.CreateDirectory(resources);
            Directory.CreateDirectory(stage);
            foreach (var job in jobs)
            {
                var file = job.assetBundleName;
                bool embedded = file == "characterbridge-gear.bundle" || file == "characterbridge-edge.bundle" || file == "characterbridge-eyes.bundle" ||
                                file == "characterbridge-lens.bundle" || file == "characterbridge-scene.bundle";
                File.Copy(Path.Combine(output, file), Path.Combine(embedded ? resources : stage, file), true);
            }
            Debug.Log("Verified eight CharacterBridge client bundles.");
        }
    }
}
