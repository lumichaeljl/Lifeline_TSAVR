using TMPro;
using UnityEngine;

// Lifeline: the heartbeat. It always beats (and buzzes your hand if you touch the patient).
// The numbers are only shown in Training. They follow your head, so you can see them while looking down at the patient.
namespace Lifeline
{
    public class HeartBeat : MonoBehaviour
    {
        public bool showScreen;
        TextMeshPro hr, blood; GameObject screen; AudioSource audioSrc; float timer;

        public static HeartBeat Build(Transform parent)
        {
            var go = new GameObject("Heart monitor"); go.transform.SetParent(parent, false);
            var b = go.AddComponent<HeartBeat>();
            b.screen = new GameObject("Heart rate"); b.screen.transform.SetParent(Camera.main.transform, false);
            b.screen.transform.localPosition = new Vector3(-.43f, .29f, .68f);   // up and to the left, closer than the patient so nothing covers it
            Look.Box("Back", b.screen.transform, new Vector3(.085f, -.017f, .006f), new Vector3(.21f, .13f, .004f), new Color(.07f, .08f, .08f)).GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            b.hr = Line(b.screen.transform, .015f, .046f); b.blood = Line(b.screen.transform, -.035f, .026f);
            b.audioSrc = go.AddComponent<AudioSource>(); b.audioSrc.spatialBlend = 0f; b.audioSrc.volume = .35f; b.audioSrc.clip = Beep();
            return b;
        }

        static TextMeshPro Line(Transform parent, float y, float size)
        {
            var t = U.Tag(parent, new Vector3(0, y, 0), "", size); DestroyImmediate(t.GetComponent<FaceCamera>());
            t.alignment = TextAlignmentOptions.Left; t.rectTransform.pivot = new Vector2(0, .5f); t.transform.localPosition = new Vector3(0, y, 0); t.color = Look.Good; return t;
        }

        void OnDestroy() { if (screen != null) Destroy(screen); }

        // A short sine beep made in code (no audio file needed).
        static AudioClip Beep()
        {
            int n = 3528; var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = Mathf.Sin(2f * Mathf.PI * 880f * i / 44100f) * (1f - i / (float)n);
            var c = AudioClip.Create("beep", n, 1, 44100, false); c.SetData(d, 0); return c;
        }

        void Update()
        {
            screen.SetActive(showScreen);
            if (Game.Blood == null) return;
            float bpm = Game.Blood.Bpm; float frac = Game.Blood.Fraction;
            timer += Time.deltaTime;
            if (timer >= 60f / Mathf.Max(20f, bpm)) { timer = 0f; OnBeat(); }
            hr.transform.localScale = Vector3.Lerp(hr.transform.localScale, Vector3.one, Time.deltaTime * 8f);
            if (!showScreen) return;
            hr.text = "<b>HR " + Mathf.RoundToInt(bpm) + "</b>";
            float loss = 0f, worst = 0f; foreach (var i in Game.I.injuries) { loss += i.bleedRate; worst += i.baseBleed; }
            blood.text = "BLOOD " + Mathf.RoundToInt(frac * 100f) + "%" + (worst <= 0f ? "" : loss < worst * .05f ? "\nbleeding stopped"
                : loss < worst * .5f ? "\n" + Look.Hex(Look.Warn, "bleeding slowly") : "\n" + Look.Hex(Look.Bad, "bleeding fast"));
        }

        void OnBeat()
        {
            hr.transform.localScale = Vector3.one * 1.12f;
            if (showScreen) audioSrc.Play();
            if (Game.Patient != null) Game.Patient.Pulse();
        }
    }

    // A simple phone. Pick it up and hold it to your ear to call 911.
    public class Phone : MonoBehaviour
    {
        const float EarReach = .25f;
        UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grab; TextMeshPro screen;

        public static GameObject Build(Transform parent, Vector3 pos)
        {
            var size = new Vector3(.085f, .17f, .014f); var g = new GameObject("Phone"); g.transform.SetParent(parent, false); g.transform.localPosition = pos;
            g.AddComponent<BoxCollider>().size = size; U.Model("Phone", g.transform, Vector3.zero, size);
            g.transform.localRotation = Quaternion.Euler(90, 0, 0);   // lying on the table, screen up
            Look.Box("Screen", g.transform, new Vector3(0, 0, -.0066f), new Vector3(.077f, .148f, .002f), Look.Danger);
            var p = g.AddComponent<Phone>();
            p.screen = U.Text("Words", g.transform, new Vector3(0, 0, -.0095f), "", .026f, Look.Text, .072f);
            U.MakeGrabbable(g, _ => false);   // always goes back to the table
            p.grab = g.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            U.Tag(parent, pos + Vector3.up * .1f, "Phone", .04f).gameObject.AddComponent<NameTag>().tool = g;
            return g;
        }

        void Update()
        {
            screen.text = Game.Called ? "<b>911</b>\n<size=60%>Help is\non the way</size>" : "<b>911</b>\n<size=60%>Hold to\nyour ear</size>";
            var head = Camera.main;
            if (grab.isSelected && !Game.Called && head != null && (transform.position - head.transform.position).magnitude < EarReach)
            { Hands.Buzz(grab, .5f, .15f); Game.PressPhone(); }
        }
    }
}
