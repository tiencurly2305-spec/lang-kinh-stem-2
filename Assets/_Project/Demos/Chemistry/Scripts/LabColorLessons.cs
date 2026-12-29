using UnityEngine;

namespace CardboardXR.Demos.Chemistry
{
    public partial class ChemistryLab
    {
        sealed class ColorStep
        {
            public readonly string Action, Equation, Observation, Fill, Addition;
            public readonly bool Settles, Fades;
            public ColorStep(string action, string equation, string observation, string fill,
                string addition = null, bool settles = false, bool fades = false)
            {
                Action = action;
                Equation = equation;
                Observation = observation;
                Fill = fill;
                Addition = addition;
                Settles = settles;
                Fades = fades;
            }
        }

        sealed class ColorLesson
        {
            public readonly string Title, StartingColor, Solid;
            public readonly string[] Tools, Reagents;
            public readonly ColorStep[] Steps;
            public ColorLesson(string title, string startingColor, string solid,
                string[] tools, string[] reagents, params ColorStep[] steps)
            {
                Title = title;
                StartingColor = startingColor;
                Solid = solid;
                Tools = tools;
                Reagents = reagents;
                Steps = steps;
            }
        }

        static readonly ColorLesson[] ColorLessons =
        {
            new("Phức đồng(II) và amoniac", "#A6D9FD", "#6EC9F5",
                new[] { "Ống nghiệm", "Ống nhỏ giọt" }, new[] { "CuSO₄", "NH₃" },
                new ColorStep("Thêm amoniac", "Cu²⁺ + 2NH₃ + 2H₂O ⇌ Cu(OH)₂ ↓ + 2NH₄⁺",
                    "Xuất hiện kết tủa đồng(II) hiđroxit màu xanh lam nhạt.", "#C9E5F6", "#E2EDF4", settles: true),
                new ColorStep("Thêm amoniac dư", "Cu(OH)₂ + 4NH₃ ⇌ [Cu(NH₃)₄]²⁺ + 2OH⁻",
                    "Kết tủa tan, tạo dung dịch phức màu xanh lam thẫm.", "#163EA9", "#E2EDF4")),
            new("Chuẩn độ sắt(II) bằng thuốc tím", "#E1EED6", "#C388CF",
                new[] { "Bình tam giác", "Buret" }, new[] { "FeSO₄", "H₂SO₄", "KMnO₄" },
                new ColorStep("Nhỏ thuốc tím", "MnO₄⁻ + 5Fe²⁺ + 8H⁺ → Mn²⁺ + 5Fe³⁺ + 4H₂O",
                    "Màu tím biến mất. Trong dung dịch vẫn còn ion Fe²⁺.", "#ECEAD8", "#6F1E9C", fades: true),
                new ColorStep("Nhỏ giọt kế tiếp", "MnO₄⁻ + 5Fe²⁺ + 8H⁺ → Mn²⁺ + 5Fe³⁺ + 4H₂O",
                    "Giọt thuốc tím vẫn mất màu. Mô phỏng đã gần điểm cuối.", "#ECEAD8", "#6F1E9C", fades: true),
                new ColorStep("Nhỏ đến điểm cuối", "Điểm cuối: MnO₄⁻ vừa dư",
                    "Màu hồng nhạt bền xuất hiện khi thuốc tím vừa dư.", "#F3A9CD", "#6F1E9C")),
            new("Kết tủa sắt(III) hiđroxit", "#E8C36D", "#A1482C",
                new[] { "Ống nghiệm", "Ống nhỏ giọt" }, new[] { "FeCl₃", "NaOH" },
                new ColorStep("Thêm natri hiđroxit", "FeCl₃ + 3NaOH → Fe(OH)₃ ↓ + 3NaCl",
                    "Kết tủa Fe(OH)₃ màu nâu đỏ hình thành rồi lắng xuống.", "#E3DDD0", "#E9EDF0", settles: true)),
            new("Tinh bột và iot", "#E8E6CE", "#282350",
                new[] { "Ống nghiệm", "Ống nhỏ giọt", "Cốc thủy tinh" }, new[] { "Tinh bột", "I₂" },
                new ColorStep("Thêm dung dịch iot", "Amylozơ + polyiodua ⇌ Phức màu xanh tím",
                    "Polyiodua nằm trong xoắn amylozơ, tạo màu xanh tím.", "#26206C", "#AB6632"),
                new ColorStep("Làm ấm cách thủy", "Làm ấm: phức màu kém bền",
                    "Màu xanh tím nhạt dần khi đun nóng.", "#CB9B61"),
                new ColorStep("Để nguội mô phỏng", "Để nguội: phức màu hình thành lại",
                    "Màu xanh tím xuất hiện trở lại khi để nguội.", "#26206C")),
            new("Thử protein bằng phản ứng biuret", "#F4E3C8", "#6FABE8",
                new[] { "Ống nghiệm", "Ống nhỏ giọt" }, new[] { "Protein", "Thuốc thử biuret" },
                new ColorStep("Thêm thuốc thử biuret", "Protein + Cu²⁺ trong môi trường kiềm → Phức màu tím",
                    "Ion đồng(II) tạo phức màu tím với các liên kết peptit.", "#852B9E", "#5B9AD9"))
        };

        Transform lessonMenu, colorBench, colorLiquid, colorDrop, nextColorButton, replayColorButton, collectedItems;
        Transform colorTube, colorFlask, colorDropper, colorBuret, colorBath;
        TextMesh colorTitle, colorEquation, colorObservation;
        readonly Transform[] solidGrains = new Transform[16];
        MaterialPropertyBlock colorBlock;
        int colorIndex = -1, colorStepIndex, collectedCount;
        bool menuOpen, animatingColor, sampleReady, titrationAcidified;
        float colorElapsed;
        Color fillBefore, fillAfter;
        float solidBefore;
        const float ColorDuration = 1.65f;

        void BuildLessonMenu()
        {
            lessonMenu = Node("Danh sách thí nghiệm", world, V(0,2.06f,2.97f));
            Box(lessonMenu,Vector3.zero,V(2.87f,1.28f,.05f),Navy);
            Label(lessonMenu,"CHỌN THÍ NGHIỆM",V(0,.49f,-.04f),2.62f,.111f,Amber);
            for (int i = 0; i <= ColorLessons.Length; i++)
            {
                int selected = i - 1;
                var title = selected < 0 ? "Sắt và axit clohiđric" : ColorLessons[selected].Title;
                Button(lessonMenu,title,V(i % 2 == 0 ? -.68f : .68f,.23f-.25f*(i/2),-.05f),1.27f,
                    () => SelectLesson(selected));
            }
            Button(lessonMenu,"Đóng",V(0,-.51f,-.05f),.75f,ToggleLessonMenu,"#344C61");
        }

        void BuildColorBench()
        {
            colorBench = Node("Thí nghiệm màu",world,Vector3.zero);
            var board = Node("Hiện tượng và phương trình",colorBench,V(0,2.34f,3.31f));
            Box(board,Vector3.zero,V(2.72f,.76f,.04f),Navy);
            colorTitle = Label(board,"",V(0,.255f,-.03f),2.54f,.108f,Amber);
            colorEquation = Label(board,"",V(0,.015f,-.03f),2.54f,.10f);
            colorObservation = Label(board,"",V(0,-.226f,-.03f),2.53f,.085f);

            var glass = Node("Dụng cụ trên bàn",colorBench,V(0,1.04f,3.13f));
            colorTube = Node("Ống nghiệm", glass, Vector3.zero);
            Box(colorTube,V(0,.028f,0),V(.086f,.016f,.035f),Glass);
            colorFlask = Node("Bình tam giác", glass, Vector3.zero);
            Box(colorFlask,V(0,.018f,0),V(.22f,.024f,.046f),Glass);
            foreach (var side in new[] { -1, 1 })
            {
                Box(colorTube,V(.042f*side,.16f,0),V(.012f,.27f,.035f),Glass);
                var slope = Box(colorFlask,V(.075f*side,.125f,0),V(.018f,.218f,.048f),Glass);
                slope.localRotation = Quaternion.Euler(0,0,21f*side);
                Box(colorFlask,V(.036f*side,.267f,0),V(.013f,.078f,.048f),Glass);
            }
            colorDropper = Node("Ống nhỏ giọt", glass, V(-.26f,.035f,0));
            Glassware(colorDropper, 2);
            colorBuret = Node("Buret", glass, V(0,.32f,0));
            Glassware(colorBuret, 6);
            colorBath = Node("Cốc cách thủy", glass, V(.30f,.011f,0));
            Box(colorBath,V(0,.02f,.055f),V(.25f,.028f,.13f),Glass);
            foreach (var side in new[] { -1, 1 })
            {
                Box(colorBath,V(.116f*side,.116f,.055f),V(.018f,.20f,.13f),Glass);
                Box(colorBath,V(.076f*side,.084f,.062f),V(.064f,.092f,.07f),"#8ED5EA");
            }
            collectedItems = Node("Hóa chất đã lấy", colorBench, V(0,1.04f,3.10f));
            colorLiquid = Jar(glass,V(0,.105f,-.016f),.068f,.13f,"#DFF0EB");
            colorDrop = Ball(glass,V(0,.44f,-.045f),.029f,White);
            for (int i = 0; i < solidGrains.Length; i++)
                solidGrains[i] = Ball(glass,Vector3.zero,.027f,White);
            nextColorButton = Button(colorBench,"Tiếp tục",V(.74f,1.83f,3.14f),1.28f,UseColorBench);
            replayColorButton = Button(colorBench,"Làm lại",V(.74f,1.83f,3.14f),1.28f,ResetColorLesson);
        }

        void ToggleLessonMenu()
        {
            if (station != Station.Bench) return;
            menuOpen = !menuOpen;
            RefreshLessonMenu();
        }

        void RefreshLessonMenu()
        {
            bool atBench = station == Station.Bench;
            lessonMenu.gameObject.SetActive(atBench && menuOpen);
            startButton.gameObject.SetActive(atBench && !menuOpen && stage != Stage.Micro);
            colorBench.gameObject.SetActive(atBench && !menuOpen && colorIndex >= 0);
            tray.gameObject.SetActive(!menuOpen && stage != Stage.Micro && colorIndex < 0);
            pourButton.gameObject.SetActive(atBench && !menuOpen && stage == Stage.Ready);
            results.gameObject.SetActive(atBench && !menuOpen && stage == Stage.Result);
            SyncLessonContext();
        }

        void SelectLesson(int index)
        {
            ResetLesson();
            colorIndex = index;
            if (index < 0) StartLesson();
            else ResetColorLesson();
            RefreshLessonMenu();
            Prompt();
        }

        void SetBoard(TextMesh label, string text, float width, float height)
        {
            label.text = text;
            Fit(label,width,height);
        }

        void SetSampleColor(Transform item, Color color)
        {
            colorBlock ??= new MaterialPropertyBlock();
            colorBlock.SetColor("_BaseColor",color);
            item.GetComponent<Renderer>().SetPropertyBlock(colorBlock);
        }

        void ResetColorLesson()
        {
            var lesson = ColorLessons[colorIndex];
            colorStepIndex = 0;
            collectedCount = 0;
            sampleReady = false;
            titrationAcidified = false;
            animatingColor = false;
            foreach (Transform item in collectedItems)
            {
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
            }
            colorTube.gameObject.SetActive(false);
            colorFlask.gameObject.SetActive(false);
            colorDropper.gameObject.SetActive(false);
            colorBuret.gameObject.SetActive(false);
            colorBath.gameObject.SetActive(false);
            colorBath.localPosition = V(.30f,.011f,0);
            colorLiquid.gameObject.SetActive(false);
            fillBefore = Hue(lesson.StartingColor);
            SetSampleColor(colorLiquid,fillBefore);
            colorDrop.gameObject.SetActive(false);
            SetGrains(0f,1f);
            SetBoard(colorTitle,lesson.Title,2.54f,.108f);
            SetBoard(colorEquation,"",2.54f,.10f);
            SetBoard(colorObservation,"Lấy dụng cụ và hóa chất ở hai tủ.",2.53f,.085f);
            AdvanceColorButton();
            PromptColorLesson();
        }

        void PromptColorLesson()
        {
            var lesson = ColorLessons[colorIndex];
            var total = lesson.Tools.Length + lesson.Reagents.Length;
            if (collectedCount < total)
            {
                bool tool = collectedCount < lesson.Tools.Length;
                var item = tool ? lesson.Tools[collectedCount] : lesson.Reagents[collectedCount - lesson.Tools.Length];
                var shelf = tool ? "Tủ dụng cụ" : "Tủ hóa chất";
                Say($"Chuẩn bị {collectedCount + 1}/{total} · {shelf}: lấy {item}.");
            }
            else if (station != Station.Bench) Say("Đã lấy đủ. Bấm Về bàn để thực hành.");
            else if (!sampleReady) Say("Đã lấy đủ. Bấm nút bên phải để chuẩn bị mẫu.");
            else if (colorIndex == 1 && !titrationAcidified) Say("Chuẩn bị môi trường axit trước khi chuẩn độ.");
            else if (animatingColor) Say("Quan sát sự thay đổi trên bàn.");
            else if (colorStepIndex < lesson.Steps.Length)
                Say($"Thực hành {colorStepIndex + 1}/{lesson.Steps.Length} · {lesson.Steps[colorStepIndex].Action}.");
            else Say("Hoàn thành. Xem hiện tượng và phương trình trên bảng.");
        }

        void ChooseColorSupply(string id, Station shelf)
        {
            var lesson = ColorLessons[colorIndex];
            if (station != shelf || collectedCount >= lesson.Tools.Length + lesson.Reagents.Length)
            {
                PromptColorLesson();
                return;
            }
            bool needsTool = collectedCount < lesson.Tools.Length;
            int reagentIndex = collectedCount - lesson.Tools.Length;
            string required = needsTool ? lesson.Tools[collectedCount] : lesson.Reagents[reagentIndex];
            if (id != required || shelf != (needsTool ? Station.Tools : Station.Chemicals))
            {
                Say($"Đã chọn {id}. Bước này cần {required}.");
                return;
            }

            if (needsTool)
            {
                var tool = id switch
                {
                    "Ống nghiệm" => colorTube, "Bình tam giác" => colorFlask,
                    "Ống nhỏ giọt" => colorDropper, "Buret" => colorBuret, _ => colorBath
                };
                tool.gameObject.SetActive(true);
            }
            else
            {
                var bottle = Bottle(collectedItems, id, V(.54f + .24f * reagentIndex,0,0), "#548A81");
                bottle.localScale = Vector3.one * .82f;
            }
            collectedCount++;
            AdvanceColorButton();
            PromptColorLesson();
        }

        void AdvanceColorButton()
        {
            var lesson = ColorLessons[colorIndex];
            if (collectedCount < lesson.Tools.Length + lesson.Reagents.Length)
            {
                nextColorButton.gameObject.SetActive(false);
                replayColorButton.gameObject.SetActive(false);
                return;
            }
            var steps = lesson.Steps;
            bool hasNext = colorStepIndex < steps.Length;
            nextColorButton.gameObject.SetActive(hasNext);
            replayColorButton.gameObject.SetActive(!hasNext);
            if (hasNext)
                SetBoard(nextColorButton.GetComponentInChildren<TextMesh>(),
                    !sampleReady ? "Cho mẫu vào dụng cụ" :
                    colorIndex == 1 && !titrationAcidified ? "Axit hóa mẫu" : steps[colorStepIndex].Action,1.23f,.105f);
        }

        void UseColorBench()
        {
            var lesson = ColorLessons[colorIndex];
            if (station != Station.Bench || menuOpen || collectedCount < lesson.Tools.Length + lesson.Reagents.Length) return;
            if (sampleReady)
            {
                if (colorIndex == 1 && !titrationAcidified)
                {
                    titrationAcidified = true;
                    SetBoard(colorObservation,"Mẫu sắt(II) đã ở trong môi trường axit.",2.53f,.085f);
                    AdvanceColorButton();
                    PromptColorLesson();
                    return;
                }
                StartColorStep();
                return;
            }
            sampleReady = true;
            colorLiquid.localPosition = colorIndex == 1 ? V(0,.062f,-.018f) : V(0,.09f,-.009f);
            colorLiquid.localScale = colorIndex == 1 ? V(.16f,.045f,.16f) : V(.054f,.057f,.054f);
            colorLiquid.gameObject.SetActive(true);
            SetBoard(colorObservation,"Mẫu đã sẵn sàng trong dụng cụ quan sát.",2.53f,.085f);
            AdvanceColorButton();
            PromptColorLesson();
        }

        void StartColorStep()
        {
            if (animatingColor || colorIndex < 0 || menuOpen || station != Station.Bench) return;
            var lesson = ColorLessons[colorIndex];
            if (colorStepIndex >= lesson.Steps.Length) return;
            var step = lesson.Steps[colorStepIndex];
            fillAfter = Hue(step.Fill);
            solidBefore = colorStepIndex > 0 && lesson.Steps[colorStepIndex - 1].Settles ? 1f : 0f;
            colorElapsed = 0f;
            animatingColor = true;
            nextColorButton.gameObject.SetActive(false);
            colorDrop.gameObject.SetActive(step.Addition != null);
            if (step.Addition != null) SetSampleColor(colorDrop,Hue(step.Addition));
            SetBoard(colorEquation,step.Equation,2.54f,.10f);
            SetBoard(colorObservation,"Đang quan sát…",2.53f,.085f);
            PromptColorLesson();
        }

        void SetGrains(float amount, float settled)
        {
            for (int i = 0; i < solidGrains.Length; i++)
            {
                var grain = solidGrains[i];
                grain.gameObject.SetActive(amount > .02f);
                if (amount <= .02f) continue;
                SetSampleColor(grain,Hue(ColorLessons[colorIndex].Solid));
                var radius = .008f + i % 3 * .006f;
                var angle = i * 2.4f;
                // Keep the visible grains just in front of the opaque, cutaway sample.
                grain.localPosition = V(Mathf.Sin(angle)*radius,.047f + (i%4)*.006f +
                    (1f-settled)*(.047f+.02f*Mathf.Cos(angle)),-.043f);
                grain.localScale = Vector3.one * (.006f + .002f*(i%3)) * amount;
            }
        }

        void AnimateColorLesson(float dt)
        {
            if (!animatingColor || !colorBench.gameObject.activeInHierarchy) return;
            colorElapsed += dt;
            var step = ColorLessons[colorIndex].Steps[colorStepIndex];
            float t = Mathf.Clamp01(colorElapsed / ColorDuration);
            if (colorIndex == 3 && colorStepIndex > 0)
            {
                var slide = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .42f));
                colorBath.localPosition = V(.30f * (colorStepIndex == 1 ? 1 - slide : slide), .011f, .08f);
            }
            colorDrop.gameObject.SetActive(step.Addition != null && t < .27f);
            colorDrop.localPosition = V(0,Mathf.Lerp(.43f,.12f,Mathf.Clamp01(t/.27f)),-.036f);
            float mix = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.82f,t));
            Color shade = Color.Lerp(fillBefore,fillAfter,mix);
            if (step.Fades) shade = Color.Lerp(shade,Hue(step.Addition),.76f*Mathf.Sin(Mathf.PI*mix));
            SetSampleColor(colorLiquid,shade);
            SetGrains(Mathf.Lerp(solidBefore,step.Settles ? 1f : 0f,mix),mix);
            if (t < 1f) return;
            fillBefore = fillAfter;
            colorStepIndex++;
            animatingColor = false;
            int split = step.Observation.Length > 51 ? step.Observation.LastIndexOf(' ',step.Observation.Length / 2) : -1;
            string observation = split < 0 ? step.Observation :
                step.Observation.Substring(0,split) + "\n" + step.Observation.Substring(split+1);
            SetBoard(colorObservation,observation,2.53f,.175f);
            AdvanceColorButton();
            PromptColorLesson();
        }
    }
}
