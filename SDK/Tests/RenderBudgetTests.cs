using System;
using System.IO;
using System.Linq;
using CharacterBridge;
using UnityEngine;
using Object = UnityEngine.Object;

// Fixed poses, real pilot assets and the production command buffers. Never
// use an editor camera's default depth, post stack or an installed game.
public static class RenderBudgetTests {
    static void Require(bool ok, string why) {
        if (!ok) throw new InvalidOperationException(why);
    }

    sealed class Subject : IDisposable {
        public GameObject root;
        public SkinnedMeshRenderer skin;
        public Portrait fx;
        AssetBundle pack;
        public Subject(string id, AssetBundle shared, PortraitStyle style) {
            string key = "characterbridge/" + id.ToLowerInvariant() + ".bundle";
            string path = Path.Combine(Environment.GetEnvironmentVariable("CB_GAME"),
                "SPT_Runtime/user/mods/Volcano-" + id, "bundles", key);
            pack = AssetBundle.LoadFromFile(path);
            try {
                var p = CharacterAsset.Read(pack, key);
                root = Object.Instantiate(pack.LoadAllAssets<GameObject>().Single());
                root.SetActive(true);
                skin = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                skin.enabled = skin.updateWhenOffscreen = true;
                skin.gameObject.layer = 22;
                var shader = CharacterAsset.ResolveRenderer(p, pack, shared, skin);
                fx = new Portrait(p, shader);
                fx.SetCompositeContract(PreviewStageTests.RawCrc(id));
                fx.Track(skin, null);
                fx.SetPreview(skin, true);
                style.Apply(fx);
                var pose = new Mesh();
                try {
                    skin.BakeMesh(pose);
                    pose.RecalculateBounds();
                    skin.localBounds = pose.bounds;
                } finally { Object.DestroyImmediate(pose); }
            } catch { Dispose(); throw; }
        }
        public void Place(float x) {
            root.transform.position += new Vector3(x,0,0) - skin.bounds.center;
        }
        public void Dispose() {
            fx?.Dispose();
            if (root) Object.DestroyImmediate(root);
            if (pack) pack.Unload(true);
        }
    }

    public static void Run() {
        using var resources = new PortraitResources(part => AssetBundle.LoadFromFile(
            Path.GetFullPath("../Build/ClientResources/characterbridge-" + part.ToLowerInvariant() + ".bundle")));
        resources.Activate();
        var style = new PortraitStyle();
        style.Apply(resources.Contour, 1);
        var previous = RenderTexture.active;
        var scissor = PortraitPlatform.Scissor;
        var shared = AssetBundle.LoadFromFile(Path.GetFullPath("../Build/ClientResources/characterbridge-render.bundle"));
        var cam = new GameObject("Budget").AddComponent<Camera>();
        cam.enabled = false;
        cam.renderingPath = RenderingPath.DeferredShading;
        cam.allowHDR = cam.allowMSAA = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.09f,.12f,.15f,.27f);
        cam.transform.SetPositionAndRotation(new Vector3(0,0,3), Quaternion.LookRotation(Vector3.back));
        cam.cullingMask = 1 << 22;
        try {
            using var a = new Subject("Daniya", shared, style);
            using var b = new Subject("Perlica", shared, style);
            PortraitPlatform.Scissor = false;
            foreach (var dims in new[] { (1920,1080), (3840,2160), (5420,2464), (1280,720) })
                Compare(cam, a, b, dims.Item1, dims.Item2);
            MeasurePasses(cam,a,b,style);
            b.root.SetActive(false);
            DanceDepth(cam,a,"Daniya");
            a.root.SetActive(false);
            b.root.SetActive(true);
            DanceDepth(cam,b,"Perlica");
            a.root.SetActive(true);
            b.root.SetActive(false);
            Shadows(cam,a);
            a.fx.Detach(cam); b.fx.Detach(cam);
            Require(cam.commandBufferCount == 0, "Camera retained stale commands");
            Debug.Log("RENDER BUDGET PASS");
        } finally {
            PortraitPlatform.Scissor = scissor;
            RenderTexture.active = previous;
            Object.DestroyImmediate(cam.gameObject);
            shared.Unload(true);
        }
    }

    // Offline attribution only. These interventions change the image and
    // are never applied to a live camera or written to workshop settings.
    static void MeasurePasses(Camera cam, Subject a, Subject b, PortraitStyle style) {
        if (Environment.GetEnvironmentVariable("CB_PASS_BENCH")!="1") return;
        var active=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(3840,2160,24,RenderTextureFormat.ARGB32);
        var sync=new Texture2D(1,1,TextureFormat.RGBA32,false);
        var batch=new Portrait.Batch { Transient=true, Partition=true };
        var timer=new System.Diagnostics.Stopwatch();
        double[] elapsed=new double[61], prepare=new double[61];
        try {
            cam.targetTexture=rt;
            cam.transform.position=new Vector3(0,0,3);
            cam.fieldOfView=60;
            cam.ResetProjectionMatrix();
            a.Place(-1.17f); b.Place(1.17f);
            // Balanced rows. Each intervention follows every other one once.
            foreach(char phase in "WABDCBCADCDBADACB") {
                bool ink=phase!='B'&&phase!='D', shadows=phase!='C'&&phase!='D';
                Portrait.SetIllustration(style.transmission,ink?style.line:0);
                a.fx.SetShadows(shadows?style.shadows:0,style.softness);
                b.fx.SetShadows(shadows?style.shadows:0,style.softness);
                for(int i=phase=='W'?-120:-12;i<elapsed.Length;++i) {
                    timer.Restart();
                    batch.Reset();
                    bool ok=a.fx.PrepareOverview(cam,batch)&&b.fx.PrepareOverview(cam,batch);
                    long submitted=timer.ElapsedTicks;
                    cam.Render();
                    RenderTexture.active=rt;
                    sync.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    timer.Stop();
                    Require(ok && batch.Groups==1,"pass benchmark layout");
                    if(i<0)continue;
                    prepare[i]=submitted*1000d/System.Diagnostics.Stopwatch.Frequency;
                    elapsed[i]=timer.Elapsed.TotalMilliseconds;
                }
                if(phase=='W')continue;
                Array.Sort(prepare);Array.Sort(elapsed);
                Debug.Log($"PASS COST {phase} ink={ink} shadows={a.fx.CasterDraws+b.fx.CasterDraws} prep={prepare[30]:F4} total={elapsed[30]:F4} p95={elapsed[57]:F4} ms");
            }
        } finally {
            a.fx.Detach(cam);b.fx.Detach(cam);
            Portrait.SetIllustration(style.transmission,style.line);
            style.Apply(a.fx);style.Apply(b.fx);
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(sync);
        }
    }

    // Suppress only the native scene draw, after the portrait has been
    // submitted. A solid occluder must still win with the repair active.
    static void DanceDepth(Camera cam,Subject a,string id) {
        const int w=640,h=360;
        var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var frame=new Texture2D(w,h,TextureFormat.RGBA32,false);
        var prior=RenderTexture.active;
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
        var mat=new Material(Shader.Find("Unlit/Color")){color=Color.green};
        var pos=cam.transform.position;
        var rot=cam.transform.rotation;
        var mask=cam.cullingMask;
        var fx=a.fx;
        try {
            wall.layer=21;
            wall.GetComponent<Renderer>().sharedMaterial=mat;
            wall.transform.localScale=new Vector3(12,12,.05f);
            cam.targetTexture=target;
            a.Place(0);
            fx.SetPreview(a.skin,false);
            var batch=new Portrait.Batch{Transient=true};
            Color32[] Draw(bool omit,bool repair,bool cover=false) {
                wall.SetActive(cover);
                cam.cullingMask=mask|(1<<21);
                batch.Reset();
                Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Visible,repair?a.skin:null),"orbit prepare "+fx.Status);
                if(omit&&!cover)
                    cam.cullingMatrix=cam.projectionMatrix*Matrix4x4.Translate(new Vector3(100,0,0))*cam.worldToCameraMatrix;
                else if(omit)cam.cullingMask=1<<21;
                try { cam.Render(); }
                finally { cam.ResetCullingMatrix(); }
                RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
                return frame.GetPixels32();
            }
            foreach(int yaw in new[]{0,90,180,270}){
                var angle=Quaternion.Euler(0,yaw,0);
                cam.transform.SetPositionAndRotation(angle*pos,angle*rot);
                wall.transform.SetPositionAndRotation(cam.transform.position*.5f,angle);
                var normal=Draw(false,false);
                var missing=Draw(true,false);
                var restored=Draw(true,true);
                var intact=Draw(false,true);
                var covered=Draw(true,true,true);
                var baseline=Draw(true,false,true);
                var center=baseline[h/2*w+w/2];
                Require(center.g>150 && center.r<40 && center.b<40,"missing opaque wall");
                int lost=0,recovered=0,changed=0,leaks=0;
                int Diff(Color32 a0,Color32 b0)=>Math.Abs(a0.r-b0.r)+Math.Abs(a0.g-b0.g)+Math.Abs(a0.b-b0.b);
                for(int i=0;i<normal.Length;i++){
                    if(Diff(normal[i],missing[i])>60){
                        lost++;
                        if(Diff(normal[i],restored[i])<20)recovered++;
                    }
                    if(Diff(normal[i],intact[i])>10)changed++;
                    if(Diff(covered[i],baseline[i])>10)leaks++;
                }
                Debug.Log($"ORBIT DEPTH {id} yaw={yaw} lost={lost} recovered={recovered} changed={changed} leaks={leaks}");
                Require(lost>100&&recovered==lost&&changed==0&&leaks==0,"orbit occlusion "+id+" "+yaw);
            }
        } finally {
            fx.Detach(cam);
            fx.SetPreview(a.skin,true);
            cam.cullingMask=mask;
            cam.transform.SetPositionAndRotation(pos,rot);
            cam.targetTexture=null;
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(frame);
            Object.DestroyImmediate(wall);
            Object.DestroyImmediate(mat);
        }
    }

    static void Shadows(Camera cam, Subject a) {
        const int w=1920, h=1080;
        var rt = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var active = RenderTexture.active;
        var frame = new Texture2D(w,h,TextureFormat.RGBA32,false);
        cam.targetTexture=rt;
        var batch = new Portrait.Batch { Transient=true };
        var fx=a.fx;
        a.Place(0);
        fx.SetPreview(a.skin,false);
        try {
            byte[] Draw(float z,float fov,bool adaptive,float power=.31f,float x=.25f) {
                cam.transform.position=new Vector3(0,0,z);
                cam.fieldOfView=fov;
                cam.ResetProjectionMatrix();
                batch.Reset();
                fx.AdaptiveShadows=adaptive;
                fx.SetShadows(power,.56f,new Vector3(x,.4f,1));
                Require(fx.PreparePlayer(cam,batch,Portrait.Vision.Visible),"player "+fx.Status);
                cam.Render();
                RenderTexture.active=rt;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
                Debug.Log($"SHADOW z={z} fov={fov} adaptive={adaptive} body={fx.BodyPixels} head={fx.HeadPixels} draws={fx.CasterDraws}");
                return frame.GetRawTextureData();
            }
            var near=Draw(3,60,false);
            Require(near.SequenceEqual(Draw(3,60,true)) && fx.BodyPixels==1024L*1024 && fx.CasterDraws>0,"near shadows");
            Require(!near.SequenceEqual(Draw(3,60,true,.31f,-.75f)),"key change");
            Require(near.SequenceEqual(Draw(3,60,true)),"key restore");
            Draw(4.7f,34,false);
            Require(fx.HeadPixels==1024L*1024,"middle baseline");
            Draw(4.7f,34,true);
            Require(fx.HeadPixels==512L*512 && fx.BodyPixels==512L*512,"middle head");
            Draw(4.7f,18,true);
            Require(fx.HeadPixels==1024L*1024,"head zoom");
            var far=Draw(14,60,false);
            var reduced=Draw(14,60,true);
            int changed=0,peak=0;
            for(int i=0;i<far.Length;++i) {
                int d=Math.Abs(far[i]-reduced[i]);
                if(d>0){++changed;peak=Math.Max(peak,d);}
            }
            Require(fx.BodyPixels==256L*256 && fx.HeadPixels==0,"far budget");
            Require(peak<=10,"excessive shadow error "+peak);
            batch.ShadowOverride=false;
            Require(far.SequenceEqual(Draw(14,60,true)),"A shadow override");
            batch.ShadowOverride=true;
            Require(reduced.SequenceEqual(Draw(14,60,false)),"B shadow override");
            batch.ShadowOverride=null;
            fx.SetPerformanceLight(a.skin,true);
            Draw(14,60,true);
            Require(fx.BodyPixels==256L*256,"world lighting fallback");
            fx.SetPerformanceLight(a.skin,false);
            fx.ShadowQuality=2;
            Draw(14,60,true);
            Require(fx.BodyPixels==512L*512,"high quality");
            fx.ShadowQuality=1;
            Draw(14,18,true);
            Require(fx.BodyPixels==512L*512,"zoom");
            Draw(3,60,true,0);
            Require(fx.LastMaps==0 && fx.CasterDraws==0 && fx.BodyPixels+fx.HeadPixels==0,"zero strength");
            Require(near.SequenceEqual(Draw(3,60,true)),"near restore");
            Debug.Log($"SHADOW DELTA changedChannels={changed} peak={peak}");
            Debug.Log("SHADOW PASS");
        } finally {
            fx.Detach(cam);
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(frame);
        }
    }

    static void Compare(Camera cam, Subject a, Subject b, int w, int h) {
        var rt = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
        var active = RenderTexture.active;
        var frame = new Texture2D(w,h,TextureFormat.RGBA32,false);
        cam.targetTexture = rt;
        cam.fieldOfView = 60;
        cam.ResetProjectionMatrix();
        cam.transform.position = new Vector3(0,0,3);
        var batch = new Portrait.Batch();
        try {
            void Render(bool temp, bool partition, int groups, Subject first, Subject second) {
                batch.Reset();
                batch.Transient = temp;
                batch.Partition = partition;
                Require(first.fx.PrepareOverview(cam,batch), "first missing " + first.fx.Status);
                Require(second.fx.PrepareOverview(cam,batch), "second missing " + second.fx.Status);
                Require(batch.Active == 2 && batch.Groups == groups && second.fx.SharedWith(cam) == (groups == 1),
                    $"partition {w} groups={batch.Groups} expected={groups} first={first.fx.Status}/{first.fx.LastStrokeName}/{first.fx.Temporary(cam)} second={second.fx.Status}/{second.fx.LastStrokeName}/{second.fx.Temporary(cam)}");
                Require(first.fx.Temporary(cam) == temp && (groups == 1 || second.fx.Temporary(cam) == temp),
                    "Unexpected attachment lifetime");
                Require(first.fx.Regions(cam) == 3-groups, "Wrong resolve count");
                cam.Render();
                RenderTexture.active = rt;
                frame.ReadPixels(new Rect(0,0,w,h),0,0,false);
            }
            void Match(byte[] reference,string label) {
                var actual = frame.GetRawTextureData<byte>();
                int changed=0,peak=0;
                for (int i=0; i<reference.Length; ++i) {
                    int diff=Math.Abs(reference[i]-actual[i]);
                    if(diff>0){++changed;peak=Math.Max(peak,diff);}
                }
                Require(changed==0,$"{label} {w} changed={changed} peak={peak}");
            }
            a.Place(-1.17f); b.Place(1.17f);
            Render(false,false,2,a,b);
            var expected=frame.GetRawTextureData();
            int left=0,right=0;
            for(int i=0;i<expected.Length;i+=4)
                if(expected[i]+2*expected[i+1]+expected[i+2]>=384){
                    if(i/4%w<w/2)++left;else ++right;
                }
            Require(left>400 && right>400,"Empty dual portrait");
            Render(true,false,2,a,b);
            Match(expected,"temporary");
            Render(true,true,1,a,b);
            Match(expected,"disjoint");
            Require(a.fx.ReadWork(cam,out long bytes,out int area) && bytes==4L*w*h &&
                !b.fx.ReadWork(cam,out _,out _) && !a.fx.PreviewCapture(cam) && !a.fx.LensTarget(cam),
                "Shared temporary exposed to a borrower");
            Render(true,true,1,b,a);
            Match(expected,"reverse");
            Debug.Log($"DUAL METRICS {w}x{h} bytes={2*bytes}->{bytes} regions={area} lit={left}/{right} diff=0");
            if (w==1920) {
                PortraitPlatform.Scissor=true;
                try {
                    Render(true,false,2,a,b);
                    Match(expected,"native pooled");
                    Render(true,true,1,a,b);
                    Match(expected,"native to partition");
                    Render(true,false,2,a,b);
                    Match(expected,"partition to native");
                } finally { PortraitPlatform.Scissor=false; }
            }
            Debug.Log($"DUAL CAPTURE PASS {w}x{h}");
            // Keep the same depth, post stack and pose. Synchronize with a
            // single pixel, excluding attachment changes and warmup frames.
            if (w==3840 && Environment.GetEnvironmentVariable("CB_RESOLVE_BENCH")=="1") {
                var sync=new Texture2D(1,1,TextureFormat.RGBA32,false);
                try {
                    var watch=new System.Diagnostics.Stopwatch();
                    // Warm the whole camera first. Two complementary blocks
                    // limit bias from clock ramp-up and ordering.
                    foreach(char phase in "WABBABAAB") {
                        bool grouped=phase=='B';
                        batch.Transient=batch.Partition=grouped;
                        double[] times=new double[61];
                        for(int i=phase=='W'?-120:-12;i<times.Length;i++) {
                            watch.Restart();
                            batch.Reset();
                            bool ok=a.fx.PrepareOverview(cam,batch)&&b.fx.PrepareOverview(cam,batch);
                            cam.Render();
                            RenderTexture.active=rt;
                            sync.ReadPixels(new Rect(0,0,1,1),0,0,false);
                            watch.Stop();
                            Require(ok&&batch.Groups==(grouped?1:2),"unexpected benchmark group");
                            if(i>=0)times[i]=watch.Elapsed.TotalMilliseconds;
                        }
                        Array.Sort(times);
                        if(phase!='W')Debug.Log($"DUAL BENCH {w} phase={phase} n={times.Length} median={times[30]:F3} p95={times[57]:F3} ms");
                    }
                } finally { Object.DestroyImmediate(sync); }
            }
            a.Place(-.19f);b.Place(.19f);
            Render(false,false,2,a,b);
            expected=frame.GetRawTextureData();
            Render(true,true,2,a,b);
            Match(expected,"overlap");
            Render(true,true,2,b,a);
            var reversed=frame.GetRawTextureData();
            Render(false,false,2,b,a);
            Match(reversed,"overlap reverse");
            Render(true,true,2,a,b);
            Match(expected,"overlap restore order");
            a.Place(-1.17f);b.Place(1.17f);
            Render(true,true,1,a,b);
            b.fx.Detach(cam);
            b.root.SetActive(false);
            batch.Reset();
            Require(a.fx.PrepareOverview(cam,batch) && a.fx.Regions(cam)==1,"stale follower");
            cam.Render();
            b.root.SetActive(true);
            Render(true,true,1,a,b);
            Debug.Log("OVERLAP RESTORE PASS "+w);
        } finally {
            a.fx.Detach(cam);b.fx.Detach(cam);
            cam.targetTexture=null;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(frame);
        }
    }
}
