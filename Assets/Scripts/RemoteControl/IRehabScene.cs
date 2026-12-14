using Formosa.MR.AdaptiveBubble;
using Formosa.MR.HandPhysics;
using Formosa.MR.Rehabilitation;

namespace Formosa.MR.RemoteControl
{
    /// <summary>What the remote session can ask the MR Rehabilitation Scene to do. Called on the Unity main thread only.</summary>
    public interface IRehabScene
    {
        void StartCalibration(string mode);
        void AdjustCalibration(float dx, float dy, float dz, float yawDeg);
        bool ConfirmCalibration(out string error);
        void CancelCalibration();
        bool IsCalibrated { get; }

        void ResetScene();
        int SpawnObject(string kind, float x, float z);   // table-local metres; returns id or -1
        bool RemoveObject(int id);
        bool MoveObject(int id, float x, float z);              // table-local metres
        bool Highlight(string what, int objectId, float seconds); // object | target | "" (clear)
        void SetTargets(PlacedItem[] points, string order);      // empty = random targets
        bool StartReachMeasure(string hand, out string error);
        TrunkSettings ApplyTrunk(TrunkSettings s);
        bool SetTrunkBaseline();
        bool SaveLayout(string name, out string error);
        bool LoadLayout(string name, out string error);
        bool DeleteLayout(string name);
        PhysicsParams ApplyPhysics(PhysicsParams requested); // returns the values actually applied
        GrabParams ApplyGrab(GrabParams requested);

        void ShowInstruction(string text, float seconds);
        void ClearInstruction();

        bool StartTask(string kind, out string error);   // touch | bubbles | physics | mechanical | assembly | tabletop
        void ConfigureLab(int reps, string side, string mode);
        bool MoveItem(int id, float x, float z);   // a piece of the running level, table-local metres
        void ConfigureEquipment(Formosa.MR.Labs.EquipmentSettings settings);   // equipment sandbox difficulty
        void PauseTask();
        void ResumeTask();
        void StopTask();
        string TaskState { get; }   // idle | running | paused

        void SetControllerConnected(bool connected);
        void SetSubject(SubjectInfo subject);

        BubbleSettings ApplyBubbleSettings(BubbleSettings requested, out string error);
        void SetBubbleForbidden(int[] cells);
        bool ForceNextBubble(int cell);
        void ResetBubbleLearning();
        bool SetView(string source, out string error);   // off | headset | virtual
        void FillState(StateMessage s);
    }

    /// <summary>Append-only session record (one JSON object per line).</summary>
    public interface ISessionLog
    {
        void Begin(SubjectInfo subject);
        void Write(string evt, string json);
    }
}
