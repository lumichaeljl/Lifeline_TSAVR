using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Lifeline greybox: small helpers for building shapes, text and buttons from code.
namespace Lifeline
{
    // Makes a world-space text face the player's head.
    public class FaceCamera : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main; if (cam == null) return;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
        }
    }

    // Makes an object flash yellow. Used for hints in Training.
    public class Pulse : MonoBehaviour
    {
        Renderer[] rs; Color[] orig;
        void OnEnable()
        {
            var list = new List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>()) if (r.GetComponent<TMP_Text>() == null) list.Add(r);
            rs = list.ToArray(); orig = new Color[rs.Length];
            for (int i = 0; i < rs.Length; i++) orig[i] = rs[i].material.color;
        }
        void Update()
        {
            float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
            for (int i = 0; i < rs.Length; i++) if (rs[i] != null) rs[i].material.color = Color.Lerp(orig[i], Color.yellow, k);
        }
        void OnDisable()
        {
            if (rs == null) return;
            for (int i = 0; i < rs.Length; i++) if (rs[i] != null) rs[i].material.color = orig[i];
        }
    }

    // Turns a shape into something you can pick up. When you let go, onRelease decides
    // if it was used (return true) or should fly back to the table (return false).
    public class Grabbable : MonoBehaviour
    {
        System.Func<Transform, bool> onRelease;
        Vector3 homePos; Quaternion homeRot; float returnAt = -1f; XRGrabInteractable grab;

        public void Init(System.Func<Transform, bool> release)
        {
            onRelease = release; homePos = transform.position; homeRot = transform.rotation;
            var rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            grab = gameObject.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.selectEntered.AddListener(_ => returnAt = -1f);
            grab.selectExited.AddListener(_ =>
            {
                if (onRelease != null && onRelease(transform)) return;
                returnAt = Time.time + 1.5f;
            });
        }

        void Update()
        {
            if (returnAt > 0f && Time.time > returnAt && grab != null && !grab.isSelected)
            {
                transform.SetPositionAndRotation(homePos, homeRot); returnAt = -1f;
            }
        }
    }

    public static class U
    {
        static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

        public static Material Mat(Color c)
        {
            if (mats.TryGetValue(c, out var m) && m != null) return m;
            // NOTE: for a phone build, add this shader to Project Settings > Graphics > Always Included Shaders.
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(sh); m.color = c; mats[c] = m; return m;
        }

        public static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 localPos, Vector3 scale, Color c, bool collider = true)
        {
            var g = GameObject.CreatePrimitive(t); g.name = name;
            g.transform.SetParent(parent, false); g.transform.localPosition = localPos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = Mat(c);
            if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }

        // World-space text. "meters" is roughly the letter height. TMP 3D text is readable from the -Z side.
        public static TextMeshPro Text(string name, Transform parent, Vector3 localPos, string s, float meters, Color c, float width = 1f, bool face = false)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            t.text = s; t.fontSize = meters * 10f; t.color = c; t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal; t.rectTransform.sizeDelta = new Vector2(width, 1f);
            if (face) go.AddComponent<FaceCamera>();
            return t;
        }

        // A pressable box. Works with a controller ray, a poke, or the desktop simulator.
        // big = label on the front. small = floating label that turns toward you.
        public static GameObject Btn(string label, Transform parent, Vector3 worldPos, Vector3 size, Color c, System.Action onPress, bool big = true)
        {
            var root = new GameObject("Btn " + label); root.transform.SetParent(parent, false); root.transform.position = worldPos;
            Prim(PrimitiveType.Cube, "Box", root.transform, Vector3.zero, size, c);
            var si = root.AddComponent<XRSimpleInteractable>();
            si.selectEntered.AddListener(_ => onPress());
            if (big) Text("Label", root.transform, new Vector3(0, 0, -size.z / 2f - 0.003f), label, size.y * 0.45f, Color.white, size.x);
            else Text("Tag", root.transform, new Vector3(0, size.y / 2f + 0.05f, 0), label, 0.04f, Color.white, 0.5f, true);
            return root;
        }

        public static Grabbable MakeGrabbable(GameObject g, System.Func<Transform, bool> onRelease)
        {
            var gr = g.AddComponent<Grabbable>(); gr.Init(onRelease); return gr;
        }

        public static void Highlight(GameObject g, bool on)
        {
            if (g == null) return;
            var p = g.GetComponent<Pulse>();
            if (on && p == null) g.AddComponent<Pulse>();
            if (!on && p != null) Object.Destroy(p);
        }
    }
}
