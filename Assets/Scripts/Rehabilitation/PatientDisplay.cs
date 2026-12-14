using Formosa.MR.RemoteControl;
using UnityEngine;
using UnityEngine.UI;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// World-space panels in front of the patient: the instruction line and a connection status line.
    /// (Pairing is done by the headset scanning the therapist page's QR — see StartMenu / SessionHost.)
    /// </summary>
    public sealed class PatientDisplay : MonoBehaviour
    {
        public Transform head;
        public Text instructionText;
        public GameObject instructionPanel;
        public Text statusText;
        public float distance = 0.9f;

        public string CurrentInstruction { get; private set; } = "";
        float hideAt = -1;
        bool paired;

        void Start() { SetPaired(false); ClearInstruction(); SnapToHead(); }

        string cloud = "";
        public void SetCloud(string status)
        {
            if (status == cloud) return;
            cloud = status;
            UpdateStatus();
        }

        void UpdateStatus()
        {
            if (!statusText) return;
            var c = cloud == "online" ? "（雲端）" : cloud == "connecting" ? "（雲端連線中…）" : cloud == "error" ? "（雲端無法連線）" : "";
            statusText.text = paired ? "治療師已連線" + c : "";
        }

        public void SetPaired(bool value)
        {
            paired = value;
            UpdateStatus();
        }

        public void ShowInstruction(string text, float seconds)
        {
            CurrentInstruction = text;
            if (instructionText) instructionText.text = text;
            if (instructionPanel) instructionPanel.SetActive(true);
            hideAt = seconds > 0 ? Time.time + seconds : -1;
        }

        public void ClearInstruction()
        {
            CurrentInstruction = "";
            if (instructionPanel) instructionPanel.SetActive(false);
            hideAt = -1;
        }

        void LateUpdate()
        {
            if (hideAt > 0 && Time.time >= hideAt) ClearInstruction();
            if (!head) return;
            var want = TargetPose();
            // lazy follow: only re-centre when the head turned away
            if (Vector3.Angle(Flat(head.forward), Flat(transform.position - head.position)) > 35f || (transform.position - want.position).magnitude > 0.6f)
                SnapToHead();
            transform.position = Vector3.Lerp(transform.position, TargetPoseSticky.position, Time.deltaTime * 2f);
            transform.rotation = Quaternion.Slerp(transform.rotation, TargetPoseSticky.rotation, Time.deltaTime * 2f);
        }

        Pose TargetPoseSticky;

        void SnapToHead() { if (head) TargetPoseSticky = TargetPose(); }

        Pose TargetPose()
        {
            var f = Flat(head.forward);
            var pos = head.position + f * distance + Vector3.up * 0.05f;
            return new Pose(pos, Quaternion.LookRotation(f));
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

        public static Texture2D QrTexture(bool[,] m, int quiet = 4)
        {
            int n = m.GetLength(0), size = n + quiet * 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int mx = x - quiet, my = y - quiet;
                    bool dark = mx >= 0 && my >= 0 && mx < n && my < n && m[my, mx];
                    // texture rows go bottom-up
                    px[(size - 1 - y) * size + x] = dark ? new Color32(0, 0, 0, 255) : new Color32(255, 255, 255, 255);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
