using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Lifeline: the case file. Menus, instructions and results are pages in a paper folder.
namespace Lifeline
{
    public class CaseFile
    {
        public static readonly Color Paper = new Color(.97f, .95f, .89f), Ink = new Color(.10f, .09f, .08f), Mute = new Color(.27f, .24f, .19f), Red = new Color(.74f, .12f, .09f);
        static readonly Color Manila = new Color(.86f, .70f, .42f), ManilaBack = new Color(.74f, .58f, .33f), PaperBack = new Color(.88f, .85f, .77f), Line = new Color(.70f, .65f, .54f), Figure = new Color(.72f, .66f, .54f);
        const float PageZ = -.034f;

        static TMP_FontAsset font; static Mesh body, ring;
        public readonly Transform T; readonly TextMeshPro tab;

        public CaseFile(Transform parent, Vector3 pos, float tilt, float w, float h, string tabText)
        {
            T = new GameObject("Case file").transform; T.SetParent(parent, false); T.localPosition = pos; T.localRotation = Quaternion.Euler(tilt, 0, 0);
            Look.Box("Back", T, new Vector3(0, .02f, .02f), new Vector3(w, h + .04f, .02f), ManilaBack);
            Look.Box("Tab", T, new Vector3(-w / 2f + .27f, h / 2f + .045f, .004f), new Vector3(.5f, .16f, .02f), Manila);
            Look.Box("Front", T, Vector3.zero, new Vector3(w, h, .03f), Manila);
            Look.Box("Page 2", T, new Vector3(.015f, -.008f, -.018f), new Vector3(w - .10f, h - .09f, .006f), PaperBack).transform.localRotation = Quaternion.Euler(0, 0, -1.2f);
            Look.Box("Page", T, new Vector3(0, 0, -.026f), new Vector3(w - .11f, h - .10f, .008f), Paper);
            tab = Text(-w / 2f + .27f, h / 2f + .06f, tabText, .052f, Ink, .48f, z: -.02f);
        }

        public string Tab { set { tab.text = value; } }

        // Typewriter text. With a height, long text shrinks to fit.
        public static TextMeshPro Write(Transform parent, Vector3 pos, string s, float size, Color c, float w, TextAlignmentOptions align = TextAlignmentOptions.Center, float height = 0f)
        {
            if (font == null) font = Resources.Load<TMP_FontAsset>("Typewriter");
            var t = U.Text("Text", parent, pos, s, size, c, w, false, align); t.font = font; t.fontStyle = FontStyles.Bold;
            if (height > 0f) { U.Fit(t, height, .03f); t.overflowMode = TextOverflowModes.Truncate; }
            return t;
        }

        public TextMeshPro Text(float x, float y, string s, float size, Color c, float w, TextAlignmentOptions align = TextAlignmentOptions.Center, float height = 0f, float z = -.045f)
        { return Write(T, new Vector3(x, y, z), s, size, c, w, align, height); }

        public GameObject Box(float x, float y, float w, float h, Color c, float z = PageZ, float depth = .004f) => Look.Box("Mark", T, new Vector3(x, y, z), new Vector3(w, h, depth), c);
        public void Rule(float y, float w) { Box(0, y, w, .006f, Line); }

        // dark = the main choice, otherwise an outlined button.
        public void Button(string s, float x, float y, float w, float h, float size, bool dark, System.Action onPress)
        {
            var g = Holder("Btn " + s, x, y); var box = Look.Box("Box", g, Vector3.zero, new Vector3(w, h, .03f), Ink, true).transform;
            if (!dark) Look.Box("Face", box, new Vector3(0, 0, -.01f), new Vector3(w - .02f, h - .02f, .02f), Paper);
            var label = Write(g, new Vector3(0, 0, -.027f), s, size, dark ? Paper : Ink, w - .04f);
            Press(g, box, label.transform, new Vector3(w, h, .03f), onPress);
        }

        // One line of a checklist. The whole line can be pressed. Returns the X, which the caller shows or hides.
        public GameObject Check(string s, string note, float y, float w, System.Action onPress)
        {
            var g = Holder("Check " + s, 0, y); var box = Look.Box("Box", g, Vector3.zero, new Vector3(w, .15f, .02f), Paper, true).transform;
            Look.Box("Square", box, new Vector3(-w / 2f + .06f, 0, -.011f), new Vector3(.09f, .09f, .01f), Ink);
            Look.Box("Inside", box, new Vector3(-w / 2f + .06f, 0, -.017f), new Vector3(.07f, .07f, .01f), Paper);
            var x = Write(box, new Vector3(-w / 2f + .06f, 0, -.026f), "X", .09f, Red, .2f);
            Write(box, new Vector3(.02f, 0, -.014f), s, .078f, Ink, w - .24f, TextAlignmentOptions.Left);
            var label = Write(g, new Vector3(w / 2f - .24f, 0, -.014f), note, .056f, Mute, .44f, TextAlignmentOptions.Right);
            Press(g, box, label.transform, new Vector3(w, .15f, .02f), onPress); Rule(y - .085f, w);
            return x.gameObject;
        }

        Transform Holder(string name, float x, float y) { var g = new GameObject(name).transform; g.SetParent(T, false); g.localPosition = new Vector3(x, y, -.045f); return g; }

        static void Press(Transform g, Transform box, Transform label, Vector3 size, System.Action onPress)
        {
            var si = g.gameObject.AddComponent<XRSimpleInteractable>(); var p = g.gameObject.AddComponent<Pressable>();
            p.Init(box, label, size); si.selectEntered.AddListener(_ => p.After(onPress));
        }

        // A crooked rubber stamp.
        public void Stamp(float x, float y, string s, float size, float w, float h, Color c)
        {
            var g = Holder("Stamp", x, y); g.localPosition += Vector3.forward * .009f; g.localRotation = Quaternion.Euler(0, 0, 7); const float t = .014f;
            foreach (int side in new[] { -1, 1 })
            {
                Look.Box("Edge", g, new Vector3(0, h / 2f * side, 0), new Vector3(w + t, t, .004f), c);
                Look.Box("Edge", g, new Vector3(w / 2f * side, 0, 0), new Vector3(t, h, .004f), c);
            }
            Write(g, new Vector3(0, 0, -.004f), s, size, c, w);
        }

        // The patient's outline seen from the front, with a red ring where the injury is.
        public void Body(float x, float y, float height, Vector3 injury)
        {
            const float Tall = 1.76f;
            if (body == null) body = Outline();
            if (ring == null) ring = Ring(.10f, .135f);
            var g = Holder("Body", x, y); g.localPosition += Vector3.forward * .008f; g.localScale = Vector3.one * height / Tall;
            Flat("Outline", g, new Vector3(0, -Tall / 2f, 0), body, Figure); Flat("Ring", g, new Vector3(injury.x, injury.y - Tall / 2f, -.01f), ring, Red);
        }

        static void Flat(string name, Transform parent, Vector3 pos, Mesh m, Color c)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = pos;
            g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = U.Mat(c); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // The patient model pressed flat like paper, so the outline always matches the real body.
        static Mesh Outline()
        {
            var src = Resources.Load<GameObject>("Patient").GetComponentInChildren<MeshFilter>(); var v = src.sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++) { var p = src.transform.TransformPoint(v[i]); v[i] = new Vector3(-p.x, p.y, 0); }
            return FlatMesh(v, src.sharedMesh.triangles);
        }

        static Mesh Ring(float inside, float outside)
        {
            const int n = 32; var v = new Vector3[n * 2]; var t = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * Mathf.PI / n; var d = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0); v[i * 2] = d * inside; v[i * 2 + 1] = d * outside;
                int a0 = i * 2, b0 = (i + 1) % n * 2; new[] { a0, a0 + 1, b0 + 1, a0, b0 + 1, b0 }.CopyTo(t, i * 6);
            }
            return FlatMesh(v, t);
        }

        static Mesh FlatMesh(Vector3[] v, int[] t)
        {
            var normals = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) normals[i] = Vector3.back;
            var m = new Mesh { name = "Flat", vertices = v, triangles = t, normals = normals }; m.RecalculateBounds(); return m;
        }
    }
}
