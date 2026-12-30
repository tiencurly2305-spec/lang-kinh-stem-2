using System.Collections.Generic;
using UnityEngine;
using CardboardXR.UI;
using CardboardXR.Interaction;
using TMPro;

namespace CardboardXR.Demos
{
    public sealed class PhysicsLesson : LessonPanel
    {
        static readonly Color Electric = new(1f,.52f,.08f);
        static readonly Color Magnetic = new(.13f,.82f,1f);
        static readonly Color Direction = new(.61f,1f,.18f);
        static readonly Color ProtonColor = new Color32(240, 51, 49, 255);
        static readonly Color NeutronColor = new Color32(45, 122, 242, 255);
        static readonly Color ElectronColor = new Color32(172, 179, 188, 255);
        const int WaveSamples = 81;
        const float EmissionTime = 1.55f;
        const float Duration = 4.55f;
        readonly List<Material> materials = new();
        readonly Vector3[] electric = new Vector3[WaveSamples];
        readonly Vector3[] magnetic = new Vector3[WaveSamples];
        readonly LineRenderer[] electricVectors = new LineRenderer[7];
        readonly LineRenderer[] magneticVectors = new LineRenderer[7];
        readonly List<Renderer> protons = new();
        readonly List<Renderer> neutrons = new();
        readonly List<Transform> departing = new();

        static readonly string[] Isotopes = { "Coban-53m", "Urani-238", "Cacbon-14", "Tecneti-99m" };
        static readonly string[] Equations =
        {
            "Co-53m → Fe-52 + p",
            "U-238 → Th-234 + He-4 (α)",
            "C-14 → N-14 + electron + phản neutrino (β⁻)",
            "Tc-99m → Tc-99 + photon (γ)"
        };
        static readonly string[] HalfLives = { "≈ 0,25 giây (toàn phần)", "≈ 4,47 tỉ năm", "≈ 5.730 năm", "≈ 6 giờ" };
        static readonly string[] EmissionLabels =
        {
            "Một proton rời hạt nhân trong nhánh phân rã phát proton.",
            "Hạt α gồm hai proton và hai nơtron.",
            "Một nơtron chuyển thành proton, phát electron và phản neutrino.",
            "Hạt nhân mất năng lượng dưới dạng photon gamma."
        };
        static readonly int[] ProtonCounts = { 27, 92, 6, 43 };
        static readonly int[] NeutronCounts = { 26, 146, 8, 56 };
        const int Fission = 3;
        readonly Transform[] fissionBeads = new Transform[236];
        readonly Vector3[] initial = new Vector3[236];
        readonly Vector3[] final = new Vector3[236];
        readonly M3Button[] tabs = new M3Button[4];
        Transform display, cluster, emitted, secondEmission;
        Vector3 launchPoint;
        LineRenderer eCurve, bCurve;
        Material proton, neutron;
        Renderer transforming;
        [SerializeField] Shader lineShader;
        readonly Dictionary<Material, Material> lineMaterials = new();
        M3Button toggle, variation;
        int section, isotope;
        float time, lastFrame;
        bool running, reversed, emissionShown;
        int waveLengthIndex;
        float WaveLength => .72f + .26f * waveLengthIndex;

        public override void OnDemoEnter(CoreServices core)
        {
            Open(core, "Vật lí · Mô phỏng 3D", "physics", 306);
            AddAura(() => section, AuraCards.Physics, 306);
            var modes = Section("Mô phỏng", 4, 78);
            var controls = Section("Điều khiển", -80, 78);
            tabs[0] = GroupButton(modes, "Phóng xạ", -201, -9, 126, () => Show(0));
            tabs[3] = GroupButton(modes, "Phân hạch", -67, -9, 126, () => Show(Fission));
            tabs[1] = GroupButton(modes, "Đường sức từ", 67, -9, 126, () => Show(1));
            tabs[2] = GroupButton(modes, "Sóng điện từ", 201, -9, 126, () => Show(2));
            toggle = GroupButton(controls, "Chạy", -201, -9, 126, Toggle);
            GroupButton(controls, "Xoay mô hình", -67, -9, 126, () => { if (!Held) display.Rotate(Vector3.up, 35, Space.Self); });
            variation = GroupButton(controls, "Đổi đồng vị", 67, -9, 126, Vary);
            GroupButton(controls, "Đặt lại", 201, -9, 126, () => { if (!Held) { Recenter(); Show(section); } });
            Show(0);
        }

        bool Held => display && Core && Core.HandsI10 && Core.HandsI10.Owns(display);

        void Show(int next)
        {
            if (Held) return;
            if (display != null)
            {
                display.gameObject.SetActive(false);
                Destroy(display.gameObject);
            }
            foreach (var material in materials) Destroy(material);
            materials.Clear();
            lineMaterials.Clear();
            section = next;
            for (int i = 0; i < tabs.Length; i++) tabs[i].Selected = i == next;
            variation.Interactable = next != Fission;
            time = 0;
            running = section == 2;
            display = new GameObject("Minh họa").transform;
            display.SetParent(Stage, false);
            display.localPosition = new Vector3(0,.34f,.05f);
            display.localScale = Vector3.one * 1.5f;
            display.localRotation = Quaternion.Euler(section == 2 ? 10 : 0, section == 2 ? -28 : 0, 0);
            toggle.Interactable = section != 1;
            toggle.Text = running ? "Tạm dừng" : "Chạy";
            variation.Text = section == 1 ? "Đảo cực" : section == 2 ? "Bước sóng" : "Đổi đồng vị";
            if (section == 0) BuildDecay();
            if (section == Fission) BuildFission();
            if (section == 1) BuildField();
            if (section == 2) BuildWave();
            if (section == 1 || section == 2)
            {
                var target = display.gameObject.AddComponent<I10HandTarget>();
                target.AllowDepthMotion = true;
                target.SpatialPermission = () => !Aura;
                target.LabLabel = section == 1 ? "Từ trường" : "Sóng điện từ";
                target.PartLabel = part => part.name;
            }
            NotifyLessonContextChanged();
        }

        void Toggle()
        {
            if (time >= Duration && section == 0) ResetDecay();
            if (time >= Duration && section == Fission) { time = 0; DrawFission(); }
            running = !running;
            toggle.Text = running ? "Tạm dừng" : "Chạy";
        }

        void Vary()
        {
            if (Held) return;
            if (section == 0) isotope = (isotope + 1) % Isotopes.Length;
            if (section == 1) reversed = !reversed;
            if (section == 2) waveLengthIndex = (waveLengthIndex + 1) % 3;
            Show(section);
        }

        Material Paint(Color color)
        {
            var material = Colored(color);
            materials.Add(material);
            return material;
        }

        GameObject Shape(PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.SetParent(display, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            if (section == 1) obj.AddComponent<ScreenHoldTarget>().BeginHold = Vary;
            else Destroy(obj.GetComponent<Collider>());
            if (Ink != null) ModelOutline.Add(obj.GetComponent<MeshFilter>(), Ink, .0016f);
            return obj;
        }

        LineRenderer Line(string name, Material color, int count, float width = .009f)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(display, false);
            var line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            if (lineShader != null && lineShader.isSupported && !lineMaterials.TryGetValue(color, out _))
            {
                var edge = new Material(lineShader);
                edge.SetColor("_BaseColor", color.GetColor("_BaseColor"));
                materials.Add(edge);
                lineMaterials.Add(color, edge);
            }
            line.sharedMaterial = lineMaterials.TryGetValue(color, out var bordered) ? bordered : color;
            line.positionCount = count;
            line.widthMultiplier = width;
            line.numCapVertices = 2;
            if (section == 2 && count == 5)
            {
                var box = obj.AddComponent<BoxCollider>();
                box.size = Vector3.one * .025f;
                obj.AddComponent<ScreenHoldTarget>().BeginHold = Toggle;
            }
            return line;
        }

        static void Arrow(LineRenderer line, Vector3 tail, Vector3 tip, Vector3 side)
        {
            var length = (tip - tail).magnitude;
            line.enabled = length > .012f;
            if (line.TryGetComponent<BoxCollider>(out var shape))
            {
                shape.enabled = line.enabled;
                shape.center = (tail + tip) * .5f;
                var d = tip - tail;
                shape.size = new Vector3(Mathf.Abs(d.x),Mathf.Abs(d.y),Mathf.Abs(d.z)) + Vector3.one*.025f;
            }
            if (!line.enabled) return;
            var back = tip - (tip - tail).normalized * Mathf.Min(.032f, length * .35f);
            var wing = side.normalized * Mathf.Min(.016f, length * .27f);
            line.SetPosition(0, tail);
            line.SetPosition(1, tip);
            line.SetPosition(2, back + wing);
            line.SetPosition(3, tip);
            line.SetPosition(4, back - wing);
        }

        void BuildWave()
        {
            var e = Paint(Electric);
            var b = Paint(Magnetic);
            eCurve = Line("Điện trường E", e, WaveSamples, .012f);
            bCurve = Line("Cảm ứng từ B", b, WaveSamples, .012f);
            Arrow(Line("Chiều truyền", Paint(Direction), 5), new(-.83f,0,0), new(.85f,0,0), Vector3.up);
            for (var i = 0; i < electricVectors.Length; i++)
            {
                electricVectors[i] = Line("Véc tơ E", e, 5, .005f);
                magneticVectors[i] = Line("Véc tơ B", b, 5, .005f);
            }
            float freqHz = 0.38f / Mathf.Max(0.1f, WaveLength);
            Note.text = $"Sóng điện từ · λ = {WaveLength:F2} m · f = {freqHz:F2} Hz · v = 0,38 m/s (mô phỏng). Cam: E (V/m) · Lam: B (T) cùng pha.";
            DrawWave();
        }

        void DrawWave()
        {
            // The phase travels to +X. E is along +Y and B along the direction that gives +X
            // in Unity's plotted coordinates. Both signed amplitudes are measured on the same phase.
            for (var i = 0; i < WaveSamples; i++)
            {
                float x = -.76f + 1.52f * i / (WaveSamples - 1);
                float value = .22f * Mathf.Sin(2 * Mathf.PI * (x - .38f * time) / WaveLength);
                electric[i] = new Vector3(x, value, 0);
                magnetic[i] = new Vector3(x, 0, value);
            }
            eCurve.SetPositions(electric);
            bCurve.SetPositions(magnetic);
            for (var i = 0; i < electricVectors.Length; i++)
            {
                var index = 5 + i * 11;
                var tail = new Vector3(electric[index].x, 0, 0);
                Arrow(electricVectors[i], tail, electric[index], Vector3.right);
                Arrow(magneticVectors[i], tail, magnetic[index], Vector3.right);
            }
        }

        void BuildField()
        {
            // Outside an ideal dipole the field lines obey r = r0 sin²(theta).
            // Stop the curves at the magnet and join through its interior for illustration.
            var north = Paint(ProtonColor);
            var south = Paint(NeutronColor);
            var field = Paint(Direction);
            float sign = reversed ? -1 : 1;
            Shape(PrimitiveType.Cube, "Cực Bắc", new Vector3(0,.085f * sign,0), new(.13f,.17f,.13f), north);
            Shape(PrimitiveType.Cube, "Cực Nam", new Vector3(0,-.085f * sign,0), new(.13f,.17f,.13f), south);
            PoleLabel("N", .085f * sign);
            PoleLabel("S", -.085f * sign);
            var endpoints = new Vector3[61];
            for (var ring = 0; ring < 2; ring++)
            for (var i = 0; i < 8; i++)
            {
                float azimuth = i * Mathf.PI / 4 + ring * Mathf.PI / 8;
                var sideways = new Vector3(Mathf.Cos(azimuth), 0, Mathf.Sin(azimuth));
                for (var j = 0; j < 58; j++)
                {
                    var theta = Mathf.Lerp(.46f, Mathf.PI - .46f, j / 57f);
                    var sine = Mathf.Sin(theta);
                    var radius = (.43f + .18f * ring) * sine * sine;
                    endpoints[j + 1] = radius * (sideways * sine + Vector3.up * (Mathf.Cos(theta) * sign));
                }
                endpoints[0] = Vector3.up * (.17f * sign);
                endpoints[59] = -endpoints[0];
                endpoints[60] = endpoints[0];
                var line = Line("Đường sức từ", field, endpoints.Length, .004f);
                line.SetPositions(endpoints);
                Arrow(Line("Chiều đường sức", field, 5, .007f), endpoints[24], endpoints[27], sideways);
            }
            Note.text = "Đỏ: cực Bắc (N) · Xanh lam: cực Nam (S). Bên ngoài nam châm, đường sức hướng từ Bắc sang Nam.";
        }

        void PoleLabel(string letter, float y)
        {
            foreach (var side in new[] { -1, 1 })
            {
                var label = new GameObject("Kí hiệu cực " + letter).AddComponent<TextMeshPro>();
                label.transform.SetParent(display, false);
                label.transform.SetLocalPositionAndRotation(new Vector3(0, y, side * .067f),
                    Quaternion.Euler(0, side == 1 ? 180 : 0, 0));
                label.transform.localScale = Vector3.one * .025f;
                label.fontSize = 14;
                label.alignment = TextAlignmentOptions.Center;
                label.color = Color.white;
                label.text = letter;
            }
        }

        static List<Vector3> NuclearSites()
        {
            var lattice = new List<Vector3>();
            for (int x = -5; x <= 5; x++)
            for (int y = -5; y <= 5; y++)
            for (int z = -5; z <= 5; z++)
                if (((x + y + z) & 1) == 0) lattice.Add(new Vector3(x,y,z));
            lattice.Sort((a,b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            return lattice;
        }

        void BuildFission()
        {
            var red = Paint(ProtonColor);
            var blue = Paint(NeutronColor);
            var sites = NuclearSites();
            // Distribute both species through each daughter. The last bead is the incoming neutron.
            var members = new[] { new List<int>(), new List<int>() };
            const float spacing = .030f;
            for (int i = 0; i < 236; i++)
            {
                bool positive = i < 235 && (i + 1) * 92 / 235 != i * 92 / 235;
                members[positive ? 1 : 0].Add(i);
                initial[i] = sites[i] * spacing;
                fissionBeads[i] = Bead(display, positive ? "Proton" : "Neutron", initial[i],
                    spacing * 1.38f, positive ? red : blue).transform;
            }
            for (int fragment = 0; fragment < 2; fragment++)
            {
                int mass = fragment == 0 ? 141 : 92;
                int charge = fragment == 0 ? 56 : 36;
                Vector3 offset = fragment == 0 ? new Vector3(-.32f,.09f,0) : new Vector3(.39f,-.08f,0);
                for (int i = 0; i < mass; i++)
                {
                    bool positive = (i + 1) * charge / mass != i * charge / mass;
                    var pool = members[positive ? 1 : 0];
                    int id = pool[pool.Count - 1];
                    pool.RemoveAt(pool.Count - 1);
                    final[id] = offset + sites[i] * spacing;
                }
            }
            var flights = new[] { new Vector3(.63f,.30f,-.04f), new Vector3(-.57f,-.17f,.08f), new Vector3(.08f,.42f,.18f) };
            for (int i = 0; i < flights.Length; i++) final[members[0][i]] = flights[i];
            DrawFission();
        }

        void DrawFission()
        {
            float fraction = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(EmissionTime, Duration, time));
            float approach = Mathf.Clamp01(time / EmissionTime);
            float stretch = .12f * Mathf.Sin(approach * Mathf.PI) * approach;
            for (int i = 0; i < fissionBeads.Length; i++)
            {
                var origin = initial[i];
                if (i == 235) origin = Vector3.Lerp(new Vector3(-.64f,.15f,-.06f), origin, approach);
                else origin = Vector3.Scale(origin, new Vector3(1 + stretch,1 - stretch,1));
                fissionBeads[i].localPosition = Vector3.Lerp(origin, final[i], fraction);
            }
            bool split = time >= EmissionTime;
            if (time == 0 || emissionShown != split)
                Note.text = split ? "Một kênh phân hạch: bari-141 + krypton-92 + 3 nơtron. Đỏ: proton · Lam: nơtron."
                    : "Một nơtron tiến tới hạt nhân urani-235. Bấm Chạy để quan sát phân hạch.";
            emissionShown = split;
        }

        void BuildDecay()
        {
            proton = Paint(ProtonColor);
            neutron = Paint(NeutronColor);
            var particle = Paint(ElectronColor);
            var photon = Paint(new Color(1f,.83f,.15f));
            cluster = new GameObject("Hạt nhân mẹ").transform;
            cluster.SetParent(display, false);
            cluster.localPosition = new Vector3(-.24f,.02f,0);
            emitted = new GameObject("Hạt phát ra").transform;
            emitted.SetParent(display, false);
            secondEmission = null;
            transforming = null;
            protons.Clear();
            neutrons.Clear();
            departing.Clear();

            int count = ProtonCounts[isotope] + NeutronCounts[isotope];
            var lattice = NuclearSites();
            float spacing = count < 20 ? .065f : count < 75 ? .049f : .031f;
            for (int i = 0; i < count; i++)
            {
                bool positive = (i + 1) * ProtonCounts[isotope] / count != i * ProtonCounts[isotope] / count;
                var bead = Bead(cluster, positive ? "Proton" : "Neutron", lattice[i] * spacing,
                    spacing * 1.38f, positive ? proton : neutron);
                (positive ? protons : neutrons).Add(bead);
            }
            Vector3 launch = new Vector3(1,.26f,-.18f).normalized;
            RankForDeparture(protons, launch);
            RankForDeparture(neutrons, launch);
            var from = isotope == 2 ? neutrons[0] : protons[0];
            launchPoint = cluster.localPosition + from.transform.localPosition;
            if (isotope < 2)
            {
                int size = isotope == 0 ? 1 : 4;
                for (int i = 0; i < size; i++)
                {
                    bool positive = i < 2;
                    int index = positive ? i : i - 2;
                    departing.Add((positive ? protons : neutrons)[index].transform);
                    var location = size == 1 ? Vector3.zero :
                        new Vector3((i % 2 - .5f) * .048f,(i / 2 - .5f) * .048f,i % 2 * .024f);
                    Bead(emitted, positive ? "Proton" : "Neutron", location, .061f,
                        positive ? proton : neutron);
                }
            }
            else if (isotope == 2)
            {
                // Start the beta electron beyond the drawn nuclear surface.
                launchPoint = cluster.localPosition + launch * (lattice[count - 1].magnitude * spacing + .045f);
                transforming = neutrons[0];
                Bead(emitted, "Electron", Vector3.zero, .055f, particle);
                secondEmission = new GameObject("Phản neutrino").transform;
                secondEmission.SetParent(display, false);
                Bead(secondEmission, "Phản neutrino", Vector3.zero, .032f, photon);
            }
            else
            {
                var wave = Line("Photon gamma", photon, 27, .012f);
                wave.transform.SetParent(emitted, false);
                for (int i = 0; i < 27; i++)
                    wave.SetPosition(i, new Vector3(.007f * i,.022f * Mathf.Sin(i * .64f),0));
            }
            var path = Line("Quỹ đạo minh họa", Paint(new Color(1f,.85f,.33f)), 2, .008f);
            path.transform.SetParent(emitted, false);
            path.SetPosition(0, -launch * .13f);
            path.SetPosition(1, Vector3.zero);
            ResetDecay();
        }

        Renderer Bead(Transform parent, string name, Vector3 location, float size, Material material)
        {
            var bead = Shape(PrimitiveType.Sphere, name, Vector3.zero, Vector3.one * size, material);
            bead.transform.SetParent(parent, false);
            bead.transform.localPosition = location;
            return bead.GetComponent<Renderer>();
        }

        static void RankForDeparture(List<Renderer> beads, Vector3 launch)
            => beads.Sort((a,b) => Vector3.Dot(b.transform.localPosition,launch)
                .CompareTo(Vector3.Dot(a.transform.localPosition,launch)));

        void ResetDecay()
        {
            time = 0;
            emissionShown = false;
            cluster.localRotation = Quaternion.identity;
            foreach (var nucleon in departing) nucleon.gameObject.SetActive(true);
            if (transforming != null) transforming.sharedMaterial = neutron;
            emitted.gameObject.SetActive(false);
            if (secondEmission != null) secondEmission.gameObject.SetActive(false);
            var legend = isotope == 2 ? "Đỏ: proton · Lam: nơtron · Xám: electron" : "Đỏ: proton · Lam: nơtron";
            Note.text = $"{Isotopes[isotope]} · {Equations[isotope]}\n{legend} · Chu kì bán rã {HalfLives[isotope]}.";
        }

        void DrawDecay()
        {
            float flight = time - EmissionTime;
            if (flight < 0)
            {
                float angle = Mathf.Sin(time / EmissionTime * Mathf.PI) * 29f;
                cluster.localRotation = Quaternion.Euler(angle * .5f, angle, angle * .15f);
                return;
            }
            if (!emissionShown)
            {
                emissionShown = true;
                cluster.localRotation = Quaternion.identity;
                foreach (var nucleon in departing) nucleon.gameObject.SetActive(false);
                if (transforming != null) transforming.sharedMaterial = proton;
                emitted.gameObject.SetActive(true);
                if (secondEmission != null) secondEmission.gameObject.SetActive(true);
                Note.text = $"{Equations[isotope]} · {EmissionLabels[isotope]}\n" +
                    (isotope == 2 ? "Electron màu xám. " : "") + "Hoạt ảnh được làm chậm.";
            }
            emitted.localPosition = launchPoint + new Vector3(.36f,.09f,-.045f) * flight;
            if (secondEmission != null)
                secondEmission.localPosition = launchPoint + new Vector3(.19f,-.094f,.12f) * flight;
        }

        void Update()
        {
            if (Aura || !running || Time.unscaledTime - lastFrame < 1f / 30f) return;
            var delta = Mathf.Min(.10f, Time.unscaledTime - lastFrame);
            lastFrame = Time.unscaledTime;
            if (section == 2)
            {
                time += delta;
                DrawWave();
            }
            else if (section == 0 || section == Fission)
            {
                time = Mathf.Min(Duration, time + delta);
                if (section == Fission) DrawFission();
                else DrawDecay();
                if (time >= Duration)
                {
                    running = false;
                    toggle.Text = "Chạy lại";
                }
            }
        }

        protected override void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            base.OnDestroy();
        }
        public override int AuraTopic => section;
        public override Transform AuraModel => display;
        public override bool AuraExecute(string action, int index)
        {
            if (Aura || Held) return false;
            if (action=="open" && index>=0 && index<4) Show(index);
            else if (action=="rotate") display.Rotate(Vector3.up,35,Space.Self);
            else if ((action=="pause" || action=="play") && section!=1) { if (running != (action=="play")) Toggle(); }
            else if (action=="reset") { Recenter(); Show(section); }
            else return false;
            return true;
        }
    }
}
