using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Lifeline: small helpers for building shapes, text and buttons from code.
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

    // Keeps a tool's name floating above it, and hides the name while it is held or once it is used.
    public class NameTag : MonoBehaviour
    {
        public GameObject tool; Renderer r; XRGrabInteractable grab;
        void Awake() { r = GetComponent<Renderer>(); }
        void Start() { if (tool != null) grab = tool.GetComponent<XRGrabInteractable>(); }
        void LateUpdate()
        {
            r.enabled = tool != null && tool.activeInHierarchy && !(grab != null && grab.isSelected);
            if (r.enabled) transform.position = tool.transform.position + Vector3.up * .08f;
        }
    }

    // Makes an object glow softly. Used for hints in Training.
    public class Pulse : MonoBehaviour
    {
        static readonly Color Glow = new Color(1f, .82f, .25f);
        readonly List<Material> ms = new List<Material>(); Color[] orig;
        void OnEnable()
        {
            ms.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>()) if (r.GetComponent<TMP_Text>() == null) ms.AddRange(r.materials);
            orig = new Color[ms.Count];
            for (int i = 0; i < orig.Length; i++) orig[i] = ms[i].color;
        }
        void Update()
        {
            float k = Mathf.SmoothStep(0, 1, .5f - .5f * Mathf.Cos(Time.time * 2.8f));   // lingers on each color, so it never looks muddy
            for (int i = 0; i < orig.Length; i++) if (ms[i] != null) ms[i].color = Color.Lerp(orig[i], Glow, k * .8f);
        }
        void OnDisable()
        {
            for (int i = 0; i < ms.Count; i++) if (ms[i] != null) ms[i].color = orig[i];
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

    // The player's hands (controllers or tracked hands).
    public static class Hands
    {
        static NearFarInteractor[] all = new NearFarInteractor[0];
        public static void Find(GameObject rig) { all = rig.GetComponentsInChildren<NearFarInteractor>(true); }

        public static IEnumerable<NearFarInteractor> Active { get { foreach (var h in all) if (h != null && h.isActiveAndEnabled) yield return h; } }

        public static bool Near(Vector3 p, float reach)
        {
            foreach (var h in Active) if ((h.transform.position - p).magnitude < reach) return true;
            return false;
        }

        // The point holding this object, or null when nobody holds it.
        public static Transform Holding(XRBaseInteractable i) { return i != null && i.isSelected ? i.interactorsSelecting[0].GetAttachTransform(i) : null; }

        public static void Buzz(Component hand, float strength, float seconds)
        {
            var p = hand == null ? null : hand.GetComponentInParent<HapticImpulsePlayer>();
            if (p != null) p.SendHapticImpulse(strength, seconds);
        }
        public static void Buzz(XRBaseInteractable held, float strength, float seconds) { if (held.isSelected) Buzz(held.interactorsSelecting[0] as Component, strength, seconds); }
    }

    // A strip of cloth you grab and pull tight.
    // max = 0: done as soon as it is pulled far enough. max > 0: let go while it is snug; past max is too tight.
    public class PullTab : MonoBehaviour
    {
        const float Rest = .11f;
        float need, max; System.Action done, tooTight; XRSimpleInteractable si; Transform cloth; TextMeshPro label; Vector3 dir;
        float start = -1f, pulled, clicked; bool failed, over;

        public static PullTab Make(Transform parent, Vector3 anchor, Vector3 dir, Color c, float need, float max, System.Action done, System.Action tooTight = null)
        {
            var g = new GameObject("Pull tab"); g.transform.SetParent(parent, false); g.transform.position = anchor;
            var box = g.AddComponent<BoxCollider>(); box.center = dir * Rest; box.size = Vector3.one * .08f;
            var p = g.AddComponent<PullTab>(); p.si = g.AddComponent<XRSimpleInteractable>();
            p.need = need; p.max = max; p.done = done; p.tooTight = tooTight; p.dir = dir;
            p.cloth = U.Prim(PrimitiveType.Cube, "Cloth", g.transform, Vector3.zero, Vector3.one, c, false).transform;
            p.label = U.Tag(g.transform, Vector3.zero, "Pull", .032f);
            p.Shape(anchor + dir * Rest); return p;
        }

        void Shape(Vector3 tip)
        {
            var a = transform.position; var d = tip - a; if (d.sqrMagnitude < .0001f) return;
            cloth.position = (a + tip) / 2f; cloth.rotation = Quaternion.LookRotation(d); cloth.localScale = new Vector3(.03f, .008f, d.magnitude);
            label.transform.position = tip + Vector3.up * .06f;
        }

        // Pulled this many metres so far. False once the pull is over.
        public bool Pull(float metres)
        {
            if (failed) return false;
            pulled = Mathf.Max(0f, metres);
            if (Mathf.Abs(pulled - clicked) > .02f) { clicked = pulled; Hands.Buzz(si, .15f + pulled, .02f); }
            if (max > 0f && pulled > max) { failed = true; Hands.Buzz(si, .9f, .25f); if (tooTight != null) tooTight(); return false; }
            if (max <= 0f && pulled >= need) { Finish(); return false; }
            label.text = max > 0f && pulled >= need ? "Snug! Let go" : "Pull";
            return true;
        }

        public void LetGo()
        {
            if (!failed && max > 0f && pulled >= need) { Finish(); return; }
            start = -1f; pulled = clicked = 0f; failed = false; label.text = "Pull"; Shape(transform.position + dir * Rest);
        }

        // Hidden now, but only removed once the hand lets go.
        void Finish() { Hands.Buzz(si, .7f, .12f); over = true; cloth.gameObject.SetActive(false); label.gameObject.SetActive(false); done(); }

        void Update()
        {
            var hand = Hands.Holding(si);
            if (over) { if (hand == null) Destroy(gameObject); return; }
            if (hand == null) { if (start >= 0f) LetGo(); return; }
            float far = (hand.position - transform.position).magnitude;
            if (start < 0f) start = far;
            if (Pull(far - start)) Shape(hand.position); else if (failed && !over) Shape(transform.position + dir * Rest);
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

        // A model from Resources/Tools.fbx. They are saved squeezed into a 1 x 1 x 1 box, so "size" works like a cube's.
        // (Rod and Clip are saved at their real size.)
        public static GameObject Model(string name, Transform parent, Vector3 localPos, Vector3 size, bool collider = false)
        {
            if (tools == null) tools = Resources.Load<GameObject>("Tools").transform;
            var src = tools.Find(name); var g = new GameObject(name);
            g.transform.SetParent(parent, false); g.transform.localPosition = localPos; g.transform.localScale = size;
            g.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
            g.AddComponent<MeshRenderer>().sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            if (collider) { var box = g.AddComponent<BoxCollider>(); box.center = Vector3.zero; box.size = Vector3.one; }
            return g;
        }
        static Transform tools;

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

        // An invisible touch box you can grab in place, for parts made of simple shapes.
        public static XRSimpleInteractable Part(string name, Transform parent, Vector3 worldPos, Vector3 size)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = worldPos;
            g.AddComponent<BoxCollider>().size = size; return g.AddComponent<XRSimpleInteractable>();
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
