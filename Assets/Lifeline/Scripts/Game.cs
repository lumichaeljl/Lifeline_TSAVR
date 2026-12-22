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
        Transform stage; HeartBeat monitor; TextMeshPro hud, msg; string msgText; float msgUntil, hudTimer;
        readonly List<GameObject> hinted = new List<GameObject>();
        readonly Dictionary<InjuryKind, float> trainTime = new Dictionary<InjuryKind, float>();
        InputAction skip; float cutStart, cutLength; TextMeshPro subtitle;
        static readonly Color Sky = new Color(.35f, .45f, .65f), Void = new Color(.08f, .06f, .12f);

        static readonly InjuryKind[] AllKinds = { InjuryKind.Tourniquet, InjuryKind.Packing, InjuryKind.Splint };
        static readonly string[] KindName = { "Tourniquet", "Wound packing", "Splint" };
        static readonly string[] KindTag = { "Medium", "Hard", "Medium" };   // difficulty tags (placeholders)
        readonly bool[] sel = { true, true, true };

        // ---------------------------------------------------------------- setup
        void Awake() { I = this; }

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

            // Put the player at the start spot, facing the patient (+Z).
            var rig = GameObject.Find("XR Origin Hands (XR Rig)");
            if (rig != null) rig.transform.SetPositionAndRotation(new Vector3(0, 0, .1f), Quaternion.identity);

            // Ground: solid (the rig has gravity) and teleportable.
            var ground = U.Prim(PrimitiveType.Cube, "Ground", null, new Vector3(0, -.5f, 0), new Vector3(30, 1, 30), new Color(.25f, .25f, .28f));
            var ta = ground.AddComponent<TeleportationArea>();
            int layers = InteractionLayerMask.GetMask("Teleport");
            if (layers != 0) ta.interactionLayers = layers;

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

        void SetBackdrop(bool crash)
        {
            if (Camera.main != null) Camera.main.backgroundColor = crash ? Sky : Void;
        }

        // ---------------------------------------------------------------- stage helpers
        void ClearStage()
        {
            token++;
            running = false; inCutscene = false;
            foreach (var p in procs) p.Cleanup();
            procs.Clear(); injuries.Clear(); hinted.Clear();
            if (stage != null) Destroy(stage.gameObject);
            stage = new GameObject("Stage").transform;
            Patient = null; Blood = null; PhoneObj = null; monitor = null; hud = null; msg = null;
            mode = Mode.None;
        }

        TextMeshPro Label(string s, Vector3 pos, float h, float w = 2.2f) { return U.Text("Text", stage, pos, s, h, Color.white, w); }

        void Button(string s, Vector3 pos, Vector3 size, Color c, System.Action a) { U.Btn(s, stage, pos, size, c, a); }

        // ---------------------------------------------------------------- menu
        public void ShowMenu()
        {
            ClearStage(); SetBackdrop(false); stageName = "MENU";
            Label("LIFELINE", new Vector3(0, 2.2f, 1.8f), .25f);
            Label("First-aid training sim (greybox)", new Vector3(0, 1.85f, 1.8f), .07f);
            Button("DEMO\n(tourniquet)", new Vector3(-.55f, 1.35f, 1.6f), new Vector3(.9f, .4f, .08f), new Color(.2f, .5f, .9f), () => StartRun(true));
            Button("FULL SIMULATION", new Vector3(.55f, 1.35f, 1.6f), new Vector3(.9f, .4f, .08f), new Color(.2f, .7f, .4f), ShowOptions);
        }

        void ShowOptions()
        {
            ClearStage(); SetBackdrop(false); stageName = "OPTIONS";
            Label("Pick your injuries", new Vector3(0, 2.2f, 1.8f), .12f);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                Renderer box = null; TextMeshPro txt = null;
                System.Action refresh = () =>
                {
                    txt.text = (sel[k] ? "[X] " : "[ ] ") + KindName[k] + "  -  " + KindTag[k];
                    box.material.color = sel[k] ? new Color(.2f, .6f, .3f) : new Color(.35f, .35f, .35f);
                };
                var b = U.Btn("", stage, new Vector3(0, 1.8f - i * .38f, 1.6f), new Vector3(1.5f, .3f, .08f), Color.gray, () => { sel[k] = !sel[k]; refresh(); });
                box = b.transform.Find("Box").GetComponent<Renderer>(); txt = b.GetComponentInChildren<TextMeshPro>();
                refresh();
            }
            Button("START", new Vector3(.45f, .55f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.2f, .5f, .9f), () => StartRun(false));
            Button("BACK", new Vector3(-.45f, .55f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.5f, .2f, .2f), ShowMenu);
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
            ClearStage(); SetBackdrop(true); stageName = "CUTSCENE"; inCutscene = true;
            var scene = Instantiate(Resources.Load<GameObject>("Cutscene"), stage);
            cutStart = Time.time; cutLength = scene.GetComponent<Animation>().clip.length;
            subtitle = Label("", new Vector3(0, 1.75f, 2.2f), .11f, 2.6f);   // above the hands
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
            foreach (var l in Lines) if (t >= l.t) subtitle.text = l.s;
            // The sky darkens into the void while the city shrinks away.
            if (Camera.main != null) Camera.main.backgroundColor = Color.Lerp(Sky, Void, (t - 16.5f) / 3f);
            if (skip.WasPressedThisFrame() || t > cutLength) SkipCutscene();
        }

        public void SkipCutscene() { if (inCutscene) StartTraining(0, true); }

        // ---------------------------------------------------------------- scene building
        void BuildWorkspace(bool crash)
        {
            SetBackdrop(crash);
            if (crash)
            {
                U.Prim(PrimitiveType.Cube, "Limo", stage, new Vector3(3f, .5f, 4.5f), new Vector3(4f, 1f, 1.6f), new Color(.05f, .05f, .05f)).transform.rotation = Quaternion.Euler(0, 20, 0);
                U.Prim(PrimitiveType.Cube, "GreenCar", stage, new Vector3(-2.2f, .5f, 4.6f), new Vector3(1.6f, 1f, 3.5f), new Color(.2f, .8f, .3f)).transform.rotation = Quaternion.Euler(0, -25, 0);
                U.Prim(PrimitiveType.Cylinder, "CafeTable", stage, new Vector3(-3.5f, .4f, 2.2f), new Vector3(1f, .4f, 1f), new Color(.6f, .4f, .2f));
                U.Text("Sign", stage, new Vector3(-3.5f, 1.4f, 2.2f), "CAFE", .3f, Color.white, 2f);
            }
            else
            {
                var gd = U.Prim(PrimitiveType.Capsule, "Guide", stage, new Vector3(-1.4f, .9f, 1.6f), new Vector3(.4f, .9f, .4f), new Color(.6f, .3f, .9f), false);
                U.Prim(PrimitiveType.Sphere, "GuideHead", stage, new Vector3(-1.4f, 1.95f, 1.6f), Vector3.one * .25f, new Color(.8f, .6f, 1f), false);
                U.Text("GuideTag", stage, new Vector3(-1.4f, 2.3f, 1.6f), "GUIDE", .08f, Color.white, 1f, true);
            }
            U.Prim(PrimitiveType.Cube, "Stretcher", stage, new Vector3(.1f, .4f, 1.15f), new Vector3(2.3f, .7f, .78f), new Color(.4f, .4f, .45f));
            U.Prim(PrimitiveType.Cube, "ToolTable", stage, new Vector3(0, .425f, .55f), new Vector3(3.4f, .85f, .4f), new Color(.45f, .3f, .2f));
            Patient = Patient.Build(stage, new Vector3(-.5f, .83f, 1.15f));
            PhoneObj = U.Btn("CALL 911", stage, new Vector3(1.4f, .91f, .55f), new Vector3(.3f, .12f, .3f), new Color(.8f, .1f, .1f), PressPhone);
            monitor = HeartBeat.Build(stage, new Vector3(-1.3f, 1.5f, 1.4f));
            hud = U.Text("HUD", stage, new Vector3(0, 1.85f, 1.8f), "", .07f, Color.white, 1.8f);
            msg = U.Text("Msg", stage, new Vector3(0, 1.5f, 1.8f), "", .06f, Color.yellow, 1.8f);
        }

        static Vector3 SlotFor(InjuryKind k)
        {
            switch (k) { case InjuryKind.Tourniquet: return new Vector3(-1.1f, 0, .55f); case InjuryKind.Packing: return new Vector3(-.4f, 0, .55f); }
            return new Vector3(.5f, 0, .55f);
        }

        static Procedure NewProc(InjuryKind k)
        {
            switch (k) { case InjuryKind.Tourniquet: return new TourniquetProc(); case InjuryKind.Packing: return new PackingProc(); }
            return new SplintProc();
        }

        Injury MakeInjury(InjuryKind k, string avoidGroup)
        {
            var T = Tunables.I; var inj = new Injury { kind = k };
            if (k == InjuryKind.Tourniquet)
            {
                var uppers = Patient.limbs.FindAll(l => !l.isLower);
                var l = uppers[Random.Range(0, uppers.Count)];
                inj.limb = l; inj.woundU = l.isArm ? Random.Range(.06f, .10f) : Random.Range(.10f, .22f); inj.site = l.Name; inj.baseBleed = T.tourniquetBleed;
                inj.marker = Patient.Marker(l.Top(inj.woundU), Color.red, .06f);
            }
            else if (k == InjuryKind.Packing)
            {
                int side = Random.value < .5f ? -1 : 1;
                inj.site = (side < 0 ? "near" : "far") + " shoulder"; inj.baseBleed = T.packingBleed;
                inj.marker = Patient.Marker(Patient.ShoulderPos(side), Color.red, .1f);
            }
            else
            {
                var lowers = Patient.limbs.FindAll(l => l.isLower && l.group != avoidGroup);
                var l = lowers[Random.Range(0, lowers.Count)];
                inj.limb = l; inj.woundU = l.length / 2f; inj.site = l.Name;
                inj.marker = Patient.Marker(l.Top(inj.woundU), new Color(.2f, .4f, 1f), .06f);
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
            BuildWorkspace(false);
            var k = kinds[i];
            var inj = MakeInjury(k, ""); injuries.Add(inj);
            var p = NewProc(k); procs.Add(p); p.Begin(inj, Patient, SlotFor(k), true);
            monitor.showScreen = true;
            stageName = "TRAINING " + (i + 1) + "/" + kinds.Count + ": " + KindName[System.Array.IndexOf(AllKinds, k)] + (withHints ? "" : "  (no hints)");
            BeginRun();
        }

        void ShowGuideMenu()
        {
            ClearStage(); SetBackdrop(false); stageName = "GUIDE";
            U.Prim(PrimitiveType.Capsule, "Guide", stage, new Vector3(0, .9f, 2.4f), new Vector3(.5f, .9f, .5f), new Color(.6f, .3f, .9f), false);
            U.Prim(PrimitiveType.Sphere, "GuideHead", stage, new Vector3(0, 1.95f, 2.4f), Vector3.one * .3f, new Color(.8f, .6f, 1f), false);
            Label("GUIDE: Training done. What next?", new Vector3(0, 2.5f, 2.4f), .1f);
            Button("Redo with hints", new Vector3(-.8f, 1.3f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.2f, .5f, .9f), () => StartTraining(0, true));
            Button("Redo without hints", new Vector3(0, 1.3f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.5f, .4f, .8f), () => StartTraining(0, false));
            Button("CERTIFICATION", new Vector3(.8f, 1.3f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.8f, .6f, .1f), StartCert);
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

            ClearStage(); SetBackdrop(false); stageName = "RESULTS";
            Label(lastResults, new Vector3(0, 1.9f, 1.8f), .07f, 2.6f);
            Button("Main menu", new Vector3(-.8f, .8f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.5f, .2f, .2f), ShowMenu);
            Button("Retry certification", new Vector3(0, .8f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.8f, .6f, .1f), StartCert);
            Button("Back to training", new Vector3(.8f, .8f, 1.6f), new Vector3(.7f, .3f, .08f), new Color(.2f, .5f, .9f), () => StartTraining(0, true));
        }

        // ---------------------------------------------------------------- called by procedures
        public static void PressPhone() { Called = true; if (I != null) foreach (var p in I.procs) p.OnPhone(); Say("Calling 911..."); }

        public static void Say(string s) { if (I == null) return; I.msgText = s; I.msgUntil = Time.time + 5f; }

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
            Say(I != null && I.mode == Mode.Training ? "Mistake: " + explain : "Mistake logged.");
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
                Say("Well done! (" + p.injury.doneTime.ToString("0") + "s, " + p.injury.mistakes.Count + " mistakes)");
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
            foreach (var p in procs) p.Tick(d);
            Blood.Tick(d, injuries, mode == Mode.Training ? Tunables.I.trainingBleedScale : 1f);
            if (mode == Mode.Training) Blood.volume = Mathf.Max(Blood.volume, 25f);   // training never kills
            else if (Blood.Dead) { EndCert("The patient lost too much blood."); return; }
            else if (Now > Tunables.I.certTimeLimit) { EndCert("Time is up."); return; }

            hudTimer -= d;
            if (hudTimer <= 0f && hud != null) { hudTimer = .2f; RefreshHud(); }
        }

        void RefreshHud()
        {
            var sb = new StringBuilder(); sb.AppendLine(stageName);
            if (mode == Mode.Training) sb.AppendLine(Hints && procs.Count > 0 ? procs[0].Prompt : "No hints: do it from memory.");
            else sb.AppendLine("No hints. No monitor. Feel the pulse by touching the patient.");
            int mistakes = 0; foreach (var i in injuries) mistakes += i.mistakes.Count;
            sb.Append("Mistakes: " + mistakes);
            if (mode == Mode.Cert) sb.Append("     Time left: " + Mathf.Max(0f, Tunables.I.certTimeLimit - Now).ToString("0") + "s");
            hud.text = sb.ToString();
            msg.text = Time.time < msgUntil ? msgText : "";
        }
    }
}
