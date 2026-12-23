using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Lifeline greybox: the three procedures. Each one is a list of steps done in order.
// The step order here follows section 9 of GAME_DESIGN.md (items marked VERIFY there are not final).
namespace Lifeline
{
    public abstract class Procedure
    {
        public Injury injury;
        protected Patient patient;
        protected Transform root;
        public Transform Root => root;
        protected Vector3 slot;                       // where this procedure's tools sit on the table
        protected readonly List<string> ids = new List<string>();
        protected readonly List<string> prompts = new List<string>();
        protected int idx;

        public bool Finished => idx >= ids.Count;
        public string Prompt => Finished ? "Done! Nice work." : prompts[idx];

        public void Begin(Injury inj, Patient p, Vector3 slotPos, bool includeCall)
        {
            injury = inj; patient = p; slot = slotPos;
            root = new GameObject("Props " + inj.kind).transform;
            if (includeCall) { ids.Add("call911"); prompts.Add("Call 911 first. Pick up the phone on your right and hold it to your ear."); }
            Build();
        }

        protected abstract void Build();
        public virtual void Tick(float dt) { }
        public virtual List<GameObject> HintTargets() { return new List<GameObject>(); }

        public void OnPhone() { if (Is("call911")) Advance(); }

        protected bool Is(string id) { return !Finished && ids[idx] == id; }

        // True if "id" is the step we are on. If not, log a mistake and say what to do now.
        protected bool Attempt(string id)
        {
            if (Is(id)) return true;
            if (!Finished) Game.Fail(injury, Mistake.WrongOrder, "Not yet! Right now: " + Prompt);
            return false;
        }

        protected void Advance()
        {
            Game.Touch(injury); Game.ClearToast();
            idx++;
            if (Finished) { injury.done = true; injury.doneTime = Game.Now; Game.OnInjuryDone(this); }
            Game.RefreshHints();
        }

        public void Cleanup() { if (root != null) Object.Destroy(root.gameObject); }

        protected static GameObject Tool(string name, Transform root, Vector3 pos, Vector3 size, Color c, string tag)
        {
            var g = U.Prim(PrimitiveType.Cube, name, root, pos, size, c);
            U.Tag(root, pos + Vector3.up * .08f, tag).gameObject.AddComponent<NameTag>().tool = g;
            return g;
        }

        // Up and toward the player's side of a limb, so straps never point into the other arm or leg.
        protected static Vector3 PullDir(Limb l)
        {
            return (l.Side + Vector3.up).normalized;
        }
    }

    // ---------------------------------------------------------------- TOURNIQUET
    public class TourniquetProc : Procedure
    {
        public GameObject item, zone, band, rod, clip, pen, tag; public PullTab strap;
        XRSimpleInteractable rodInt; XRGrabInteractable penGrab; TMPro.TextMeshPro time; Vector3 heldFrom; bool held, penWasNear; TMPro.TextMeshPro rodText;
        public float rollSum; float swing, turns; bool strapOk, locked, hadPrev; Quaternion prevRot;

        protected override void Build()
        {
            ids.AddRange(new[] { "place", "strap", "twist", "lock", "report" });
            prompts.AddRange(new[]
            {
                "Grab the tourniquet and let go 2 to 3 inches ABOVE the wound (toward the body). Never on a joint (orange circle).",
                "Grab the loose end of the strap and pull it tight.",
                "Twist the rod: grab the ROD and keep twisting ONE way until it says 100%. New grip: let go, then grab again. (Test key: hold T)",
                "Tuck the rod into the clip: hold the ROD and push it toward the clip, up the limb.",
                "Write down the time for EMS: grab the PEN and touch the white tag."
            });
            item = Tool("Tourniquet", root, slot + new Vector3(0, .87f, 0), new Vector3(.22f, .03f, .06f), new Color(.15f, .15f, .15f), "Tourniquet");
            U.MakeGrabbable(item, OnRelease);
            pen = Tool("Pen", root, slot + new Vector3(.2f, .87f, 0), new Vector3(.014f, .014f, .14f), new Color(.15f, .3f, .8f), "Pen");
            U.MakeGrabbable(pen, _ => false); penGrab = pen.GetComponent<XRGrabInteractable>();
            var l = injury.limb;
            zone = U.Prim(PrimitiveType.Cylinder, "Zone", root, l.At(injury.woundU + .0635f), Ring(l.Radius(injury.woundU + .0635f) + .025f, .012f), new Color(.2f, 1f, .3f), false);
            zone.transform.up = l.Axis;
        }

        static Vector3 Ring(float radius, float halfWidth) => new Vector3(radius * 2f, halfWidth, radius * 2f);

        public bool OnRelease(Transform t)
        {
            var T = Tunables.I; Vector3 pos = t.position;
            Limb best = null; float bestD = .2f;
            foreach (var l in patient.limbs)
            {
                if (l.isLower) continue;
                float u = l.U(pos), d = l.Radial(pos);
                if (d < bestD && u > -.05f && u < l.length + .05f) { best = l; bestD = d; }
            }
            if (best == null) return false;
            Game.Touch(injury);
            if (!Attempt("place")) return false;
            if (best != injury.limb) { Game.Fail(injury, Mistake.WrongLimb, "That limb is not bleeding. Find the red wound."); return false; }
            float uu = best.U(pos), cm = (uu - injury.woundU) * 100f;
            if (uu * 100f < T.jointMarginCm || (best.length - uu) * 100f < T.jointMarginCm)
            { Game.Fail(injury, Mistake.OverJoint, "Never put a tourniquet over a joint (orange circle)."); return false; }
            if (cm < T.zoneMinCm - T.toleranceCm)
            { Game.Fail(injury, Mistake.WrongPlacement, "Too close to the wound. Go 2 to 3 inches above it, toward the body."); return false; }
            if (cm > T.zoneMaxCm + T.toleranceCm)
            { Game.Fail(injury, Mistake.TooFar, "Too far from the wound. Stay within 2 to 3 inches."); return false; }

            // Good placement: wrap a band on the limb with its strap, rod and clip.
            Vector3 p = best.At(uu), ax = best.Axis; float r = best.Radius(uu);
            band = U.Prim(PrimitiveType.Cylinder, "Band", root, p, Ring(r + .01f, .02f), new Color(.1f, .1f, .1f), false);
            band.transform.up = ax;
            Slide.From(band, t.position, band.transform.rotation);
            Vector3 pull = PullDir(best);
            strap = PullTab.Make(root, p + pull * (r + .008f), pull, new Color(.18f, .18f, .2f), .16f, 0f, OnStrap);
            rodInt = U.Part("Rod", root, best.Top(uu) + Vector3.up * .028f, new Vector3(.07f, .06f, .14f)); rod = rodInt.gameObject;
            U.Prim(PrimitiveType.Cylinder, "Stick", rod.transform, Vector3.zero, new Vector3(.016f, .06f, .016f), new Color(.75f, .75f, .78f), false).transform.localRotation = Quaternion.Euler(90, 0, 0);
            rodText = U.Tag(rod.transform, Vector3.up * .07f, "Rod", .032f);
            // The clip is a small U that the end of the rod drops into.
            clip = new GameObject("Clip"); clip.transform.SetParent(root, false);
            clip.transform.SetPositionAndRotation(best.Top(uu + .055f) + Vector3.up * .006f, Quaternion.LookRotation(ax, Vector3.up));
            var dark = new Color(.25f, .25f, .28f);
            U.Prim(PrimitiveType.Cube, "Base", clip.transform, Vector3.zero, new Vector3(.044f, .006f, .024f), dark, false);
            foreach (int side in new[] { -1, 1 }) U.Prim(PrimitiveType.Cube, "Side", clip.transform, new Vector3(.018f * side, .008f, 0), new Vector3(.007f, .014f, .024f), dark, false);
            item.SetActive(false);
            Advance();
            return true;
        }

        void OnStrap() { Game.Touch(injury); strapOk = true; Advance(); }

        // Pushing the held rod up the limb, into the clip. Pulling it back out later undoes the tourniquet.
        public void Push(float upLimb, float moved)
        {
            if (Is("lock") && upLimb > .05f)
            {
                locked = true; Hands.Buzz(rodInt, .7f, .12f);
                tag = U.Prim(PrimitiveType.Cube, "Time tag", root, clip.transform.position + Vector3.up * .035f, new Vector3(.075f, .004f, .045f), Color.white, false);
                time = U.Text("Time", root, tag.transform.position + Vector3.up * .004f, "TIME", .018f, new Color(.1f, .1f, .1f), .075f);
                time.transform.rotation = Quaternion.Euler(90, 0, 0);
                heldFrom = Vector3.positiveInfinity; Advance();
            }
            else if (locked && !injury.done && moved > .08f && moved < 9f) Loosen();
        }

        // The tip of the pen reached the clip.
        public void Write()
        {
            Game.Touch(injury);
            if (Is("twist")) { Game.Fail(injury, Mistake.NotTight, "Keep twisting until the bleeding stops first."); return; }
            if (!Attempt("report")) return;
            time.text = "TIME\n" + System.DateTime.Now.ToString("h:mm"); Hands.Buzz(penGrab, .5f, .1f); Advance();
        }

        void Loosen()
        {
            locked = false; Object.Destroy(tag); Object.Destroy(time.gameObject); turns = 0f; rollSum = 0f; injury.treated = false; idx = ids.IndexOf("twist");
            Game.Fail(injury, Mistake.Loosened, "Never loosen a tourniquet! Only medical staff remove it. Twist again.");
            Game.RefreshHints();
        }

        public override void Tick(float dt)
        {
            var T = Tunables.I;
            if (zone != null) zone.SetActive(Game.Hints && Is("place"));
            if (band == null) { injury.bleedRate = injury.baseBleed; return; }
            var hand = Hands.Holding(rodInt);
            if (hand == null) held = false;
            else if (!held) { held = true; heldFrom = hand.position; }
            if (Is("twist"))
            {
                // Test key: hold T to twist without a headset.
                var kb = Keyboard.current; if (kb != null && kb.tKey.isPressed) rollSum += 120f * dt;
                // Real twisting: how much the hand rolled around its forward axis since last frame.
                if (hand != null)
                {
                    if (hadPrev)
                    {
                        (hand.rotation * Quaternion.Inverse(prevRot)).ToAngleAxis(out float ang, out Vector3 ax);
                        if (ang > 180f) ang -= 360f;
                        if (Twist(ang * Vector3.Dot(ax, hand.forward))) Hands.Buzz(rodInt, .25f, .02f);
                    }
                    prevRot = hand.rotation; hadPrev = true; heldFrom = hand.position;   // the push into the clip starts where the twist ends
                }
                else { hadPrev = false; swing = 0f; }
                turns = Mathf.Abs(rollSum) / 360f;
                if (turns >= T.turnsToStop) { turns = T.turnsToStop; Advance(); }
            }
            else if (hand != null) { var move = hand.position - heldFrom; Push(Vector3.Dot(move, injury.limb.Axis), move.magnitude); }

            bool penNear = penGrab.isSelected && (Mathf.Min((pen.transform.position - clip.transform.position).magnitude, (pen.transform.position + pen.transform.forward * .07f - clip.transform.position).magnitude) < .06f);
            if (penNear && !penWasNear && !injury.done) Write();
            penWasNear = penNear;

            float tight = strapOk ? Mathf.Clamp01(turns / T.turnsToStop) : 0f;
            injury.bleedRate = injury.baseBleed * (1f - tight);
            injury.treated = locked && tight >= 1f;
            // Spins the way your hand turns. In the clip it lies along the limb.
            rod.transform.rotation = locked ? Quaternion.LookRotation(injury.limb.Axis, Vector3.up) : injury.limb.Flat * Quaternion.Euler(0, -Mathf.Sign(rollSum) * turns * 360f, 0);
            rodText.gameObject.SetActive(!locked); rodText.text = "Rod " + Mathf.FloorToInt(tight * 100f) + "%";
        }

        // Pick a direction and keep going: turning back while you hold the rod loosens it, like a real one.
        // It moves in 5 degree clicks so a shaky hand holding still does nothing. True when it clicked.
        public bool Twist(float handDegrees)
        {
            swing += handDegrees;
            if (Mathf.Abs(swing) < 5f) return false;
            rollSum += swing * Tunables.I.twistHelp; swing = 0f; return true;
        }

        public override List<GameObject> HintTargets()
        {
            var l = new List<GameObject>();
            if (Is("place")) { l.Add(item); l.Add(zone); }
            else if (Is("strap") && strap != null) l.Add(strap.gameObject);
            else if (Is("twist")) l.Add(rod);
            else if (Is("lock")) { l.Add(rod); l.Add(clip); }
            else if (Is("report")) { l.Add(pen); l.Add(tag); }
            else if (Is("call911")) l.Add(Game.PhoneObj);
            return l;
        }
    }

    // ---------------------------------------------------------------- PACKING
    public class PackingProc : Procedure
    {
        const float PileHeight = .08f;
        public GameObject gauze, pad; public float simDepth = -1f; TMPro.TextMeshPro padText;
        public float progress; float buzzAt, soaked; bool packed, pressed;

        protected override void Build()
        {
            ids.AddRange(new[] { "pack", "press" });
            prompts.AddRange(new[]
            {
                "Grab the gauze and let go INSIDE the wound (the red circle on the shoulder).",
                "Push DOWN hard on the gauze with your hands and stay there until it hits 100%. Too light and it keeps bleeding. (Real life: hold until help comes, at least 3 minutes.)"
            });
            gauze = Tool("Gauze", root, slot + new Vector3(0, .87f, 0), Vector3.one * .08f, Color.white, "Gauze");
            U.MakeGrabbable(gauze, OnRelease);
        }

        public bool OnRelease(Transform t)
        {
            float dWound = Vector3.Distance(t.position, injury.marker.transform.position);
            if (dWound > .14f)
            {
                if (patient.DistanceToBody(t.position) < .2f && Is("pack")) Game.Fail(injury, Mistake.WrongSpot, "Pack the gauze INTO the wound (the red circle).");
                return false;
            }
            Game.Touch(injury);
            if (!Attempt("pack")) return false;
            packed = true; gauze.SetActive(false); injury.marker.GetComponent<Renderer>().enabled = false;   // covered by the gauze now
            pad = U.Prim(PrimitiveType.Cube, "GauzePile", root, Vector3.zero, Vector3.one, Color.white, false);
            padText = U.Tag(root, injury.marker.transform.position + new Vector3(0, .2f, .08f), "", .045f);
            Squash(0f); Advance();
            return true;
        }

        // The pile of gauze gets flatter the further you push.
        void Squash(float depth)
        {
            float h = Mathf.Max(.012f, PileHeight - depth), w = Mathf.Lerp(.085f, .12f, depth / PileHeight);
            const float inside = .02f;   // the bottom sits in the wound
            Vector3 up = injury.marker.GetComponent<MeshFilter>().sharedMesh.normals[0];   // straight out of the skin
            pad.transform.rotation = Quaternion.FromToRotation(Vector3.up, up); pad.transform.position = injury.marker.transform.position + up * (h - inside) / 2f; pad.transform.localScale = new Vector3(w, h + inside, w);
        }

        // How far the lowest hand over the wound has pushed in, in metres. No button needed.
        float HandDepth()
        {
            if (simDepth >= 0f) return simDepth;
            // Test key: hold P to press without a headset.
            var kb = Keyboard.current; if (kb != null && kb.pKey.isPressed) return .07f;
            float best = 0f;
            foreach (var h in Hands.Active)
            {
                var off = h.transform.position - injury.marker.transform.position;
                if (new Vector2(off.x, off.z).magnitude > .11f || off.y < -.25f) continue;
                best = Mathf.Max(best, PileHeight - (off.y - .03f));   // the bottom of a controller is about 3 cm under its center
            }
            return best;
        }

        public override void Tick(float dt)
        {
            if (!packed) { injury.bleedRate = injury.baseBleed; return; }
            var T = Tunables.I;
            if (Is("press"))
            {
                float depth = HandDepth(), cm = depth * 100f;
                bool deep = cm > T.pressTooDeepCm, good = !deep && cm >= T.pressGoodCm;
                Squash(depth);
                if (good) { progress += dt / T.packHoldSeconds; pressed = progress * T.packHoldSeconds > 1f; }   // the first second is for getting your hands in place
                else if (pressed && cm < .5f) { pressed = false; Game.Fail(injury, Mistake.Loosened, "Don't lift your hands to check! Keep steady pressure."); }
                // The harder you push, the slower it bleeds. The gauze turns red while blood gets through.
                float leak = good || deep ? 0f : 1f - cm / T.pressGoodCm;
                injury.bleedRate = injury.baseBleed * .6f * leak;
                soaked = Mathf.Clamp01(soaked + (leak > 0f ? dt * .25f * leak : 0f));
                pad.GetComponent<Renderer>().material.color = Color.Lerp(Color.white, new Color(.6f, .03f, .05f), soaked);
                if (cm > .5f && Time.time > buzzAt)
                {
                    buzzAt = Time.time + .1f;
                    foreach (var h in Hands.Active) if ((h.transform.position - injury.marker.transform.position).magnitude < .25f) Hands.Buzz(h, deep ? .8f : Mathf.Lerp(.05f, .3f, cm / T.pressTooDeepCm), .06f);
                }
                string say = deep ? Look.Hex(Look.Bad, "Too deep, ease up") : good ? Look.Hex(Look.Good, "Good, hold it") : cm > .5f ? Look.Hex(Look.Warn, "Too light, push harder") : "Push down here";
                padText.text = (Game.I.mode == Mode.Training ? say + "\n" : "") + Mathf.FloorToInt(Mathf.Min(progress, 1f) * 100f) + "%";
                if (progress >= 1f) { padText.text = "100%"; Advance(); }
            }
            injury.treated = progress >= 1f; if (injury.treated) injury.bleedRate = 0f;
        }

        public override List<GameObject> HintTargets()
        {
            var l = new List<GameObject>();
            if (Is("pack")) { l.Add(gauze); l.Add(injury.marker); }
            else if (Is("call911")) l.Add(Game.PhoneObj);
            return l;
        }
    }

    // ---------------------------------------------------------------- SPLINT
    public class SplintProc : Procedure
    {
        public GameObject padItem, boardItem, spot; public readonly GameObject[] ties = new GameObject[2];
        public PullTab above, below; public bool simTouch;
        GameObject wrapAbove, wrapBelow; TMPro.TextMeshPro checkText; float felt; int snug;
        static readonly Color Cloth = new Color(.85f, .78f, .62f);
        float BoardLen => injury.limb.length + .2f;   // reaches 10 cm past the joint at each end

        protected override void Build()
        {
            // NOTE: "check circulation before and after" comes from sources still marked VERIFY.
            string part = injury.limb.isArm ? "hand" : "foot";
            ids.AddRange(new[] { "check1", "pad", "board", "ties", "check2" });
            prompts.AddRange(new[]
            {
                "Check blood flow first: rest your hand on their " + part + " (green circle) and feel if it's warm.",
                "Grab the soft PAD and let go on the broken limb (the blue circle is the break).",
                "Grab the rigid BOARD and lay it along the limb. It must reach past the joint above AND below (orange circles).",
                "Lay one TIE above the break and one below, never on it. Pull each end until it's snug, then let go. Not too tight!",
                "Check blood flow again: rest your hand on their " + part + ". If it's cold, pale or numb, the ties are too tight."
            });
            padItem = Tool("Pad", root, slot + new Vector3(-.2f, .87f, 0), new Vector3(.15f, .03f, .1f), new Color(.3f, .8f, .4f), "Pad");
            boardItem = Tool("Board", root, slot + new Vector3(.12f, .87f, .06f), new Vector3(BoardLen, .02f, .07f), new Color(.6f, .4f, .2f), "Rigid board");
            U.MakeGrabbable(padItem, OnPad); U.MakeGrabbable(boardItem, OnBoard);
            for (int i = 0; i < 2; i++)
            {
                var tie = ties[i] = Tool("Tie", root, slot + new Vector3(.02f + .22f * i, .87f, -.09f), new Vector3(.16f, .012f, .035f), Cloth, "Tie");
                U.MakeGrabbable(tie, t => OnTie(tie, t));
            }
            spot = patient.CheckSpot(injury.limb);
            checkText = U.Tag(root, spot.transform.position + Vector3.up * .13f, "", .035f);
        }

        // The pad and board lie on top of an arm, but along the side of a leg, where the foot isn't in the way.
        Vector3 Out => injury.limb.isArm ? Vector3.up : injury.limb.Side;
        Quaternion Along => Quaternion.LookRotation(Vector3.Cross(injury.limb.Axis, Out), Out);
        Vector3 On(float height) => injury.limb.At(injury.limb.length / 2f) + Out * (injury.limb.Radius(injury.limb.length / 2f) + height);

        bool Checking => Is("check1") || Is("check2");

        public bool OnPad(Transform t)
        {
            var l = injury.limb;
            if (l.Radial(t.position) > .15f || l.U(t.position) < 0 || l.U(t.position) > l.length) return false;
            Game.Touch(injury);
            if (!Attempt("pad")) return false;
            var pd = U.Prim(PrimitiveType.Cube, "PadOnLimb", root, On(.01f), new Vector3(l.length * .8f, .02f, .1f), new Color(.3f, .8f, .4f), false);
            pd.transform.rotation = Along; Slide.From(pd, t.position, Nearest(t.rotation, Along));
            padItem.SetActive(false); Advance(); return true;
        }

        public bool OnBoard(Transform t)
        {
            var l = injury.limb; Vector3 pos = t.position;
            if (l.Radial(pos) > .18f || l.U(pos) < -.1f || l.U(pos) > l.length + .1f) return false;
            Game.Touch(injury);
            if (!Attempt("board")) return false;
            bool aligned = Mathf.Abs(Vector3.Dot(t.right, l.Axis)) > .85f;
            bool covers = Mathf.Abs(l.U(pos) - l.length / 2f) <= (BoardLen - l.length) / 2f;
            if (!aligned) { Game.Fail(injury, Mistake.BadSplint, "Lay the board along the limb, not across it."); return false; }
            if (!covers) { Game.Fail(injury, Mistake.BadSplint, "The board must reach past the joint above AND the joint below the break."); return false; }
            var b = U.Prim(PrimitiveType.Cube, "BoardOnLimb", root, On(.03f), new Vector3(BoardLen, .02f, .07f), new Color(.6f, .4f, .2f), false);
            b.transform.rotation = Along; Slide.From(b, t.position, Nearest(t.rotation, Along));
            boardItem.SetActive(false);
            Advance(); return true;
        }

        // A board turned end to end looks the same, so start from whichever way needs less spinning.
        static Quaternion Nearest(Quaternion from, Quaternion to)
        {
            return Quaternion.Angle(from, to) > 90f ? from * Quaternion.Euler(0, 180, 0) : from;
        }

        public bool OnTie(GameObject tie, Transform t)
        {
            var l = injury.limb; float u = l.U(t.position), off = u - injury.woundU;
            if (l.Radial(t.position) > .18f || u < -.08f || u > l.length + .08f) return false;
            Game.Touch(injury);
            if (!Attempt("ties")) return false;
            if (Mathf.Abs(off) < .04f) { Game.Fail(injury, Mistake.BadSplint, "Never tie directly over the break. Tie above and below it."); return false; }
            bool up = off > 0f;   // toward the body
            if ((up ? wrapAbove : wrapBelow) != null) { Game.Fail(injury, Mistake.BadSplint, "That side already has a tie. Put one ABOVE and one BELOW the break."); return false; }

            // Wrap it around the limb, the pad and the board. It stays loose until the end is pulled.
            u = Mathf.Clamp(u, .02f, l.length - .02f);
            float r = Mathf.Max(l.Radius(u), l.Radius(l.length / 2f)); var size = new Vector3(Mathf.Max(2f * r, .07f) + .012f, 2f * r + .05f, .03f);
            var w = U.Prim(PrimitiveType.Cube, "Wrap", root, l.At(u) + Out * .02f, size + new Vector3(.02f, .02f, 0), Cloth, false);
            w.transform.rotation = Quaternion.LookRotation(l.Axis, Out);
            Vector3 pull = PullDir(l);
            var tab = PullTab.Make(root, w.transform.position + pull * (size.y * .5f), pull, Cloth, Tunables.I.tieSnugCm / 100f, Tunables.I.tieTooTightCm / 100f,
                () => { w.transform.localScale = size; if (++snug == 2) Advance(); else Game.RefreshHints(); },
                () => Game.Fail(injury, Mistake.BadSplint, "Too tight! That can cut off blood flow. Pull until it's snug, then let go."));
            if (up) { wrapAbove = w; above = tab; } else { wrapBelow = w; below = tab; }
            tie.SetActive(false); Game.RefreshHints(); return true;
        }

        public override void Tick(float dt)
        {
            injury.bleedRate = 0f; injury.treated = injury.done;
            if (Checking)
            {
                // Resting a hand here while someone is still bleeding may just be feeling the pulse, so it doesn't count yet.
                bool ready = injury.firstActionTime >= 0f || Game.I.injuries.TrueForAll(x => x == injury || x.treated);
                felt = ready && (simTouch || Hands.Near(spot.transform.position, .11f)) ? felt + dt : 0f;
                float k = felt / Tunables.I.checkSeconds;
                checkText.text = felt > 0f ? "Feeling... " + Mathf.FloorToInt(Mathf.Min(k, 1f) * 100f) + "%" : Game.Hints ? "Rest your hand here" : "";
                if (k >= 1f) { felt = 0f; checkText.text = ""; bool first = Is("check1"); Advance(); if (first) Game.Say("Warm. Blood is getting through."); }
            }
            else checkText.text = "";
        }

        public override List<GameObject> HintTargets()
        {
            var l = new List<GameObject>();
            if (Checking) l.Add(spot);
            else if (Is("pad")) { l.Add(padItem); l.Add(injury.marker); }
            else if (Is("board")) l.Add(boardItem);
            else if (Is("ties"))
            {
                foreach (var t in ties) if (t.activeSelf) l.Add(t);
                if (above != null) l.Add(above.gameObject); if (below != null) l.Add(below.gameObject);
            }
            else if (Is("call911")) l.Add(Game.PhoneObj);
            return l;
        }
    }
}
