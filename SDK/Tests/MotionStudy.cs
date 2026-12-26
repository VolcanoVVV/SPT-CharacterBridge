using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using CharacterBridge;

// Offline counterfactuals only. Never write Transforms, change a recipe or
// let trial velocities feed back into the production solver.
internal sealed class MotionStudy {
    sealed class Link {
        public Transform bone;
        public int depth,children;
        public Link parent, guide;
        public Vector3 rest, previous, velocity, point, correction, guided;
        public Quaternion orientation;
        public float length;
    }
    readonly Link[] links;
    int guides, observations, comparisons;
    float stretch, peak, guidePeak;
    double distance2, guide2;

    internal MotionStudy(Profile p, Dictionary<string, Transform> bones) {
        var map = p.secondary.Where(n=>n.group=="Hair").ToDictionary(n=>bones[n.bone],
            n=>new Link { bone=bones[n.bone], rest=bones[n.bone].position });
        foreach (var node in map.Values) {
            if (!node.bone.parent || !map.TryGetValue(node.bone.parent, out node.parent)) continue;
            node.parent.children++;
            node.length=Vector3.Distance(node.rest,node.parent.rest);
            for (var parent=node.parent; parent!=null; ) {
                node.depth++;
                if (!parent.bone.parent || !map.TryGetValue(parent.bone.parent,out var next)) break;
                parent=next;
            }
        }
        links=map.Values.OrderBy(x=>x.depth).ThenBy(x=>x.bone.name,StringComparer.Ordinal).ToArray();
        // Preserve a real root, use the nearest independent guide on the
        // same level. Keep the follower's original rest orientation.
        var leaders=new List<Link>();
        foreach (var n in links) {
            n.orientation=n.bone.rotation;
            if (n.depth==0) continue;
            n.guide=leaders.Where(x=>x.depth==n.depth && x.parent!=n.parent)
                .OrderBy(x=>(x.rest-n.rest).sqrMagnitude).FirstOrDefault();
            if (n.guide==null || Vector3.Distance(n.guide.rest,n.rest)>.08f) {
                n.guide=null;
                leaders.Add(n);
            } else guides++;
        }
    }

    internal void Read(float dt,bool reset) {
        // One-way, fixed-length prediction. The velocity correction below
        // follows DFTL on linear spans only. Anchor forks to avoid treating
        // a shared ancestor as one independent particle per child.
        foreach (var n in links) {
            Vector3 real=n.bone.position;
            if (reset || n.parent==null || n.length<1e-6f) {
                n.point=n.guided=real;n.velocity=n.correction=default;
                continue;
            }
            var a=n.parent;
            var restDirection=a.bone.rotation*Quaternion.Inverse(a.orientation)*(n.rest-a.rest);
            var goal=a.point+restDirection;
            var prediction=n.previous+n.velocity*dt;
            prediction=Vector3.Lerp(prediction,goal,1-Mathf.Exp(-18*dt));
            var direction=prediction-a.point;
            if (direction.sqrMagnitude<1e-12f) direction=restDirection;
            n.point=a.point+direction.normalized*n.length;
            n.correction=n.point-prediction;
            n.velocity=(n.point-n.previous)/dt*Mathf.Exp(-7*dt);
            float error=Vector3.Distance(n.point,real);
            stretch=Mathf.Max(stretch,Mathf.Abs(Vector3.Distance(a.point,n.point)-n.length));
            distance2+=error*error;peak=Mathf.Max(peak,error);observations++;
            n.guided=real;
            if (n.guide==null) continue;
            var g=n.guide.parent;
            n.guided=a.guided+g.bone.rotation*Quaternion.Inverse(g.orientation)*(n.rest-a.rest);
            float diff=Vector3.Distance(n.guided,real);
            guide2+=diff*diff;guidePeak=Mathf.Max(guidePeak,diff);comparisons++;
        }
        foreach (var n in links) {
            if (!reset && n.parent!=null && n.parent.parent!=null && n.parent.children==1)
                n.parent.velocity-=.85f*n.correction/dt;
            n.previous=n.point;
        }
    }

    internal void Report(string id,int hz) {
        if (!(stretch<.0001f && distance2<double.PositiveInfinity && guide2<double.PositiveInfinity))
            throw new InvalidOperationException("Invalid constrained hair trial "+id);
        double rms=1000*Math.Sqrt(distance2/Math.Max(observations,1));
        double guideRms=1000*Math.Sqrt(guide2/Math.Max(comparisons,1));
        Debug.Log(FormattableString.Invariant($"MOTION TRIAL {id} hz={hz} links={links.Length} samples={observations} dftlRmsMM={rms:F3} dftlMaxMM={peak*1000:F3} stretchMM={stretch*1000:F5} followers={guides} guideSamples={comparisons} guideRmsMM={guideRms:F3} guideMaxMM={guidePeak*1000:F3}"));
    }
}
