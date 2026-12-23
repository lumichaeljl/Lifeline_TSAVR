using TMPro;
using UnityEngine;

// Lifeline greybox: the heartbeat. It always beats (and buzzes your hand if you touch the patient).
// The monitor screen with numbers is only shown in Training.
namespace Lifeline
{
    public class HeartBeat : MonoBehaviour
    {
        const float BarW = .63f;
        public bool showScreen;
        TextMeshPro hr, blood; Transform blip, bar; GameObject screen; AudioSource audioSrc; float timer;

        public static HeartBeat Build(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Heart monitor"); go.transform.SetParent(parent, false); go.transform.position = pos;
            var b = go.AddComponent<HeartBeat>();
            b.screen = new GameObject("Screen"); b.screen.transform.SetParent(go.transform, false);
            var s = b.screen.transform;
            go.transform.rotation = Quaternion.Euler(0, 32, 0);   // turned toward the player
            Look.Box("Panel", s, Vector3.zero, new Vector3(.8f, .52f, .05f), Look.Panel);
            U.Text("Title", s, new Vector3(0, .185f, -.03f), "HEART RATE", .04f, Look.Dim, .7f);
            b.hr = U.Text("HR", s, new Vector3(.03f, .06f, -.03f), "75", .17f, Look.Good, .7f);
            b.blip = U.Prim(PrimitiveType.Sphere, "Blip", s, new Vector3(-.24f, .06f, -.03f), Vector3.one * .06f, Look.Good, false).transform;
            b.blood = U.Text("Blood", s, new Vector3(0, -.095f, -.03f), "Blood 100%", .045f, Look.Text, .7f);
            Look.Box("BarBack", s, new Vector3(0, -.175f, -.027f), new Vector3(.66f, .05f, .01f), Look.Row);
            b.bar = U.Prim(PrimitiveType.Cube, "Bar", s, new Vector3(0, -.175f, -.034f), new Vector3(BarW, .03f, .01f), Look.Danger, false).transform;
            b.audioSrc = go.AddComponent<AudioSource>(); b.audioSrc.spatialBlend = 0f; b.audioSrc.volume = .35f; b.audioSrc.clip = Beep();
            return b;
        }

        // A short sine beep made in code (no audio files needed for the greybox).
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
            blip.localScale = Vector3.Lerp(blip.localScale, Vector3.one * .06f, Time.deltaTime * 8f);
            if (!showScreen) return;
            hr.text = Mathf.RoundToInt(bpm).ToString();
            float loss = 0f, worst = 0f; foreach (var i in Game.I.injuries) { loss += i.bleedRate; worst += i.baseBleed; }
            blood.text = "Blood " + Mathf.RoundToInt(frac * 100f) + "%   " + (worst <= 0f ? "" : loss < worst * .05f ? Look.Hex(Look.Good, "bleeding stopped")
                : loss < worst * .5f ? Look.Hex(Look.Warn, "bleeding slowly") : Look.Hex(Look.Bad, "bleeding fast"));
            bar.localScale = new Vector3(BarW * frac, .03f, .01f);
            bar.localPosition = new Vector3(-BarW / 2f * (1f - frac), -.175f, -.034f);
        }

        void OnBeat()
        {
            blip.localScale = Vector3.one * .12f;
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
            var g = Look.Box("Phone", parent, pos, new Vector3(.085f, .17f, .014f), new Color(.08f, .08f, .10f), true);
            g.transform.localRotation = Quaternion.Euler(90, 0, 0);   // lying on the table, screen up
            Look.Box("Screen", g.transform, new Vector3(0, .004f, -.0075f), new Vector3(.075f, .145f, .002f), Look.Danger);
            var p = g.AddComponent<Phone>();
            p.screen = U.Text("Words", g.transform, new Vector3(0, .004f, -.0095f), "", .026f, Look.Text, .072f);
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
