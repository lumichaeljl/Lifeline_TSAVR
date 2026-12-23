using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

// Lifeline: the game flow. Menu -> cutscene -> training (one lesson at a time)
// -> guide menu -> certification -> results. Everything is built from code, so there is
// nothing to wire up in the Inspector. Put this on one object (the scene builder does it).
namespace Lifeline
{
    public enum Mode { None, Training, Cert }

    [RequireComponent(typeof(Tunables))]
    public class Game : MonoBehaviour
    {
        public static Game I;
        public static BloodModel Blood;
        public static Patient Patient;
        public static GameObject PhoneObj;
        public static bool Hints;
        public static bool Called;
        static float runStart;
        public static float Now => Time.time - runStart;

        public Mode mode;
        public string stageName = "";
        public bool inCutscene;
        public List<InjuryKind> kinds = new List<InjuryKind>();
        public readonly List<Injury> injuries = new List<Injury>();
        public readonly List<Procedure> procs = new List<Procedure>();
        public string lastResults = "";

        int lesson; int token; bool running; bool priorityFlag;
        Transform stage, stretcher; HeartBeat monitor; CaseFile page; TextMeshPro hudTitle, hudStep, hudCount, barName, toast; GameObject toastBox, bar; Transform barFill; float toastUntil, hudTimer;
        readonly List<GameObject> hinted = new List<GameObject>();
        readonly Dictionary<InjuryKind, float> trainTime = new Dictionary<InjuryKind, float>();
        InputAction skip; float cutStart, cutLength; GameObject[] subtitles; GameObject rig; TeleportationArea floor;
        readonly List<GameObject> walking = new List<GameObject>();   // the rig parts that move the player

        static readonly InjuryKind[] AllKinds = { InjuryKind.Tourniquet, InjuryKind.Packing, InjuryKind.Splint };
        static readonly string[] KindName = { "Tourniquet", "Wound packing", "Splint" };
        static readonly string[] KindTag = { "Medium", "Hard", "Medium" };   // difficulty tags (placeholders)
        readonly bool[] sel = { true, true, true };

        // ---------------------------------------------------------------- setup
        void Awake()
        {
            I = this;
            // Hide the template's "Move / Turn / Grab" labels before they detach from the controllers.
            rig = GameObject.Find("XR Origin Hands (XR Rig)"); if (rig == null) return;
            Hands.Find(rig);
            foreach (var t in rig.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Affordance Callouts")) t.gameObject.SetActive(false);
                if (t.parent != null && t.parent.name == "Locomotion" && (t.name == "Move" || t.name == "Jump")) walking.Add(t.gameObject);
            }
        }

        void Start()
        {
            Bootstrap();
            ShowMenu();
        }

        void Bootstrap()
        {
            // Hide the template scene's decoration (kept in the file, just switched off).
            foreach (var n in new[] { "Interactables", "UI", "Environment", "Teleport Area Setup", "Cube" })
            { var g = GameObject.Find(n); if (g != null) g.SetActive(false); }

            Look.Setup(); ToStart();

            // Ground: solid (the rig has gravity) and teleportable.
            var ground = U.Prim(PrimitiveType.Cube, "Ground", null, new Vector3(0, -.5f, 0), new Vector3(60, 1, 60), new Color(.34f, .32f, .44f));
            floor = ground.AddComponent<TeleportationArea>();
            int layers = InteractionLayerMask.GetMask("Teleport");
            if (layers != 0) floor.interactionLayers = layers;

            var cam = Camera.main;
            if (cam != null) cam.clearFlags = CameraClearFlags.SolidColor;

            // A / Space / gamepad A skips the cutscene.
            skip = new InputAction("skip", InputActionType.Button);
            skip.AddBinding("<Keyboard>/space");
            skip.AddBinding("<Gamepad>/buttonSouth");
            skip.AddBinding("<XRController>{RightHand}/primaryButton");
            skip.AddBinding("<XRController>{LeftHand}/primaryButton");
            skip.Enable();
        }

        // Puts the player's head over the start spot, facing the patient (+Z), wherever they stand in their room.
        void ToStart()
        {
            if (rig == null) return;
            var spot = new Vector3(0, 0, .1f); rig.transform.SetPositionAndRotation(spot, Quaternion.identity);
            if (Camera.main == null) return;
            var off = Camera.main.transform.position - spot; off.y = 0; rig.transform.position = spot - off;
        }

        void CanWalk(bool on) { foreach (var g in walking) g.SetActive(on); if (floor != null) floor.enabled = on; }

        // ---------------------------------------------------------------- stage helpers
        void ClearStage()
        {
            token++;
            running = false; inCutscene = false; CanWalk(true); Look.Mood(1f);
            foreach (var p in procs) p.Cleanup();
            procs.Clear(); injuries.Clear(); hinted.Clear();
            if (stage != null) Destroy(stage.gameObject);
            stage = new GameObject("Stage").transform;
            Patient = null; Blood = null; PhoneObj = null; monitor = null; page = null; hudTitle = hudStep = hudCount = barName = toast = null; toastBox = bar = null; toastUntil = 0f;
            mode = Mode.None;
        }

        // ---------------------------------------------------------------- menu
        public void ShowMenu()
        {
            ClearStage(); stageName = "MENU";
            var f = new CaseFile(stage, new Vector3(0, 1.55f, 1.6f), 4, 1.5f, 1.05f, "");
            foreach (float y in new[] { .38f, .09f }) f.Box(0, y, 1.24f, .01f, CaseFile.Red);
            f.Text(0, .235f, "LIFELINE", .2f, CaseFile.Red, 1.4f);
            f.Button("OPEN FULL CASE", 0, -.09f, 1.1f, .19f, .088f, true, ShowOptions);
            f.Button("QUICK DEMO", 0, -.33f, 1.1f, .17f, .078f, false, () => StartRun(true));
        }

        void ShowOptions()
        {
            ClearStage(); stageName = "OPTIONS";
            var f = new CaseFile(stage, new Vector3(0, 1.55f, 1.6f), 4, 1.5f, 1.2f, "Injuries");
            f.Text(0, .42f, "Pick your injuries", .1f, CaseFile.Ink, 1.36f);
            for (int i = 0; i < 3; i++)
            {
                int k = i; GameObject x = null;
                x = f.Check(KindName[k], KindTag[k], .24f - i * .17f, 1.26f, () => { sel[k] = !sel[k]; x.SetActive(sel[k]); });
                x.SetActive(sel[k]);
            }
            f.Button("BACK", -.33f, -.41f, .56f, .17f, .075f, false, ShowMenu);
            f.Button("START", .33f, -.41f, .56f, .17f, .075f, true, () => StartRun(false));
        }

        // ---------------------------------------------------------------- run start + cutscene
        public void StartRun(bool isDemo)
        {
            kinds.Clear(); trainTime.Clear();
            if (isDemo) kinds.Add(InjuryKind.Tourniquet);
            else for (int i = 0; i < 3; i++) if (sel[i]) kinds.Add(AllKinds[i]);
            if (kinds.Count == 0) return;
            StartCutscene();
        }

        // The crash is an animation in Resources/Cutscene.fbx (it plays by itself). Words are added here.
        void StartCutscene()
        {
            ClearStage(); Look.Mood(0f); stageName = "CUTSCENE"; inCutscene = true;
            ToStart(); CanWalk(false);   // the player sits at the cafe table: they can look around and turn, not walk away
            var scene = City();
            cutStart = Time.time; cutLength = scene.GetComponent<Animation>().clip.length;
            // Every line gets its own strip of paper, sized to the words. They sit above the hands.
            subtitles = new GameObject[Lines.Length];
            for (int i = 0; i < Lines.Length; i++)
            {
                var g = subtitles[i] = new GameObject("Subtitle"); g.transform.SetParent(stage, false); g.transform.localPosition = new Vector3(0, 1.72f, 2.2f);
                if (Lines[i].s != "")
                {
                    var t = CaseFile.Write(g.transform, new Vector3(0, 0, -.015f), Lines[i].s, .09f, CaseFile.Ink, 3.4f);
                    Look.Box("Strip", g.transform, Vector3.zero, new Vector3(t.GetPreferredValues(Lines[i].s, 3.4f, 1f).x + .16f, .17f, .02f), CaseFile.Paper);
                }
                g.SetActive(false);
            }
        }

        // The cutscene's street, with the better looking cafe hung on the parts it replaces, so it still moves and shrinks with them.
        GameObject City()
        {
            var g = Instantiate(Resources.Load<GameObject>("Cutscene"), stage); var cafe = Instantiate(Resources.Load<GameObject>("Cafe"), stage).transform;
            while (cafe.childCount > 0)
            {
                var part = cafe.GetChild(0); var old = g.transform.Find(part.name);
                foreach (var r in old.GetComponentsInChildren<Renderer>()) r.enabled = false;
                if (part.name == "CafeSign") part.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // no cable shadows across the patient
                part.SetParent(old, true);
            }
            Destroy(cafe.gameObject); return g;
        }

        // Start time in seconds and what is said. An empty line clears the text.
        static readonly (float t, string s)[] Lines =
        {
            (0f, "Press A (or Space) to skip"), (2.5f, "Nice quiet morning. Just me and my coffee."), (5.6f, ""),
            (8.3f, "OH NO. Are they okay?!"), (10.2f, "What do I do? I don't know what to do!"), (12.5f, ""),
            (15f, "GUIDE: Yo, I gotchu."), (17f, "GUIDE: Time is stopped. Let me show you how to help."),
        };

        void TickCutscene()
        {
            float t = Time.time - cutStart;
            for (int i = 0; i < Lines.Length; i++) subtitles[i].SetActive(t >= Lines[i].t && (i + 1 == Lines.Length || t < Lines[i + 1].t));
            // The sky darkens into the void while the city shrinks away.
            Look.Mood((t - 16.5f) / 3f);
            if (skip.WasPressedThisFrame() || t > cutLength) SkipCutscene();
        }

        public void SkipCutscene() { if (inCutscene) StartTraining(0, true); }

        // ---------------------------------------------------------------- scene building
        void BuildWorkspace(bool crash)
        {
            Look.Mood(crash ? 0f : 1f);
            if (crash) CrashStreet(); else Look.Guide(stage);
            // Training: the patient is right in front of you, with the tools on your left and the phone on your right.
            // Certification: a tool table sits in between and you walk around.
            float z = crash ? 1.15f : .79f;
            stretcher = U.Model("Stretcher", stage, new Vector3(.1f, .4f, z), new Vector3(2.3f, .7f, .78f), true).transform;
            if (crash) U.Model("TableLong", stage, new Vector3(0, .425f, .55f), new Vector3(3.4f, .85f, .4f), true);
            else
            {
                U.Model("TableTools", stage, new Vector3(-.9f, .425f, .18f), new Vector3(.9f, .85f, .36f), true);
                U.Model("TablePhone", stage, new Vector3(.75f, .425f, .18f), new Vector3(.6f, .85f, .36f), true);
            }
            Patient = Patient.Build(stage, new Vector3(-.5f, .83f, z));
            PhoneObj = Phone.Build(stage, crash ? new Vector3(1.4f, .86f, .55f) : new Vector3(.65f, .86f, .18f));
            monitor = HeartBeat.Build(stage);
        }

        // The page that tells you what to do. In training it shows the step, in certification only the time left.
        void BuildPage()
        {
            bool test = mode == Mode.Cert; var L = TextAlignmentOptions.Left; var R = TextAlignmentOptions.Right;
            page = test ? new CaseFile(stage, new Vector3(0, 1.74f, 1.85f), 4, 1.6f, .66f, "Final test") : new CaseFile(stage, new Vector3(.12f, 1.50f, 1.55f), 12, 1.36f, .74f, "");
            float x = test ? -.16f : .16f, w = test ? 1.04f : .84f, y = test ? -.05f : .03f;
            hudTitle = page.Text(x, test ? .18f : .235f, test ? "TREAT EVERY INJURY" : "", .085f, CaseFile.Ink, w, L);
            hudStep = page.Text(x, y, test ? "No hints. Touch the patient to feel the pulse." : "", .054f, CaseFile.Mute, w, TextAlignmentOptions.TopLeft, .28f);
            hudCount = page.Text(test ? .4f : .28f, test ? -.21f : -.262f, "", .046f, CaseFile.Mute, .6f, R);
            if (test) { barName = page.Text(.54f, .10f, "", .14f, CaseFile.Red, .5f); page.Text(.54f, -.01f, "left", .055f, CaseFile.Mute, .4f); }
            else
            {
                barName = page.Text(x, -.135f, "", .05f, CaseFile.Ink, w, L);
                bar = page.Box(x, -.19f, w, .05f, CaseFile.Ink, -.036f, .01f);
                Look.Box("Empty", bar.transform, new Vector3(0, 0, -.006f), new Vector3(w - .014f, .036f, .01f), CaseFile.Paper);
                barFill = Look.Box("Fill", bar.transform, new Vector3(0, 0, -.010f), new Vector3(w - .014f, .036f, .01f), CaseFile.Red).transform;
                page.Body(-.45f, 0f, .60f, Patient.Standing(injuries[0].marker.transform.position));
            }
            toastBox = new GameObject("Note"); toastBox.transform.SetParent(page.T, false); toastBox.transform.localPosition = new Vector3(x, y + (test ? .01f : .035f), -.05f);
            Look.Box("Good", toastBox.transform, Vector3.zero, new Vector3(w + .04f, .24f, .006f), NoteGood); Look.Box("Bad", toastBox.transform, Vector3.zero, new Vector3(w + .04f, .24f, .006f), NoteBad);
            toast = CaseFile.Write(toastBox.transform, new Vector3(0, 0, -.008f), "", .052f, CaseFile.Red, w - .02f, L, .21f);
            toastBox.SetActive(false); hudTimer = 0f;
        }
        static readonly Color NoteGood = new Color(.82f, .93f, .78f), NoteBad = new Color(1f, .84f, .78f), GoodInk = new Color(.08f, .34f, .15f);

        // The same street as the cutscene, a moment after the crash, without the things that would be in the way.
        void CrashStreet()
        {
            var g = City();
            var a = g.GetComponent<Animation>(); a.enabled = false; a.clip.SampleAnimation(g, 12.4f);
            foreach (Transform t in g.transform)
                foreach (var n in new[] { "PlayerTable", "Cup", "Driver", "Guide", "Smoke", "Puff", "ImpactStar", "LatePop", "LooseWheel" })
                    if (t.name.StartsWith(n)) t.gameObject.SetActive(false);
        }

        Vector3 SlotFor(InjuryKind k)
        {
            if (mode == Mode.Training) return new Vector3(k == InjuryKind.Splint ? -.9f : -.7f, 0, .18f);
            switch (k) { case InjuryKind.Tourniquet: return new Vector3(-1.1f, 0, .55f); case InjuryKind.Packing: return new Vector3(-.4f, 0, .55f); }
            return new Vector3(.5f, 0, .55f);
        }

        static Procedure NewProc(InjuryKind k)
        {
            switch (k) { case InjuryKind.Tourniquet: return new TourniquetProc(); case InjuryKind.Packing: return new PackingProc(); }
            return new SplintProc();
        }

        static readonly Color Wound = new Color(.75f, .04f, .06f);

        Injury MakeInjury(InjuryKind k, string avoidGroup)
        {
            var T = Tunables.I; var inj = new Injury { kind = k };
            bool near = mode == Mode.Training;   // you can't walk in training, so the injury is always on your side
            if (k == InjuryKind.Tourniquet)
            {
                var uppers = Patient.limbs.FindAll(l => !l.isLower && (!near || l.group.StartsWith("near")));
                var l = uppers[Random.Range(0, uppers.Count)];
                inj.limb = l; inj.woundU = l.isArm ? Random.Range(.06f, .10f) : Random.Range(.10f, .22f); inj.site = l.Name; inj.baseBleed = T.tourniquetBleed;
                inj.marker = Patient.Circle("Wound", l, inj.woundU, .03f, Wound);
            }
            else if (k == InjuryKind.Packing)
            {
                int side = near || Random.value < .5f ? -1 : 1;
                inj.site = (side < 0 ? "near" : "far") + " shoulder"; inj.baseBleed = T.packingBleed;
                inj.marker = Patient.ShoulderWound(side, Wound);
            }
            else
            {
                var lowers = Patient.limbs.FindAll(l => l.isLower && l.group != avoidGroup && (!near || l.group.StartsWith("near")));
                var l = lowers[Random.Range(0, lowers.Count)];
                inj.limb = l; inj.woundU = l.length / 2f; inj.site = l.Name;
                inj.marker = Patient.Circle("Wound", l, inj.woundU, .03f, new Color(.2f, .4f, 1f));
            }
            return inj;
        }

        void BeginRun()
        {
            Blood = new BloodModel(); Called = false; runStart = Time.time; priorityFlag = false; running = true;
            RefreshHints();
        }

        // ---------------------------------------------------------------- training
        public void StartTraining(int i, bool withHints)
        {
            ClearStage(); mode = Mode.Training; Hints = withHints; lesson = i;
            BuildWorkspace(false); ToStart(); CanWalk(false);
            var k = kinds[i];
            var inj = MakeInjury(k, ""); injuries.Add(inj);
            var center = Vector3.right * inj.marker.transform.position.x;   // line the wound up with the player
            Patient.transform.position -= center; stretcher.position -= center;
            var p = NewProc(k); procs.Add(p); p.Begin(inj, Patient, SlotFor(k), true);
            monitor.showScreen = true; BuildPage();
            stageName = "TRAINING " + (i + 1) + "/" + kinds.Count + ":  " + KindName[System.Array.IndexOf(AllKinds, k)] + (withHints ? "" : "  (no hints)");
            BeginRun();
            // The patient and tools grow up from the floor, and the page grows in the air.
            // The guide doesn't: they were already standing there.
            Vector3 floorPoint = new Vector3(0, 0, 1.15f);
            foreach (Transform t in stage)
                if (!t.name.StartsWith("Guide")) Pop.Out(t.gameObject, t == page.T ? t.position : floorPoint);
            foreach (Transform t in p.Root) Pop.Out(t.gameObject, floorPoint);
        }

        void ShowGuideMenu()
        {
            ClearStage(); stageName = "GUIDE";
            Look.Guide(stage);
            var f = new CaseFile(stage, new Vector3(0, 1.55f, 1.75f), 4, 1.7f, 1f, "Training done");
            f.Text(0, .30f, "NICE WORK", .14f, CaseFile.Ink, 1.5f); f.Text(0, .14f, "What do you want to do next?", .06f, CaseFile.Mute, 1.5f);
            f.Button("Redo with hints", -.38f, -.06f, .68f, .18f, .056f, false, () => StartTraining(0, true));
            f.Button("Redo, no hints", .38f, -.06f, .68f, .18f, .056f, false, () => StartTraining(0, false));
            f.Button("GET CERTIFIED", 0, -.30f, 1.44f, .2f, .1f, true, StartCert);
        }

        // ---------------------------------------------------------------- certification
        public void StartCert()
        {
            ClearStage(); mode = Mode.Cert; Hints = false; stageName = "CERTIFICATION";
            BuildWorkspace(true);
            string avoid = "";
            foreach (var k in kinds)
            {
                var inj = MakeInjury(k, avoid); injuries.Add(inj);
                if (k == InjuryKind.Tourniquet && inj.limb != null) avoid = inj.limb.group;
            }
            // The splint can only avoid the tourniquet's limb if the tourniquet was made first (the order is fixed).
            for (int i = 0; i < injuries.Count; i++)
            {
                var p = NewProc(injuries[i].kind); procs.Add(p);
                p.Begin(injuries[i], Patient, SlotFor(injuries[i].kind), i == 0);
            }
            monitor.showScreen = false; BuildPage();
            BeginRun();
        }

        void EndCert(string reason)
        {
            if (!running) return;
            float t = Now; var results = new List<Result>(); var tips = new HashSet<Mistake>();
            foreach (var inj in injuries)
            {
                results.Add(Scorer.Score(inj, Called, t));
                foreach (var m in inj.mistakes) tips.Add(m.m);
            }
            if (!Called) tips.Add(Mistake.NoCall911);
            var sb = new StringBuilder();
            sb.AppendLine("RESULTS" + (reason != null ? "  -  " + reason : ""));
            foreach (var r in results)
            {
                sb.Append(KindName[System.Array.IndexOf(AllKinds, r.kind)] + ":  " + (r.certified ? "LIFELINE CERTIFIED" : "not certified") + "   score " + r.score + "   " + r.time.ToString("0") + "s   mistakes " + r.mistakes);
                if (trainTime.TryGetValue(r.kind, out float tt)) sb.Append("   (training " + tt.ToString("0") + "s)");
                sb.AppendLine();
            }
            foreach (var m in tips) sb.AppendLine("Tip: " + Scorer.Tip(m));
            sb.Append("Training sim only. Not an official certification.");
            lastResults = sb.ToString();

            ShowResults(results, tips, reason);
        }

        void ShowResults(List<Result> results, HashSet<Mistake> tips, string reason)
        {
            ClearStage(); stageName = "RESULTS";
            float h = .82f + .16f * results.Count, y = h / 2f - .19f;
            var f = new CaseFile(stage, new Vector3(0, 1.55f, 1.75f), 4, 1.9f, h, "Case closed");
            foreach (var r in results)
            {
                f.Text(-.32f, y, KindName[System.Array.IndexOf(AllKinds, r.kind)], .08f, CaseFile.Ink, 1f, TextAlignmentOptions.Left);
                f.Text(.27f, y, r.time.ToString("0") + "s, " + r.mistakes + (r.mistakes == 1 ? " mistake" : " mistakes"), .05f, CaseFile.Mute, .7f, TextAlignmentOptions.Left);
                f.Text(.62f, y, r.score.ToString(), .09f, r.certified ? CaseFile.Ink : CaseFile.Red, .4f, TextAlignmentOptions.Right);
                f.Rule(y - .08f, 1.66f); y -= .16f;
            }
            bool pass = results.TrueForAll(r => r.certified); y -= .12f;
            var sb = new StringBuilder(reason == null ? "" : reason + "\n"); foreach (var m in tips) sb.AppendLine("Tip: " + Scorer.Tip(m));
            if (sb.Length == 0) sb.Append("No mistakes. That is how it's done.");
            f.Text(-.40f, y, sb.ToString().TrimEnd(), .053f, CaseFile.Mute, .84f, TextAlignmentOptions.Left, .32f);
            f.Stamp(.44f, y, pass ? "LIFELINE\nCERTIFIED" : "NOT YET\nCERTIFIED", .1f, .66f, .27f, pass ? CaseFile.Red : CaseFile.Mute);
            y -= .28f;
            f.Button("Main menu", -.56f, y, .5f, .14f, .058f, false, ShowMenu);
            f.Button("Train again", 0, y, .5f, .14f, .058f, false, () => StartTraining(0, true));
            f.Button("Try again", .56f, y, .5f, .14f, .058f, true, StartCert);
            f.Text(0, y - .115f, "Training sim only. Not an official certification.", .042f, CaseFile.Mute, 1.7f);
        }

        // ---------------------------------------------------------------- called by procedures
        public static void PressPhone() { Called = true; if (I != null) foreach (var p in I.procs) p.OnPhone(); Say("Calling 911..."); }

        // Shows a note over the instructions for 5 seconds.
        public static void Say(string s) { Say(s, Look.Text); }
        static void Say(string s, Color c)
        {
            if (I == null || I.toast == null) return;
            bool bad = c == Look.Bad; I.toast.text = s; I.toast.color = bad ? CaseFile.Red : GoodInk; I.toastBox.transform.Find("Good").gameObject.SetActive(!bad); I.toastBox.transform.Find("Bad").gameObject.SetActive(bad);
            I.toastBox.SetActive(true); I.hudStep.enabled = false; I.toastUntil = Time.time + 5f;
        }

        // A step done right clears the last warning.
        public static void ClearToast() { if (I != null) I.toastUntil = 0f; }

        public static void Touch(Injury i)
        {
            if (I == null) return;
            if (i.firstActionTime < 0f) i.firstActionTime = Now;
            // Prioritizing is part of the test: bleeding comes before the broken bone.
            if (I.mode == Mode.Cert && i.kind == InjuryKind.Splint && !I.priorityFlag && I.injuries.Exists(x => x.kind != InjuryKind.Splint && !x.treated))
            { I.priorityFlag = true; Fail(i, Mistake.WrongPriority, "Stop the heavy bleeding BEFORE splinting."); }
        }

        public static void Fail(Injury i, Mistake m, string explain)
        {
            i.mistakes.Add((Now, m));
            Say(I != null && I.mode == Mode.Training ? explain : "Mistake logged.", Look.Bad);
        }

        public static void RefreshHints()
        {
            if (I == null) return;
            foreach (var g in I.hinted) U.Highlight(g, false);
            I.hinted.Clear();
            if (!Hints || I.mode != Mode.Training) return;
            foreach (var p in I.procs) foreach (var g in p.HintTargets()) if (g != null) { U.Highlight(g, true); I.hinted.Add(g); }
        }

        public static void OnInjuryDone(Procedure p)
        {
            if (I == null) return;
            if (I.mode == Mode.Training)
            {
                I.trainTime[p.injury.kind] = p.injury.doneTime;
                Say("Well done! (" + p.injury.doneTime.ToString("0") + "s, " + p.injury.mistakes.Count + (p.injury.mistakes.Count == 1 ? " mistake)" : " mistakes)"), Look.Good);
                I.StartCoroutine(I.After(I.token, 3f, I.NextLesson));
            }
            else if (I.injuries.TrueForAll(x => x.done)) I.EndCert(null);
        }

        IEnumerator After(int tk, float s, System.Action a) { yield return new WaitForSeconds(s); if (tk == token) a(); }

        void NextLesson()
        {
            if (lesson + 1 < kinds.Count) StartTraining(lesson + 1, Hints);
            else ShowGuideMenu();
        }

        // ---------------------------------------------------------------- per-frame
        void Update()
        {
            if (inCutscene) { TickCutscene(); return; }
            if (!running) return;

            float d = Time.deltaTime;
            // A step can finish by itself here and end the run, which clears the list.
            int run = token; foreach (var p in procs.ToArray()) { p.Tick(d); if (run != token) return; }
            Blood.Tick(d, injuries, mode == Mode.Training ? Tunables.I.trainingBleedScale : 1f);
            if (mode == Mode.Training) Blood.volume = Mathf.Max(Blood.volume, 25f);   // training never kills
            else if (Blood.Dead) { EndCert("The patient lost too much blood."); return; }
            else if (Now > Tunables.I.certTimeLimit) { EndCert("Time is up."); return; }

            hudTimer -= d;
            if (hudTimer <= 0f && hudStep != null) { hudTimer = .2f; RefreshHud(); }
        }

        void RefreshHud()
        {
            int mistakes = 0; foreach (var i in injuries) mistakes += i.mistakes.Count;
            hudCount.text = "Mistakes: " + mistakes; hudCount.color = mistakes > 0 ? CaseFile.Red : CaseFile.Mute;
            if (Time.time > toastUntil) { toastBox.SetActive(false); hudStep.enabled = true; }
            if (mode == Mode.Cert) { int left = Mathf.Max(0, Mathf.CeilToInt(Tunables.I.certTimeLimit - Now)); barName.text = left / 60 + ":" + (left % 60).ToString("00"); return; }
            var p = procs[0]; var b = p.Bar;
            page.Tab = p.StepCount; hudTitle.text = Hints ? p.Title : "FROM MEMORY"; hudStep.text = Hints ? p.Prompt : "No hints this time. Do each step in order.";
            bar.SetActive(b.name != null); barName.text = b.name == null ? "" : b.name + " " + Mathf.FloorToInt(b.value * 100f) + "%";
            float full = .826f; barFill.localScale = new Vector3(Mathf.Max(.001f, b.value), 1, 1); barFill.localPosition = new Vector3(-full / 2f * (1f - b.value), 0, -.010f);
        }
    }
}
