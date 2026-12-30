using System.Collections.Generic;
using System.IO;
using CardboardXR.Gemini.MR01;
using UnityEditor;
using UnityEngine;

namespace CardboardXR.Gemini.Editor
{
    /// <summary>
    /// Builds Assets/External/Gemini/Resources/MR01/Mr01PrefabCatalog.asset from verified MR-01 UI prefabs
    /// and Grap 3D lab/subject prefabs without modifying Assets/_Project/Resources/I13 (preserves 37/33 invariant).
    /// </summary>
    public static class Mr01CatalogBuilder
    {
        const string CatalogAssetPath = "Assets/External/Gemini/Resources/MR01/Mr01PrefabCatalog.asset";

        static readonly (string Key, string AssetPath)[] PrefabSpecs =
        {
            // Authored MR-01 UI panels not in I13 (single shell mounts them genuinely at runtime)
            ("MR01_Apps_MediaHub_Proposal",        "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Apps_MediaHub_Proposal.prefab"),
            ("MR01_Cast_ClassroomWifiQrPanel",     "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Cast_ClassroomWifiQrPanel.prefab"),
            ("MR01_System_SettingsAndLibraryPanel","Assets/External/Gemini/UI_MR01/Prefabs/MR01_System_SettingsAndLibraryPanel.prefab"),
            ("MR01_PhysMath_FormulaParamPanel",    "Assets/External/Gemini/UI_MR01/Prefabs/MR01_PhysMath_FormulaParamPanel.prefab"),
            ("MR01_Bio_ScaleAndQuizPanel",         "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Bio_ScaleAndQuizPanel.prefab"),
            ("MR01_Chem_GuidedAndMicroPanel",      "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Chem_GuidedAndMicroPanel.prefab"),
            ("MR01_Chem_MeasurementReadoutPanel",  "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Chem_MeasurementReadoutPanel.prefab"),
            ("MR01_Onboarding_28GesturesPanel",    "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Onboarding_28GesturesPanel.prefab"),
            ("MR01_PalmMenu_3x4",                  "Assets/External/Gemini/UI_MR01/Prefabs/MR01_PalmMenu_3x4.prefab"),
            ("MR01_ExtendedSubjectsPanel",         "Assets/External/Gemini/UI_MR01/Prefabs/MR01_ExtendedSubjectsPanel.prefab"),
            ("MR01_Nav_CalibrationPanel",          "Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_CalibrationPanel.prefab"),
            // Grap PR #13 multi-part 3D prefabs for Geography, Space/Solar System, Physics, Biology, Chemistry
            ("Grap_geo_earth_layers_globe",                 "Assets/External/Grap/Geography/Prefabs/Grap_geo_earth_layers_globe.prefab"),
            ("Grap_geo_solar_system_orrery_separable",      "Assets/External/Grap/Geography/Prefabs/Grap_geo_solar_system_orrery_separable.prefab"),
            ("Grap_geo_tectonic_subduction_plates",         "Assets/External/Grap/Geography/Prefabs/Grap_geo_tectonic_subduction_plates.prefab"),
            ("Grap_geo_geological_strata_layers_separable", "Assets/External/Grap/Geography/Prefabs/Grap_geo_geological_strata_layers_separable.prefab"),
            ("Grap_geo_stratovolcano_cross_section",        "Assets/External/Grap/Geography/Prefabs/Grap_geo_stratovolcano_cross_section.prefab"),
            ("Grap_geo_nasa_eo1_earth_satellite",           "Assets/External/Grap/Geography/Prefabs/Grap_geo_nasa_eo1_earth_satellite.prefab"),
            ("Grap_geo_nasa_lunar_aristarchus_topography",  "Assets/External/Grap/Geography/Prefabs/Grap_geo_nasa_lunar_aristarchus_topography.prefab"),
            ("Grap_phys_optics_bench_lenses_prism",         "Assets/External/Grap/Physics/Prefabs/Grap_phys_optics_bench_lenses_prism.prefab"),
            ("Grap_phys_transformer_separable_coils",       "Assets/External/Grap/Physics/Prefabs/Grap_phys_transformer_separable_coils.prefab"),
            ("Grap_phys_dc_motor_separable",                "Assets/External/Grap/Physics/Prefabs/Grap_phys_dc_motor_separable.prefab"),
            ("Grap_phys_nasa_hubble_optical_telescope",     "Assets/External/Grap/Physics/Prefabs/Grap_phys_nasa_hubble_optical_telescope.prefab"),
            ("Grap_bio_hra_heart_4chamber_separable",       "Assets/External/Grap/Biology/Prefabs/Grap_bio_hra_heart_4chamber_separable.prefab"),
            ("Grap_bio_surgical_dissection_kit_separable",  "Assets/External/Grap/Biology/Prefabs/Grap_bio_surgical_dissection_kit_separable.prefab"),
            ("Grap_bio_cc0_dissection_tray",                "Assets/External/Grap/Biology/Prefabs/Grap_bio_cc0_dissection_tray.prefab"),
            ("Grap_bio_animal_cell_separable_organelles",   "Assets/External/Grap/Biology/Prefabs/Grap_bio_animal_cell_separable_organelles.prefab"),
            ("Grap_bio_pdb_1bna_bdna_double_helix",         "Assets/External/Grap/Biology/Prefabs/Grap_bio_pdb_1bna_bdna_double_helix.prefab"),
            ("Grap_chem_volumetric_flask_250ml_separable",  "Assets/External/Grap/Chemistry/Prefabs/Grap_chem_volumetric_flask_250ml_separable.prefab"),
            ("Grap_chem_titration_burette_stand_separable", "Assets/External/Grap/Chemistry/Prefabs/Grap_chem_titration_burette_stand_separable.prefab"),
            ("Grap_chem_cc0_lab_tongs_pliers",              "Assets/External/Grap/Chemistry/Prefabs/Grap_chem_cc0_lab_tongs_pliers.prefab"),
        };

        [MenuItem("Lăng Kính STEM/MR-01/Rebuild Runtime Prefab Catalog")]
        public static void Rebuild()
        {
            var dir = Path.GetDirectoryName(CatalogAssetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var catalog = AssetDatabase.LoadAssetAtPath<Mr01PrefabCatalog>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<Mr01PrefabCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }

            var entries = new List<Mr01PrefabCatalog.Entry>(PrefabSpecs.Length);
            int missing = 0;
            foreach (var (key, path) in PrefabSpecs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    missing++;
                    Debug.LogWarning($"[MR01CatalogBuilder] Missing prefab for key '{key}': {path}");
                    continue;
                }
                entries.Add(new Mr01PrefabCatalog.Entry { key = key, prefab = prefab });
            }

            catalog.SetEntries(entries);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[MR01CatalogBuilder] PASS catalog rebuilt: {entries.Count}/{PrefabSpecs.Length} prefabs (missing={missing}).");
        }
    }
}
