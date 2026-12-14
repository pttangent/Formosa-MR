using Formosa.MR.RemoteControl;
using UnityEngine;
using TMPro;
using Formosa.MR.AdaptiveBubble;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// World-space panels in front of the patient: the instruction line and a connection status line.
    /// (Pairing is done by the headset scanning the therapist page's QR — see StartMenu / SessionHost.)
    /// </summary>
    public sealed class PatientDisplay : MonoBehaviour
    {
        public Transform head, stand;
        public BubbleGame bubbles;
        [System.NonSerialized] public bool menuVisible;
        Canvas signCanvas;
        [Tooltip("Once the table is calibrated the panel becomes a low sign at the table's far edge: visible while looking at the table, never between the eyes and the work area.")]
        public Transform table;
        public GameObject tableVisual;
        public RectTransform anchorPanel;          // the panel placed at the sign position (instruction panel)
        public float tableScale = 0.0006f, headScale = 0.001f;
        public float signHeight = 0.14f, signBehind = 0.01f;
        public TMP_Text instructionText;
        public GameObject instructionPanel;
        public TMP_Text statusText;
        public GameObject statusPill;
        public float distance = 0.9f;

        public string CurrentInstruction { get; private set; } = "";
        float hideAt = -1;
        bool paired;

        void Start() { SetPaired(false); ClearInstruction(); }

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
            if (statusPill) statusPill.SetActive(paired);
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

        public bool OnTable => table && tableVisual && tableVisual.activeInHierarchy;

        /// <summary>Pose of the table sign: centred beyond the far edge, raised a little, tilted to face the eyes.</summary>
        public Pose TableSignPose()
        {
            float halfD = tableVisual.transform.localScale.z * RehabSceneController.DefaultTableSize.y * 0.5f;
            var p = table.TransformPoint(new Vector3(0, signHeight, halfD + signBehind));
            var look = p - head.position;
            var rot = Quaternion.LookRotation(look.sqrMagnitude > 1e-6f ? look : table.forward, Vector3.up);
            // the canvas pivot is its centre; move it so the anchor panel lands on the sign point
            var off = anchorPanel ? (Vector3)(anchorPanel.anchoredPosition * tableScale) : Vector3.zero;
            return new Pose(p - rot * off, rot);
        }

        public bool CoversBubble(Pose sign, Vector3 center, float radius)
        {
            var inv = Quaternion.Inverse(sign.rotation);
            var ray = inv*(center-head.position);
            var panel = inv*(sign.position-head.position);
            if (ray.z <= 0 || panel.z <= 0) return false;
            float scale = ray.z/panel.z;
            return Mathf.Abs(ray.x-panel.x*scale) < .192f*scale+radius+.02f &&
                   Mathf.Abs(ray.y-panel.y*scale) < .072f*scale+radius+.02f;
        }

        public void Arrange()
        {
            if (!signCanvas) signCanvas = GetComponent<Canvas>();
            bool show = !menuVisible;
            if (OnTable && bubbles)
                for (int i=0;i<2;i++)
                    if (bubbles.Position((HandTracking.Side)i) is Vector3 center &&
                        CoversBubble(TableSignPose(),center,bubbles.Settings.diameter*.5f)) show=false;
            if (stand)
            {
                stand.gameObject.SetActive(show && OnTable && CurrentInstruction.Length>0);
                if (stand.gameObject.activeSelf)
                {
                    stand.localScale = Vector3.one*.001f;
                    stand.SetPositionAndRotation(TableSignPose().position-table.up*signHeight,table.rotation);
                }
            }
            if (signCanvas) signCanvas.enabled = show;
            if (statusPill) statusPill.SetActive(show && paired);
            // Mesh boards are independent of the canvas.
            if (instructionPanel) instructionPanel.SetActive(show && CurrentInstruction.Length>0);
        }

        void LateUpdate()
        {
            if (hideAt > 0 && Time.time >= hideAt) ClearInstruction();
            if (!head) return;
            Arrange();
            if (OnTable)
            {
                var sign = TableSignPose();
                transform.localScale = Vector3.one * tableScale;
                transform.SetPositionAndRotation(sign.position, sign.rotation);
                return;
            }
            transform.localScale = Vector3.one * headScale;
            // World-locked: placed in front once each time the sign appears without a table, then left there.
            bool shown = signCanvas && signCanvas.enabled;
            if (shown && (!wasShown || !placedFree)) SnapToHead();
            wasShown = shown;
        }

        bool wasShown, placedFree;

        void OnEnable() { if (OVRManager.display != null) OVRManager.display.RecenteredPose += SnapToHead; }
        void OnDisable() { if (OVRManager.display != null) OVRManager.display.RecenteredPose -= SnapToHead; }

        public void SnapToHead()
        {
            // An untracked head sits exactly at the origin: wait for a real pose before anchoring.
            if (!head || Application.isPlaying && head.position == Vector3.zero && head.rotation == Quaternion.identity) return;
            var pose = TargetPose();
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            placedFree = true;
        }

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
