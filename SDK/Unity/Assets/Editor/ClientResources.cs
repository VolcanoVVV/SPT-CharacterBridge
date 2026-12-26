using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CharacterBridge.EditorTools
{
    public static class ClientResources
    {
        static AssetBundleBuild Job(string name, params string[] paths)
        {
            return new AssetBundleBuild {assetBundleName = "characterbridge-" + name + ".bundle", assetNames = paths};
        }

        [MenuItem("CharacterBridge/构建客户端资源")]
        public static void Build() => BuildResources(true);
        public static void BuildCore() => BuildResources(false);
        static void BuildResources(bool withDance)
        {
            var jobs = new System.Collections.Generic.List<AssetBundleBuild> {
                Job("gear", "Assets/Editor/Equipment1.shader"),
                Job("edge", "Assets/EdgeResolve.shader"),
                Job("eyes", "Assets/EyeFilm.shader", "Assets/EyeIndex.txt"),
                Job("lens", "Assets/Editor/PreviewLens/Lens.shader", "Assets/Editor/PreviewLens/Hide.shader"),
                Job("scene", "Assets/SceneReceiver.shader"),
                Job("render", "Assets/Toon.shader", "Assets/Portrait.shader"),
            };
            if (withDance)
            {
                jobs.Add(Job("library", "Assets/LibraryBlur.shader"));
                jobs.Add(Job("preview", "Assets/ActionCard.shader"));
            }
            var output = Path.GetFullPath("../Build/ClientResources");
            Directory.CreateDirectory(output);
            var manifest = BuildPipeline.BuildAssetBundles(output, jobs.ToArray(),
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
                            if (path == "Assets/EdgeResolve.shader") {
                                var probe = new Material(shader);
                                try {
                                    if (probe.FindPass("EdgeResolve") != 0 || probe.FindPass("LocalPortrait") != 4)
                                        throw new Exception("EdgeResolve pass layout changed.");
                                } finally { UnityEngine.Object.DestroyImmediate(probe); }
                            }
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
            Directory.CreateDirectory(resources);
            foreach (var job in jobs)
            {
                var file = job.assetBundleName;
                bool embedded = file == "characterbridge-gear.bundle" || file == "characterbridge-edge.bundle" || file == "characterbridge-eyes.bundle" ||
                                file == "characterbridge-lens.bundle" || file == "characterbridge-scene.bundle";
                if (embedded) File.Copy(Path.Combine(output, file), Path.Combine(resources, file), true);
                // The role verification tools also open the shared renderer from Stage.
                if (file == "characterbridge-render.bundle")
                {
                    Directory.CreateDirectory(BuildBridge.Stage);
                    File.Copy(Path.Combine(output, file), Path.Combine(BuildBridge.Stage, file), true);
                }
            }
            Debug.Log(withDance ? "Verified eight CharacterBridge client bundles." : "Verified six CharacterBridge client bundles.");
        }
    }
}
