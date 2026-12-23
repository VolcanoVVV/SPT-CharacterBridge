using System;
using System.IO;
using UnityEngine;

namespace CharacterBridge {
// Owned by the client session. Never load a model, script or shader from a
// user-supplied path here. The six client resources are built by Unity 6.
internal sealed class PortraitResources : IDisposable {
    readonly Func<string, AssetBundle> load;
    AssetBundle scene, edge, render, eyes;
    Shader contour;
    bool active, disposed;
    internal Shader Contour => contour;
    internal bool Active => active;
    internal PortraitResources(Func<string, AssetBundle> load = null) {
        this.load = load ?? Embedded;
    }

    internal static AssetBundle Embedded(string part) {
        string name = "CharacterBridge." + part + ".bundle";
        using var stream = typeof(PortraitResources).Assembly.GetManifestResourceStream(name)
            ?? throw new FileNotFoundException(name);
        if (stream.Length <= 0 || stream.Length > int.MaxValue) throw new InvalidDataException(name);
        var bytes = new byte[(int)stream.Length];
        int read = 0;
        while (read < bytes.Length) {
            int count = stream.Read(bytes, read, bytes.Length - read);
            if (count == 0) throw new EndOfStreamException(name);
            read += count;
        }
#if CB_IL2CPP
        // The file request is present in EFT. Its synchronous memory loader
        // can be stripped even though interop still exposes the C# method.
        if (Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall("UnityEngine.AssetBundle::LoadFromMemory_Internal_Injected") == IntPtr.Zero) {
            var path = BundleCache(BepInEx.Paths.CachePath, bytes);
            var request = AssetBundle.LoadFromFileAsync(path);
            if (request == null) throw new IOException("Cannot request " + name);
            return request.assetBundle;
        }
#endif
        return AssetBundle.LoadFromMemory(bytes);
    }

#if CB_IL2CPP
    internal static string BundleCache(string root, byte[] bytes) {
        var directory = Path.Combine(root, "CharacterBridge");
        var digest = System.Security.Cryptography.SHA256.HashData(bytes);
        var path = Path.Combine(directory, Convert.ToHexString(digest) + ".bundle");
        for (var parent = new DirectoryInfo(directory); parent != null; parent = parent.Parent)
            if (parent.LinkTarget != null) throw new IOException("Linked Core cache");
        Directory.CreateDirectory(directory);
        if (new FileInfo(path).LinkTarget != null) throw new IOException("Linked Core bundle");
        if (!File.Exists(path)) {
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(bytes);
        }
        using var input = File.OpenRead(path);
        if (input.Length != bytes.Length || !System.Security.Cryptography.SHA256.HashData(input).AsSpan().SequenceEqual(digest))
            throw new InvalidDataException("Invalid cached Core bundle");
        return path;
    }
#endif

    AssetBundle Open(string part) {
        if (disposed) throw new ObjectDisposedException(nameof(PortraitResources));
        var bundle = load(part);
        if (!bundle) throw new InvalidDataException("Cannot load Unity 6 " + part + " bundle");
        return bundle;
    }

    internal AssetBundle Renderer(RigAddresses addresses) {
        if (disposed) throw new ObjectDisposedException(nameof(PortraitResources));
        if (addresses.Has(RigAddresses.Portrait)) return null;
        if (!render) render = Open("Render");
        return render;
    }

    // Install before ResolveDisplay chooses the eye layout. Older profiles
    // without an explicit map depend on this mesh/texture catalog.
    internal void LoadEyes(Action<string> report) {
        if (disposed) throw new ObjectDisposedException(nameof(PortraitResources));
        if (eyes) return;
        try {
            eyes = Open("Eyes");
            EyeDriver.Install(RigAssets.Load<Shader>(eyes, "assets/eyefilm.shader"),
                RigAssets.Load<TextAsset>(eyes, "assets/eyeindex.txt").text);
            if (!EyeDriver.Filter) throw new InvalidDataException("Unsupported EyeFilm");
        } catch (Exception error) {
            EyeDriver.Install(null, null);
            Drop(ref eyes);
            report?.Invoke("Using authored eye textures: " + error);
        }
    }

    internal void Activate() {
        if (disposed) throw new ObjectDisposedException(nameof(PortraitResources));
        if (active) return;
        try {
            edge = Open("Edge");
            contour = RigAssets.Load<Shader>(edge, "assets/edgeresolve.shader");
            if (!contour.isSupported || contour.name != "Hidden/CharacterBridge/EdgeResolve")
                throw new InvalidDataException("Invalid EdgeResolve");
            scene = Open("Scene");
            Portrait.SetSceneReceiver(RigAssets.Load<Shader>(scene, "assets/scenereceiver.shader"));
            active = true;
        } catch {
            Release();
            throw;
        }
    }

    static void Drop(ref AssetBundle bundle) {
        var owned = bundle;
        bundle = null;
        if (owned) owned.Unload(true);
    }

    internal void Release() {
        if (!ReferenceEquals(eyes, null)) {
            EyeDriver.Install(null, null);
            Drop(ref eyes);
        }
        if (!active && ReferenceEquals(render, null) && ReferenceEquals(scene, null) && ReferenceEquals(edge, null)) return;
        contour = null;
        try {
            if (active) {
                active = false;
                Portrait.SetContour(null, Color.white, 0, 0, false);
                Portrait.SetEnvironment(0, 0, 0, 0);
                Portrait.SetLighting(null);
                Portrait.SetSceneReceiver(null);
                Portrait.SetInkDistance(false);
                Portrait.SetFoldStyle(0, 0, 0);
                Portrait.SetInkResponse(.82f, .68f);
                Portrait.FogGain = Portrait.SnowGain = Portrait.FarGain = 1;
                Portrait.FarStart = 15;
                Portrait.FarEnd = 65;
                Portrait.SetIllustration(.72f, 1);
                Shader.SetGlobalVector("_CBStyleSwitch", Vector4.zero);
            }
        } finally {
            try { Drop(ref scene); }
            finally { try { Drop(ref edge); } finally { Drop(ref render); } }
        }
    }

    public void Dispose() {
        if (disposed) return;
        disposed = true;
        Release();
    }
}
}
