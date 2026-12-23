using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Lifeline: the patient. The body is the model in Resources/Patient.fbx; the limbs are invisible lines inside it.
namespace Lifeline
{
    // One arm or leg segment. Its transform.up points from the far end toward the body.
    public class Limb : MonoBehaviour
    {
        public string group;      // "near arm", "far leg" ... (near/far = closer to or farther from the player)
        public bool isArm;
        public bool isLower;      // forearm / shin (true) or upper arm / thigh (false)
        public float length;
        public float nearRadius, farRadius;   // thickness at the body end and at the far end

        public Vector3 Axis => transform.up;
        public Vector3 Distal => transform.position - Axis * (length / 2f);
        // Metres from the far end (distal end) toward the body, measured along the limb.
        public float U(Vector3 world) => Vector3.Dot(world - Distal, Axis);
        // How far a point is from the limb's centre line.
        public float Radial(Vector3 world) => Vector3.Cross(world - Distal, Axis).magnitude;
        public Vector3 At(float u) => Distal + Axis * u;
        public float Radius(float u) => Mathf.Lerp(farRadius, nearRadius, u / length);
        // The point on the skin facing the ceiling.
        public Vector3 Top(float u) => At(u) + Vector3.up * Radius(u);
        // Sideways, toward the player.
        public Vector3 Side { get { var s = Vector3.Cross(Axis, Vector3.up).normalized; return s.z > 0f ? -s : s; } }
        // Rotation for a flat object lying along the limb.
        public Quaternion Flat => Quaternion.LookRotation(Vector3.Cross(Axis, Vector3.up), Vector3.up);
        public string Name => group + (isLower ? (isArm ? " forearm" : " shin") : (isArm ? " upper arm" : " thigh"));
    }

    public class Patient : MonoBehaviour
    {
        public readonly List<Limb> limbs = new List<Limb>();
        Collider[] cols;
        readonly List<IXRHoverInteractor> touching = new List<IXRHoverInteractor>();

        static readonly Color Grey = new Color(.8f, .8f, .8f);
        static readonly Color Joint = new Color(1f, .55f, .1f);
        MeshCollider skin;   // the real body shape, switched on only while painting circles

        // Turns a point on the standing model (x = side, y = toward the back, z = height above the feet)
        // into a point on the lying patient. Every number in Build was measured on Resources/Patient.fbx.
        static Vector3 P(float x, float y, float z) => new Vector3(1.25f - z, -.008f - y, x);

        // The reverse, for the picture in the case file: x = side, y = height above the feet.
        public Vector3 Standing(Vector3 world) { var p = transform.InverseTransformPoint(world); return new Vector3(p.z, 1.25f - p.x, 0); }

        // The patient lies on their back, head toward -X, feet toward +X.
        public static Patient Build(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Patient"); go.transform.SetParent(parent, false); go.transform.position = pos;
            var p = go.AddComponent<Patient>(); var t = go.transform;
            var body = Instantiate(Resources.Load<GameObject>("Patient"), t); body.name = "Body";
            body.transform.localPosition = P(0, 0, 0);
            body.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.left);   // face up, head toward -X
            foreach (var r in body.GetComponentsInChildren<Renderer>()) r.sharedMaterial = U.Mat(Grey);

            // Invisible touch shapes that follow the model.
            var torso = Empty("Torso", t, P(0, .01f, 1.16f)).AddComponent<BoxCollider>(); torso.size = new Vector3(.60f, .20f, .32f);
            Empty("Head", t, P(0, 0, 1.68f)).AddComponent<SphereCollider>().radius = .11f;
            foreach (int side in new[] { -1, 1 })
            {
                string s = side < 0 ? "near" : "far";
                Vector3 shoulder = P(.176f * side, .012f, 1.412f), elbow = P(.256f * side, .012f, 1.113f), wrist = P(.318f * side, .012f, .881f);
                Vector3 hip = P(.095f * side, .018f, .92f), knee = P(.113f * side, -.004f, .50f), ankle = P(.124f * side, .01f, .10f);
                p.AddLimb(t, s + " arm", true, false, shoulder, elbow, .062f, .039f);
                p.AddLimb(t, s + " arm", true, true, elbow, wrist, .039f, .031f);
                p.AddLimb(t, s + " leg", false, false, hip, knee, .108f, .063f);
                p.AddLimb(t, s + " leg", false, true, knee, ankle, .063f, .045f);
                Empty("Hand", t, P(.345f * side, .005f, .78f)).AddComponent<SphereCollider>().radius = .06f;
                Empty("Foot", t, P(.13f * side, -.09f, .04f)).AddComponent<SphereCollider>().radius = .07f;
            }
            p.cols = go.GetComponentsInChildren<Collider>();
            // Lets hands "touch" the patient so the heartbeat can buzz the controller.
            var touch = go.AddComponent<XRSimpleInteractable>();
            touch.hoverEntered.AddListener(a => p.touching.Add(a.interactorObject));
            touch.hoverExited.AddListener(a => p.touching.Remove(a.interactorObject));
            // Added last, so the touch shapes above never include it.
            p.skin = body.GetComponentInChildren<MeshFilter>().gameObject.AddComponent<MeshCollider>(); p.skin.enabled = false;
            // orange circles = joints. Elbows and knees belong to the lower limb so they are only made once.
            foreach (var l in p.limbs)
            {
                p.Circle("Joint", l, l.length, .026f, Joint);
                if (l.isLower) p.Circle("Joint", l, l.isArm ? 0f : .025f, .024f, Joint);   // just above the ankle, clear of the foot
            }
            return p;
        }

        static GameObject Empty(string name, Transform parent, Vector3 localPos)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = localPos; return g;
        }

        // near = the end closest to the body, far = the end closest to the fingers/toes (both relative to the patient root).
        void AddLimb(Transform root, string group, bool arm, bool lower, Vector3 near, Vector3 far, float nearRadius, float farRadius)
        {
            var g = Empty(group + (lower ? " lower" : " upper"), root, (near + far) / 2f);
            g.transform.up = near - far;
            var l = g.AddComponent<Limb>(); l.group = group; l.isArm = arm; l.isLower = lower; l.length = (near - far).magnitude;
            l.nearRadius = nearRadius; l.farRadius = farRadius;
            var c = g.AddComponent<CapsuleCollider>(); c.radius = (nearRadius + farRadius) / 2f; c.height = l.length + c.radius;
            limbs.Add(l);
        }

        public Limb Find(string group, bool lower)
        {
            foreach (var l in limbs) if (l.group == group && l.isLower == lower) return l;
            return null;
        }

        // A flat circle painted on the skin. Every point is found by looking from outside toward "inside", a spot
        // in the middle of that body part, so the circle wraps around it. curve = how thick the part is there.
        GameObject Circle(string name, Vector3 inside, float curve, float radius, Color c, Vector3? into = null)
        {
            const int rings = 3, seg = 20;
            Vector3 d = (into ?? Vector3.down).normalized, side = Vector3.Cross(d, Vector3.right).normalized, fwd = Vector3.Cross(side, d);
            skin.enabled = true; Physics.SyncTransforms();
            float lift = .003f + circles.Count * .0001f;   // newer circles sit on top of older ones
            Vector3 On(Vector3 sideways, float dist)
            {
                float a = dist / curve; Vector3 o = sideways * Mathf.Sin(a) - d * Mathf.Cos(a);
                // A hit much further out is a different part (the foot sticking up past the ankle), so leave it alone.
                return skin.Raycast(new Ray(inside + o * .3f, -o), out var h, .3f) && (h.point - inside).magnitude < curve * 2.5f ? h.point + h.normal * lift : inside + o * curve;
            }
            Vector3 mid = On(side, 0f);
            var v = new List<Vector3> { Vector3.zero }; var t = new List<int>();
            for (int r = 1; r <= rings; r++) for (int i = 0; i < seg; i++)
            {
                float a = i * 2f * Mathf.PI / seg;
                v.Add(On(side * Mathf.Cos(a) + fwd * Mathf.Sin(a), radius * r / rings) - mid);
                int me = (r - 1) * seg + i + 1, next = (r - 1) * seg + (i + 1) % seg + 1;
                if (r == 1) t.AddRange(new[] { 0, me, next });
                else t.AddRange(new[] { me - seg, me, next, me - seg, next, next - seg });
            }
            skin.enabled = false;
            var m = new Mesh { name = "Circle" }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            var g = new GameObject(name); g.transform.position = mid; g.transform.SetParent(transform, true);
            g.AddComponent<MeshFilter>().sharedMesh = m; var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = U.Mat(c);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            circles.Add(m); return g;
        }
        public GameObject Circle(string name, Limb l, float u, float radius, Color c) => Circle(name, l.At(u), l.Radius(u), radius, c);
        // The wound on the front of the near (-1) or far (+1) shoulder.
        public GameObject ShoulderWound(int side, Color c) => Circle("Wound", transform.TransformPoint(P(.16f * side, .023f, 1.37f)), .1f, .045f, c);
        readonly List<Mesh> circles = new List<Mesh>();
        void OnDestroy() { foreach (var m in circles) Destroy(m); }

        // Where to feel for blood flow: the back of the hand or the top of the foot at the end of this limb.
        public GameObject CheckSpot(Limb l)
        {
            return l.isArm ? Circle("CheckSpot", l.Distal - l.Axis * .125f, .03f, .018f, Look.Good)
                           : Circle("CheckSpot", l.Distal + new Vector3(.06f, .10f, 0), .05f, .024f, Look.Good, new Vector3(1f, -.6f, .9f));   // turned toward the player
        }

        public float DistanceToBody(Vector3 w)
        {
            float best = 99f;
            foreach (var c in cols) { if (c == null) continue; best = Mathf.Min(best, (c.ClosestPoint(w) - w).magnitude); }
            return best;
        }

        // Called on every heartbeat: buzz any controller that is touching the patient.
        public void Pulse()
        {
            foreach (var h in touching)
            {
                var comp = h as Component; if (comp == null) continue;
                if (DistanceToBody(comp.transform.position) > .3f) continue;
                var player = comp.GetComponentInParent<HapticImpulsePlayer>();
                if (player != null) player.SendHapticImpulse(.5f, .08f);
            }
        }
    }
}
