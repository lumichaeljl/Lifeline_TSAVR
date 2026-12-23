using System.Collections.Generic;
using UnityEngine;

// Lifeline greybox: the data model (numbers, injuries, blood, scoring).
// Nothing in this file touches VR. It is plain game logic.
namespace Lifeline
{
    public enum InjuryKind { Tourniquet, Packing, Splint }

    public enum Mistake { WrongPlacement, OverJoint, TooFar, WrongLimb, NotTight, Loosened, WrongOrder, NoCall911, WrongPriority, WrongSpot, BadSplint }

    // Every number you may want to tweak lives here.
    // Select the "Lifeline" object in the scene to change them in the Inspector.
    public class Tunables : MonoBehaviour
    {
        public static Tunables I;

        [Header("Blood (volume starts at 100)")]
        public float bloodStart = 100f;
        public float tourniquetBleed = 0.5f;      // volume lost per second if untreated
        public float packingBleed = 0.4f;
        public float trainingBleedScale = 0.35f;  // training bleeds slower so you can learn

        [Header("Heart rate (a game model, not medical data)")]
        public float heartNormal = 75f;
        public float heartPeak = 130f;
        public float heartCritical = 45f;

        [Header("Tourniquet")]
        public float zoneMinCm = 5.08f;           // 2 inches above the wound
        public float zoneMaxCm = 7.62f;           // 3 inches above the wound
        public float toleranceCm = 1.5f;
        public float jointMarginCm = 4f;          // this close to a joint counts as "over a joint"
        public float turnsToStop = 3f;
        public float twistHelp = 3f;              // the rod turns this many times further than your wrist

        [Header("Packing")]
        public float pressGoodCm = 4f;            // push the gauze down at least this far
        public float pressTooDeepCm = 11f;        // the gauze is 8 cm tall, so this is your hand going through the body
        public float packHoldSeconds = 15f;       // real life: at least 3 minutes. Shortened for the game.

        [Header("Splint")]
        public float tieSnugCm = 8f;              // pull a tie this far, then let go
        public float tieTooTightCm = 22f;
        public float checkSeconds = 2f;           // how long to feel the fingers or toes

        [Header("Certification")]
        public float certTimeLimit = 240f;
        public int passScoreMin = 70;

        void Awake() { I = this; }
    }

    // One injury on the patient.
    public class Injury
    {
        public InjuryKind kind;
        public string site;            // words shown to the player, e.g. "far upper arm"
        public Limb limb;              // limb it sits on (null for the shoulder wound)
        public float woundU;           // metres from the distal end of the limb
        public GameObject marker;      // the red/blue circle on the body
        public float baseBleed;        // blood lost per second when untreated
        public float bleedRate;        // blood lost per second right now
        public bool treated;           // bleeding stopped / problem solved
        public bool done;              // every step finished
        public float doneTime = -1f;
        public float firstActionTime = -1f;
        public readonly List<(float time, Mistake m)> mistakes = new List<(float, Mistake)>();
    }

    // The patient's blood. Heart rate is worked out from how much is left.
    public class BloodModel
    {
        public float volume;
        public BloodModel() { volume = Tunables.I.bloodStart; }
        public bool Dead => volume <= 0f;
        public float Fraction => Mathf.Clamp01(volume / Tunables.I.bloodStart);

        public void Tick(float dt, List<Injury> injuries, float scale)
        {
            foreach (var i in injuries) volume -= i.bleedRate * dt * scale;
            volume = Mathf.Max(0f, volume);
        }

        // Full blood = normal. Losing blood = faster. Almost none left = weak and slow.
        public float Bpm
        {
            get
            {
                var t = Tunables.I; float f = Fraction;
                if (f > 0.6f) return Mathf.Lerp(t.heartNormal, t.heartPeak, (1f - f) / 0.4f);
                return Mathf.Lerp(t.heartPeak, t.heartCritical, (0.6f - f) / 0.6f);
            }
        }
    }

    public struct Result
    {
        public InjuryKind kind; public int score; public bool certified; public float time; public int mistakes;
    }

    public static class Scorer
    {
        // 100 points, minus 12 per mistake, minus 10 if you never called 911, minus a little for being slow.
        // The pass mark is OUR game choice (Tunables.passScoreMin), not a medical standard.
        public static Result Score(Injury i, bool called911, float runTime)
        {
            int s = 100 - 12 * i.mistakes.Count;
            if (!called911) s -= 10;
            float t = i.doneTime >= 0f ? i.doneTime : runTime;
            if (t > 90f) s -= Mathf.Min(20, (int)((t - 90f) / 6f));
            if (!i.done) s = 0;
            s = Mathf.Clamp(s, 0, 100);
            return new Result { kind = i.kind, score = s, certified = i.done && s >= Tunables.I.passScoreMin, time = t, mistakes = i.mistakes.Count };
        }

        // Offline tips from your mistakes (no internet needed).
        public static string Tip(Mistake m)
        {
            switch (m)
            {
                case Mistake.WrongPlacement: return "Place it 2 to 3 inches above the wound, toward the body.";
                case Mistake.OverJoint: return "Never put a tourniquet over a joint.";
                case Mistake.TooFar: return "Too far above the wound: stay within 2 to 3 inches.";
                case Mistake.WrongLimb: return "Find the bleeding wound first, then treat that spot.";
                case Mistake.NotTight: return "Keep twisting until the bleeding stops.";
                case Mistake.Loosened: return "Never loosen a tourniquet or lift your hands off packing.";
                case Mistake.WrongOrder: return "Follow the steps in order.";
                case Mistake.NoCall911: return "Call 911 (or have someone call) right away.";
                case Mistake.WrongPriority: return "Stop heavy bleeding before treating a broken bone.";
                case Mistake.WrongSpot: return "Pack the gauze right into the wound.";
                case Mistake.BadSplint: return "Splint: pad the limb, run the board past the joints above and below the break, and tie above and below it, never on it.";
            }
            return "";
        }
    }
}
