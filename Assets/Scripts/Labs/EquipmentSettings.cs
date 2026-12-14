using System;
using UnityEngine;

namespace Formosa.MR.Labs
{
    /// <summary>
    /// Therapist-set difficulty for the equipment sandbox. VR gives no force feedback, so resistance is
    /// shown as a speed cap and a breakaway dead zone (pseudo-haptics): moving the hand faster than the
    /// part can follow makes the grip slip. Defaults are the "medium" preset and the original geometry.
    /// Numbers: docs/equipment-difficulty-research.md.
    /// </summary>
    [Serializable]
    public class EquipmentSettings
    {
        public string level = "medium";     // easy | medium | hard | custom (label only)
        public float resistance = .4f;      // 0..1 virtual resistance (crank, wheel, rotator, slider, carried bar)
        public float slip = .05f;           // m the handle may lag the hand before the grip slips
        public float reach = 0f;            // m the equipment sits further from the patient
        public float hold = .5f;            // s a bar, ring, end stop or button must stay put before it counts
        public int rungs = 5;               // climbing frame
        public float rungSpacing = .065f;   // m between rungs
        public float firstRung = .076f;     // m above the frame foot
        public float towerSpan = .20f;      // m between the two spindles
        public float towerRise = 0f;        // m riser under the right spindle
        public float ringHole = .05f;       // m ring bore (spindle is 24 mm)
        public float turnArc = 90f;         // deg, rotator end to end per repetition
        public float wheelRadius = .10f;    // m handle radius on the table wheel
        public float boxStroke = .18f;      // m slider travel
        public float pressDepth = .006f;    // m a standing-table button must go down

        public EquipmentSettings Clamped() => new EquipmentSettings
        {
            level = level is "easy" or "medium" or "hard" ? level : "custom",
            resistance = Mathf.Clamp01(resistance),
            slip = Mathf.Clamp(slip, .02f, .10f),
            reach = Mathf.Clamp(reach, -.05f, .20f),
            hold = Mathf.Clamp(hold, 0f, 3f),
            rungs = Mathf.Clamp(rungs, 3, 8),
            rungSpacing = Mathf.Clamp(rungSpacing, .035f, .12f),
            firstRung = Mathf.Clamp(firstRung, .05f, .20f),
            towerSpan = Mathf.Clamp(towerSpan, .12f, .40f),
            towerRise = Mathf.Clamp(towerRise, 0f, .20f),
            ringHole = Mathf.Clamp(ringHole, .03f, .07f),
            turnArc = Mathf.Clamp(turnArc, 40f, 170f),
            wheelRadius = Mathf.Clamp(wheelRadius, .06f, .15f),
            boxStroke = Mathf.Clamp(boxStroke, .08f, .26f),
            pressDepth = Mathf.Clamp(pressDepth, .003f, .012f),
        };

        public static EquipmentSettings Preset(string level) => level switch
        {
            "easy" => new EquipmentSettings { level = "easy", resistance = .1f, slip = .07f, reach = 0f, hold = 0f,
                rungs = 4, rungSpacing = .08f, towerSpan = .16f, towerRise = 0f, ringHole = .06f, turnArc = 60f,
                wheelRadius = .08f, boxStroke = .12f, pressDepth = .004f },
            "hard" => new EquipmentSettings { level = "hard", resistance = .8f, slip = .035f, reach = .12f, hold = 1f,
                rungs = 7, rungSpacing = .045f, towerSpan = .34f, towerRise = .14f, ringHole = .032f, turnArc = 150f,
                wheelRadius = .14f, boxStroke = .24f, pressDepth = .010f },
            _ => new EquipmentSettings(),
        };

        /// <summary>Speed cap scale: 1 free, 0.2 at full resistance.</summary>
        public float SpeedScale => Mathf.Lerp(1f, .2f, Mathf.Clamp01(resistance));
        /// <summary>Hand lead (m at the handle) needed before a resting part starts to move.</summary>
        public float DeadZone => Mathf.Lerp(.003f, .03f, Mathf.Clamp01(resistance));
        /// <summary>Slip distance, always beyond the dead zone so a resting part can still be started.</summary>
        public float SlipDistance => Mathf.Max(Mathf.Clamp(slip, .02f, .10f), DeadZone + .015f);
    }
}
