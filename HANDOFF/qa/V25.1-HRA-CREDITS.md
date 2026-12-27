# V25.1 · QA release packaging — HRA credits addendum

Verified source metadata (10/10 exact versions) on 27 December 2026. Asset manifest: [G-M4 at integration d057349](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/blob/d057349b60901e1a193c62a64bef9fbda0aa02d7/Assets/External/Grap/Manifests/grap-models-manifest.json). Preserve the existing [NOTICE.txt](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/blob/d057349b60901e1a193c62a64bef9fbda0aa02d7/NOTICE.txt), which covers legacy assets. This addendum is not a replacement.

All ten source versions below are licensed under [CC BY 4.0 license](https://creativecommons.org/licenses/by/4.0/) ([legal code](https://creativecommons.org/licenses/by/4.0/legalcode)). Sources identify Kristen Browne and Heidi Schlehlein as creators, published by HuBMAP / Human Reference Atlas. The HRA does not endorse this project; educational visualization only, not a medical resource. Modifications listed below are from the project G-M4 manifest, not a new physical validation.

## Asset-specific credits

### 3D Reference Organ for Heart, Female, v1.3 — `bio.hra_heart_4chamber_separable`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm449.shrv.225
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/heart-female/v1.3/assets/3d-vh-f-heart.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/heart-female/v1.3/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Preserved all anatomical chamber/valve/vessel sub-meshes (including identifiable left ventricle), normalized to 0.15 m, decimated to mobile LOD0 (~22k tris) and LOD1 (~7.5k tris) — 10x lighter than baseline 243k FBX.

### 3D Reference Organ for Brain, Male, v1.4 — `bio.hra_brain_allen`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm538.nkct.649
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/brain-male/v1.4/assets/3d-allen-m-brain.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/brain-male/v1.4/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.18 m, decimated from 656,268 raw tris down to mobile-safe LOD0 (~24k tris) and LOD1 (~7.5k tris) while preserving anatomical sub-regions.

Additional source credit: Allen Institute for Brain Science / Allen brain reference atlas, Ding et al. (2016), *Comprehensive Cellular-Resolution Atlas of the Adult Human Brain*, Journal of Comparative Neurology 524, 3127–3481. HRA version-specific metadata expressly identifies the Allen-derived model and CC BY 4.0.

### 3D Reference Organ for Kidney, Male, Left, v1.3 — `bio.hra_kidney_nephron_lobes`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm759.jkkf.434
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/kidney-male-left/v1.3/assets/3d-vh-m-kidney-l.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/kidney-male-left/v1.3/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.13 m, preserved 22 separable anatomical sub-meshes, decimated from 83,692 tris to mobile LOD0 (~18k tris) and LOD1 (~6k tris) — 12x lighter than baseline 226k Than.fbx.

### 3D Reference Organ for Spinal Cord, Male, v1.1 — `bio.hra_spinal_cord_segments`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm575.vdjw.494
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/spinal-cord-male/v1.1/assets/3d-vh-m-spinal-cord.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/spinal-cord-male/v1.1/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.42 m spinal column length, preserved separable spinal nerve segments, decimated to LOD0 (~12k tris) and LOD1 (~4k tris).

### 3D Reference Organ for Pelvis, Male, v1.3 — `bio.hra_pelvis_skeletal`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm384.sbwx.873
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/pelvis-male/v1.3/assets/3d-vh-m-pelvis.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/pelvis-male/v1.3/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.28 m anatomical pelvis width, preserved skeletal sub-parts, decimated to LOD0 (~18k tris) and LOD1 (~6k tris).

### 3D Reference Organ for Small Intestine, Male, v1.2 — `bio.hra_small_intestine_digestive`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm789.xtdk.794
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/small-intestine-male/v1.2/assets/3d-vh-m-small-intestine.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/small-intestine-male/v1.2/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.24 m, preserved anatomical segments, decimated to mobile LOD0 (~15k tris) and LOD1 (~5k tris).

### 3D Reference Organ for Pancreas, Male, v1.2 — `bio.hra_pancreas_endocrine`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2023. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm368.xmjz.722
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/pancreas-male/v1.2/assets/3d-vh-m-pancreas.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/pancreas-male/v1.2/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.16 m, preserved anatomical regions, decimated to mobile LOD0 (~15k tris) and LOD1 (~5k tris).

### 3D Reference Organ for Lung, Male, v1.4 — `bio.hra_lung_respiratory_separable`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm532.klzd.394
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/lung-male/v1.4/assets/3d-vh-m-lung.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/lung-male/v1.4/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.26 m anatomical lung span, preserved separable trachea/bronchi/lobe sub-meshes, decimated to mobile LOD0 (~22k tris) and LOD1 (~7k tris).

### 3D Reference Organ for Liver, Male, v1.2 — `bio.hra_liver_lobes_separable`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm896.wmsl.867
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/liver-male/v1.2/assets/3d-vh-m-liver.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/liver-male/v1.2/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.21 m anatomical width, preserved separable hepatic lobes, decimated to mobile LOD0 (~18k tris) and LOD1 (~6k tris) — 3.3x lighter than baseline 60k Gan.fbx.

### 3D Reference Organ for Eye, Male, Left, v1.3 — `bio.hra_eye_cornea_retina_separable`
- Creators: Browne, Kristen; Schlehlein, Heidi. 2024. Publisher: HuBMAP.
- DOI: https://doi.org/10.48539/hbm769.rwtz.963
- Original 3D model: https://cdn.humanatlas.io/digital-objects/ref-organ/eye-male-left/v1.3/assets/3d-vh-m-eye-l.glb
- Official version metadata: https://human-reference-atlas.s3.us-east-2.amazonaws.com/digital-objects/ref-organ/eye-male-left/v1.3/doi.json
- License: CC BY 4.0 — https://creativecommons.org/licenses/by/4.0/
- Modifications (Lăng Kính STEM / Grap): Normalized to 0.12 m enlarged educational eye diameter, preserved separable optical & retinal layers, decimated from 346k baseline down to LOD0 (~20k tris) and LOD1 (~6.5k tris) — 17x lighter for Android.

## General HRA reference

Kristen Browne, Heidi Schlehlein, Bruce W. Herr II, Ellen Quardokus, Andreas Bueckle, and Katy Börner (2024), HuBMAP CCF 3D Reference Object Library: https://humanatlas.io/3d-reference-library.

## Release QA checklist (handoff to Grap #5)

- The G-M4 manifest contains 64 model pairs; ten are the HRA CC BY 4.0 entries above, rather than the seven in G-M3. The other 54 source records (NASA, PubChem, Poly Haven, RCSB and original Apache-2.0 models) remain documented in the manifest; reconcile the actual APK asset set and preserve their applicable notices and source credits. Asset hashes alone do not prove that notices reach users.
- Preserve existing LICENSE, NOTICE and LICENSE-DejaVu. Add a readable release notice or credits file alongside the APK, or make it accessible from the build itself, with the full applicable credits and license links. Verify release recipients can access it. Keep any supplied copyright or disclaimer notices. Include its SHA-256 in release evidence.
- This is a provenance and packaging check: 10/10 HRA DOI metadata records confirm CC BY 4.0 for the exact source versions. Final APK contents, actual credits packaging, non-HRA source terms and device behavior remain NOT RUN. Do not claim full legal clearance or device acceptance on this check. Parallel with P0 fixes; verify before distribution.

