using TMPro;
using UnityEngine;

// Lifeline greybox: the heartbeat. It always beats (and buzzes your hand if you touch the patient).
// The monitor screen with numbers is only shown in Training.
namespace Lifeline
{
    public class HeartBeat : MonoBehaviour
    {
        public bool showScreen;
        TextMeshPro hr, blood; Transform blip, bar; GameObject screen; AudioSource audioSrc; float timer;

        public static HeartBeat Build(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Heart monitor"); go.transform.SetParent(parent, false); go.transform.position = pos;
            var b = go.AddComponent<HeartBeat>();
            b.screen = new GameObject("Screen"); b.screen.transform.SetParent(go.transform, false);
            var s = b.screen.transform;
            U.Prim(PrimitiveType.Cube, "Panel", s, Vector3.zero, new Vector3(.9f, .6f, .05f), new Color(.05f, .08f, .05f), false);
            b.hr = U.Text("HR", s, new Vector3(0, .12f, -.04f), "HR 75", .12f, new Color(.2f, 1f, .3f), .8f);
            b.blood = U.Text("Blood", s, new Vector3(0, -.08f, -.04f), "Blood 100%", .06f, Color.white, .8f);
            b.blip = U.Prim(PrimitiveType.Sphere, "Blip", s, new Vector3(-.3f, .22f, -.04f), Vector3.one * .06f, new Color(.2f, 1f, .3f), false).transform;
            var back = U.Prim(PrimitiveType.Cube, "BarBack", s, new Vector3(0, -.2f, -.035f), new Vector3(.7f, .05f, .01f), new Color(.2f, .2f, .2f), false);
            b.bar = U.Prim(PrimitiveType.Cube, "Bar", s, new Vector3(0, -.2f, -.045f), new Vector3(.7f, .05f, .01f), Color.red, false).transform;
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
            hr.text = "HR " + Mathf.RoundToInt(bpm);
            blood.text = "Blood " + Mathf.RoundToInt(frac * 100f) + "%";
            bar.localScale = new Vector3(.7f * frac, .05f, .01f);
            bar.localPosition = new Vector3(-.35f * (1f - frac), -.2f, -.045f);
        }

        void OnBeat()
        {
            blip.localScale = Vector3.one * .12f;
            if (showScreen) audioSrc.Play();
            if (Game.Patient != null) Game.Patient.Pulse();
        }
    }
}
