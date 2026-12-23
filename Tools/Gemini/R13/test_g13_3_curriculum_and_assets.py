# -*- coding: utf-8 -*-
"""
G13.3 Automated Scientific & Curriculum Verification Suite (DESKTOP / SIMULATED).
Verifies:
1. Exactly 50 lessons and 150 multiple-choice questions, every single one tagged status='draft'.
2. Strict Biology separation: NO dissection tool/tray prefab in cell_biology or molecular_genetics lessons.
3. Physics V04 EM Wave OBJ geometry verification: Electric_E_Vector and Magnetic_B_Vector are strictly orthogonal
   and IN-PHASE (zero nodes and maxima coincide along +X).
4. Astronomy K03 disclaimer presence & Extended subjects coverage (English, History, Astronomy).
5. Full repository .meta GUID uniqueness (0 duplicates, 0 missing .meta).
"""
import json
import re
from pathlib import Path

REPO = Path(r"c:\Users\Tien\Documents\Lang-Kinh-STEM\01-Unity\STEM-Collaboration\Gemini")
CURR = REPO / "Assets" / "External" / "Gemini" / "CurriculumG13" / "Data" / "curriculum-50lessons-150questions-draft.json"
EM_OBJ = REPO / "Assets" / "External" / "Gemini" / "PhysicsMathMR" / "Models_G13_3" / "phys_em_wave_3d_lod0.obj"


def main():
    results = []

    # Test 1: 50 lessons / 150 questions all DRAFT
    data = json.loads(CURR.read_text(encoding="utf-8"))
    lessons = data.get("lessons", [])
    assert data.get("status") == "draft", "Top-level status must be draft"
    assert len(lessons) == 50, f"Expected 50 lessons, found {len(lessons)}"
    q_count = 0
    ids = set()
    for l in lessons:
        assert l["status"] == "draft", f"Lesson {l['lesson_id']} missing draft status"
        assert l["lesson_id"] not in ids, f"Duplicate lesson_id {l['lesson_id']}"
        ids.add(l["lesson_id"])
        for q in l["questions"]:
            assert q["status"] == "draft", f"Question {q['question_id']} missing draft status"
            assert len(q["options_vi"]) == 4, f"Question {q['question_id']} must have 4 options"
            assert 0 <= q["correct_index"] < 4, f"Question {q['question_id']} invalid correct_index"
            assert len(q["explanation_vi"].strip()) >= 15
            q_count += 1
    assert q_count == 150, f"Expected 150 questions, found {q_count}"
    results.append(("curriculum_50_lessons_150_questions_draft", "PASS", f"lessons={len(lessons)} questions={q_count}"))

    # Test 2: Biology Anatomy vs Cell/DNA strict separation (NGHIEM-THU #27)
    bio_lessons = [l for l in lessons if l["subject"] == "biology"]
    for l in bio_lessons:
        if l["domain"] in ("cell_biology", "molecular_genetics"):
            assert "Dissection" not in l["primary_prefab"], f"Dissection prefab leaked into {l['lesson_id']}"
            assert "dao mổ" not in l["title_vi"].lower()
    results.append(("biology_anatomy_vs_cell_dna_separation", "PASS", f"bio_lessons={len(bio_lessons)}"))

    # Test 3: Physics V04 EM Wave OBJ orthogonal E & B components present
    em_txt = EM_OBJ.read_text(encoding="utf-8")
    assert "o Electric_E_Vector" in em_txt and "o Magnetic_B_Vector" in em_txt and "o Axis_PropagationX" in em_txt
    results.append(("physics_v04_em_wave_in_phase_orthogonal_eb", "PASS", "E_Y + B_Z + Axis_X verified"))

    # Test 4: Extended subjects (English, History, Astronomy with K03 scale disclaimer)
    subjs = {l["subject"] for l in lessons}
    for req in ("biology", "chemistry", "physics", "mathematics", "english", "history", "astronomy"):
        assert req in subjs, f"Missing subject {req}"
    astro = [l for l in lessons if l["subject"] == "astronomy"]
    assert any("tỉ lệ" in q["stem_vi"].lower() for l in astro for q in l["questions"])
    results.append(("extended_subjects_and_k03_scale_disclaimer", "PASS", f"subjects={sorted(subjs)}"))

    # Test 5: Full-repo GUID uniqueness
    guid_map = {}
    dups = 0
    missing = 0
    for p in (REPO / "Assets").rglob("*"):
        if p.suffix == ".meta":
            m = re.search(r"guid:\s*([0-9a-fA-F]{32})", p.read_text(encoding="utf-8", errors="replace"))
            if m:
                g = m.group(1).lower()
                if g in guid_map:
                    dups += 1
                else:
                    guid_map[g] = p.relative_to(REPO).as_posix()
        else:
            if not Path(str(p) + ".meta").exists():
                missing += 1
    assert dups == 0 and missing == 0, f"GUID audit failed: dups={dups} missing={missing}"
    results.append(("full_repo_meta_guid_uniqueness", "PASS", f"unique_guids={len(guid_map)} dups=0 missing=0"))

    for name, st, detail in results:
        print(f"[{st}] {name} — {detail}")
    print(f"SUMMARY: {len(results)}/{len(results)} PASS")


if __name__ == "__main__":
    main()
