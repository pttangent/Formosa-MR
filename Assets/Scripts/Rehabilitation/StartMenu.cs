using System;
using System.Collections.Generic;
using Formosa.MR.HandTracking;
using Formosa.MR.RemoteControl;
using UnityEngine;
using TMPro;
using Oculus.Interaction;
using Formosa.MR.Labs;

namespace Formosa.MR.Rehabilitation
{
    /// <summary>
    /// First thing the patient (or developer) sees in the headset, operated by touching buttons with a fingertip:
    ///   直接開始    — standalone: calibrate and run tasks from in-headset buttons (debugging without a therapist)
    ///   連結治療師  — the passthrough camera scans the QR on the therapist's page, then the page takes control
    /// The menu hides while a therapist is connected and returns if the therapist leaves.
    /// </summary>
    public sealed partial class StartMenu : MonoBehaviour
    {
        [Serializable]
        public class Button
        {
            public string action; public RectTransform rect; public MeshRenderer enamel; public TMP_Text label;
            public PokeInteractable poke; public bool primary;
            [NonSerialized] public bool down;
            [NonSerialized] public Transform miniature;
            [NonSerialized] public float phase;
            // Keep the centre of a raised model on the eye-to-key ray. This is a
            // translation only: each eye still sees the physical depth of the object.
            public void Frame(Vector3 eye)
            {
                if(!miniature) return;
                var target=rect.TransformPoint(0,19,0);
                var ray=eye-target;
                float depth=-Vector3.Dot(ray,rect.forward);
                if(depth<.08f) return;
                float ratio=Mathf.Min(.36f,.038f/depth);
                miniature.position=target+ratio*ray;
                var scale=rect.lossyScale;
                float width=Mathf.Clamp(depth/ray.magnitude,.62f,1);
                miniature.localScale=new Vector3(width,1,scale.x/scale.z)*(1-ratio)*.88f;
            }
            public void Spin(float dt)
            {
                if(!miniature) return;
                phase+=dt*.72f;
                miniature.localRotation=Quaternion.Euler(-23,0,0)*Quaternion.AngleAxis(48*Mathf.Sin(phase),Vector3.up);
            }

            public void Position(float scale, float travel)
            {
                // Keep the 15 mm stroke space independent of dock scale.
                rect.localScale = new Vector3(1,1,.001f/scale);
                rect.localPosition = Vector3.back*((.015f-Mathf.Clamp(travel,0,Stroke))/scale);
                poke.transform.localPosition = Vector3.back*((.015f-Stroke)/scale);
            }
        }

        public Transform head;
        public RehabSceneController scene;
        public SessionHost host;
        public GameObject mainPanel, localPanel, connectPanel;
        public TMP_Text localStatus, connectStatus, dockPauseLabel, cue;
        public ClapSequence clap;
        public bool ControlsOpen { get; private set; }
        bool wasTraining;
        string previousTask;
        public GameObject dockPanel, reviewPanel, categories, grossPanel, finePanel;
        public GameObject handPanel, areaPanel;
        public TMP_Text areaTitle, areaNote, sizeLabel;
        public GameObject equipmentPanel, supportPanel, fitPanel;
        public TMP_Text fitLabel, switchPause;
        public RectTransform switchBar;

        string CurrentGroup()=>scene.TaskKind switch
        {
            "equipment"=>"equipment",
            "physics" or "tabletop"=>"gross",
            "mechanical" or "assembly"=>"fine",
            "bubbles"=>"bubbleHands",
            _=>""
        };
        string group = "";
        string bubbleHand="both";
        Vector2 centre;
        bool compact;
        Vector2 region;
        bool spaceAvailable;
        public GameObject alignPanel;
        public TMP_Text alignCue,digit;
        public Transform midline;
        float heldTime, meanX;
        int tick;

        void DrawLine(float x)
        {
            var t=scene.tableAnchor;
            midline.SetPositionAndRotation(t.TransformPoint(x,.008f,centre.y),t.rotation);
            midline.localScale=new Vector3(.009f,.005f,region.y+scene.bubbles.Settings.diameter);
        }

        void ResetAlignment(string message)
        {
            heldTime=0; tick=0;
            digit.text="3";
            alignCue.text=message;
            DrawLine(centre.x);
        }

        public void Align(float dt)
        {
            if(!alignPanel.activeSelf || group!="align") return;
            var hands=scene.Hands;
            if(dt<=0 || dt>.2f || hands==null || !hands.TryGetHand(Side.Left,out var l) ||
                !hands.TryGetHand(Side.Right,out var r))
            {
                ResetAlignment("雙手合十，讓頭顯看見雙手");
                return;
            }
            var axis=r.palm-l.palm;
            if(axis.magnitude is <.012f or >.085f || l.grip>.5f || r.grip>.5f ||
                Vector3.Dot(l.palmNormal,axis.normalized)<.52f || Vector3.Dot(r.palmNormal,-axis.normalized)<.52f ||
                Vector3.Dot(scene.tableAnchor.right,axis.normalized)<.55f)
            {
                ResetAlignment("雙手合十，對準身體中線");
                return;
            }
            float x=scene.tableAnchor.InverseTransformPoint((l.palm+r.palm)*.5f).x;
            float minHalf=(scene.bubbles.Settings.diameter*.5f+.008f)*1.34f;
            if(Mathf.Abs(x-centre.x)>region.x*.5f-minHalf)
            {
                ResetAlignment("中線太靠邊，請調整練習區");
                return;
            }
            if(heldTime>0 && Mathf.Abs(x-meanX)>.03f)
            {
                ResetAlignment("保持合十，請勿左右移動");
                return;
            }
            meanX=Mathf.Lerp(meanX,x,dt/(heldTime+dt));
            DrawLine(meanX);
            alignCue.text="保持合十，正在校準中線";
            int number=3-Mathf.FloorToInt(heldTime);
            if(tick!=number)
            {
                digit.text=number.ToString();
                tick=number;
                if(Application.isPlaying) Fx.Soft(transform.position);
            }
            heldTime+=dt;
            if(heldTime>=2.9999f) BeginBubbles(meanX-centre.x);
        }

        void BeginBubbles(float offset)
        {
            var settings=scene.bubbles.Settings.Clamped();
            settings.hand=bubbleHand;
            settings.width=region.x; settings.depth=region.y;
            settings.midlineOffset=offset;
            settings.centerX=centre.x; settings.near=centre.y-region.y*.5f;
            scene.bubbles.Configure(settings);
            if(!scene.StartTask("bubbles",out _))
            {
                group="area";
                areaNote.text="沒有可用位置，請放大範圍或換手";
                Present(false);
                return;
            }
            group="";
            Present(true);
        }

        void PlaceRegion()
        {
            var scale=scene.tableVisual.transform.localScale;
            var tableSize=Vector2.Scale(RehabSceneController.DefaultTableSize,new Vector2(scale.x,scale.z));
            var settings=scene.bubbles.Settings;
            // Leave a radius around the outside of the cell centres for the sphere.
            float margin=settings.diameter*.5f+.006f;
            var available=tableSize-Vector2.one*(2*margin);
            region=Vector2.Min(available,compact ? new Vector2(.42f,.21f) : new Vector2(.62f,.32f));
            spaceAvailable=region.x>=.2f && region.y>=.1f;
            var limit=Vector2.Max(Vector2.zero,(available-region)*.5f);
            centre.x=Mathf.Clamp(centre.x,-limit.x,limit.x);
            centre.y=Mathf.Clamp(centre.y,-limit.y,limit.y);
            var hand=bubbleHand=="left" ? "左手" : bubbleHand=="right" ? "右手" : "雙手";
            areaTitle.text=hand+"　放置練習區";
            sizeLabel.text=compact ? "放大" : "縮小";
            areaNote.text=spaceAvailable ? "移動亮框避開物品　每次 5 cm" : "空間不足，請重新校準桌面";
        }

        void ShowRegion()
        {
            grid.gameObject.SetActive(spaceAvailable);
            var t=scene.tableAnchor;
            grid.transform.SetPositionAndRotation(t.TransformPoint(centre.x,.004f,centre.y),t.rotation*Quaternion.Euler(90,0,0));
            // CalibrationGrid's luminous outline lies at 257/560 and 137/320 from centre.
            float edge=scene.bubbles.Settings.diameter+.012f;
            grid.transform.localScale=new Vector3((region.x+edge)*560/514,(region.y+edge)*320/274,1);
            gridProps ??= new MaterialPropertyBlock();
            gridProps.SetFloat("_Ring",1);
            grid.SetPropertyBlock(gridProps);
        }
        bool recalibrating, editingHeight, sampling;
        float completedUntil;
        public GameObject guidePanel;
        public TMP_Text handCue, percent, heightLabel;
        public RectTransform fill;
        public Renderer grid;
        MaterialPropertyBlock gridProps;
        Pose guidePose;

        void SurfaceGuide(bool show, bool finishing)
        {
            guidePanel.SetActive(show);
            var cal = scene.Calibrator;
            bool tracking = show && (cal.Stage=="sampling" || finishing);
            if (areaPanel.activeSelf || alignPanel.activeSelf) { ShowRegion(); return; }
            grid.gameObject.SetActive(tracking || reviewPanel.activeSelf);
            grid.transform.localScale=new Vector3(.56f,.32f,1);
            if (tracking || reviewPanel.activeSelf)
            {
                var t = scene.tableAnchor;
                var pose = tracking ? cal.Preview : new Pose(t.position,t.rotation);
                var centre = pose.position - pose.forward * TableCalibrator.TableDepthOffset;
                grid.transform.SetPositionAndRotation(centre+Vector3.up*.003f,pose.rotation*Quaternion.Euler(90,0,0));
                gridProps ??= new MaterialPropertyBlock();
                gridProps.SetFloat("_Ring",tracking ? cal.Progress : 1);
                grid.SetPropertyBlock(gridProps);
                if (tracking)
                {
                    var p = centre + pose.forward*.21f + Vector3.up*.142f;
                    guidePose = new Pose(p,Quaternion.LookRotation(p-head.position,Vector3.up));
                }
            }
            if (!show) return;
            handCue.text = finishing ? "校準完成，請核對高度" : cal.Cue;
            float progress = cal.Progress;
            percent.text = Mathf.FloorToInt(progress*100)+"%";
            fill.localScale = new Vector3(progress,1,1);
            fill.anchoredPosition = new Vector2(165*(progress-1),0);
            fill.gameObject.SetActive(progress>0);
        }
        public PokeInteractor[] tips;
        public const float Stroke = .008f;
        public List<Button> buttons = new List<Button>();
        public float distance = 0.42f;
        public float dockScale = 0.0007f, freeScale = 0.001f;
        // Companion orange, with the lighter accent reserved for proximity.
        public Color idle = new Color32(0xFD, 0x8D, 0x33, 0xFF), hot = new Color32(0xFE, 0xAA, 0x66, 0xFF);
        public Color idle2 = new Color32(0xFE, 0xEE, 0xDD, 0xFF), hot2 = new Color32(0xFF, 0xE3, 0xCC, 0xFF);
        float readyAt;

        public string Mode { get; private set; } = "main";   // main | local | connect | hidden
        Pose anchor;
        Vector3 anchorEye;
        bool placed;
        float placeAfter;
        ScanFinder finder;
        public ScanFinder Finder => finder;
        /// <summary>World-locked: the menu stays where it was placed; it is only re-placed by a clap, a recenter, or when training ends.</summary>
        public bool Placed => placed;

        void Start()
        {
            Show("main");
            placeAfter = Time.unscaledTime + .3f;   // wait for a tracked head pose before anchoring
            var go = new GameObject("ScanFinder");
            finder = go.AddComponent<ScanFinder>();
            finder.head = head; finder.host = host;
            if (OVRManager.display != null) OVRManager.display.RecenteredPose += OnRecentered;
        }



        public void Show(string mode)
        {
            if (Mode=="local" && mode!="local" && scene &&
                (editingHeight || scene.Calibrator.Stage is "detecting" or "waiting_for_hands" or "sampling" or "review"))
                scene.CancelCalibration();
            Mode = mode;
            editingHeight = sampling = false;
            completedUntil = 0;
            group = "";
            recalibrating = false;
            transform.localScale = Vector3.one*freeScale;
            ControlsOpen = false;
            if (clap) clap.Clear();
            Present(false);
        }

        public void Present(bool training)
        {
            bool controls = training && ControlsOpen;
            bool switching=controls && Mode=="local" && CurrentGroup()!="";
            switchBar.gameObject.SetActive(switching);
            dockPanel.SetActive(controls && !switching);
            mainPanel.SetActive(!training && Mode=="main");
            connectPanel.SetActive(!training && Mode=="connect");
            bool local = Mode=="local" && !training;
            var cal = scene.Calibrator;
            if (local && sampling && cal.Stage=="review")
            {
                completedUntil = Time.unscaledTime+.48f;
                Fx.Soft(scene.tableAnchor.position);
            }
            sampling = local && cal.Stage=="sampling";
            bool finishing = local && cal.Stage=="review" && Time.unscaledTime < completedUntil;
            bool guiding = local && (finishing || sampling || cal.Stage=="waiting_for_hands");
            bool review = local && !guiding && (cal.Stage=="review" || editingHeight);
            bool choose = local && !review && !guiding && scene.IsCalibrated && !recalibrating;
            localPanel.SetActive(local && !review && !choose && !guiding);
            reviewPanel.SetActive(review);
            if (review) heightLabel.text = $"桌面高度　{scene.HeightOffsetMm:+0;-0;0} mm";
            handPanel.SetActive((choose || switching) && group=="bubbleHands");
            areaPanel.SetActive(choose && group=="area");
            alignPanel.SetActive(choose && group=="align");
            midline.gameObject.SetActive(alignPanel.activeSelf);
            SurfaceGuide(guiding,finishing);
            categories.SetActive(choose && group=="");
            grossPanel.SetActive((choose || switching) && group=="gross");
            finePanel.SetActive((choose || switching) && group=="fine");
            bool library=(choose || switching) && group=="equipment";
            if(library || equipmentPanel.activeSelf) transform.localScale=Vector3.one*(library ? .0008f : freeScale);
            equipmentPanel.SetActive(library);
            supportPanel.SetActive((choose || switching) && group=="support");
            if(switching)
            {
                transform.localScale=Vector3.one*(library ? .00078f : .00086f);
                switchBar.anchoredPosition=new Vector2(0,library ? -288 : group=="support" ? -242 : -261);
                switchPause.text=scene.TaskState=="paused" ? "繼續" : "暫停";
            }
            if(choose || switching)
            {
                foreach(var b in buttons)
                {
                    if(b.miniature || !b.rect.gameObject.activeInHierarchy || b.action=="categories") continue;
                    var parent=b.rect.parent.parent.gameObject;
                    if(parent!=equipmentPanel && parent!=grossPanel && parent!=finePanel && parent!=handPanel) continue;
                    string mode=b.action=="support"?"stand":b.action.Substring(5);
                    b.miniature=EquipmentLab.Miniature(b.rect,mode);
                    b.phase=.46f;
                    b.Spin(0);
                }
            }
            var gear=scene.ActiveLab as EquipmentLab;
            bool fitting=training && !controls && gear?.Step=="fit" && gear.State=="running";
            if(fitting && !fitPanel.activeSelf)
            {
                transform.localScale=Vector3.one*freeScale;
                SnapToHead();
            }
            fitPanel.SetActive(fitting);
            if(fitting) fitLabel.text=$"雙手攤開，保持一秒　{gear.FitProgress:P0}";
            if (scene && scene.display) scene.display.menuVisible = training || Mode!="hidden";
        }

        public void TrainingStep(bool training, float dt)
        {
            if (!training || previousTask!=scene.TaskKind || !wasTraining)
            {
                ControlsOpen = false;
                if (clap) clap.Clear();
                if (!training && wasTraining && Mode!="hidden") SnapToHead();
            }
            wasTraining = training;
            previousTask = scene.TaskKind;
            if (!training && Mode!="hidden" && clap && clap.Sample(scene.Hands,dt))
            {
                // Bring the world-locked menu back in front after walking away from it.
                SnapToHead();
                Fx.Clap(clap.Centre,head.position);
            }
            else if (training && !ControlsOpen && clap && clap.Sample(scene.Hands,dt))
            {
                ControlsOpen = true;
                if(Mode=="local") group=CurrentGroup();
                // Anchor once in the current viewing direction. The controls stay put while poking.
                transform.localScale = Vector3.one*freeScale;
                var facing=Quaternion.LookRotation(head.forward,Vector3.up);
                var lift=Mode=="local" && group!="" ? .045f : 0;
                transform.SetPositionAndRotation(head.position+head.forward*distance+facing*Vector3.up*lift,facing);
                readyAt = Time.time + .35f;
                Fx.Clap(clap.Centre,head.position);
            }
            Present(training);
            if (training && ControlsOpen) RefreshControls();
        }

        void RefreshControls()
        {
            bool remote = Mode=="hidden";
            foreach (var b in buttons)
            {
                if(b.rect.parent.parent!=dockPanel.transform) continue;
                if (b.action=="pause" || b.action=="stop") b.rect.parent.gameObject.SetActive(!remote);
                if (b.action=="close") ((RectTransform)b.rect.parent).anchoredPosition = new Vector2(remote ? 0 : 132,-64);
            }
            dockPauseLabel.text = scene.TaskState=="paused" ? "繼續" : "暫停";
            string prompt = scene.ActiveLab?.Prompt;
            if (string.IsNullOrEmpty(prompt)) prompt = scene.TaskKind=="bubbles" ? $"左手藍色 {scene.bubbles.LeftPops}　右手橘色 {scene.bubbles.RightPops}" : "伸手碰觸桌上的目標";
            cue.text = remote ? "治療師操作中　"+prompt : scene.TaskState=="paused" ? "已暫停，按「繼續」返回訓練" : prompt;
        }

        void Update()
        {
            bool therapist = host && host.Session != null && host.Session.Controller >= 0;
            if (therapist && Mode != "hidden") Show("hidden");
            if (!therapist && Mode == "hidden") Show(host && host.Connecting ? "connect" : "main");
            bool training = scene.TaskState!="idle";
            TrainingStep(training,Time.unscaledDeltaTime);
            if (alignPanel.activeSelf) Align(Time.unscaledDeltaTime);
            bool visible = training ? ControlsOpen : Mode!="hidden";
            Recenter();
            bool docked = false;
            if (visible && !training)
            {
                docked = Dock();
                if (!docked) Hold();
                RefreshText();
            }
            Grip(visible && !docked, Time.unscaledDeltaTime);
            var hands = scene ? scene.Hands : null;
            for (int i=0; i<tips.Length; i++)
            {
                var tip = tips[i];
                if (visible && hands != null && hands.TryGetHand((Side)i,out var h))
                {
                    tip.transform.position = h.indexTip;
                    tip.gameObject.SetActive(true);
                }
                else tip.gameObject.SetActive(false);
            }
            foreach (var b in buttons)
                if (b.rect.gameObject.activeInHierarchy) b.Position(transform.lossyScale.x, b.down ? Stroke : 0);
        }

        // Consume the SDK's bounded-surface selection after both fingertip drivers ran.
        void LateUpdate()
        {
            Button fire = null;
            foreach (var b in buttons)
            {
                if (!b.rect.gameObject.activeInHierarchy) { b.down = false; continue; }
                float travel = 0;
                bool hover = false, selected = false;
                foreach (var tip in tips)
                {
                    if (!tip.isActiveAndEnabled || tip.Interactable != b.poke) continue;
                    float gap = Vector3.Dot(b.poke.transform.position-tip.transform.position, transform.forward)-tip.Radius;
                    hover |= gap <= .15f+Stroke;
                    travel = Mathf.Max(travel, Stroke-gap);
                    selected |= tip.SelectedInteractable == b.poke;
                }
                if(!hover && !selected) b.Spin(Time.unscaledDeltaTime);
                b.Position(transform.lossyScale.x, selected ? Stroke : travel);
                if(b.miniature && head) b.Frame(head.position);
                Fx.Tint(b.enamel,b.primary ? (hover ? hot : idle) : (hover ? hot2 : idle2));
                if (selected && !b.down && Time.time >= readyAt) fire = b;
                b.down = selected;
            }
            if (fire == null) return;
            readyAt = Time.time + .35f;
            Fx.Click(fire.rect.position);
            Do(fire.action);
        }

        /// <summary>Button actions (also used by tests).</summary>
        public void Do(string action)
        {
            switch (action)
            {
                case "local": host.StartLocal(); Show("local"); break;
                case "connect": host.BeginTherapistScan(); Show("connect"); break;
                case "cancel": host.CancelTherapistScan(); Show("main"); break;
                case "rescan": host.BeginTherapistScan(); break;
                case "menu": scene.StopTask(); Show("main"); break;
                case "gear:ladder": case "gear:wheel": case "gear:tower": case "gear:bike":
                case "gear:box": case "gear:turn": case "gear:stand":
                    if(action=="gear:stand" && group!="support") break;
                    Vector2 fit=Vector2.zero;
                    if(scene.TaskState!="idle")
                    {
                        if(!ControlsOpen || Mode!="local" || scene.ActiveLab is not EquipmentLab current || current.IsHolding) break;
                        if(current.FitProgress>=1) fit=current.HandScale;
                        scene.StopTask();
                    }
                    scene.ConfigureLab(12,scene.TrainingSide,action.Substring(5));
                    if(scene.StartTask("equipment",out _))
                    {
                        if(fit!=Vector2.zero && scene.ActiveLab is EquipmentLab next) next.UseFit(fit);
                        group="equipment";
                        ControlsOpen=false;
                        Present(true);
                    }
                    break;
                case "task:physics": case "task:mechanical": case "task:assembly": case "task:tabletop":
                    if (scene.TaskState != "idle") scene.StopTask();
                    scene.ConfigureLab(12, scene.TrainingSide, "");
                    if (!scene.StartTask(action.Substring(5), out var err)) scene.ShowInstruction(err == "calibration_required" ? "請先找到桌面（自動找桌面或手掌校準）" : "無法開始：" + err, 4);
                    else { ControlsOpen = false; Present(true); }
                    break;
                case "equipment": case "support":
                case "gross": case "fine": group = action; break;
                case "categories":
                    if(ControlsOpen){scene.StopTask();ControlsOpen=false;}
                    group = "";
                    break;
                case "height": editingHeight = true; break;
                case "raise": scene.SetHeightOffset(scene.HeightOffsetMm+2); break;
                case "lower": scene.SetHeightOffset(scene.HeightOffsetMm-2); break;
                case "zero": scene.SetHeightOffset(0); break;
                case "retry": editingHeight = false; scene.CancelCalibration(); recalibrating = true; group = ""; break;
                case "cal_auto": scene.StartCalibration("auto"); break;
                case "cal_hands":
                    var p = head.position + Flat(head.forward)*.43f - Vector3.up*.19f;
                    guidePose = new Pose(p,Quaternion.LookRotation(p-head.position,Vector3.up));
                    scene.StartCalibration("both_hands");
                    break;
                case "cal_ok": if (scene.ConfirmCalibration(out _)) { editingHeight = recalibrating = false; } break;
                case "touch": scene.StartTask("touch", out _); break;
                case "bubbles": case "task:bubbles": group="bubbleHands"; break;
                case "hand:left": case "hand:right": case "hand:both":
                    bubbleHand=action.Substring(5);
                    if(ControlsOpen && scene.TaskKind=="bubbles" && Mode=="local")
                    {
                        var settings=scene.bubbles.Settings.Clamped();
                        settings.hand=bubbleHand;
                        scene.StopTask();
                        scene.bubbles.Configure(settings);
                        ControlsOpen=false;
                        if(scene.StartTask("bubbles",out _)){group="";Present(true);break;}
                    }
                    group="area";
                    PlaceRegion();
                    break;
                case "area:left": centre.x-=.05f; PlaceRegion(); break;
                case "area:right": centre.x+=.05f; PlaceRegion(); break;
                case "area:near": centre.y-=.05f; PlaceRegion(); break;
                case "area:far": centre.y+=.05f; PlaceRegion(); break;
                case "area:center": centre=Vector2.zero; PlaceRegion(); break;
                case "area:size": compact=!compact; PlaceRegion(); break;
                case "area:start":
                    PlaceRegion();
                    if (!spaceAvailable) break;
                    if (bubbleHand=="both")
                    {
                        group="align";
                        ResetAlignment("雙手合十，對準身體中線");
                        Present(false);
                    }
                    else BeginBubbles(0);
                    break;
                case "area:back": group="area"; PlaceRegion(); break;
                case "close": ControlsOpen = false; Present(true); break;
                case "pause":
                    if (scene.TaskState=="running") scene.PauseTask();
                    else { scene.ResumeTask(); ControlsOpen = false; Present(true); }
                    break;
                case "stop": ControlsOpen = false; scene.StopTask(); break;
            }
        }

        void OnDestroy()
        {
            if (OVRManager.display != null) OVRManager.display.RecenteredPose -= OnRecentered;
            if (finder) Destroy(finder.gameObject);
            foreach(var b in buttons)
                if(b.miniature)
                    foreach(var filter in b.miniature.GetComponentsInChildren<MeshFilter>(true))
                        Fx.DestroyNow(filter.sharedMesh);
        }

        void RefreshText()
        {
            if (Mode == "local" && localStatus && scene)
            {
                var cal = scene.Calibrator;
                string cue = scene.display ? scene.display.CurrentInstruction : "";
                localStatus.text = cal.Stage switch
                {
                    "review" => "核對桌面高度，再按「確認桌面」",
                    "sampling" => $"雙手平放，保持不動　{cal.Progress:P0}",
                    "done" => "桌面已校準，請選擇關卡",
                    _ => !string.IsNullOrEmpty(cue) ? cue : "請先自動找桌面，或用手掌校準"
                };
            }
            if (Mode == "connect" && connectStatus && host)
            {
                connectStatus.text = host.ConnectMessage;
                // While a link is being set up, a stray touch must not drop it: no rescan until it fails.
                foreach (var b in buttons)
                    if (b.action == "rescan" && b.rect.parent.gameObject.activeSelf != host.CanRescan)
                        b.rect.parent.gameObject.SetActive(host.CanRescan);
            }
        }

        // Only calibration review stays beside the work area.
        public bool Dock()
        {
            if (guidePanel.activeSelf)
            {
                transform.localScale = Vector3.one*freeScale;
                transform.SetPositionAndRotation(guidePose.position,guidePose.rotation);
                return true;
            }
            bool onTable = (reviewPanel.activeSelf || areaPanel.activeSelf || alignPanel.activeSelf) && scene && scene.tableVisual && scene.tableVisual.activeInHierarchy && head;
            transform.localScale = Vector3.one * (onTable ? dockScale : equipmentPanel.activeSelf ? .0008f : freeScale);
            if (!onTable) return false;
            var t = scene.tableAnchor;
            float halfD = scene.tableVisual.transform.localScale.z * RehabSceneController.DefaultTableSize.y * .5f;
            float side = scene.TrainingSide=="left" ? 1 : -1;
            if (areaPanel.activeSelf || alignPanel.activeSelf)
            {
                transform.localScale=Vector3.one*.00078f;
                var place=t.TransformPoint(0,Mathf.Max(.28f,head.position.y-t.position.y-.12f),-.065f);
                transform.SetPositionAndRotation(place,Quaternion.LookRotation(place-head.position,Vector3.up));
                return true;
            }
            var p = t.TransformPoint(new Vector3(side*.29f,.15f-scene.HeightOffsetMm*.001f,-Mathf.Min(.26f,halfD)+.04f));
            var face = p - head.position; face.y *= 0.6f;     // tilt up toward the eyes, not fully
            var rot = Quaternion.LookRotation(face.sqrMagnitude > 1e-6f ? face : t.forward, Vector3.up);
            transform.SetPositionAndRotation(p,rot);
            return true;
        }

        // World-locked. The panel never moves with the head; while scanning it steps aside, still fixed in the
        // room, so the space in front is clear for the therapist's QR code and the viewfinder.
        void Hold()
        {
            if (!head) return;
            if (!placed)
            {
                if (Time.unscaledTime < placeAfter) return;
                SnapToHead();
            }
            var pose = anchor;
            if (!userPlaced && Mode == "connect" && host && host.Scanning)
            {
                pose = AsidePose();
                transform.localScale = Vector3.one * .0008f;
            }
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        /// <summary>Left of and below the anchored spot, turned toward where the user stood.</summary>
        public Pose AsidePose()
        {
            var right = anchor.rotation * Vector3.right;
            var p = anchor.position - right * .30f + Vector3.down * .10f;
            return new Pose(p, Quaternion.LookRotation(Flat(p - anchorEye)));
        }

        public void SnapToHead()
        {
            if (!head) return;
            var f = Flat(head.forward);
            anchorEye = head.position;
            anchor = new Pose(head.position + f * distance + Vector3.down * 0.12f, Quaternion.LookRotation(f));
            transform.SetPositionAndRotation(anchor.position, anchor.rotation);
            placed = true;
            userPlaced = false;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }
    }
}
