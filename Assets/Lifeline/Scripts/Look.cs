using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Lifeline: how the game looks. Colors, lighting, rounded panels and small animations.
namespace Lifeline
{
    public static class Look
    {
        // One small set of colors. Red is only for danger, mistakes and the 911 phone.
        public static readonly Color Panel = new Color(.10f, .11f, .18f);
        public static readonly Color Row = new Color(.17f, .19f, .29f);
        public static readonly Color Main = new Color(.16f, .44f, .90f);
        public static readonly Color Second = new Color(.30f, .34f, .46f);
        public static readonly Color Danger = new Color(.85f, .16f, .18f);
        public static readonly Color Good = new Color(.30f, .85f, .50f);
        public static readonly Color Warn = new Color(1f, .80f, .35f);
        public static readonly Color Bad = new Color(1f, .45f, .42f);
        public static readonly Color Text = new Color(.96f, .97f, 1f);
        public static readonly Color Dim = new Color(.66f, .71f, .83f);
        public static readonly Color GuideBody = new Color(.6f, .3f, .9f);
        public static readonly Color GuideHead = new Color(.8f, .6f, 1f);

        static readonly Color Sky = new Color(.47f, .70f, .93f), Void = new Color(.06f, .05f, .11f);
        static Light sun;

        // Replaces the template's baked blue light with our own. Changes only the running game, not the scene file.
        public static void Setup()
        {
            LightmapSettings.lightProbes = null;
            var probe = GameObject.Find("Reflection Probe"); if (probe != null) probe.SetActive(false);
            var s = GameObject.Find("Directional Light"); if (s != null) sun = s.GetComponent<Light>();
            RenderSettings.reflectionIntensity = 0f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
        }

        // 0 = sunny street, 1 = the void. In the void, thick dark fog fades the floor out around the player.
        public static void Mood(float k)
        {
            k = Mathf.Clamp01(k);
            var back = Color.Lerp(Sky, Void, k);
            if (Camera.main != null) Camera.main.backgroundColor = back;
            RenderSettings.fogColor = back;
            RenderSettings.fogDensity = Mathf.Lerp(.004f, .15f, k * k);
            RenderSettings.ambientLight = Color.Lerp(new Color(.60f, .61f, .66f), new Color(.46f, .44f, .56f), k);
            if (sun == null) return;
            sun.transform.rotation = Quaternion.Euler(50, 30, 0);   // from behind the player, so signs and buttons are lit
            sun.color = Color.Lerp(new Color(1f, .95f, .85f), new Color(1f, .97f, .94f), k);
            sun.intensity = Mathf.Lerp(1.1f, .9f, k);
        }

        // ---------------------------------------------------------------- rounded boxes
        static readonly Dictionary<Vector3, Mesh> meshes = new Dictionary<Vector3, Mesh>();

        // A box with rounded corners (seen from the front) and a thin bevelled edge.
        public static Mesh Rounded(Vector3 size)
        {
            if (meshes.TryGetValue(size, out var m) && m != null) return m;
            const int seg = 5; const int n = 4 * (seg + 1);
            float hx = size.x / 2f, hy = size.y / 2f, hz = size.z / 2f;
            float r = Mathf.Min(.05f, Mathf.Min(hx, hy) * .6f), b = Mathf.Min(.008f, Mathf.Min(r, size.z) * .25f);
            var v = new List<Vector3>(); var t = new List<int>();

            void Ring(float inset, float z)
            {
                for (int c = 0; c < 4; c++) for (int i = 0; i <= seg; i++)
                {
                    float a = (c + i / (float)seg) * Mathf.PI / 2f;
                    float cx = (c == 0 || c == 3 ? 1 : -1) * (hx - r), cy = (c < 2 ? 1 : -1) * (hy - r);
                    v.Add(new Vector3(cx + Mathf.Cos(a) * (r - inset), cy + Mathf.Sin(a) * (r - inset), z));
                }
            }
            void Cap(float z, bool front)
            {
                int o = v.Count; Ring(b, z); v.Add(new Vector3(0, 0, z));
                for (int i = 0; i < n; i++)
                { int j = (i + 1) % n; t.Add(o + n); t.Add(o + (front ? j : i)); t.Add(o + (front ? i : j)); }
            }
            void Strip(float inA, float zA, float inB, float zB)
            {
                int o = v.Count; Ring(inA, zA); Ring(inB, zB);
                for (int i = 0; i < n; i++)
                { int j = (i + 1) % n; t.AddRange(new[] { o + i, o + j, o + n + j, o + i, o + n + j, o + n + i }); }
            }
            Cap(-hz, true); Strip(b, -hz, 0, -hz + b); Strip(0, -hz + b, 0, hz - b); Strip(0, hz - b, b, hz); Cap(hz, false);

            m = new Mesh { name = "Rounded" }; m.SetVertices(v); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds(); meshes[size] = m; return m;
        }

        public static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Color c, bool collider = false)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = localPos;
            g.AddComponent<MeshFilter>().sharedMesh = Rounded(size);
            g.AddComponent<MeshRenderer>().sharedMaterial = U.Mat(c);
            if (collider) g.AddComponent<BoxCollider>().size = size;
            return g;
        }

        public static string Hex(Color c, string s) => "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">" + s + "</color>";

        // The guide always stands in the same place, so they never jump between scenes.
        public static void Guide(Transform parent)
        {
            U.Prim(PrimitiveType.Capsule, "Guide", parent, new Vector3(-1.4f, .9f, 1.6f), new Vector3(.4f, .9f, .4f), GuideBody, false);
            U.Prim(PrimitiveType.Sphere, "GuideHead", parent, new Vector3(-1.4f, 1.95f, 1.6f), Vector3.one * .25f, GuideHead, false);
            U.Text("GuideTag", parent, new Vector3(-1.4f, 2.2f, 1.6f), "GUIDE", .06f, Text, 1f, true);
        }
    }

    // Makes a button react: brighter and slightly bigger when pointed at, pushed in when pressed.
    // (The controllers already buzz by themselves.)
    public class Pressable : MonoBehaviour
    {
        const float PushTime = .12f;
        XRSimpleInteractable si; Transform box; Renderer rend; Transform label; Vector3 boxPos, labelPos, push;
        float pressedAt = -9f, hover, down; System.Action later; float laterAt; MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public void Init(Transform boxT, Transform labelT, Vector3 size)
        {
            si = GetComponent<XRSimpleInteractable>(); box = boxT; label = labelT; rend = box.GetComponent<Renderer>();
            boxPos = box.localPosition; labelPos = label.localPosition; mpb = new MaterialPropertyBlock();
            push = size.z <= size.y ? new Vector3(0, 0, size.z * .4f) : new Vector3(0, -size.y * .4f, 0);
            si.selectEntered.AddListener(_ => pressedAt = Time.time);
        }

        // Runs the action after the push is visible. Used by menu buttons, which disappear when pressed.
        public void After(System.Action a) { if (later != null) return; later = a; laterAt = Time.time + PushTime; pressedAt = Time.time; }

        void LateUpdate()
        {
            float step = Time.deltaTime * 10f;
            bool isDown = Time.time < pressedAt + PushTime || si.isSelected;
            hover = Mathf.MoveTowards(hover, si.isHovered ? 1f : 0f, step);
            down = Mathf.MoveTowards(down, isDown ? 1f : 0f, step * 1.5f);
            box.localPosition = boxPos + push * down; label.localPosition = labelPos + push * down;
            box.localScale = Vector3.one * (1f + .04f * hover);
            if (hover > 0f) { mpb.SetColor(BaseColor, Color.Lerp(rend.sharedMaterial.color, Color.white, .28f * hover)); rend.SetPropertyBlock(mpb); }
            else rend.SetPropertyBlock(null);
            if (later != null && Time.time >= laterAt) { var a = later; later = null; a(); }
        }
    }

    // Grows an object out of a point, the reverse of how the city shrinks away.
    // Objects that share a point grow together, so they stay lined up with each other.
    public class Pop : MonoBehaviour
    {
        const float Length = .5f;
        Vector3 pivot, home, full; float born;

        public static void Out(GameObject g, Vector3 pivot)
        {
            if (!g.activeSelf) return;
            var p = g.AddComponent<Pop>(); p.pivot = pivot; p.home = g.transform.position; p.full = g.transform.localScale; p.born = Time.time;
            p.Set(0f);
        }
        void Set(float k)
        {
            k = Mathf.Max(.001f, Mathf.SmoothStep(0, 1, k));
            transform.position = Vector3.LerpUnclamped(pivot, home, k); transform.localScale = full * k;
        }
        void Update()
        {
            float k = (Time.time - born) / Length; Set(k);
            if (k >= 1f) Destroy(this);
        }
    }

    // Slides an object from where it was let go to where it belongs.
    public class Slide : MonoBehaviour
    {
        Vector3 a, b; Quaternion ra, rb; float t, length; System.Action done;

        // Moves "g" from the given place to a target.
        public static void To(GameObject g, Vector3 pos, Quaternion rot, float length, System.Action onDone = null)
        {
            var s = g.GetComponent<Slide>(); if (s == null) s = g.AddComponent<Slide>();
            s.a = g.transform.position; s.ra = g.transform.rotation; s.b = pos; s.rb = rot; s.t = 0f; s.length = length; s.done = onDone;
        }

        // "g" is already in its final place: start it at the tool the player just let go of and slide it home.
        public static void From(GameObject g, Vector3 pos, Quaternion rot)
        {
            Vector3 home = g.transform.position; Quaternion homeRot = g.transform.rotation;
            g.transform.SetPositionAndRotation(pos, rot); To(g, home, homeRot, .25f);
        }

        void Update()
        {
            t += Time.deltaTime / length; float k = Mathf.SmoothStep(0, 1, t);
            transform.SetPositionAndRotation(Vector3.Lerp(a, b, k), Quaternion.Slerp(ra, rb, k));
            if (t >= 1f) { var d = done; Destroy(this); if (d != null) d(); }
        }
    }
}
