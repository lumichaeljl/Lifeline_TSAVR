using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Lifeline greybox: the patient is made of straight shapes.
namespace Lifeline
{
    // One arm or leg segment (a cylinder). Its transform.up points from the far end toward the body.
    public class Limb : MonoBehaviour
    {
        public string group;      // "near arm", "far leg" ... (near/far = closer to or farther from the player)
        public bool isArm;
        public bool isLower;      // forearm / shin (true) or upper arm / thigh (false)
        public float length;

        public Vector3 Axis => transform.up;
        public Vector3 Distal => transform.position - Axis * (length / 2f);
        // Metres from the far end (distal end) toward the body, measured along the limb.
        public float U(Vector3 world) => Vector3.Dot(world - Distal, Axis);
        // How far a point is from the limb's centre line.
        public float Radial(Vector3 world) => Vector3.Cross(world - Distal, Axis).magnitude;
        public Vector3 At(float u) => Distal + Axis * u;
        public string Name => group + (isLower ? (isArm ? " forearm" : " shin") : (isArm ? " upper arm" : " thigh"));
    }

    public class Patient : MonoBehaviour
    {
        public readonly List<Limb> limbs = new List<Limb>();
        Collider[] cols;
        readonly List<IXRHoverInteractor> touching = new List<IXRHoverInteractor>();

        static readonly Color Skin = new Color(.85f, .68f, .55f);
        static readonly Color Joint = new Color(1f, .55f, .1f);

        // The patient lies on their back, head toward -X, feet toward +X.
        public static Patient Build(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Patient"); go.transform.SetParent(parent, false); go.transform.position = pos;
            var p = go.AddComponent<Patient>(); var t = go.transform;
            U.Prim(PrimitiveType.Cube, "Torso", t, Vector3.zero, new Vector3(.55f, .16f, .34f), Skin);
            U.Prim(PrimitiveType.Sphere, "Head", t, new Vector3(-.45f, .02f, 0), Vector3.one * .2f, Skin);
            foreach (int side in new[] { -1, 1 })
            {
                string s = side < 0 ? "near" : "far";
                p.AddLimb(t, s + " arm", true, false, new Vector3(.025f, 0, .24f * side), .45f, .055f);
                p.AddLimb(t, s + " arm", true, true, new Vector3(.45f, 0, .24f * side), .40f, .05f);
                p.AddLimb(t, s + " leg", false, false, new Vector3(.555f, 0, .10f * side), .55f, .07f);
                p.AddLimb(t, s + " leg", false, true, new Vector3(1.08f, 0, .10f * side), .50f, .06f);
            }
            p.cols = go.GetComponentsInChildren<Collider>();
            // Lets hands "touch" the patient so the heartbeat can buzz the controller.
            var touch = go.AddComponent<XRSimpleInteractable>();
            touch.hoverEntered.AddListener(a => p.touching.Add(a.interactorObject));
            touch.hoverExited.AddListener(a => p.touching.Remove(a.interactorObject));
            return p;
        }

        // localCenter is relative to the patient root; the limb points toward -X (toward the head/body).
        void AddLimb(Transform root, string group, bool arm, bool lower, Vector3 localCenter, float len, float radius)
        {
            var g = U.Prim(PrimitiveType.Cylinder, group + (lower ? " lower" : " upper"), root, localCenter, new Vector3(radius * 2f, len / 2f, radius * 2f), Skin);
            g.transform.up = Vector3.left;
            var l = g.AddComponent<Limb>(); l.group = group; l.isArm = arm; l.isLower = lower; l.length = len;
            limbs.Add(l);
            // orange balls = joints, at both ends
            U.Prim(PrimitiveType.Sphere, "Joint", root, localCenter + Vector3.left * (len / 2f), Vector3.one * .09f, Joint, false);
            U.Prim(PrimitiveType.Sphere, "Joint", root, localCenter - Vector3.left * (len / 2f), Vector3.one * .09f, Joint, false);
        }

        public Limb Find(string group, bool lower)
        {
            foreach (var l in limbs) if (l.group == group && l.isLower == lower) return l;
            return null;
        }

        // A small ball showing where an injury is.
        public GameObject Marker(Vector3 world, Color c, float size = .08f)
        {
            return U.Prim(PrimitiveType.Sphere, "Wound", transform, transform.InverseTransformPoint(world), Vector3.one * size, c, false);
        }

        // The top of the shoulder on the near (-1) or far (+1) side.
        public Vector3 ShoulderPos(int side) => transform.TransformPoint(new Vector3(-.2f, .1f, .2f * side));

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
