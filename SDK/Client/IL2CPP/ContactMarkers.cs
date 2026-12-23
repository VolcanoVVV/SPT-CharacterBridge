using UnityEngine;
namespace CharacterBridge
{
    internal sealed partial class WorkshopRuntime
    {
        Material handLines;
        bool markerFailure;
        internal void DrawContacts(Camera camera, Rig.ContactSample left, Rig.ContactSample right)
        {
            if (markerFailure) return;
            try { DrawMarkers(camera, left, right); }
            catch (System.Exception error)
            {
                markerFailure = true;
                log("Hand markers unavailable: " + error);
            }
        }
        void ReleaseMarkers()
        {
            if (handLines is not null && handLines) Object.Destroy(handLines);
            handLines = null;
            markerFailure = false;
        }
        void DrawMarkers(Camera camera, Rig.ContactSample left, Rig.ContactSample right)
        {
            if (left.weight + right.weight <= 0) return;
            if (!handLines)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (!shader) throw new System.InvalidOperationException("Missing contact line shader");
                handLines = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                handLines.SetInt("_ZWrite", 0); handLines.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
            if (!handLines.SetPass(0)) throw new System.InvalidOperationException("Unsupported contact line pass");
            GL.PushMatrix();
            try
            {
                GL.LoadOrtho(); GL.Begin(GL.LINES);
                try { Mark(camera, left); Mark(camera, right); } finally { GL.End(); }
            }
            finally { GL.PopMatrix(); }
        }
        static void Mark(Camera cam, Rig.ContactSample s)
        {
            if (s.weight <= 0) return;
            Line(cam, s.target, s.actual, new Color(1, .45f, 0));
            if (s.digits > 0) Line(cam, s.thumbTarget, s.thumb, new Color(.85f, .24f, 1));
        }
        static void Line(Camera cam, Vector3 a, Vector3 b, Color color)
        {
            var p = cam.WorldToViewportPoint(a); var q = cam.WorldToViewportPoint(b);
            if (p.z <= 0 || q.z <= 0) return;
            p.z = q.z = 0;
            Vector3 x = Vector3.right * (4f / Mathf.Max(1, cam.pixelWidth)), y = Vector3.up * (4f / Mathf.Max(1, cam.pixelHeight));
            GL.Color(Color.white); GL.Vertex(p); GL.Vertex(q);
            GL.Color(Color.green); GL.Vertex(p - x); GL.Vertex(p + x); GL.Vertex(p - y); GL.Vertex(p + y);
            GL.Color(color); GL.Vertex(q - x - y); GL.Vertex(q + x + y); GL.Vertex(q + x - y); GL.Vertex(q - x + y);
        }
    }
}
