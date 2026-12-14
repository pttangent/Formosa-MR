using Formosa.MR.HandTracking;
using Formosa.MR.InputSimulation;
using Formosa.MR.Labs;
using Formosa.MR.Rehabilitation;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

public class PanelSightlineTests
{
    StartMenu menu;
    PatientDisplay sign;
    Transform table, eye;

    [SetUp]
    public void SetUp()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/MRRehabilitation.unity");
        menu = Object.FindFirstObjectByType<StartMenu>();
        sign = menu.scene.display;
        table = menu.scene.tableAnchor;
        eye = menu.head;
        eye.position = table.TransformPoint(0,.46f,-.52f);
        menu.Show("local");
    }

    [Test]
    public void CalibrationOnlyHasOneBoard()
    {
        menu.scene.tableVisual.SetActive(false);
        sign.ShowInstruction("請看向桌面，正在尋找桌子",0);
        sign.Arrange();
        Assert.IsFalse(sign.instructionPanel.activeInHierarchy);
        Assert.IsTrue(menu.localStatus.gameObject.activeInHierarchy);
        Assert.IsFalse(menu.mainPanel.activeSelf || menu.connectPanel.activeSelf || menu.dockPanel.activeSelf);
    }

    [TestCase("left")]
    [TestCase("right")]
    public void DockAndSignClearTheSeatedViewOfEachLab(string side)
    {
        menu.scene.tableVisual.SetActive(true);
        menu.scene.ConfigureLab(12,side,"");
        menu.Present(true);
        foreach (var height in new[]{.38f,.52f})
        {
            eye.position = table.TransformPoint(0,height,-.52f);
            sign.ShowInstruction("目前關卡",0);
            sign.Arrange();
            Assert.IsFalse(menu.dockPanel.activeInHierarchy);
            Assert.IsFalse(sign.instructionPanel.activeInHierarchy);
            Assert.IsFalse(sign.stand.gameObject.activeInHierarchy);
            Assert.IsEmpty(menu.GetComponentsInChildren<MeshRenderer>());
            var pose = sign.TableSignPose();
            sign.transform.localScale = Vector3.one * sign.tableScale;
            sign.transform.SetPositionAndRotation(pose.position,pose.rotation);
            Assert.IsFalse(Blocked(menu.dockPanel,pose.position));
            foreach (string kind in new[]{"physics","mechanical","assembly","tabletop","slide"})
            {
                var lab = LabCatalog.Create(kind=="slide" ? "tabletop" : kind);
                lab.Begin(new LabContext { table=table,side=side,seed=33,mode=kind=="slide" ? kind : "" });
                foreach (var part in table.Find(lab.Kind+"Lab").GetComponentsInChildren<MeshRenderer>())
                {
                    Assert.IsFalse(Blocked(menu.dockPanel,part.bounds.center),kind);
                    Assert.IsFalse(Blocked(sign.instructionPanel,part.bounds.center),kind);
                }
                lab.End();
            }
            var centerRay = Vector3.Lerp(eye.position,pose.position,.6f);
            Assert.IsTrue(sign.CoversBubble(pose,centerRay,.05f));
            Assert.IsFalse(sign.CoversBubble(pose,table.position,.05f));
        }
    }

    [Test]
    public void RealReviewPanelClearsTheSign()
    {
        menu.scene.StartCalibration("manual");
        menu.Present(false);
        Assert.IsTrue(menu.Dock());
        Assert.IsFalse(Blocked(menu.reviewPanel,sign.TableSignPose().position));
    }

    [Test]
    public void ClapRequiresApproachAndOpposingPalmsAndRearmsAfterSeparation()
    {
        var hands = new SimulatedHandSource();
        menu.scene.Hands = hands;
        void Tick(float span, bool facing=true)
        {
            hands.Set(Side.Left,new HandSample{palm=Vector3.left*span*.5f,palmNormal=facing ? Vector3.right : Vector3.back});
            hands.Set(Side.Right,new HandSample{palm=Vector3.right*span*.5f,palmNormal=facing ? Vector3.left : Vector3.back});
            menu.TrainingStep(true,.04f);
        }
        for(int i=0;i<30;i++) Tick(.22f,false);
        Tick(.05f,false);
        Assert.IsFalse(menu.ControlsOpen);
        for(int i=0;i<40;i++) Tick(.23f-.0045f*i);
        Tick(.05f);
        Assert.IsFalse(menu.ControlsOpen);
        void Clap() { Tick(.25f); Tick(.2f); Tick(.12f); Tick(.055f); Tick(.08f); }
        Clap();
        Assert.IsTrue(menu.ControlsOpen);
        menu.Do("close");
        for(int i=0;i<24;i++) Tick(.05f);
        Assert.IsFalse(menu.ControlsOpen);
        Clap();
        Assert.IsTrue(menu.ControlsOpen);
        menu.TrainingStep(false,.04f);
        Assert.IsFalse(menu.ControlsOpen);
    }

    [Test]
    public void PalmNormalsAgreeForMirroredOpenHands()
    {
        var a = new Vector3(.03f,.08f,0);
        var b = new Vector3(-.03f,.08f,0);
        Assert.AreEqual(Vector3.back,PalmMenuGesture.Normal(Side.Left,Vector3.zero,b,a));
        Assert.AreEqual(Vector3.back,PalmMenuGesture.Normal(Side.Right,Vector3.zero,a,b));
        var inner = new Vector3(.03f,0,.08f);
        var outer = new Vector3(-.03f,0,.08f);
        Assert.AreEqual(Vector3.down,PalmMenuGesture.Normal(Side.Left,Vector3.zero,inner,outer));
        Assert.AreEqual(Vector3.down,PalmMenuGesture.Normal(Side.Right,Vector3.zero,outer,inner));
        var input = (OvrHandSource)menu.scene.handSourceBehaviour;
        foreach (var hand in new[]{input.leftHand,input.rightHand})
            Assert.AreEqual("Formosa/Glove",hand.GetComponent<SkinnedMeshRenderer>().sharedMaterial.shader.name);
    }

    [Test]
    public void SocketsHaveClearanceFromEachOtherAndBoardEdges()
    {
        foreach (var b in menu.buttons)
        {
            var socket = (RectTransform)b.rect.parent;
            var panel = (RectTransform)socket.parent;
            // The socket lip extends two mm past the cap on every side.
            var half = socket.sizeDelta*.5f+Vector2.one*2;
            var pos = socket.anchoredPosition;
            if (panel.Find("PanelTitle") is RectTransform title)
            {
                float bottom = title.anchoredPosition.y - title.sizeDelta.y*.5f;
                Assert.GreaterOrEqual(bottom-pos.y-half.y,38,b.action);
            }
            if (panel.gameObject==menu.localPanel)
            {
                var cue = menu.localStatus.rectTransform;
                Assert.GreaterOrEqual(cue.anchoredPosition.y-cue.sizeDelta.y*.5f-pos.y-half.y,28,b.action);
            }
            if (b.primary)
            {
                Assert.AreEqual("FD8D33",ColorUtility.ToHtmlStringRGB(b.enamel.sharedMaterial.GetColor("_BaseColor")));
                Assert.AreEqual("FD8D33",ColorUtility.ToHtmlStringRGB(menu.idle));
                var material = b.label.fontSharedMaterial;
                Assert.AreEqual(0f,material.GetFloat("_OutlineWidth"));
                Assert.IsFalse(material.IsKeywordEnabled("OUTLINE_ON"));
                Assert.AreEqual(Color.white,b.label.color);
            }
            Assert.GreaterOrEqual(panel.sizeDelta.x*.5f-Mathf.Abs(pos.x)-half.x,15,b.action);
            Assert.GreaterOrEqual(panel.sizeDelta.y*.5f-Mathf.Abs(pos.y)-half.y,15,b.action);
            foreach (var other in menu.buttons)
            {
                var next = (RectTransform)other.rect.parent;
                if (other==b || next.parent!=panel) continue;
                var delta = pos-next.anchoredPosition;
                var gap = new Vector2(Mathf.Abs(delta.x),Mathf.Abs(delta.y))-half-next.sizeDelta*.5f-Vector2.one*2;
                Assert.GreaterOrEqual(Mathf.Max(gap.x,gap.y),14,b.action+" / "+other.action);
            }
        }
    }

    [Test]
    public void LibraryPresentsSevenRotatingModelsWithoutInteractionOrAudioOnTheModels()
    {
        menu.scene.StartCalibration("manual");
        menu.Do("cal_ok");
        menu.Do("equipment");
        menu.Present(false);
        int count=0;
        foreach(var b in menu.buttons)
        {
            if(!b.miniature) continue;
            count++;
            Assert.AreSame(b.rect,b.miniature.parent);
            Assert.IsNotEmpty(b.label.text);
            Assert.IsNotEmpty(b.miniature.GetComponentsInChildren<MeshRenderer>());
            Assert.IsEmpty(b.miniature.GetComponentsInChildren<Collider>());
            Assert.IsEmpty(b.miniature.GetComponentsInChildren<SoundingPart>());
            var before=b.miniature.localRotation;
            b.Spin(.3f);
            Assert.Greater(Quaternion.Angle(before,b.miniature.localRotation),1);
        }
        Assert.AreEqual(7,count);
        menu.Do("support");
        menu.Present(false);
        Assert.IsTrue(menu.supportPanel.activeSelf);
        Assert.IsFalse(menu.equipmentPanel.activeSelf);
    }

    [TestCase("gear:bike","gear:tower",7)]
    [TestCase("task:physics","task:tabletop",2)]
    [TestCase("task:mechanical","task:assembly",2)]
    public void ClapOffersPeerModelsAndSwitchesInPlace(string first,string second,int count)
    {
        var hands=new SimulatedHandSource();
        menu.scene.Hands=hands;
        menu.scene.StartCalibration("manual");
        menu.Do("cal_ok");
        menu.Do(first);
        var size=new Vector2(.95f,1.05f);
        if(menu.scene.ActiveLab is EquipmentLab gear) gear.UseFit(size);
        var before=table.position;
        for(int i=0;i<20;i++) menu.TrainingStep(true,.04f);
        foreach(float span in new[]{.24f,.21f,.14f,.055f,.085f})
        {
            hands.Set(Side.Left,new HandSample{palm=Vector3.left*span*.5f,palmNormal=Vector3.right});
            hands.Set(Side.Right,new HandSample{palm=Vector3.right*span*.5f,palmNormal=Vector3.left});
            menu.TrainingStep(true,.04f);
        }
        Assert.IsTrue(menu.switchBar.gameObject.activeSelf);
        Assert.IsFalse(menu.dockPanel.activeSelf);
        Assert.AreEqual(count,menu.buttons.FindAll(b=>b.rect.gameObject.activeInHierarchy && b.miniature).Count);
        Assert.IsTrue(menu.buttons.Exists(b=>b.action==second && b.rect.gameObject.activeInHierarchy));
        menu.Do(second);
        Assert.IsFalse(menu.ControlsOpen);
        Assert.AreEqual("running",menu.scene.TaskState);
        Assert.AreEqual(before,table.position);
        if(menu.scene.ActiveLab is EquipmentLab next)
        {
            Assert.AreEqual("tower",next.Step);
            Assert.AreEqual(size,next.HandScale);
        }
        else Assert.AreEqual(second.Substring(5),menu.scene.TaskKind);
        menu.scene.StopTask();
    }

    [Test]
    public void TrainingCategoriesReplaceCalibrationAndOpenOneGroupAtATime()
    {
        menu.scene.StartCalibration("manual");
        menu.Present(false);
        Assert.IsTrue(menu.reviewPanel.activeSelf);
        menu.Do("cal_ok");
        menu.Present(false);
        Assert.IsTrue(menu.categories.activeSelf);
        Assert.IsFalse(menu.localPanel.activeSelf || menu.reviewPanel.activeSelf);
        foreach (string group in new[]{"gross","fine","equipment"})
        {
            menu.Do(group);
            menu.Present(false);
            Assert.AreEqual(group=="equipment",menu.equipmentPanel.activeSelf);
            Assert.AreEqual(group=="gross",menu.grossPanel.activeSelf);
            Assert.AreEqual(group=="fine",menu.finePanel.activeSelf);
            Assert.IsFalse(menu.categories.activeSelf);
            menu.Do("categories");
        }
        menu.Do("retry");
        menu.Present(false);
        Assert.IsTrue(menu.localPanel.activeSelf);
    }

    [Test]
    public void GuideFollowsValidSamplesAndResetsOnFlippedHand()
    {
        var hands = new SimulatedHandSource();
        var cal = menu.scene.Calibrator;
        menu.Do("cal_hands");
        HandSample Palm(float x, Vector3 normal) => new HandSample {
            palm = table.TransformPoint(x,.035f,-.18f), palmNormal = normal,
            indexTip = table.TransformPoint(x,.008f,-.09f)
        };
        hands.Set(Side.Left,Palm(-.11f,Vector3.down));
        hands.Set(Side.Right,Palm(.11f,Vector3.down));
        void Step(int n)
        {
            for (int i=0;i<n;i++)
            {
                cal.Tick(hands,.1f);
                menu.Present(false);
                menu.Dock();
            }
        }
        Step(10);
        Assert.IsTrue(menu.grid.gameObject.activeSelf);
        Assert.IsFalse(menu.localPanel.activeSelf);
        Assert.AreEqual(.5f,menu.fill.localScale.x,.001f);
        Assert.IsFalse(Blocked(menu.guidePanel,table.TransformPoint(.11f,0,-.18f)));
        hands.Set(Side.Right,Palm(.11f,Vector3.up));
        Step(1);
        Assert.IsFalse(menu.grid.gameObject.activeSelf);
        Assert.Zero(cal.Progress);
        hands.Set(Side.Right,Palm(.11f,Vector3.down));
        Step(20);
        Assert.AreEqual("review",cal.Stage);
        Assert.AreEqual(table.position.y,cal.Result.position.y,.0001f);
        Assert.AreEqual("100%",menu.percent.text);
    }

    [Test]
    public void HeightSurvivesConfirmationAndCanBeReopenedOrReset()
    {
        var scene = menu.scene;
        scene.StartCalibration("manual");
        float y = table.position.y;
        menu.Do("raise");
        menu.Do("raise");
        menu.Do("lower");
        menu.Do("cal_ok");
        menu.Do("height");
        menu.Present(false);
        Assert.IsTrue(menu.reviewPanel.activeSelf);
        Assert.AreEqual(y+.002f,table.position.y,.0001f);
        for(int i=0;i<40;i++) menu.Do("lower");
        Assert.AreEqual(-50,scene.HeightOffsetMm);
        menu.Do("retry");
        Assert.AreEqual(2,scene.HeightOffsetMm);
        Assert.AreEqual(y+.002f,table.position.y,.0001f);
        menu.Do("zero");
        Assert.AreEqual(y,table.position.y,.0001f);
    }

    [TestCase("left")]
    [TestCase("right")]
    [TestCase("both")]
    public void BubbleSetupReservesVisibleTableSpace(string hand)
    {
        menu.scene.StartCalibration("manual");
        menu.Do("cal_ok");
        menu.Do("task:bubbles");
        menu.Present(false);
        Assert.IsTrue(menu.handPanel.activeSelf);
        menu.Do("hand:"+hand);
        menu.Do("area:size");
        for(int i=0;i<18;i++) { menu.Do("area:right"); menu.Do("area:near"); }
        menu.Present(false);
        Assert.IsTrue(menu.Dock());
        Assert.IsTrue(menu.areaPanel.activeSelf);
        Assert.IsTrue(menu.grid.gameObject.activeSelf);
        menu.Do("area:start");
        if(hand=="both")
        {
            var hands=new SimulatedHandSource();
            menu.scene.Hands=hands;
            Assert.IsTrue(menu.alignPanel.activeSelf);
            float x=table.InverseTransformPoint(menu.grid.transform.position).x-.04f;
            hands.Set(Side.Left,new HandSample{palm=table.TransformPoint(x-.025f,.21f,0),palmNormal=table.right});
            var right=new HandSample{palm=table.TransformPoint(x+.025f,.21f,0),palmNormal=-table.right};
            hands.Set(Side.Right,right);
            for(int i=0;i<20;i++) menu.Align(.1f);
            hands.Lose(Side.Left);
            menu.Align(.1f);
            Assert.AreEqual("3",menu.digit.text);
            hands.Set(Side.Left,new HandSample{palm=table.TransformPoint(x-.025f,.21f,0),palmNormal=table.right});
            for(int i=0;i<29;i++) menu.Align(.1f);
            Assert.AreEqual("idle",menu.scene.TaskState);
            menu.Align(.1f);
            Assert.IsFalse(menu.ControlsOpen);
            Assert.IsFalse(menu.midline.gameObject.activeSelf);
            Assert.AreEqual(-.04f,menu.scene.bubbles.Settings.midlineOffset,.001f);
        }
        var game=menu.scene.bubbles;
        Assert.AreEqual("running",game.State);
        Assert.AreEqual(hand,game.Settings.hand);
        Assert.AreEqual(hand!="left",game.RightCell>=0);
        Assert.AreEqual(hand!="right",game.LeftCell>=0);
        Assert.IsFalse(menu.grid.gameObject.activeSelf);
        Assert.IsFalse(menu.areaPanel.activeSelf);
        Assert.Greater(game.Settings.centerX,0);
        for(int i=0;i<game.Grid.Count;i++)
        {
            var p=table.InverseTransformPoint(game.CellWorld(i));
            Assert.Less(Mathf.Abs(p.x)+game.Settings.diameter*.5f,.45f);
            Assert.Less(Mathf.Abs(p.z)+game.Settings.diameter*.5f,.3f);
        }
        game.Stop();
    }

    bool Blocked(GameObject board, Vector3 target)
    {
        if (!board.activeInHierarchy) return false;
        var rect = (RectTransform)board.transform;
        var a = rect.InverseTransformPoint(eye.position);
        var b = rect.InverseTransformPoint(target);
        if (a.z*b.z>0) return false;
        return rect.rect.Contains(Vector3.Lerp(a,b,a.z/(a.z-b.z)));
    }
    void Hold()=>typeof(StartMenu).GetMethod("Hold",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(menu,null);

    [Test]
    public void MenuIsWorldLockedAndIgnoresHeadMotion()
    {
        menu.Show("main");
        eye.rotation=Quaternion.identity;
        menu.SnapToHead();
        Hold();
        var pose=new Pose(menu.transform.position,menu.transform.rotation);
        eye.position+=new Vector3(.3f,.05f,-.2f);
        eye.rotation=Quaternion.Euler(10,70,0);
        for(int i=0;i<5;i++) Hold();
        Assert.AreEqual(0,Vector3.Distance(pose.position,menu.transform.position),1e-5f);
        Assert.AreEqual(0,Quaternion.Angle(pose.rotation,menu.transform.rotation),1e-3f);
    }

    // The straight view from the eye to the viewfinder (centre and corners) never crosses the scanning panel.
    [Test]
    public void ScanningPanelStepsAsideFromTheViewfinder()
    {
        eye.rotation=Quaternion.Euler(8,0,0);
        menu.Show("connect");
        menu.host.BeginTherapistScan();
        try
        {
            Assert.IsTrue(menu.host.Scanning);
            menu.SnapToHead();
            Hold();
            var corners=new Vector3[4];
            ((RectTransform)menu.connectPanel.transform).GetWorldCorners(corners);
            var plane=new Plane(corners[0],corners[1],corners[2]);
            var finder=eye.position+eye.forward*ScanFinder.Distance;
            float h=ScanFinder.Size*.5f+.03f;
            foreach(var off in new[]{Vector3.zero,new Vector3(h,h,0),new Vector3(-h,h,0),new Vector3(h,-h,0),new Vector3(-h,-h,0)})
            {
                var target=finder+eye.rotation*off;
                var ray=new Ray(eye.position,target-eye.position);
                if(!plane.Raycast(ray,out float d) || d>(target-eye.position).magnitude) continue;
                var hit=menu.connectPanel.transform.InverseTransformPoint(ray.GetPoint(d));
                var rect=((RectTransform)menu.connectPanel.transform).rect;
                Assert.IsFalse(rect.Contains(new Vector2(hit.x,hit.y)),"panel blocks the viewfinder at "+off);
            }
            Assert.Greater(Vector3.Angle(eye.forward,menu.transform.position-eye.position),20,"panel left the centre of view");
        }
        finally { menu.host.CancelTherapistScan(); }
    }

    void Grip(float dt=.02f)=>typeof(StartMenu).GetMethod("Grip",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(menu,new object[]{true,dt});

    [Test]
    public void PanelEdgesCarryTheMenuAndItStaysWhereReleased()
    {
        var hands=new SimulatedHandSource();
        menu.scene.Hands=hands;
        menu.Show("main");
        eye.rotation=Quaternion.identity;
        menu.SnapToHead();
        Hold();
        Assert.IsTrue(menu.PanelRect(out var rect));
        var right=menu.transform.TransformPoint(new Vector3(rect.xMax+5,rect.center.y,0));
        var middle=menu.transform.TransformPoint(rect.center);
        Assert.IsTrue(menu.OnEdge(right));
        Assert.IsFalse(menu.OnEdge(middle),"the panel face is for buttons, not for grabbing");
        void Pinch(Vector3 at,float strength){hands.Set(Side.Right,new HandSample{palm=at+Vector3.back*.06f,pinchPoint=at,indexTip=at,pinch=strength});Grip();}
        // A pinch on the face does nothing.
        Pinch(middle,0);Pinch(middle,1);
        Assert.IsFalse(menu.Dragging);
        Pinch(middle,0);
        // Pinch the edge and carry it 30 cm right and 10 cm up.
        Pinch(right,0);Pinch(right,1);
        Assert.IsTrue(menu.Dragging);
        var move=new Vector3(.3f,.1f,0);
        for(int k=1;k<=10;k++) Pinch(right+move*(k/10f),1);
        Pinch(right+move,0);
        Assert.IsFalse(menu.Dragging);
        Assert.IsTrue(menu.UserPlaced);
        var placed=menu.transform.position;
        Assert.Less(Vector3.Distance(menu.transform.TransformPoint(new Vector3(rect.xMax+5,rect.center.y,0)),right+move),.01f,"grabbed point stays under the fingers");
        eye.rotation=Quaternion.Euler(0,-60,0);
        for(int k=0;k<5;k++) Hold();
        Assert.AreEqual(0,Vector3.Distance(placed,menu.transform.position),1e-5f);
        // Recentering brings it back in front of the eyes.
        menu.SnapToHead();
        Assert.IsFalse(menu.UserPlaced);
    }
}
