using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace CardboardXR.Demos.Chemistry
{
    // Scene root. Positions in the room are in metres; the XR rig always stays under Core's control.
    public partial class ChemistryLab : Demo
    {
        [SerializeField] Font labelFont;
        [SerializeField] Shader surfaceShader;
        [SerializeField] Shader typeShader;
        Material typeMaterial;
        enum Station { Bench, Tools, Chemicals }
        enum Stage { Menu, Tube, Iron, Acid, Ready, Reacting, Result, Micro }

        Transform world, head, guidance;
        Station station;
        Stage stage;
        TextMesh instruction, locationText;
        Transform startButton, pourButton, results, microscope, tray, tube, iron, acid, cap, liquid, stream;
        readonly Transform[] bubbles = new Transform[12];
        Material solution;
        float elapsed;

        public override void OnDemoEnter(CoreServices core)
        {
            i13Core = core;
            Open(core.Head);
            OpenFreeLab();
        }

        public override void OnDemoExit(CoreServices core)
        {
            CancelLabActions();
            if (freeLab) freeLab.gameObject.SetActive(false);
            if (core.HandsI10) core.HandsI10.SetLabMode(false);
        }

        void Open(Transform eye)
        {
            if (world != null) return;
            head = eye;
            typeMaterial = new Material(typeShader);
            RefreshAtlas(labelFont);
            Font.textureRebuilt += RefreshAtlas;
            world = Node("Phòng thực hành", transform, Vector3.zero);
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude > .001f)
                world.rotation = Quaternion.LookRotation(forward);
            world.position = head.position - world.rotation * V(0f, 1.60f, .95f);
            Stock();
            BuildBench();
            BuildLessonMenu();
            BuildColorBench();
            BuildMicroscope();
            BuildGuidance();
            ChangeStation(Station.Bench);
            ResetLesson();
        }

        RectTransform aura;

        void ReviewLesson()
        {
            if (aura) return;
            if (menuOpen || (stage == Stage.Menu && colorIndex < 0))
            {
                Say("Chọn một thí nghiệm rồi mở AURA.");
                return;
            }
            aura = AuraCards.ShowChemistry(transform, colorIndex, () => {
                aura = null;
                world.gameObject.SetActive(true);
            });
            I13Panel.EnableDrag(aura, i13Core);
            WorldUi.PlaceInFront(aura, head, 1.75f, 0, 0);
            world.gameObject.SetActive(false);
        }

        void BuildGuidance()
        {
            guidance = Node("Bảng hướng dẫn", world, Vector3.zero);
            Box(guidance,V(0,2.93f,3.5f),V(2.66f,.47f,.045f),Navy);
            var subject = WorldUi.Panel("Biểu tượng Hóa học", guidance, new Vector2(62, 62), 2.6f, Color.clear);
            subject.localPosition = V(-1.12f,3.055f,3.454f);
            LessonPanel.SubjectIcon(subject, "chemistry", Vector2.zero, 60);
            locationText = Label(guidance,"BÀN THỰC HÀNH",V(0,3.05f,3.463f),2.5f,.085f,Amber);
            instruction = Label(guidance,"Chọn bài học",V(0,2.86f,3.46f),2.52f,.18f);
            Button(guidance,"AURA",V(.99f,3.05f,3.39f),.55f,ReviewLesson);
            Button(guidance,"Hóa MR tự do",V(0,2.53f,3.39f),1.2f,OpenFreeLab);
            Button(guidance,"Tủ dụng cụ",V(-.90f,.57f,2.74f),.83f,()=>ChangeStation(Station.Tools));
            Button(guidance,"Về bàn",V(0,.57f,2.74f),.77f,()=>ChangeStation(Station.Bench));
            Button(guidance,"Tủ hóa chất",V(.90f,.57f,2.74f),.83f,()=>ChangeStation(Station.Chemicals));
        }

        void ChangeStation(Station next)
        {
            if (stage == Stage.Micro && next != Station.Bench) CloseMicro();
            station = next;
            if (next != Station.Bench) menuOpen = false;
            float x = next == Station.Tools ? -3.35f : next == Station.Chemicals ? 3.35f : 0;
            // Stations stay anchored in the room. Only the instruction panel changes.
            guidance.localPosition = V(x,0,0);
            locationText.text = next == Station.Tools ? "TỦ DỤNG CỤ" :
                next == Station.Chemicals ? "TỦ HÓA CHẤT" : "BÀN THỰC HÀNH";
            Fit(locationText,2.5f,.085f);
            RefreshLessonMenu();
            Prompt();
        }

        void Say(string text)
        {
            instruction.text = text;
            Fit(instruction,2.52f,.18f);
        }

        void Prompt()
        {
            if (colorIndex >= 0)
            {
                PromptColorLesson();
                return;
            }
            switch(stage)
            {
                case Stage.Menu: Say("Bấm Chọn thí nghiệm để mở danh sách."); break;
                case Stage.Tube: Say("1/4 · Đến tủ dụng cụ. Chọn ống nghiệm."); break;
                case Stage.Iron: Say("2/4 · Đến tủ hóa chất. Chọn sắt (Fe)."); break;
                case Stage.Acid: Say("3/4 · Chọn lọ axit clohiđric (HCl)."); break;
                case Stage.Ready: Say("4/4 · Về bàn. Chọn Rót HCl vào ống nghiệm."); break;
                case Stage.Reacting: Say("Quan sát mặt sắt và màu dung dịch."); break;
                case Stage.Result: Say("Sắt tan dần, H₂ thoát ra. Muốn xem các hạt?"); break;
                case Stage.Micro: Say("Mô hình hạt · Bấm Bước tiếp để theo dõi."); break;
            }
        }

        void ResetLesson()
        {
            stage = Stage.Menu;
            colorIndex = -1;
            menuOpen = false;
            animatingColor = false;
            elapsed = 0;
            tube.gameObject.SetActive(false);
            iron.gameObject.SetActive(false);
            acid.gameObject.SetActive(false);
            liquid.gameObject.SetActive(false);
            stream.gameObject.SetActive(false);
            foreach (var b in bubbles) b.gameObject.SetActive(false);
            iron.localScale = Vector3.one;
            acid.SetLocalPositionAndRotation(V(.52f,1.04f,3.12f),Quaternion.identity);
            RefreshLessonMenu();
            microscope.gameObject.SetActive(false);
            tray.gameObject.SetActive(true);
            Prompt();
        }

        void StartLesson()
        {
            if (stage != Stage.Menu) return;
            stage = Stage.Tube;
            Prompt();
        }

        void Choose(string id, Station shelf)
        {
            if (colorIndex >= 0)
            {
                ChooseColorSupply(id, shelf);
                return;
            }
            if (stage == Stage.Menu && station == shelf) {
                int index=System.Array.IndexOf(Chemicals,id);
                string name=index<0?id:ChemicalNames[index]+" ("+id+")";
                Say(name+". Về bàn để chọn bài thực hành.");
                return;
            }
            if (station != shelf) { Say("Đến đúng tủ bằng các nút phía dưới."); return; }
            if (stage == Stage.Tube && id == "Ống nghiệm") {
                tube.gameObject.SetActive(true);
                stage = Stage.Iron;
            } else if (stage == Stage.Iron && id == "Fe") {
                iron.gameObject.SetActive(true);
                stage = Stage.Acid;
            } else if (stage == Stage.Acid && id == "HCl") {
                acid.gameObject.SetActive(true);
                pourButton.gameObject.SetActive(station == Station.Bench);
                stage = Stage.Ready;
            } else {
                if (stage == Stage.Tube || stage == Stage.Iron || stage == Stage.Acid) {
                    string needed = stage == Stage.Tube ? "ống nghiệm" : stage == Stage.Iron ? "sắt (Fe)" : "axit clohiđric (HCl)";
                    Say("Đã nhìn: " + id + ". Bước này cần " + needed + ".");
                } else Prompt();
                return;
            }
            Prompt();
        }

        void BuildBench()
        {
            Box(world,V(0,.96f,3.32f),V(2.80f,.12f,.94f),Navy);
            foreach (var x in new[]{-1.24f,1.24f})
                Box(world,V(x,.46f,3.38f),V(.12f,.92f,.75f),Wood);
            tray = Node("Thí nghiệm",world,Vector3.zero);
            Box(tray,V(0,1.029f,3.15f),V(1.42f,.018f,.46f),"#D5CDB9");
            tube = Node("Ống nghiệm · hình cắt",tray,V(-.15f,1.045f,3.13f));
            Box(tube,V(0,.025f,0),V(.50f,.05f,.33f),Teal);
            Box(tube,V(.20f,.27f,.07f),V(.033f,.53f,.04f),Navy);
            Box(tube,V(.12f,.46f,.07f),V(.20f,.03f,.045f),Navy);
            foreach(float edge in new[]{-.095f,.095f})
                Box(tube,V(edge,.30f,0),V(.017f,.44f,.035f),Glass);
            Box(tube,V(0,.075f,0),V(.188f,.022f,.038f),Glass);
            foreach(float edge in new[]{-.103f,.103f})
                Box(tube,V(edge,.53f,0),V(.04f,.02f,.05f),White);

            liquid = Jar(tube,V(0,.18f,.035f),.17f,.17f,"#B1DDE0");
            solution = new Material(Paint("#B1DDE0"));
            liquid.GetComponent<Renderer>().sharedMaterial = solution;
            iron = Node("Mẩu sắt",tube,V(0,.102f,-.054f));
            Box(iron,V(-.026f,.018f,0),V(.061f,.050f,.046f),"#526168");
            Box(iron,V(.033f,.015f,0),V(.054f,.032f,.046f),"#65777B");
            acid = Bottle(tray,"HCl",V(.52f,1.04f,3.12f),"#B66F39");
            cap = acid.Find("Nắp");
            stream = Jar(tray,V(-.15f,1.53f,3.13f),.017f,.24f,Glass);
            for (var i=0;i<bubbles.Length;i++)
                bubbles[i] = Ball(tube,Vector3.zero,.022f,"#DAF9FB");
            startButton = Button(world,"Chọn thí nghiệm",V(-.74f,1.83f,3.13f),1.28f,ToggleLessonMenu);
            pourButton = Button(world,"Rót HCl vào ống nghiệm",V(.74f,1.83f,3.17f),1.28f,BeginReaction);
            results = Node("Kết quả",world,V(0,2.14f,3.30f));
            Box(results,V(0,0,0),V(2.55f,.56f,.045f),Navy);
            Label(results,"Fe + 2HCl → FeCl₂ + H₂ ↑",V(0,.14f,-.032f),2.38f,.115f);
            Label(results,"Dung dịch sắt(II) clorua có màu lục nhạt.",V(0,-.035f,-.032f),2.35f,.08f);
            Button(results,"Xem vi mô",V(-.6f,-.32f,-.04f),1.1f,StartMicro);
            Button(results,"Làm lại",V(.60f,-.32f,-.04f),1.1f,ResetLesson);
        }

        void BeginReaction()
        {
            if (stage != Stage.Ready || station != Station.Bench) return;
            stage = Stage.Reacting;
            elapsed = 0;
            pourButton.gameObject.SetActive(false);
            Prompt();
        }

        void RunReaction(float t)
        {
            var rest = V(.52f,1.04f,3.12f);
            var tipped = V(.20f,1.69f,3.13f);
            float tilt = Mathf.SmoothStep(0,1,Mathf.Clamp01(t/.85f)) *
                (1-Mathf.SmoothStep(0,1,Mathf.Clamp01((t-2.3f)/.9f)));
            acid.SetLocalPositionAndRotation(Vector3.Lerp(rest,tipped,tilt),Quaternion.Euler(0,0,92*tilt));
            cap.gameObject.SetActive(t < .15f || t > 3.3f);
            stream.gameObject.SetActive(t >= .85f && t < 2.3f);
            stream.localPosition = V(-.143f,1.58f,3.13f);
            stream.localScale = V(.017f,.108f,.017f);
            float fill = Mathf.Clamp01((t-.85f)/1.48f);
            float change = Mathf.Clamp01((t-1.15f)/5.25f);
            liquid.gameObject.SetActive(fill>.001f);
            liquid.localPosition = V(0,.085f+.12f*fill,.035f);
            liquid.localScale = V(.17f,.12f*fill,.17f);
            solution.SetColor("_BaseColor",Color.Lerp(Hue("#BDDFE3"),Hue("#AADEB6"),change));
            iron.localScale = Vector3.one*(1-change);
            for (int i=0;i<bubbles.Length;i++)
            {
                float age = (t-1.15f)*.94f - i/(float)bubbles.Length;
                bool visible = age>=0 && t < 6.3f+i*.06f;
                bubbles[i].gameObject.SetActive(visible);
                if (!visible) continue;
                float phase = Mathf.Repeat(age,1);
                bubbles[i].localPosition = V(.048f*Mathf.Sin(i*2.7f+phase*3),.12f+phase*.48f,-.074f);
                bubbles[i].localScale = Vector3.one*(.012f+phase*.022f);
            }
            if (t < 7.2f) return;
            stage = Stage.Result;
            RefreshLessonMenu();
            Prompt();
        }

        void Update()
        {
            if (aura) return;
            if (FreeLabActive) { UpdateFreeLab(); return; }
#if UNITY_EDITOR
            PreviewInput();
#endif
            if (colorIndex >= 0) AnimateColorLesson(Time.deltaTime);
            if (menuOpen) return;
            if (stage == Stage.Reacting) {
                elapsed += Time.deltaTime;
                RunReaction(elapsed);
            } else if (stage == Stage.Micro) AdvanceAnimation(Time.deltaTime);
        }

#if UNITY_EDITOR
        Camera preview;
        void Start()
        {
            // Opening this scene directly in the editor lets teachers test it with a mouse.
            if (CoreServices.Instance != null || world != null) return;
            preview = Node("Camera xem thử",transform,Vector3.zero).gameObject.AddComponent<Camera>();
            preview.fieldOfView=77;
            Open(preview.transform);
        }
        void PreviewInput()
        {
            if (!preview || Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            var ray=preview.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray,out var hit,20) && hit.collider.TryGetComponent<LabTarget>(out var target))
                target.Click?.Invoke();
        }
#endif
        void RefreshAtlas(Font changed)
        {
            if (changed == labelFont && typeMaterial != null) typeMaterial.mainTexture = labelFont.material.mainTexture;
        }

        void OnDestroy()
        {
            if (freeLab) Destroy(freeLab.gameObject);
            Font.textureRebuilt -= RefreshAtlas;
            if (typeMaterial != null) Destroy(typeMaterial);
            if (solution != null) Destroy(solution);
            foreach (var mesh in vesselMeshes) Destroy(mesh);
            foreach (var material in materials.Values) Destroy(material);
            materials.Clear();
        }
        LessonView freePanel = LessonView.LabOverview;
        LessonView lastView;
        int lastTopic = -1;

        public override int AuraTopic => FreeLabActive || menuOpen || (stage == Stage.Menu && colorIndex < 0)
            ? -1 : colorIndex + 11;

        public override LessonView CurrentLessonView => FreeLabActive ? freePanel : station switch
        {
            Station.Tools => LessonView.LabTools,
            Station.Chemicals => LessonView.LabChemicals,
            _ when stage == Stage.Micro => LessonView.LabMicroscope,
            _ when AuraTopic >= 0 => LessonView.LabExperiment,
            _ => LessonView.LabOverview
        };

        void SyncLessonContext()
        {
            var view = CurrentLessonView;
            int topic = AuraTopic;
            if (view == lastView && topic == lastTopic) return;
            lastView = view;
            lastTopic = topic;
            NotifyLessonContextChanged();
        }

        public override bool AuraControlsAvailable => world != null;
        public override bool AuraOpenTools()
        {
            if (!world || stage == Stage.Reacting || aura) return false;
            if (FreeLabActive) OpenFreeShelf(0);
            else ChangeStation(Station.Tools);
            return true;
        }
        public override bool AuraExecute(string action,int index)
        {
            if (FreeLabActive || aura || action!="open" || index<10 || index>15) return false;
            SelectLesson(index-11);
            return true;
        }
    }
}
