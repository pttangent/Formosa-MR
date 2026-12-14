using System;
using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandPhysics;
using Formosa.MR.Rehabilitation;

namespace Formosa.MR.RemoteControl
{
    // JSON messages between the MR Rehabilitation Scene (headset, hosts the session) and the MR Control Web (therapist).
    // Web -> scene: CommandMessage. Scene -> web: HelloMessage, AckMessage, StateMessage (+ binary JPEG preview frames).
    // Command types (see docs/mr-control-protocol.md):
    //   pair, ping, subject.set, calibration.start|adjust|confirm|cancel, scene.reset, object.spawn|remove,
    //   physics.update, interaction.update, instruction.show|clear, task.start|pause|resume|stop, view.set

    [Serializable]
    public class SubjectInfo
    {
        public string subjectId = "";   // 受試者編號
        public string sex = "";         // male | female | other | undisclosed
        public int age;                 // years, 0 = not given
        public string handedness = "";  // left | right | ambi
        public string affectedSide = "";// left | right | both | none
        public string notes = "";

        public bool IsComplete => !string.IsNullOrWhiteSpace(subjectId) && !string.IsNullOrEmpty(sex) && age > 0;
    }

    [Serializable]
    public class PhysicsParams
    {
        public float gravityScale = 1f;   // x Physics.gravity
        public float mass = 0.3f;         // kg (virtual only)
        public float friction = 0.6f;
        public float bounciness = 0.1f;
        public float damping = 0.2f;      // linear damping
        public float objectScale = 1f;    // x base size (5 cm)
        public float targetRadius = 0.06f;// touch task target radius (m)

        public PhysicsParams Clamped() => new PhysicsParams
        {
            gravityScale = Clamp(gravityScale, 0.1f, 2f),
            mass = Clamp(mass, 0.05f, 5f),
            friction = Clamp(friction, 0f, 1f),
            bounciness = Clamp(bounciness, 0f, 1f),
            damping = Clamp(damping, 0f, 10f),
            objectScale = Clamp(objectScale, 0.5f, 3f),
            targetRadius = Clamp(targetRadius, 0.03f, 0.15f),
        };

        static float Clamp(float v, float lo, float hi) => float.IsNaN(v) ? lo : v < lo ? lo : v > hi ? hi : v;
    }

    [Serializable]
    public class CommandMessage
    {
        public string id = "";
        public string type = "";
        public string code = "";              // pair
        public SubjectInfo subject;           // subject.set
        public bool supportConfirmed;
        public string mode = "";              // calibration.start: auto | both_hands | one_hand | manual
        public float dx, dy, dz, yaw;         // calibration.adjust (metres, degrees)
        public string kind = "";              // object.spawn: cube | sphere | cylinder
        public float x, z;                    // object.spawn table-local (metres)
        public int objectId;                  // object.remove
        public PhysicsParams physics;         // physics.update
        public GrabParams grab;               // interaction.update
        public string source = "";            // view.set: off | headset | virtual
        public string taskKind = "";          // task.start: touch | bubbles | physics | mechanical | assembly | tabletop
        public int reps;                      // task.start (labs): successes per set, 0 = default 12
        public string side = "";              // task.start (labs): trained side left | right
        public Formosa.MR.Labs.EquipmentSettings equipment;   // task.start (equipment): difficulty
        public BubbleSettings bubble;         // bubble.settings
        public int[] cells;                   // bubble.cells: forbidden cell indices
        public int cell = -1;                 // bubble.next
        public PlacedItem[] points;           // targets.set (table-local x/z)
        public string order = "";             // targets.set: sequence | random
        public string name = "";              // layout.save | layout.load | layout.delete
        public string target = "";            // object.highlight: object | target
        public string hand = "";              // reach.measure: left | right
        public TrunkSettings trunk;           // trunk.settings
        public string text = "";              // instruction.show
        public float seconds;                 // instruction.show (0 = until cleared)
        public long t;                        // ping
    }

    [Serializable]
    public class HelloMessage
    {
        public string type = "hello";
        public string role = "viewer";        // controller | viewer
        public string sessionName = "";
        public string reason = "";            // pair failure reason
    }

    [Serializable]
    public class AckMessage
    {
        public string type = "ack";
        public string id = "";
        public string command = "";
        public bool ok;
        public string error = "";
        public PhysicsParams physics;         // values actually applied by physics.update
        public GrabParams grab;               // values actually applied by interaction.update
        public BubbleSettings bubble;         // values actually applied by bubble.settings
    }

    [Serializable]
    public class TrunkSettings
    {
        public float threshold = 0.06f;   // m of head displacement counted as trunk compensation
        public bool cue = true;           // tell the patient to sit back
        public bool strict;               // shaping: touches made while compensating do not count
    }

    [Serializable]
    public class TrunkState
    {
        public TrunkSettings settings = new TrunkSettings();
        public bool baseline, over;
        public float forward, lateral;    // m, head offset from the seated baseline
        public int events;
    }

    [Serializable]
    public class ReachState
    {
        public bool measuring;
        public float progress;
        public string hand = "";
        public float originX, originZ;    // patient's seated point on the table frame
        public float[] sectors = new float[Placement.Sectors];   // max reach (m) at −90°…+90°
    }

    /// <summary>Adaptive Bubble Lab status + per-cell maps (index = (z * ny + y) * nx + x).</summary>
    [Serializable]
    public class BubbleState
    {
        public BubbleSettings settings = new BubbleSettings();
        public string state = "idle";
        public int nx, ny, nz;
        public int[] forbidden = new int[0], cooling = new int[0];
        public int[] shows = new int[0], pops = new int[0];
        public float[] meanK = new float[0], qmax = new float[0];
        public int current = -1, done, popped;
        public int leftCell = -1, rightCell = -1, leftPops, rightPops;
        public float elapsed, lastK, lastReward, epsilon, ruleLevel = -1;
        public string lastResult = "";
        public int qSteps;
    }

    [Serializable]
    public class ObjectState { public int id; public string kind; public float x, y, z; }

    /// <summary>A piece of the running level, draggable from MR Control Web (item.move).</summary>
    [Serializable]
    public class ItemState { public int id; public string kind, label; public float x, z, w, d; }

    [Serializable]
    public class LabState
    {
        public string kind = "";
        public string title = "";
        public string step = "";       // current sub-task (button / knob / lever, tap / slide, ...)
        public string prompt = "";
        public int successes, misses, goal;
        public float seconds;
        public float surfaceShift;     // automatic table-height correction so far (m)
        public int slips;              // equipment: grips lost by moving faster than the resistance allows
        public Formosa.MR.Labs.EquipmentSettings equipment;   // equipment: difficulty in use
    }

    [Serializable]
    public class StateMessage
    {
        public string type = "state";
        public string role = "viewer";
        public bool hasController;
        public SubjectInfo subject = new SubjectInfo();
        public string calibration = "none";   // none | detecting | waiting_for_hands | sampling | review | done
        public string calibrationMode = "";
        public float calibrationProgress;
        public float calibrationQuality;      // 0..1
        public string calibrationSource = ""; // scene | depth | hands | manual
        public string calibrationError = "";  // last auto-detect failure
        public float tableWidth, tableDepth;  // m
        public float tableX, tableY, tableZ, tableYaw;
        public string task = "idle";          // idle | running | paused
        public string taskKind = "touch";      // touch | bubbles | physics | mechanical | assembly | tabletop
        public LabState lab = new LabState();
        public BubbleState bubble = new BubbleState();
        public PlacedItem[] targets = new PlacedItem[0];   // therapist-placed touch targets (empty = random)
        public string targetOrder = "sequence";
        public int targetIndex = -1;
        public string highlight = "";     // object:<id> | target | ""
        public ReachState reach = new ReachState();
        public TrunkState trunk = new TrunkState();
        public string[] layouts = new string[0];
        public float taskSeconds;
        public int touches;
        public bool leftTracked, rightTracked;
        public float fps;
        public float battery = -1f;
        public string instruction = "";
        public string view = "off";           // off | headset | virtual
        public string viewStatus = "";        // headset capture: requesting | running | denied | stopped | unsupported
        public GrabParams grab = new GrabParams();
        public int grabsLeft, grabsRight;
        public int heldLeft, heldRight;       // object id held by each hand, 0 = none
        public PhysicsParams physics = new PhysicsParams();
        public ObjectState[] objects = new ObjectState[0];
        public ItemState[] items = new ItemState[0];   // pieces of the running level (table-local, m)
        public long pong;                     // echoes the last ping from this connection
    }
}
