using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos.Chemistry
{
    public partial class ChemistryLab
    {
        [Serializable] sealed class Chemical
        {
            public string id, nameVi, state, dataQuality;
            public double defaultMolarity;
        }
        [Serializable] sealed class Inventories { public Chemical[] chemicals; }
        [Serializable] sealed class Rule
        {
            public string[] reactants, requiredAlso;
            public string outcome, equation, missingConditionNote;
        }
        [Serializable] sealed class RuleBook { public Rule[] rules; }

        static readonly (string Name, string Prefab)[] Equipment = {
            ("Cốc 250 mL", "MR01_Chem_Beaker250ml"),
            ("Bình tam giác 250 mL", "MR01_Chem_Erlenmeyer250ml"),
            ("Ống nghiệm", "MR01_Chem_TestTube20ml"),
            ("Giá ống nghiệm", "MR01_Chem_TestTubeRack"),
            ("Ống nhỏ giọt", "MR01_Chem_DropperPipette"),
            ("Que khuấy", "MR01_Chem_StirringRod")
        };

        CoreServices i13Core;
        Transform freeLab, receiver, sourceBottle, mouth, rod;
        RectTransform supplyPanel, statusPanel;
        Button[] rows;
        Chemical[] catalog;
        Rule[] reactions;
        I13Solution remaining, solutionInCup, overflow;
        I13BottleGrip bottleGrip;
        GameObject[] extras = new GameObject[Equipment.Length];
        int shelf, pageIndex, picked = -1;
        double delivered;
        float flow, flowExpires, nextStatus;
        bool mixed, pausedFlow;
        Vector3 previousRodTip;

        bool FreeLabActive => freeLab && freeLab.gameObject.activeSelf;

        void OpenFreeLab()
        {
            if (!freeLab && !CreateFreeLab())
            {
                Say("Thiếu tài nguyên bàn thực hành MR.");
                return;
            }
            world.gameObject.SetActive(false);
            freeLab.gameObject.SetActive(true);
            if (i13Core) i13Core.HandsI10.SetLabMode(true);
            RefreshPicker();
            UpdateFreeStatus();
        }

        bool CreateFreeLab()
        {
            var stock = I13Prefab.Data("chemicals-inventory");
            var rulebook = I13Prefab.Data("reactions-verified");
            if (!stock || !rulebook) return false;
            catalog = JsonUtility.FromJson<Inventories>(stock.text)?.chemicals;
            reactions = JsonUtility.FromJson<RuleBook>(rulebook.text)?.rules;
            if (catalog == null || catalog.Length != 39 || reactions == null) return false;

            freeLab = new GameObject("Bàn Hóa học MR").transform;
            freeLab.SetParent(transform, false);
            freeLab.SetPositionAndRotation(world.position, world.rotation);
            // V25.1: Anchor chemistry bench onto confirmed ARCore horizontal plane when available;
            // otherwise stay in honest world-space detached from head camera (never camera-parented).
            if (i13Core && i13Core.Placer != null)
            {
                if (i13Core.Placer.TryGetBestHorizontalPlane(out _, out var planePt, out var planeNormal, out _))
                    i13Core.Placer.AnchorExistingObjectAsync(freeLab.gameObject, planePt, planeNormal);
                else
                    i13Core.Placer.AnchorExistingObjectAsync(freeLab.gameObject, world.position, Vector3.up);
            }
            var bench = Place("MR01_Chem_Bench", new Vector3(0, 0, 3.11f));
            var tools = Place("MR01_Chem_CabinetTools", new Vector3(-.89f, 0, 3.70f));
            var chemicals = Place("MR01_Chem_CabinetReagents", new Vector3(.89f, 0, 3.70f));
            // V25.1: Flank panels wider (+/-0.84m, +/-14deg yaw) so bench & glassware are completely clear,
            // and use progressive disclosure dock (4 groups: Dụng cụ | Hóa chất | Thí nghiệm | Kiến thức).
            supplyPanel = I13Panel.Mount("MR01_Chem_SupplyPickerPanel", freeLab, new Vector3(-.84f, 2.02f, 2.75f));
            statusPanel = I13Panel.Mount("MR01_Chem_ReactionStatusPanel", freeLab, new Vector3(.84f, 2.02f, 2.75f));
            if (!bench || !tools || !chemicals || !supplyPanel || !statusPanel)
            {
                freeLab.gameObject.SetActive(false);
                Destroy(freeLab.gameObject);
                freeLab = null;
                return false;
            }
            supplyPanel.localRotation = Quaternion.Euler(0f, 14f, 0f);
            statusPanel.localRotation = Quaternion.Euler(0f, -14f, 0f);

            I13Panel.EnableDrag(supplyPanel, i13Core);
            I13Panel.EnableDrag(statusPanel, i13Core);
            rows = new Button[6];
            for (int i = 0; i < rows.Length; i++)
            {
                int index = i;
                rows[i] = I13Panel.BindText(supplyPanel, "Supply_" + i, () => {
                    picked = pageIndex * rows.Length + index;
                    RefreshPicker();
                });
            }
            // Non-overlapping pagination below supply list
            I13Panel.Action(supplyPanel, "Trước", -132, -214, 88, () => ChangePage(-1));
            I13Panel.Action(supplyPanel, "Tiếp", 132, -214, 88, () => ChangePage(1));
            I13Panel.Bind(supplyPanel, "BtnPlaceOnBench", PlaceSelected);

            // Non-overlapping reaction controls cleanly below status panel body
            I13Panel.Action(statusPanel, "Mở/Đóng nắp", -125, -214, 118, () => { bottleGrip?.Toggle(); UpdateFreeStatus(); });
            I13Panel.Action(statusPanel, "Rót 5 mL", 5, -214, 112, () => {
                if (sourceBottle && bottleGrip != null && bottleGrip.Open && !pausedFlow) Pour(5);
                else I13Panel.Set(statusPanel, "Equation", "Mở nắp và chọn một dung dịch có dữ liệu.");
            });
            I13Panel.Action(statusPanel, "Hướng dẫn", 130, -214, 112, CloseFreeLab);
            I13Panel.Bind(statusPanel, "BtnPause", () => {
                pausedFlow = !pausedFlow;
                StopFreeFlow();
                I13Panel.Set(statusPanel, "BtnPause/Label", pausedFlow ? "Tiếp tục" : "Tạm dừng");
            });
            I13Panel.Bind(statusPanel, "BtnReset", ResetFreeLab);
            I13Panel.Bind(statusPanel, "BtnMicro", () =>
                I13Panel.Set(statusPanel, "MicroHint", "Mô hình ngoại tuyến · kết quả ngoài dữ liệu được ghi rõ."));

            // Clean 4-group progressive disclosure dock below bench (only 1 submenu open at a time)
            var groupDock = MrUi.Window("Nhóm Hóa MR", freeLab, 640, 62, 2.45f);
            groupDock.localPosition = new Vector3(0f, 1.38f, 2.45f);
            MrUi.Button(groupDock, "Dụng cụ", -232, 0, 140, () => {
                SetShelf(0);
                supplyPanel.gameObject.SetActive(true);
                statusPanel.gameObject.SetActive(false);
            }, true, height: 44);
            MrUi.Button(groupDock, "Hóa chất", -78, 0, 140, () => {
                SetShelf(1);
                supplyPanel.gameObject.SetActive(true);
                statusPanel.gameObject.SetActive(false);
            }, height: 44);
            MrUi.Button(groupDock, "Thí nghiệm", 78, 0, 140, () => {
                supplyPanel.gameObject.SetActive(false);
                statusPanel.gameObject.SetActive(true);
            }, height: 44);
            MrUi.Button(groupDock, "AURA · Kiến thức", 232, 0, 152, () => {
                if (aura) return;
                aura = AuraCards.ShowControls(freeLab, head, () => aura = null);
            }, height: 44);

            // Default progressive state: start clean with only Experiment/Status visible; Tools/Chemicals open on demand
            supplyPanel.gameObject.SetActive(false);
            statusPanel.gameObject.SetActive(true);
            ResetFreeLab();
            return true;
        }

        void CloseFreeLab()
        {
            StopFreeFlow();
            if (i13Core) i13Core.HandsI10.SetLabMode(false);
            freeLab.gameObject.SetActive(false);
            world.gameObject.SetActive(true);
        }

        GameObject Place(string key, Vector3 at)
        {
            var prefab = I13Prefab.Get(key);
            if (!prefab) return null;
            var item = Instantiate(prefab, freeLab, false);
            item.transform.localPosition = at;
            return item;
        }

        public override bool AuraSelectTool(string name)
        {
            if (!FreeLabActive || !supplyPanel || rows == null || rows.Length == 0 || aura) return false;
            int item = System.Array.FindIndex(Equipment, tool => tool.Name == name);
            if (item < 0) return false;
            shelf = 0;
            pageIndex = item / rows.Length;
            picked = item;
            RefreshPicker();
            return true;
        }

        void SetShelf(int value)
        {
            shelf = value;
            pageIndex = 0;
            picked = -1;
            RefreshPicker();
        }

        void ChangePage(int delta)
        {
            int count = shelf == 0 ? Equipment.Length : catalog.Length;
            pageIndex = Mathf.Clamp(pageIndex + delta, 0, (count - 1) / rows.Length);
            picked = -1;
            RefreshPicker();
        }

        void RefreshPicker()
        {
            if (!supplyPanel) return;
            int count = shelf == 0 ? Equipment.Length : catalog.Length;
            I13Panel.Set(supplyPanel, "Title", shelf == 0 ? "Dụng cụ" : "Kho 39 chất · dữ liệu thử");
            I13Panel.Set(supplyPanel, "BtnPlaceOnBench/Label", picked < 0 ? "Chọn một mục" : "Đặt lên bàn");
            for (int i = 0; i < rows.Length; i++)
            {
                int j = pageIndex * rows.Length + i;
                string label = j >= count ? "" : shelf == 0 ? Equipment[j].Name : catalog[j].nameVi;
                I13Panel.Set(supplyPanel, "Supply_" + i, (j == picked ? "› " : "") + label);
                if (rows[i]) rows[i].interactable = j < count;
            }
        }

        void PlaceSelected()
        {
            if (picked < 0) return;
            if (shelf == 0)
            {
                if (extras[picked]) Retire(extras[picked].transform);
                var item = Place(Equipment[picked].Prefab, new Vector3(-.3f + picked * .11f, .89f, 3.05f));
                if (!item) return;
                extras[picked] = item;
                item.AddComponent<I10HandTarget>().EnableGravityOnRelease();
                if (picked == 5) { rod = item.transform; previousRodTip = rod.position; }
                if (picked == 0 || picked == 1 || picked == 2)
                {
                    if (receiver && receiver != item.transform) Retire(receiver);
                    receiver = item.transform;
                    solutionInCup = new I13Solution(picked == 2 ? 20 : 250);
                    mixed = false;
                }
                UpdateFreeStatus();
                return;
            }
            PlaceChemical(catalog[picked]);
        }

        void PlaceChemical(Chemical item)
        {
            StopFreeFlow();
            Retire(sourceBottle);
            var objectOnBench = Place(item.state == "solid" ? "MR01_Chem_BottleWideMouth" :
                "MR01_Chem_BottleClear_DetachedCap", new Vector3(-.18f, .90f, 3.12f));
            if (!objectOnBench) return;
            sourceBottle = objectOnBench.transform;
            var owner = objectOnBench.AddComponent<I10HandTarget>();
            var lid = sourceBottle.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "DetachedLid_TwoHand25");
            mouth = sourceBottle.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PourMouth");
            bottleGrip = null;
            if (lid)
            {
                if (!lid.GetComponent<Collider>())
                {
                    var box = lid.gameObject.AddComponent<BoxCollider>();
                    box.size = new Vector3(.042f, .034f, .042f);
                }
                bottleGrip = new I13BottleGrip(lid, IsOverReceiver, Rate);
                owner.Bottle = bottleGrip;
                lid.gameObject.AddComponent<CardboardXR.Interaction.ScreenHoldTarget>().BeginHold = bottleGrip.Toggle;
            }
            remaining = new I13Solution(100);
            if (item.state == "aqueous" && item.dataQuality == "verified_basic" && item.defaultMolarity > 0)
                remaining.Fill(item.id, 100, item.defaultMolarity);
            else if (item.id == "H2O") remaining.Fill(item.id, 100, 0d);
            objectOnBench.name = item.nameVi;
            UpdateFreeStatus();
            if (remaining.VolumeMl == 0) I13Panel.Set(statusPanel, "Equation", item.nameVi + " · Chưa có mô hình định lượng tự do.");
        }

        void ResetFreeLab()
        {
            StopFreeFlow();
            Retire(sourceBottle);
            if (receiver) Retire(receiver);
            foreach (var item in extras) if (item) Retire(item.transform);
            Array.Clear(extras, 0, extras.Length);
            sourceBottle = mouth = rod = null;
            bottleGrip = null;
            remaining = null;
            var cup = Place("MR01_Chem_Beaker250ml", new Vector3(.15f, .9f, 3.12f));
            receiver = cup ? cup.transform : null;
            if (cup) cup.AddComponent<I10HandTarget>().EnableGravityOnRelease();
            solutionInCup = new I13Solution(250);
            overflow = new I13Solution(10000);
            delivered = 0;
            mixed = pausedFlow = false;
            UpdateFreeStatus();
        }

        static void Retire(Transform item)
        {
            if (!item) return;
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
        }

        bool IsOverReceiver()
        {
            if (!FreeLabActive || pausedFlow || !mouth || !receiver || remaining == null || remaining.VolumeMl <= 0) return false;
            if (Vector3.Dot(receiver.up, Vector3.up) < .9f) return false;
            var offset = receiver.InverseTransformPoint(mouth.position);
            return offset.y > .018f && offset.y < .25f && new Vector2(offset.x, offset.z).sqrMagnitude < .0121f;
        }

        void Rate(float rate)
        {
            flow = Mathf.Clamp01(rate);
            flowExpires = Time.unscaledTime + .18f;
        }

        void StopFreeFlow() { flow = 0f; flowExpires = 0f; }

        void UpdateFreeLab()
        {
            if (flow > 0 && Time.unscaledTime <= flowExpires && bottleGrip != null && bottleGrip.Open &&
                IsOverReceiver() && i13Core && !i13Core.Gaze.DirectInputActive &&
                i13Core.Fusion.WorldAnchorsAvailable)
                Pour(flow * 25d * Math.Min(Time.deltaTime, .05f));
            else if (flow > 0) StopFreeFlow();
            if (!rod || !receiver || solutionInCup == null || solutionInCup.VolumeMl <= 0) return;
            var tip = rod.position;
            var offset = receiver.InverseTransformPoint(tip);
            if (!mixed && new Vector2(offset.x, offset.z).sqrMagnitude < .009f &&
                offset.y > 0f && offset.y < .15f && (tip - previousRodTip).sqrMagnitude > .000004f)
            {
                mixed = true;
                UpdateFreeStatus();
            }
            previousRodTip = tip;
        }

        void Pour(double ml)
        {
            if (remaining == null || solutionInCup == null || !receiver) return;
            delivered += remaining.Transfer(ml, solutionInCup, overflow);
            if (Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + .15f;
                UpdateFreeStatus();
            }
        }

        void UpdateFreeStatus()
        {
            if (!statusPanel) return;
            string status = "Chưa đủ dữ liệu để kết luận phản ứng.";
            string equation = "";
            int outcome = 3;
            var ids = solutionInCup?.Constituents.OrderBy(id => id, StringComparer.Ordinal).ToArray() ?? Array.Empty<string>();
            var rule = reactions?.FirstOrDefault(x => x.reactants != null && x.reactants.All(ids.Contains) &&
                ids.All(id => x.reactants.Contains(id) || (x.requiredAlso?.Contains(id) ?? false)));
            if (rule != null)
            {
                if ((rule.requiredAlso?.Any(id => !ids.Contains(id)) ?? false) || rule.outcome == "missing_condition")
                {
                    status = "Thiếu điều kiện. " + rule.missingConditionNote;
                    outcome = 2;
                }
                else if (rule.outcome == "no_reaction")
                {
                    status = "Không phản ứng trong điều kiện mô hình đang xét.";
                    outcome = 1;
                }
                else if (ids.Length == 2 && ids.Contains("HCl") && ids.Contains("NaOH"))
                {
                    double converted = Math.Min(solutionInCup.Amount("HCl"), solutionInCup.Amount("NaOH"));
                    status = "Có phản ứng trong mô hình trung hòa.";
                    outcome = 0;
                    equation = $"HCl + NaOH → NaCl + H₂O · {converted * 1000:F2} mmol theo tỉ lệ 1:1.";
                }
                else status = "Có quy tắc bản nháp. Dùng bài có hướng dẫn để xem hiện tượng.";
            }
            I13Panel.Set(statusPanel, "Equation", status + (equation.Length == 0 ? "" : "\n" + equation));
            I13Panel.Set(statusPanel, "QuantText",
                $"Đã rót {delivered:F1} mL · trong cốc {solutionInCup?.VolumeMl ?? 0:F1} mL\nCòn trong chai {remaining?.VolumeMl ?? 0:F1} mL · tràn {overflow?.VolumeMl ?? 0:F1} mL");
            I13Panel.Set(statusPanel, "MicroHint", mixed ? "Đã khuấy trong mô hình." : "Kho mô phỏng · không dùng làm hướng dẫn thí nghiệm thật.");
            for (int i = 0; i < 4; i++)
            {
                var badge = statusPanel.Find("Outcome_" + i);
                if (badge) badge.gameObject.SetActive(i == outcome);
            }
        }
    }
}
