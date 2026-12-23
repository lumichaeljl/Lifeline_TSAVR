using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

// Lifeline greybox: the game flow. Menu -> cutscene -> training (one lesson at a time)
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
        Transform stage, stretcher; HeartBeat monitor; TextMeshPro hudTitle, hudStep, hudCount, toast; GameObject toastBox; float toastUntil, hudTimer;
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
            Patient = null; Blood = null; PhoneObj = null; monitor = null; hudTitle = hudStep = hudCount = toast = null; toastBox = null; toastUntil = 0f;
            mode = Mode.None;
        }

        // Menus are a dark rounded panel with text and buttons just in front of it.
        const float PanelZ = 1.85f, TextZ = 1.82f, ButtonZ = 1.79f;

        void Panel(float y, float w, float h) { Look.Box("Panel", stage, new Vector3(0, y, PanelZ), new Vector3(w, h, .04f), Look.Panel); }

        TextMeshPro Label(string s, float x, float y, float size, Color c, float w = 2f, TextAlignmentOptions align = TextAlignmentOptions.Center)
        { return U.Text("Text", stage, new Vector3(x, y, TextZ), s, size, c, w, false, align); }

        GameObject Button(string s, float x, float y, float w, float h, Color c, System.Action a)
        {
            Pressable p = null;
            p = U.Btn(s, stage, new Vector3(x, y, ButtonZ), new Vector3(w, h, .06f), c, () => p.After(a)).GetComponent<Pressable>();
            return p.gameObject;
        }

        // ---------------------------------------------------------------- menu
        public void ShowMenu()
        {
            ClearStage(); stageName = "MENU";
            Panel(1.55f, 2f, 1.05f);
            Label("<b>LIFELINE</b>", 0, 1.88f, .22f, Look.Text);
            Label("First-aid training sim", 0, 1.68f, .06f, Look.Dim);
            Button("<b>DEMO</b>\n<size=60%>Tourniquet only</size>", -.46f, 1.34f, .84f, .36f, Look.Main, () => StartRun(true));
            Button("<b>FULL SIMULATION</b>\n<size=60%>Choose your injuries</size>", .46f, 1.34f, .84f, .36f, Look.Main, ShowOptions);
        }

        void ShowOptions()
        {
            ClearStage(); stageName = "OPTIONS";
            Panel(1.45f, 1.8f, 1.6f);
            Label("<b>Pick your injuries</b>", 0, 2.09f, .11f, Look.Text);
            Renderer start = null;
            for (int i = 0; i < 3; i++)
            {
                int k = i; float y = 1.83f - i * .27f;
                GameObject tick = null; TextMeshPro name = null;
                System.Action refresh = () =>
                {
                    tick.SetActive(sel[k]); name.color = sel[k] ? Look.Text : Look.Dim;
                    if (start != null) start.sharedMaterial = U.Mat(sel[0] || sel[1] || sel[2] ? Look.Main : Look.Second);
                };
                var b = U.Btn("", stage, new Vector3(0, y, ButtonZ), new Vector3(1.6f, .22f, .06f), Look.Row, () => { sel[k] = !sel[k]; refresh(); });
                var box = b.transform.Find("Box");
                Look.Box("Check", box, new Vector3(-.68f, 0, -.033f), new Vector3(.11f, .11f, .01f), Look.Second);
                tick = Look.Box("Tick", box, new Vector3(-.68f, 0, -.04f), new Vector3(.075f, .075f, .01f), Look.Good);
                name = U.Text("Name", box, new Vector3(-.05f, 0, -.033f), KindName[k], .075f, Look.Text, 1.05f, false, TextAlignmentOptions.Left);
                U.Text("Level", box, new Vector3(.5f, 0, -.033f), KindTag[k], .055f, Look.Dim, .45f, false, TextAlignmentOptions.Right);
                refresh();
            }
            Button("Back", -.42f, .86f, .76f, .24f, Look.Second, ShowMenu);
            start = Button("<b>START</b>", .42f, .86f, .76f, .24f, Look.Main, () => StartRun(false)).transform.Find("Box").GetComponent<Renderer>();
            if (!sel[0] && !sel[1] && !sel[2]) start.sharedMaterial = U.Mat(Look.Second);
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
            var scene = Instantiate(Resources.Load<GameObject>("Cutscene"), stage);
            cutStart = Time.time; cutLength = scene.GetComponent<Animation>().clip.length;
            // Every line gets its own dark strip, sized to the words. They sit above the hands.
            subtitles = new GameObject[Lines.Length];
            for (int i = 0; i < Lines.Length; i++)
            {
                var g = subtitles[i] = new GameObject("Subtitle"); g.transform.SetParent(stage, false); g.transform.localPosition = new Vector3(0, 1.72f, 2.2f);
                if (Lines[i].s != "")
                {
                    var t = U.Text("Words", g.transform, new Vector3(0, 0, -.015f), Lines[i].s, .09f, Look.Text, 3f);
                    Look.Box("Strip", g.transform, Vector3.zero, new Vector3(t.GetPreferredValues(Lines[i].s, 3f, 1f).x + .16f, .17f, .02f), Look.Panel);
                }
                g.SetActive(false);
            }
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
            float z = crash ? 1.15f : .79f; var table = new Color(.24f, .26f, .36f);
            stretcher = U.Prim(PrimitiveType.Cube, "Stretcher", stage, new Vector3(.1f, .4f, z), new Vector3(2.3f, .7f, .78f), new Color(.45f, .48f, .56f)).transform;
            if (crash) U.Prim(PrimitiveType.Cube, "ToolTable", stage, new Vector3(0, .425f, .55f), new Vector3(3.4f, .85f, .4f), table);
            else
            {
                U.Prim(PrimitiveType.Cube, "ToolTable", stage, new Vector3(-.9f, .425f, .18f), new Vector3(.9f, .85f, .36f), table);
                U.Prim(PrimitiveType.Cube, "PhoneTable", stage, new Vector3(.75f, .425f, .18f), new Vector3(.6f, .85f, .36f), table);
            }
            Patient = Patient.Build(stage, new Vector3(-.5f, .83f, z));
            PhoneObj = Phone.Build(stage, crash ? new Vector3(1.4f, .86f, .55f) : new Vector3(.65f, .86f, .18f));
            monitor = HeartBeat.Build(stage, new Vector3(1.32f, 1.62f, 1.5f));
            Panel(1.88f, 1.7f, .5f);
            hudTitle = Label("", -.3f, 2.06f, .05f, Look.Dim, 1f, TextAlignmentOptions.Left);
            hudCount = Label("", .4f, 2.06f, .05f, Look.Dim, .8f, TextAlignmentOptions.Right);
            hudStep = U.Fit(Label("", 0, 1.83f, .075f, Look.Text, 1.58f), .34f, .045f);
            toastBox = new GameObject("Toast"); toastBox.transform.SetParent(stage, false); toastBox.transform.localPosition = new Vector3(0, 1.51f, PanelZ);
            Look.Box("Panel", toastBox.transform, Vector3.zero, new Vector3(1.7f, .19f, .04f), Look.Panel);
            toast = U.Fit(U.Text("Words", toastBox.transform, new Vector3(0, 0, TextZ - PanelZ), "", .06f, Look.Text, 1.58f), .16f, .04f);
            toastBox.SetActive(false);
        }

        // The same street as the cutscene, a moment after the crash, without the things that would be in the way.
        void CrashStreet()
        {
            var g = Instantiate(Resources.Load<GameObject>("Cutscene"), stage);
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
            monitor.showScreen = true;
            stageName = "TRAINING " + (i + 1) + "/" + kinds.Count + ":  " + KindName[System.Array.IndexOf(AllKinds, k)] + (withHints ? "" : "  (no hints)");
            BeginRun();
            // The patient and tools grow up from the floor, and the screens grow in the air.
            // The guide doesn't: they were already standing there.
            Vector3 floorPoint = new Vector3(0, 0, 1.15f), air = new Vector3(0, 1.88f, PanelZ);
            foreach (Transform t in stage)
                if (!t.name.StartsWith("Guide")) Pop.Out(t.gameObject, t == monitor.transform ? t.position : t.position.z > 1.7f ? air : floorPoint);
            foreach (Transform t in p.Root) Pop.Out(t.gameObject, floorPoint);
        }

        void ShowGuideMenu()
        {
            ClearStage(); stageName = "GUIDE";
            Look.Guide(stage);
            Panel(1.5f, 2f, 1f);
            Label("<b>Training done!</b>", 0, 1.84f, .12f, Look.Text);
            Label("What do you want to do next?", 0, 1.68f, .06f, Look.Dim);
            Button("Redo\nwith hints", -.62f, 1.31f, .56f, .36f, Look.Second, () => StartTraining(0, true));
            Button("Redo\nwithout hints", 0, 1.31f, .56f, .36f, Look.Second, () => StartTraining(0, false));
            Button("<b>GET\nCERTIFIED</b>", .62f, 1.31f, .56f, .36f, Look.Main, StartCert);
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
            monitor.showScreen = false;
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
            const float W = 2.3f, RowH = .22f, Top = 2.4f;
            float tipH = tips.Count == 0 ? 0f : Mathf.Min(.42f, .06f + .075f * tips.Count);
            float h = .3f + results.Count * (RowH + .03f) + tipH + .5f;
            Panel(Top - h / 2f, W, h);
            float y = Top - .15f;
            Label("<b>RESULTS</b>" + (reason != null ? "   <size=55%>" + Look.Hex(Look.Bad, reason) + "</size>" : ""), 0, y, .12f, Look.Text, W - .2f);
            y -= .15f + RowH / 2f;
            foreach (var r in results)
            {
                Look.Box("Row", stage, new Vector3(0, y, ButtonZ + .03f), new Vector3(W - .16f, RowH, .02f), Look.Row);
                string small = r.time.ToString("0") + "s,  " + r.mistakes + (r.mistakes == 1 ? " mistake" : " mistakes");
                if (trainTime.TryGetValue(r.kind, out float tt)) small += "   (training " + tt.ToString("0") + "s)";
                RowText("<b>" + KindName[System.Array.IndexOf(AllKinds, r.kind)] + "</b>\n<size=75%>" + Look.Hex(Look.Dim, small) + "</size>", -.52f, y, .065f, Look.Text, 1f, TextAlignmentOptions.Left);
                RowText(r.certified ? "<b>LIFELINE CERTIFIED</b>" : "Not certified", .33f, y, .065f, r.certified ? Look.Good : Look.Bad, .84f, TextAlignmentOptions.Center);
                RowText("<b>" + r.score + "</b>", .87f, y, .1f, Look.Text, .3f, TextAlignmentOptions.Right);
                y -= RowH + .03f;
            }
            y += RowH / 2f;
            if (tips.Count > 0)
            {
                var sb = new StringBuilder(); foreach (var m in tips) sb.AppendLine(Look.Hex(Look.Warn, "Tip:") + " " + Scorer.Tip(m));
                U.Fit(Label(sb.ToString().TrimEnd(), 0, y - tipH / 2f, .05f, Look.Text, W - .24f, TextAlignmentOptions.Left), tipH - .02f, .035f);
                y -= tipH;
            }
            Button("Main menu", -.72f, y - .15f, .66f, .22f, Look.Second, ShowMenu);
            Button("Back to training", 0, y - .15f, .66f, .22f, Look.Second, () => StartTraining(0, true));
            Button("<b>Try again</b>", .72f, y - .15f, .66f, .22f, Look.Main, StartCert);
            Label("Training sim only. Not an official certification.", 0, y - .335f, .05f, Look.Dim);
        }

        void RowText(string s, float x, float y, float size, Color c, float w, TextAlignmentOptions align)
        {
            U.Text("Text", stage, new Vector3(x, y, ButtonZ + .015f), s, size, c, w, false, align);
        }

        // ---------------------------------------------------------------- called by procedures
        public static void PressPhone() { Called = true; if (I != null) foreach (var p in I.procs) p.OnPhone(); Say("Calling 911..."); }

        // Shows a short message under the instructions for 5 seconds.
        public static void Say(string s) { Say(s, Look.Text); }
        static void Say(string s, Color c)
        {
            if (I == null || I.toast == null) return;
            I.toast.text = s; I.toast.color = c; I.toastBox.SetActive(true); I.toastUntil = Time.time + 5f;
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
            string count = Look.Hex(mistakes > 0 ? Look.Bad : Look.Dim, "Mistakes: " + mistakes);
            if (mode == Mode.Cert) count = Mathf.Max(0f, Tunables.I.certTimeLimit - Now).ToString("0") + "s left     " + count;
            hudTitle.text = stageName; hudCount.text = count;
            if (mode == Mode.Cert) hudStep.text = "Treat every injury.\n<size=70%>" + Look.Hex(Look.Dim, "No hints. No monitor. Touch the patient to feel the pulse.") + "</size>";
            else hudStep.text = Hints && procs.Count > 0 ? procs[0].Prompt : "No hints: do it from memory.";
            if (Time.time > toastUntil) toastBox.SetActive(false);
        }
    }
}
