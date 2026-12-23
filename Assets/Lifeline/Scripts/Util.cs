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

    // Keeps a tool's name floating above it, and hides the name once the tool is used.
    public class NameTag : MonoBehaviour
    {
        public GameObject tool; Renderer r;
        void Awake() { r = GetComponent<Renderer>(); }
        void LateUpdate()
        {
            r.enabled = tool != null && tool.activeInHierarchy;
            if (r.enabled) transform.position = tool.transform.position + Vector3.up * .08f;
        }
    }

    // Makes an object glow softly. Used for hints in Training.
    public class Pulse : MonoBehaviour
    {
        static readonly Color Glow = new Color(1f, .82f, .25f);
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
            float k = Mathf.SmoothStep(0, 1, .5f - .5f * Mathf.Cos(Time.time * 2.8f));   // lingers on each color, so it never looks muddy
            for (int i = 0; i < rs.Length; i++) if (rs[i] != null) rs[i].material.color = Color.Lerp(orig[i], Glow, k);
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
            grab.selectEntered.AddListener(_ => { returnAt = -1f; var s = GetComponent<Slide>(); if (s != null) Destroy(s); });
            grab.selectExited.AddListener(_ =>
            {
                if (onRelease != null && onRelease(transform)) return;
                returnAt = Time.time + .6f;
            });
        }

        void Update()
        {
            if (returnAt > 0f && Time.time > returnAt && grab != null && !grab.isSelected)
            {
                Slide.To(gameObject, homePos, homeRot, .4f); returnAt = -1f;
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
            m = new Material(sh); m.color = c; m.SetFloat("_Smoothness", .15f); mats[c] = m; return m;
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
        public static TextMeshPro Text(string name, Transform parent, Vector3 localPos, string s, float meters, Color c, float width = 1f, bool face = false, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            t.text = s; t.fontSize = meters * 10f; t.color = c; t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal; t.rectTransform.sizeDelta = new Vector2(width, 1f);
            if (face) go.AddComponent<FaceCamera>();
            return t;
        }

        // Lets text shrink (down to "min") so it always fits inside a box of this height.
        public static TextMeshPro Fit(TextMeshPro t, float height, float min)
        {
            t.fontSizeMax = t.fontSize; t.fontSizeMin = min * 10f; t.enableAutoSizing = true;
            t.rectTransform.sizeDelta = new Vector2(t.rectTransform.sizeDelta.x, height); return t;
        }

        // A pressable rounded box. Works with a controller ray, a poke, or the desktop simulator.
        // big = label on the front. small = floating label that turns toward you.
        public static GameObject Btn(string label, Transform parent, Vector3 worldPos, Vector3 size, Color c, System.Action onPress, bool big = true)
        {
            var root = new GameObject("Btn " + label); root.transform.SetParent(parent, false); root.transform.position = worldPos;
            var box = Look.Box("Box", root.transform, Vector3.zero, size, c, true);
            var si = root.AddComponent<XRSimpleInteractable>();
            si.selectEntered.AddListener(_ => onPress());
            var text = big ? Fit(Text("Label", root.transform, new Vector3(0, 0, -size.z / 2f - 0.003f), label, Mathf.Min(.085f, size.y * .4f), Look.Text, size.x * .88f), size.y * .85f, .03f)
                           : Tag(root.transform, new Vector3(0, size.y / 2f + 0.045f, 0), label, .032f);
            root.AddComponent<Pressable>().Init(box.transform, text.transform, size);
            return root;
        }

        // A small floating label with a dark outline, readable in front of anything.
        public static TextMeshPro Tag(Transform parent, Vector3 localPos, string s, float meters = .04f)
        {
            var t = Text("Tag", parent, localPos, s, meters, Look.Text, .5f, true);
            if (outline == null) outline = Resources.Load<Material>("Fonts & Materials/LiberationSans SDF - Outline");
            if (outline != null) t.fontSharedMaterial = outline;
            return t;
        }
        static Material outline;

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
