using System;
using System.Collections.Generic;
using CardboardXR.Interaction;
using UnityEngine;
using static CardboardXR.Demos.I10StudyMath;

namespace CardboardXR.Demos
{
    // Mounted on the existing gallery model. MR-01 owns routes and parameter controls.
    [DisallowMultipleComponent]
    internal sealed class I10StudyModel : MonoBehaviour
    {
        static readonly string[] Gallery = { "MR01_Phys_TriplePendulum", "MR01_Math_OxyzAxes",
            "MR01_Math_CubeCrossSection", "MathFunctionGraph", "Grap_phys_optics_bench_lenses_prism",
            "Grap_phys_transformer_separable_coils", "Grap_phys_dc_motor_separable" };
        static readonly string[] Geography = { "Grap_geo_solar_system_orrery_separable", "Grap_geo_earth_layers_globe",
            "Grap_geo_tectonic_subduction_plates", "Grap_geo_stratovolcano_cross_section",
            "Grap_geo_geological_strata_layers_separable" };

        internal static void BindGallery(Transform root, string scope)
        {
            var name = root.name.Replace("(Clone)", "").Trim();
            int index = Array.IndexOf(scope == "geography" ? Geography : Gallery, name);
            if (scope == "geography" && name.StartsWith("GeoModel_", StringComparison.Ordinal) &&
                int.TryParse(name.Substring(9), out int fallback)) index = fallback;
            if (index >= 0) Bind(root, scope, index);
        }

        internal static I10StudyModel Bind(Transform root, string scope, int index)
        {
            if (!root || index < 0 || !(scope switch {
                "geography" => index < 5, "math" => index >= 1 && index <= 3,
                "physics" => index == 0 || index >= 4 && index <= 6, _ => false })) return null;
            if (root.TryGetComponent<I10StudyModel>(out var bound)) return bound;
            var model = root.gameObject.AddComponent<I10StudyModel>();
            model.Mount(scope, index);
            return model;
        }

        readonly Dictionary<Transform, string> names = new();
        readonly Dictionary<Transform, (Vector3 pos, Quaternion rot, Vector3 scale)> starts = new();
        readonly List<LineRenderer> grid = new();
        static readonly Color Blue = new(.09f, .65f, .97f);
        static readonly Color Amber = new(1f, .53f, .09f);
        MaterialPropertyBlock block;
        Material material;
        Transform stage, selected, dieA, dieB, coin, vector, nodeA, nodeB, rig, support;
        LineRenderer wire, trace;
        I10HandTarget owner;
        string subject;
        int item, experiment, lastReading;
        float a = 1, b, c, seconds, nextPlot;
        bool surface, paused;
        string reading;
        internal string Reading => reading;
        internal Transform Selection => selected;

        void Remember(Transform t) => starts[t] = (t.localPosition, t.localRotation, t.localScale);

        void Mount(string scope, int index)
        {
            subject = scope;
            item = index;
            block = new MaterialPropertyBlock();
            material = Resources.Load<Material>("I13/UrpPracticeLit");
            owner = GetComponent<I10HandTarget>() ?? gameObject.AddComponent<I10HandTarget>();
            owner.AllowDepthMotion = true;
            owner.LabLabel = GetComponent<I10ClassroomContent>()?.PublicTitle ?? name;
            owner.PartLabel = t => names.TryGetValue(t, out var label) ? label : owner.LabLabel;
            Remember(transform);
            var meshes = GetComponentsInChildren<MeshRenderer>();
            var bounds = new Bounds(transform.position, Vector3.zero);
            if (meshes.Length > 0) bounds = meshes[0].bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);
            if (scope == "geography")
            {
                BindGeography(meshes);
                Parameters(50f, 15f, 0);
                return;
            }
            // Local units on the supplemental model start in metres, then follow the
            // same root when both hands translate, rotate, scale or reset the lesson.
            stage = new GameObject("Thực hành").transform;
            stage.SetParent(transform, false);
            stage.localScale = Vector3.one / Mathf.Max(.0001f, Mathf.Abs(transform.lossyScale.x));
            stage.position = bounds.center + transform.right * .33f;
            if (scope == "physics") { BuildExperiment(); return; }
            if (item == 2) { BuildChance(); BuildSection(); }
            if (item == 1)
            {
                wire = Line(stage, "OM", 2, Blue);
                vector = Piece(stage, "Điểm M", PrimitiveType.Sphere, Vector3.zero, Vector3.one * .045f, Amber);
                Selectable(vector, "Điểm M", () => Parameters(a >= 5 ? 1 : a + 1, b, c));
                Parameters(3, 4, 0);
            }
            if (item == 3)
            {
                wire = transform.Find("ParabolaCurve")?.GetComponent<LineRenderer>();
                var toggle = Piece(stage, "2D ↔ 3D", PrimitiveType.Cube, Vector3.zero, Vector3.one * .052f, Blue);
                Selectable(toggle, "Đồ thị 2D ↔ 3D", () => { surface = !surface; ShowSurface(); });
            }
        }

        internal void SetSimulationVisible(bool visible)
        {
            if(stage && stage.gameObject.activeSelf != visible) stage.gameObject.SetActive(visible);
        }

        internal void Parameters(float first, float second, float third)
        {
            if (!float.IsFinite(first) || !float.IsFinite(second) || !float.IsFinite(third)) return;
            a = first; b = second; c = third;
            if (subject == "geography")
            {
                if (item == 2)
                {
                    var arrival = Seismic(a, b);
                    reading = $"P {arrival.p:F2} s · S {arrival.s:F2} s";
                    owner.LabLabel = reading;
                }
                return;
            }
            if (subject == "physics") { seconds = nextPlot = 0; DrawExperiment(); return; }
            if (item == 3) DrawGraph();
            if (item == 1)
            {
                var v = new Vector3(a, b, c);
                vector.localPosition = v * (.16f / Mathf.Max(5f, v.magnitude));
                wire.SetPosition(0, Vector3.zero);
                wire.SetPosition(1, vector.localPosition);
                names[vector] = reading = $"OM = ({a:G3}, {b:G3}, {c:G3}) · |OM| = {v.magnitude:G4}";
            }
        }

        internal void ResetPose()
        {
            selected = null;
            seconds = nextPlot = 0;
            paused = false;
            foreach (var pair in starts)
            {
                if (!pair.Key) continue;
                var home = pair.Value;
                pair.Key.SetLocalPositionAndRotation(home.pos, home.rot);
                pair.Key.localScale = home.scale;
            }
            if (subject == "physics") DrawExperiment();
            if (dieA)
            {
                rolling=false;
                Array.Clear(sumCounts,0,sumCounts.Length);
                throws=0;
                ReadDice();
            }
        }

        void Selectable(Transform t, string label, Action action)
        {
            names[t] = label;
            var hold = t.GetComponent<ScreenHoldTarget>() ?? t.gameObject.AddComponent<ScreenHoldTarget>();
            if (hold.BeginHold == null) hold.BeginHold = () => { if (isActiveAndEnabled && owner.SpatiallyReady) action(); };
        }

        static string GeoName(string key)
        {
            string[] planets = { "Sao Thủy", "Sao Kim", "Trái Đất", "Sao Hỏa", "Sao Mộc", "Sao Thổ", "Sao Thiên Vương", "Sao Hải Vương" };
            if (key.StartsWith("Planet_") && key.Length >= 9 && int.TryParse(key.Substring(7, 2), out int n) && n >= 1 && n <= 8)
                return key.EndsWith("Ring") ? "Vành đai Sao Thổ" : planets[n - 1];
            return key switch {
                "Sun_Star" => "Mặt Trời", "Earth_Crust_Main" => "Vỏ Trái Đất", "Earth_Crust_DetachableWedge" => "Lát cắt vỏ",
                "Earth_InnerCore" => "Nhân trong", "Earth_OuterCore" => "Nhân ngoài", "Earth_Mantle" => "Manti",
                "Stratovolcano_DetachableHalf" => "Mặt cắt núi lửa", "Stratovolcano_MainHalf" => "Sườn núi lửa",
                "Volcano_MainConduit" => "Ống dẫn magma", "Volcano_MagmaChamber" => "Buồng magma",
                "Stratum_01_BedrockGranite" => "Đá gốc granit", "Stratum_02_Limestone" => "Đá vôi",
                "Stratum_03_Sandstone" => "Đá cát kết", "Stratum_04_ShaleFossilBed" => "Đá phiến chứa hóa thạch",
                "Stratum_05_TopsoilAlluvium" => "Đất mặt", "Oceanic_SubductingPlate" => "Mảng đại dương",
                "Continental_OverridingPlate" => "Mảng lục địa", "Asthenosphere_MantleBase" => "Quyển mềm",
                "Subduction_MagmaConduit" => "Đường dẫn magma", _ => key.Replace('_', ' ')
            };
        }

        void BindGeography(MeshRenderer[] meshes)
        {
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            foreach (var mesh in meshes)
            {
                if (!mesh.enabled || mesh.name.StartsWith("Orbit_") ||
                    !mesh.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var t = mesh.transform;
                // A moving hierarchy must never receive a non-convex mesh collider.
                var geo = filter.sharedMesh;
                long indices=0;
                for (int part=0;part<geo.subMeshCount;part++) indices+=geo.GetIndexCount(part);
                if (indices>12000 || !geo.isReadable || t.GetComponentInParent<Rigidbody>())
                {
                    var proxy=t.gameObject.AddComponent<BoxCollider>();
                    proxy.center=geo.bounds.center;
                    proxy.size=Vector3.Max(geo.bounds.size,Vector3.one*.0001f);
                }
                else t.gameObject.AddComponent<MeshCollider>().sharedMesh=geo;
                Remember(t);
                Selectable(t, GeoName(t.name), () =>
                {
                    selected = selected == t ? null : t;
                    reading = names[t];
                    if (item == 2)
                    {
                        var arrival = Seismic(a,b);
                        names[t] = $"{GeoName(t.name)} · P {arrival.p:F1} s · S {arrival.s:F1} s";
                    }
                    // Expose inner structure without changing the identity of any other piece.
                    if (item == 1 || item == 3 || item == 4)
                    {
                        var at = starts[t].pos;
                        if ((t.localPosition - at).sqrMagnitude > 1e-8f) t.localPosition = at;
                        else t.position += transform.right * .09f;
                    }
                });
            }
            owner.IsLoosePart = t => selected && t == selected;
        }

        Transform Piece(Transform parent, string label, PrimitiveType type, Vector3 at, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = label;
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            t.localScale = size;
            var renderer = go.GetComponent<Renderer>();
            if (material) renderer.sharedMaterial = material;
            block.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(block);
            return t;
        }

        LineRenderer Line(Transform parent, string label, int count, Color color)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.positionCount = count;
            line.widthMultiplier = .003f;
            if (material) line.sharedMaterial = material;
            block.SetColor("_BaseColor", color);
            line.SetPropertyBlock(block);
            return line;
        }

        void DrawGraph()
        {
            if (!wire) return;
            reading = $"y(1) = {Height(a,b,c,1):G5} · y(2) = {Height(a,b,c,2):G5}";
            owner.LabLabel = reading;
            double max = 1;
            for (int i = 0; i < wire.positionCount; i++)
                max = Math.Max(max, Math.Abs(Height(a,b,c,i * 4d / (wire.positionCount - 1) - 2)));
            for (int i = 0; i < wire.positionCount; i++)
            {
                double x = i * 4d / (wire.positionCount - 1) - 2;
                wire.SetPosition(i, new Vector3((float)x * .125f,(float)(Height(a,b,c,x)/max*.21),-.004f));
            }
            ShowSurface();
        }

        Vector3 firstSample, midSample, lastSample;
        void ShowSurface()
        {
            if (!wire || wire.positionCount < 3) return;
            wire.enabled = !surface;
            if (surface && grid.Count == 0)
                for (int i = 0; i < 18; i++) grid.Add(Line(transform, "Lưới đồ thị", 33, Blue));
            foreach (var curve in grid) curve.enabled = surface;
            if (!surface) return;
            // Sample the existing MR-01 curve, including its zoom and normalization.
            // The centre slice of z=0 must coincide exactly with the live 2D plot.
            firstSample = wire.GetPosition(0);
            midSample = wire.GetPosition(wire.positionCount/2);
            lastSample = wire.GetPosition(wire.positionCount-1);
            float quadratic = (firstSample.y + lastSample.y)*.5f - midSample.y;
            float linear = (lastSample.y - firstSample.y)*.5f;
            Vector3 Plot(float u, float v) => new(lastSample.x*u,
                quadratic*(u*u + v*v) + linear*u + midSample.y, lastSample.x*v + midSample.z);
            for (int i = 0; i < grid.Count; i++)
                for (int k = 0; k < 33; k++)
                {
                    float x = k / 16f - 1, z = i % 9 * .25f - 1;
                    grid[i].SetPosition(k, i < 9 ? Plot(x,z) : Plot(z,x));
                }
        }

        static readonly Vector3[] Faces = { Vector3.up, Vector3.right, Vector3.forward,
            Vector3.back, Vector3.left, Vector3.down };

        Transform Die(float x)
        {
            var die = Piece(stage,"Xúc xắc",PrimitiveType.Cube,new Vector3(x,.05f,0),Vector3.one*.065f, Color.white);
            for (int n = 1; n <= 6; n++)
            {
                var orientation = Quaternion.FromToRotation(Vector3.forward, Faces[n-1]);
                void Pip(float u, float v)
                {
                    var dot = Piece(die,"Chấm",PrimitiveType.Sphere,orientation * new Vector3(u,v,.494f),
                        Vector3.one * .14f,n == 1 ? Color.red : Color.black);
                    dot.GetComponent<Collider>().enabled = false;
                }
                if ((n & 1) != 0) Pip(0,0);
                if (n >= 2) { Pip(-.27f,-.27f); Pip(.27f,.27f); }
                if (n >= 4) { Pip(.27f,-.27f); Pip(-.27f,.27f); }
                if (n == 6) { Pip(-.27f,0); Pip(.27f,0); }
            }
            Remember(die);
            Selectable(die, "Gieo xúc xắc", Roll);
            return die;
        }

        static int Face(Transform die)
        {
            var up = Quaternion.Inverse(die.localRotation)*Vector3.up;
            return UpFace(up.x, up.y, up.z);
        }

        // Two separate lanes on the movable tray. Integrate height and angular
        // velocity locally so the lesson works at any gallery scale or orientation.
        struct ThrowState
        {
            public float velocity,height,spin;
            public Vector3 axis;
            public Quaternion rest;
            public bool resting;
        }
        ThrowState firstThrow,secondThrow;
        bool rolling;
        readonly int[] sumCounts=new int[13];
        int throws;
        static ThrowState Launch() => new ThrowState {
            velocity=UnityEngine.Random.Range(.92f,1.24f),spin=UnityEngine.Random.Range(610f,1260f),
            axis=UnityEngine.Random.onUnitSphere };
        void Roll()
        {
            if(rolling)return;
            firstThrow=Launch();secondThrow=Launch();rolling=true;
            names[dieA]=names[dieB]=reading="Đang gieo…";
        }
        static bool StepThrow(Transform die,ref ThrowState state,float dt)
        {
            if (!state.resting)
            {
                state.velocity-=9.81f*dt;
                state.height+=state.velocity*dt;
                die.localRotation=Quaternion.AngleAxis(state.spin*dt,state.axis)*die.localRotation;
                if(state.height<=0f && state.velocity<0)
                {
                    state.height=0;
                    state.velocity*=-.38f;
                    state.spin*=.5f;
                    if(state.velocity<.1f)
                    {
                        state.resting=true;
                        var normal=die.localRotation*Faces[Face(die)-1];
                        state.rest=Quaternion.FromToRotation(normal,Vector3.up)*die.localRotation;
                    }
                }
                var at=die.localPosition;
                at.y=.05f+state.height;
                die.localPosition=at;
                return false;
            }
            die.localRotation=Quaternion.RotateTowards(die.localRotation,state.rest,dt*500f);
            return Quaternion.Angle(die.localRotation,state.rest)<.01f;
        }

        void ReadDice()
        {
            int x = Face(dieA), y = Face(dieB);
            names[dieA] = names[dieB] = reading = $"{x} + {y} = {x+y} · P lý thuyết = {Ways(x+y)}/36" +
                (throws>0 ? $" · Đã gặp {sumCounts[x+y]}/{throws}" : "");
        }

        void BuildSection()
        {
            var local=new GameObject("Khối đơn vị").transform;
            local.SetParent(stage,false);
            local.localPosition=new Vector3(0,.255f,0);
            local.localRotation=Quaternion.Euler(22,-31,0);
            Vector3 Corner(int bits)=>new Vector3(bits&1,(bits>>1)&1,(bits>>2)&1);
            Vector3 Plot(Vector3 p)=>(p-Vector3.one*.5f)*.13f;
            for(int i=0;i<8;i++)
            for(int bit=1;bit<=4;bit*=2)
            {
                if((i&bit)!=0)continue;
                var edge=Line(local,"Cạnh",2,Blue);
                edge.SetPosition(0,Plot(Corner(i)));
                edge.SetPosition(1,Plot(Corner(i|bit)));
            }
            var section=Line(local,"Thiết diện",6,Amber);
            section.loop=true;
            var dial=Piece(local,"Đổi mặt cắt",PrimitiveType.Sphere,
                Vector3.right*.115f,Vector3.one*.04f,Amber);
            int step=3;
            void Refresh()
            {
                double k=step*.5;
                var points=CubeSection(k);
                section.positionCount=points.Length;
                for(int j=0;j<points.Length;j++)
                {
                    var p=points[j];
                    section.SetPosition(j,Plot(new Vector3((float)p.x,(float)p.y,(float)p.z)));
                }
                names[dial]=reading=$"x+y+z = {k:G3} · {points.Length} đỉnh · chạm để đổi";
            }
            Selectable(dial,"Đổi mặt cắt",()=>{ step=step%5+1; Refresh(); });
            Refresh();
        }

        void BuildChance()
        {
            dieA = Die(-.055f); dieB = Die(.055f);
            ReadDice();
            coin = Piece(stage, "Đồng xu", PrimitiveType.Cylinder, new Vector3(-.06f,-.058f,0),
                new Vector3(.055f,.003f,.055f), Amber);
            var dot = Piece(coin, "Mặt ngửa", PrimitiveType.Cylinder, Vector3.up, new Vector3(.46f,.2f,.46f),Blue);
            dot.GetComponent<Collider>().enabled = false;
            Remember(coin);
            Selectable(coin, "Tung đồng xu", () => {
                bool heads = UnityEngine.Random.Range(0,2) == 0;
                coin.localRotation = Quaternion.Euler(heads ? 65 : 245,0,0);
                names[coin] = reading = (heads ? "Ngửa" : "Sấp") + " · P = 1/2";
            });
            var box = Piece(stage, "Hộp bi", PrimitiveType.Cube, new Vector3(.055f,-.085f,0),
                new Vector3(.11f,.035f,.048f), new Color(.28f,.34f,.4f));
            var balls = new Transform[5];
            for (int i = 0; i < balls.Length; i++)
            {
                balls[i] = Piece(stage,"Bi",PrimitiveType.Sphere,new Vector3(.015f+i*.02f,-.058f,0),
                    Vector3.one*.019f, i < 2 ? Amber : Blue);
                Remember(balls[i]);
            }
            void Draw()
            {
                int chosen = UnityEngine.Random.Range(0,5);
                for (int i = 0; i < balls.Length; i++)
                    balls[i].localPosition = starts[balls[i]].pos + Vector3.up * (chosen == i ? .036f : 0f);
                reading = chosen < 2 ? "Bi cam · P = 2/5" : "Bi xanh · P = 3/5";
                names[box] = reading;
                foreach (var ball in balls) names[ball] = reading;
            }
            Selectable(box, "Rút bi có hoàn lại", Draw);
            foreach (var ball in balls) Selectable(ball,"Rút bi có hoàn lại",Draw);
        }

        // Time plots and positions share the same equations. Distances on the
        // companion model are scaled for presentation. No solver writes to the gallery root.
        void BuildExperiment()
        {
            rig = new GameObject("Mô phỏng").transform;
            rig.SetParent(stage, false);
            nodeA = Piece(rig,"A",PrimitiveType.Sphere,Vector3.zero,Vector3.one*.035f,Amber);
            nodeB = Piece(rig,"B",PrimitiveType.Sphere,Vector3.zero,Vector3.one*.035f,Blue);
            support = Piece(rig, "Giá", PrimitiveType.Cube, Vector3.zero, Vector3.one, new Color(.45f,.48f,.55f));
            Selectable(support, "Giá", () => paused = !paused);
            wire = Line(rig,"Vị trí",4,Blue);
            trace = Line(rig,"Theo thời gian",49,Amber);
            Selectable(nodeA,"Chạy / dừng",() => paused = !paused);
            Selectable(nodeB,"Đổi mô phỏng",() => {
                int count = item == 0 ? 4 : 2;
                experiment = (experiment + 1) % count;
                seconds = nextPlot = 0; paused = false;
                DrawExperiment();
            });
            DrawExperiment();
        }

        void Update()
        {
            if (rolling && dieA && dieB && owner && owner.SpatiallyReady)
            {
                float dt=Mathf.Min(.025f,Time.deltaTime);
                bool doneA=StepThrow(dieA,ref firstThrow,dt);
                bool doneB=StepThrow(dieB,ref secondThrow,dt);
                if(doneA && doneB)
                {
                    rolling=false; throws++;
                    sumCounts[Face(dieA)+Face(dieB)]++;
                    ReadDice();
                }
            }
            if (surface && wire && wire.positionCount >= 3 &&
                (firstSample != wire.GetPosition(0) || midSample != wire.GetPosition(wire.positionCount/2) ||
                 lastSample != wire.GetPosition(wire.positionCount-1))) ShowSurface();
            if (!rig || !rig.gameObject.activeInHierarchy || paused) return;
            seconds += Time.deltaTime;
            if (seconds < nextPlot) return;
            nextPlot = seconds + 1f / 30f;
            DrawExperiment();
        }

        void StateAt(float t, out Vector3 left, out Vector3 right, out float ordinate)
        {
            double scale = Math.Max(.1, a);
            if (item == 0 && experiment == 0)
            {
                double theta = Pendulum(scale,t);
                right = Vector3.up * .11f;
                left = right + new Vector3((float)Math.Sin(theta), -(float)Math.Cos(theta),0) * (float)DiagramLength(scale);
                ordinate = (float)theta / .15f;
            }
            else if (item == 0 && experiment == 1)
            {
                // Mass m approaches a stationary unit mass. The markers just touch at t=1.
                var after = AfterImpact(scale,1,.06,0);
                float dt = t % 2 - 1;
                left = Vector3.right * (-.0175f + dt * (dt <= 0 ? .06f : (float)after.left));
                right = Vector3.right * (.0175f + Mathf.Max(dt,0) * (float)after.right);
                ordinate = dt < 0 ? 1 : (float)(after.left / .06);
            }
            else if (item == 0 && experiment == 2)
            {
                double dt = t % 1;
                ordinate = (float)(.5 * PulleyAcceleration(scale,2) * dt * dt / 5);
                left = new Vector3(-.055f,ordinate * .096f,0);
                right = new Vector3(.055f,-left.y,0);
            }
            else if (item == 0)
            {
                float angle = Mathf.PI / 6;
                double dt = t % .8f;
                ordinate = (float)(.5 * InclineForce(scale,angle) / scale * dt * dt / 1.6);
                left = new Vector3(-.1f,.06f,0) + new Vector3(Mathf.Cos(angle),-Mathf.Sin(angle),0) * (.24f * ordinate);
                right = left + Vector3.down * .07f;
            }
            else if (item == 4)
            {
                double d = .30 * scale;
                double image = ImageDistance(.15,d);
                double factor = LensScale(d, image);
                float sign = experiment == 0 ? 1f : -1f;
                left = new Vector3((float)(-d * factor),(float)(.035 * factor),0);
                right = double.IsInfinity(image) ? new Vector3(sign*.12f,(float)(-.035*.12/d),0) :
                    new Vector3((float)(image * factor) * sign, (float)(-.035 * image / d * factor),0);
                ordinate = 0;
            }
            else if (item == 5 && experiment == 0)
            {
                // RMS ratio, represented by two in-phase normalized voltages. Slow time.
                float wave = Mathf.Sin(2f * Mathf.PI * t);
                ordinate = wave * (float)(SecondaryVoltage(scale) / 220);
                left = new Vector3(-.065f,.085f*wave,0);
                right = new Vector3(.065f,.085f*ordinate,0);
            }
            else if (item == 6 && experiment == 0)
            {
                float angle = Mathf.PI * t;
                ordinate = (float)(PeakTorque(scale)/PeakTorque(2)) * Mathf.Abs(Mathf.Sin(angle));
                left = new Vector3(.08f*Mathf.Cos(angle),.08f*Mathf.Sin(angle),0);
                right = -left;
            }
            else
            {
                double omega = Math.PI * scale;
                double phase = omega * t;
                ordinate = (float)(Emf(250,.01,.2,omega,t) / (.5 * omega));
                left = new Vector3(.08f*(float)Math.Cos(phase),.08f*ordinate,0);
                right = experiment == 0 ? -left : Vector3.up * (ordinate*.09f);
            }
        }

        void DrawExperiment()
        {
            StateAt(seconds,out var left,out var right,out _);
            nodeA.localPosition = left; nodeB.localPosition = right;
            wire.SetPosition(0,left); wire.SetPosition(3,right);
            bool pulley = item == 0 && experiment == 2;
            bool incline = item == 0 && experiment == 3;
            support.localRotation = Quaternion.Euler(0,0,incline ? -30 : 0);
            support.localPosition = incline ? new Vector3(-.005f,-.024f,0) : item == 4 ? Vector3.zero :
                Vector3.up * (experiment == 1 ? -.023f : .135f);
            support.localScale = item == 4 ? new Vector3(.008f,.18f,.04f) : new Vector3(.25f,.008f,.042f);
            names[support] = incline ? "Mặt phẳng nghiêng" : pulley ? "Giá ròng rọc" :
                item == 4 ? (experiment == 0 ? "Thấu kính" : "Gương cầu lõm") : "Giá";
            wire.SetPosition(1,pulley ? new Vector3(left.x,.11f,0) : item == 4 ? Vector3.zero : left);
            wire.SetPosition(2,pulley ? new Vector3(right.x,.11f,0) : item == 4 ? Vector3.zero : right);
            trace.enabled = item != 4;
            if (trace.enabled)
                for (int i = 0; i < trace.positionCount; i++)
                {
                    StateAt(Mathf.Max(0,seconds - (48-i)*.04f),out _,out _,out float y);
                    trace.SetPosition(i,new Vector3(-.12f+i*.005f,-.15f+.029f*y,0));
                }
            int bucket = (int)(seconds*5);
            if (seconds > 0 && bucket == lastReading) return;
            lastReading = bucket;
            double m = Math.Max(.1,a);
            reading = item switch {
                0 when experiment == 0 => $"Con lắc · T = {2*Math.PI*Math.Sqrt(m/9.81):F2} s",
                0 when experiment == 1 => $"Va chạm đàn hồi · m₁ = {m:F1} kg",
                0 when experiment == 2 => $"Ròng rọc · a = {PulleyAcceleration(m,2):F2} m/s²",
                0 => $"Dốc 30° · F = {InclineForce(m,Math.PI/6):F2} N",
                4 => (experiment == 0 ? "Thấu kính" : "Gương cầu lõm") +
                    (double.IsInfinity(ImageDistance(.15,.3*m)) ? " · ảnh ở vô cực" :
                    $" · ảnh {(m < .5 ? "ảo" : "thật")} · d′ = {ImageDistance(.15,.3*m):G3} m"),
                5 when experiment == 0 => $"Biến áp lý tưởng · U₂ = {SecondaryVoltage(m):F1} V",
                6 when experiment == 0 => $"DC · M cực đại = {PeakTorque(m):F3} N·m · quay minh họa",
                _ => $"Cảm ứng · e = {Emf(250,.01,.2,Math.PI*m,seconds):F2} V"
            };
            names[nodeA] = reading;
            names[nodeB] = "Đổi mô phỏng";
        }
    }
}
