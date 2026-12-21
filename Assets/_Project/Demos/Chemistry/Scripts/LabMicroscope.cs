using UnityEngine;

namespace CardboardXR.Demos.Chemistry
{
    public partial class ChemistryLab
    {
        Transform metalParticle, metalLabel, ionLabel, hydrogenPair, bond;
        readonly Transform[] protons = new Transform[2];
        readonly Transform[] electrons = new Transform[2];
        readonly Transform[] protonLabels = new Transform[2];
        TextMesh microTitle, microNote, nextLabel;
        int phase;
        float phaseTime;

        void BuildMicroscope()
        {
            microscope = Node("Kính hiển vi mô phỏng",world,V(0,1.88f,3.04f));
            Box(microscope, V(0,0,.06f), V(2.65f,1.44f,.08f), Navy);
            microTitle = Label(microscope,"MÔ HÌNH HẠT",V(0,.57f,0),2.48f,.12f,Amber);
            microNote = Label(microscope,"Diễn biến ở bề mặt sắt",V(0,-.47f,-.08f),2.48f,.22f);
            var surface = Node("Bề mặt kim loại",microscope,V(-.79f,-.16f,-.10f));
            for (int i=0;i<6;i++)
                Ball(surface,V((i%3-1)*.15f,(i/3)*.14f,0),.165f,"#81989A");
            metalParticle = Node("Nguyên tử sắt ở bề mặt",microscope,Vector3.zero);
            Ball(metalParticle,Vector3.zero,.19f,"#91B0A7");
            metalLabel = Label(metalParticle,"Fe",V(0,0,-.12f),.13f,.075f,Navy).transform;
            ionLabel = Label(metalParticle,"Fe²⁺",V(0,0,-.12f),.17f,.075f,Navy).transform;
            for (int i=0;i<2;i++){
                protons[i] = Node("Hạt hiđro",microscope, Vector3.zero);
                Ball(protons[i],Vector3.zero,.14f,"#F6BC86");
                protonLabels[i] = Label(protons[i],"H⁺",V(0,0,-.09f),.10f,.078f,Navy).transform;
                electrons[i] = Node("Electron",microscope,Vector3.zero);
                Ball(electrons[i],Vector3.zero,.095f,"#F3C754");
                Label(electrons[i],"e⁻",V(0,0,-.051f),.07f,.052f,Navy);
                var chloride = Node("Ion clorua",microscope,V(.84f,.23f-i*.42f,-.12f));
                Ball(chloride,Vector3.zero,.19f,"#79CDB2");
                Label(chloride,"Cl⁻",V(0,0,-.12f),.14f,.075f,Navy);
            }
            hydrogenPair = Node("Ký hiệu phân tử hiđro",microscope,Vector3.zero);
            Label(hydrogenPair,"H₂",V(0,.13f,-.05f),.20f,.09f);
            bond = Box(microscope,Vector3.zero,V(.11f,.038f,.045f),"#FFDCC1");
            Button(microscope,"Về thí nghiệm",V(-.62f,-.84f,-.04f),1.12f,CloseMicro);
            var next = Button(microscope,"Bước tiếp",V(.62f,-.84f,-.04f),1.12f,NextPhase);
            nextLabel = next.GetComponentInChildren<TextMesh>();
        }

        void StartMicro()
        {
            if (stage != Stage.Result) return;
            stage = Stage.Micro;
            RefreshLessonMenu();
            results.gameObject.SetActive(false);
            tray.gameObject.SetActive(false);
            microscope.gameObject.SetActive(true);
            SetPhase(0);
            Prompt();
        }

        void CloseMicro()
        {
            if (stage != Stage.Micro) return;
            microscope.gameObject.SetActive(false);
            tray.gameObject.SetActive(true);
            results.gameObject.SetActive(true);
            stage = Stage.Result;
            RefreshLessonMenu();
            Prompt();
        }

        void NextPhase()
        {
            if (stage != Stage.Micro) return;
            if (phase > 0 && phaseTime < 1) {
                phaseTime = 1;
                AdvanceAnimation(0);
                return;
            }
            SetPhase((phase+1)%4);
        }

        void SetPhase(int next)
        {
            phase = next;
            phaseTime = 0;
            string[] titles = {"1 · Trước phản ứng","2 · Sắt nhường hai electron","3 · Hai ion hiđro nhận electron","4 · Sau phản ứng"};
            string[] notes = {
                "Fe ở mặt kim loại. Trong nước, HCl phân li.\nH⁺ là ký hiệu gọn của proton trong nước.",
                "Fe → Fe²⁺ + 2e⁻\nFe²⁺ đi vào dung dịch; electron ở lại kim loại.",
                "2H⁺ + 2e⁻ → H₂\nTại mặt sắt, hiđro nhận electron rồi tạo H₂.",
                "Fe + 2H⁺ → Fe²⁺ + H₂ ↑\nCl⁻ vẫn ở trong dung dịch cùng Fe²⁺."};
            microTitle.text=titles[next];
            microNote.text=notes[next];
            Fit(microTitle,2.46f,.115f);
            Fit(microNote,2.48f,.22f);
            nextLabel.text = next == 3 ? "Xem lại" : "Bước tiếp";
            Fit(nextLabel,1.03f,.09f);
            AdvanceAnimation(0);
        }

        void AdvanceAnimation(float dt)
        {
            phaseTime = Mathf.Clamp01(phaseTime + dt/2.2f);
            float progress = Mathf.SmoothStep(0,1,phaseTime);
            Vector3 startFe=V(-.64f,.13f,-.14f), ionFe=V(-.44f,-.21f,-.19f);
            metalParticle.localPosition = phase==0 ? startFe : phase==1 ? Vector3.Lerp(startFe,ionFe,progress) : ionFe;
            bool ionized=phase>=2 || (phase==1 && progress>.08f);
            metalLabel.gameObject.SetActive(!ionized);
            ionLabel.gameObject.SetActive(ionized);

            float combine = phase==2 ? Mathf.InverseLerp(.49f,1,progress) : phase==3 ? 1 : 0;
            Vector3 contact = V(-.36f,.15f,-.24f);
            Vector3 pairCentre=contact;
            if (phase==3) pairCentre+=V(.23f,.17f,0)*progress;
            for(int i=0;i<2;i++){
                Vector3 initialH=V(.20f,.23f-i*.36f,-.18f);
                Vector3 atSurface=contact+V(.02f,i==0?.10f:-.10f,0);
                float approach=phase==2 ? Mathf.Clamp01(progress/.4f) : phase==3 ? 1 : 0;
                Vector3 finalH=pairCentre+V(i==0?-.069f:.069f,0,0);
                protons[i].localPosition=Vector3.Lerp(Vector3.Lerp(initialH,atSurface,approach),finalH,combine);
                bool proton=phase<2 || (phase==2 && progress<.49f);
                protonLabels[i].gameObject.SetActive(proton);
                Vector3 surfaceElectron=startFe+V(.065f,.01f-i*.12f,-.06f);
                bool traveling = (phase==1 && progress>.08f) || (phase==2 && progress<.49f);
                electrons[i].gameObject.SetActive(traveling);
                float flight = phase==2 ? Mathf.InverseLerp(.32f,.49f,progress) : 0;
                electrons[i].localPosition=Vector3.Lerp(surfaceElectron,atSurface,flight);
            }
            bond.localPosition=pairCentre;
            bond.gameObject.SetActive(combine>.86f);
            hydrogenPair.localPosition=pairCentre;
            hydrogenPair.gameObject.SetActive(combine>.86f);
        }
    }
}
