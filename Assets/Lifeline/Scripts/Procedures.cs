using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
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
            if (includeCall) { ids.Add("call911"); prompts.Add("Call 911 first. Press the red CALL 911 button on the table."); }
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
    }

    // ---------------------------------------------------------------- TOURNIQUET
    public class TourniquetProc : Procedure
    {
        public GameObject item, zone, band, strap, rod, clip, clipboard;
        XRSimpleInteractable rodInt; TMPro.TextMeshPro rodText;
        public float rollSum; float swing, turns; bool strapOk, locked, hadPrev; Quaternion prevRot;

        protected override void Build()
        {
            ids.AddRange(new[] { "place", "strap", "twist", "lock", "report" });
            prompts.AddRange(new[]
            {
                "Grab the tourniquet and let go 2 to 3 inches ABOVE the wound (toward the body). Never on a joint (orange ball).",
                "Pull the strap tight: press the STRAP button.",
                "Twist the rod: grab the ROD and keep twisting ONE way until it says 100%. New grip: let go, then grab again. (Test key: hold T)",
                "Lock the rod in the clip: press the CLIP button.",
                "Note the time for EMS: press the CLIPBOARD button."
            });
            item = Tool("Tourniquet", root, slot + new Vector3(0, .87f, 0), new Vector3(.22f, .03f, .06f), new Color(.15f, .15f, .15f), "Tourniquet");
            U.MakeGrabbable(item, OnRelease);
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
            { Game.Fail(injury, Mistake.OverJoint, "Never put a tourniquet over a joint (orange ball)."); return false; }
            if (cm < T.zoneMinCm - T.toleranceCm)
            { Game.Fail(injury, Mistake.WrongPlacement, "Too close to the wound. Go 2 to 3 inches above it, toward the body."); return false; }
            if (cm > T.zoneMaxCm + T.toleranceCm)
            { Game.Fail(injury, Mistake.TooFar, "Too far from the wound. Stay within 2 to 3 inches."); return false; }

            // Good placement: wrap a band on the limb and show the next buttons.
            Vector3 p = best.At(uu);
            band = U.Prim(PrimitiveType.Cylinder, "Band", root, p, Ring(best.Radius(uu) + .01f, .02f), new Color(.1f, .1f, .1f), false);
            band.transform.up = best.Axis;
            Slide.From(band, t.position, band.transform.rotation);
            Vector3 top = p + Vector3.up * .14f; Vector3 ax = best.Axis;
            strap = U.Btn("Strap", root, top + ax * -.16f, Vector3.one * .06f, Look.Main, OnStrap, false);
            rod = U.Btn("Rod", root, top + ax * -.05f, new Vector3(.04f, .04f, .12f), Look.Main, () => { }, false);
            rodInt = rod.GetComponent<XRSimpleInteractable>(); rodText = rod.GetComponentInChildren<TMPro.TextMeshPro>();
            clip = U.Btn("Clip", root, top + ax * .06f, Vector3.one * .06f, Look.Main, OnClip, false);
            clipboard = U.Btn("Clipboard", root, top + ax * .17f, new Vector3(.07f, .08f, .02f), Look.Main, OnReport, false);
            item.SetActive(false);
            Advance();
            return true;
        }

        public void OnStrap() { Game.Touch(injury); if (!Attempt("strap")) return; strapOk = true; Advance(); }

        public void OnClip()
        {
            Game.Touch(injury);
            if (Is("lock")) { locked = true; Advance(); return; }
            if (locked) { if (!injury.done) Loosen(); return; }
            if (Is("twist")) { Game.Fail(injury, Mistake.NotTight, "Keep twisting until the bleeding stops first."); return; }
            Attempt("lock");
        }

        public void OnReport() { Game.Touch(injury); if (!Attempt("report")) return; Advance(); }

        void Loosen()
        {
            locked = false; turns = 0f; rollSum = 0f; injury.treated = false; idx = ids.IndexOf("twist");
            Game.Fail(injury, Mistake.Loosened, "Never loosen a tourniquet! Only medical staff remove it. Twist again.");
            Game.RefreshHints();
        }

        public override void Tick(float dt)
        {
            var T = Tunables.I;
            if (zone != null) zone.SetActive(Game.Hints && Is("place"));
            if (band == null) { injury.bleedRate = injury.baseBleed; return; }
            if (Is("twist"))
            {
                // Test key: hold T to twist without a headset.
                var kb = Keyboard.current; if (kb != null && kb.tKey.isPressed) rollSum += 120f * dt;
                // Real twisting: how much the hand rolled around its forward axis since last frame.
                if (rodInt != null && rodInt.isSelected && rodInt.interactorsSelecting.Count > 0)
                {
                    var att = rodInt.interactorsSelecting[0].GetAttachTransform(rodInt);
                    if (hadPrev)
                    {
                        (att.rotation * Quaternion.Inverse(prevRot)).ToAngleAxis(out float ang, out Vector3 ax);
                        if (ang > 180f) ang -= 360f;
                        var buzz = ((Component)rodInt.interactorsSelecting[0]).GetComponentInParent<HapticImpulsePlayer>();
                        if (Twist(ang * Vector3.Dot(ax, att.forward)) && buzz != null) buzz.SendHapticImpulse(.25f, .02f);
                    }
                    prevRot = att.rotation; hadPrev = true;
                }
                else { hadPrev = false; swing = 0f; }
                turns = Mathf.Abs(rollSum) / 360f;
                if (turns >= T.turnsToStop) { turns = T.turnsToStop; Advance(); }
            }
            float tight = strapOk ? Mathf.Clamp01(turns / T.turnsToStop) : 0f;
            injury.bleedRate = injury.baseBleed * (1f - tight);
            injury.treated = locked && tight >= 1f;
            rod.transform.rotation = injury.limb.Flat * Quaternion.Euler(0, -Mathf.Sign(rollSum) * turns * 360f, 0);   // spins the way your hand turns
            rodText.text = "Rod " + Mathf.FloorToInt(tight * 100f) + "%";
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
            else if (Is("strap")) l.Add(strap);
            else if (Is("twist")) l.Add(rod);
            else if (Is("lock")) l.Add(clip);
            else if (Is("report")) l.Add(clipboard);
            else if (Is("call911")) l.Add(Game.PhoneObj);
            return l;
        }
    }

    // ---------------------------------------------------------------- PACKING
    public class PackingProc : Procedure
    {
        public GameObject gauze, pad; XRSimpleInteractable padInt; public bool simHold; TMPro.TextMeshPro padText;
        float progress; bool packed, wasHolding;

        protected override void Build()
        {
            ids.AddRange(new[] { "pack", "press" });
            prompts.AddRange(new[]
            {
                "Grab the gauze and let go INSIDE the wound (the red ball on the shoulder).",
                "Press hard and keep holding: grab the PRESS pad and hold until it hits 100%. (Real life: hold until help comes, at least 3 minutes.)"
            });
            gauze = Tool("Gauze", root, slot + new Vector3(0, .87f, 0), Vector3.one * .08f, Color.white, "Gauze");
            U.MakeGrabbable(gauze, OnRelease);
        }

        public bool OnRelease(Transform t)
        {
            float dWound = Vector3.Distance(t.position, injury.marker.transform.position);
            if (dWound > .14f)
            {
                if (patient.DistanceToBody(t.position) < .2f && Is("pack")) Game.Fail(injury, Mistake.WrongSpot, "Pack the gauze INTO the wound (the red ball).");
                return false;
            }
            Game.Touch(injury);
            if (!Attempt("pack")) return false;
            packed = true; gauze.SetActive(false);
            var wad = U.Prim(PrimitiveType.Cube, "GauzeGoingIn", root, t.position, gauze.transform.localScale, Color.white, false);
            wad.transform.rotation = t.rotation;
            Slide.To(wad, injury.marker.transform.position, t.rotation, .25f, () => Object.Destroy(wad));
            injury.marker.GetComponent<Renderer>().sharedMaterial = U.Mat(Color.white);
            pad = U.Btn("Press", root, injury.marker.transform.position + Vector3.up * .08f, new Vector3(.12f, .04f, .12f), Look.Main, () => { }, false);
            padInt = pad.GetComponent<XRSimpleInteractable>();
            padText = U.Text("Progress", pad.transform, Vector3.up * .16f, "0%", .06f, Look.Text, .3f, true);
            Advance();
            return true;
        }

        public override void Tick(float dt)
        {
            if (!packed) { injury.bleedRate = injury.baseBleed; return; }
            var T = Tunables.I;
            bool holding = simHold || (padInt != null && padInt.isSelected);
            // Test key: hold P to press without a headset.
            var kb = Keyboard.current; if (kb != null && kb.pKey.isPressed) holding = true;
            if (Is("press"))
            {
                if (holding) progress += dt / T.packHoldSeconds;
                else if (wasHolding) Game.Fail(injury, Mistake.Loosened, "Don't lift your hands to check! Keep steady pressure.");
                wasHolding = holding;
                if (progress >= 1f) { progress = 1f; Advance(); }
            }
            padText.text = Mathf.RoundToInt(progress * 100f) + "%";
            injury.bleedRate = injury.baseBleed * .5f * (1f - progress);
            injury.treated = progress >= 1f;
        }

        public override List<GameObject> HintTargets()
        {
            var l = new List<GameObject>();
            if (Is("pack")) { l.Add(gauze); l.Add(injury.marker); }
            else if (Is("press")) l.Add(pad);
            else if (Is("call911")) l.Add(Game.PhoneObj);
            return l;
        }
    }

    // ---------------------------------------------------------------- SPLINT
    public class SplintProc : Procedure
    {
        public GameObject padItem, boardItem, check, tieA, tieB, tieX;
        bool tiedA, tiedB;
        float BoardLen => injury.limb.length + .2f;   // reaches 10 cm past the joint at each end

        protected override void Build()
        {
            // NOTE: "check circulation before and after" comes from sources still marked VERIFY.
            ids.AddRange(new[] { "check1", "pad", "board", "ties", "check2" });
            prompts.AddRange(new[]
            {
                "Check the fingers/toes first: press the CHECK button.",
                "Grab the soft PAD and let go on the broken limb (blue ball is the break).",
                "Grab the rigid BOARD and lay it along the limb. It must reach past the joint above AND below (orange balls).",
                "Tie it above and below the break: press both TIE buttons. Never tie on the break itself.",
                "Check the fingers/toes again: press the CHECK button."
            });
            var l = injury.limb;
            padItem = Tool("Pad", root, slot + new Vector3(-.2f, .87f, 0), new Vector3(.15f, .03f, .1f), new Color(.3f, .8f, .4f), "Pad");
            boardItem = Tool("Board", root, slot + new Vector3(.12f, .87f, 0), new Vector3(BoardLen, .02f, .07f), new Color(.6f, .4f, .2f), "Rigid board");
            U.MakeGrabbable(padItem, OnPad); U.MakeGrabbable(boardItem, OnBoard);
            check = U.Btn("Check", root, l.At(0) - l.Axis * .17f + Vector3.up * .1f, Vector3.one * .07f, Look.Main, OnCheck, false);
        }

        public void OnCheck() { Game.Touch(injury); if (Is("check1") || Is("check2")) Advance(); else Attempt("check1"); }

        public bool OnPad(Transform t)
        {
            var l = injury.limb;
            if (l.Radial(t.position) > .15f || l.U(t.position) < 0 || l.U(t.position) > l.length) return false;
            Game.Touch(injury);
            if (!Attempt("pad")) return false;
            var pd = U.Prim(PrimitiveType.Cube, "PadOnLimb", root, l.Top(l.length / 2f) + Vector3.up * .01f, new Vector3(l.length * .8f, .02f, .1f), new Color(.3f, .8f, .4f), false);
            pd.transform.rotation = l.Flat; Slide.From(pd, t.position, Nearest(t.rotation, l.Flat));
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
            var b = U.Prim(PrimitiveType.Cube, "BoardOnLimb", root, l.Top(l.length / 2f) + Vector3.up * .03f, new Vector3(BoardLen, .02f, .07f), new Color(.6f, .4f, .2f), false);
            b.transform.rotation = l.Flat; Slide.From(b, t.position, Nearest(t.rotation, l.Flat));
            boardItem.SetActive(false);
            Vector3 top = Vector3.up * .1f; float uf = injury.woundU, gap = Mathf.Max(.1f, l.length * .3f);
            tieA = U.Btn("Tie\nabove", root, l.Top(uf + gap) + top, Vector3.one * .06f, Look.Main, () => OnTie(1), false);
            tieB = U.Btn("Tie\nbelow", root, l.Top(uf - gap) + top, Vector3.one * .06f, Look.Main, () => OnTie(2), false);
            tieX = U.Btn("Tie ON\nbreak", root, l.Top(uf) + top, Vector3.one * .06f, Look.Danger, () => OnTie(3), false);
            Advance(); return true;
        }

        // A board turned end to end looks the same, so start from whichever way needs less spinning.
        static Quaternion Nearest(Quaternion from, Quaternion to)
        {
            return Quaternion.Angle(from, to) > 90f ? from * Quaternion.Euler(0, 180, 0) : from;
        }

        public void OnTie(int which)
        {
            Game.Touch(injury);
            if (!Is("ties")) { Attempt("ties"); return; }
            if (which == 3) { Game.Fail(injury, Mistake.BadSplint, "Never tie directly over the break. Tie above and below it."); return; }
            if (which == 1) tiedA = true; else tiedB = true;
            if (tiedA && tiedB) Advance();
        }

        public override void Tick(float dt)
        {
            injury.bleedRate = 0f; injury.treated = injury.done;
        }

        public override List<GameObject> HintTargets()
        {
            var l = new List<GameObject>();
            if (Is("check1") || Is("check2")) l.Add(check);
            else if (Is("pad")) { l.Add(padItem); l.Add(injury.marker); }
            else if (Is("board")) l.Add(boardItem);
            else if (Is("ties")) { if (!tiedA) l.Add(tieA); if (!tiedB) l.Add(tieB); }
            else if (Is("call911")) l.Add(Game.PhoneObj);
            return l;
        }
    }
}
