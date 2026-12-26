# Cấu trúc tại ca5cdba
Sơ đồ quan hệ theo mã nguồn, không xác nhận thiết bị.

    Core → StereoRig + PassthroughController → camera / pose
           ArPoseSource + HeadPoseFusion → PlacementSurface → AnchorPlacer
           H09Capture → I10FrameBridge → HandPipeline → I10HandHost
                                                   ↘ hit UI / vật thể / LessonGate
    MrHome → I13Panel + I13Prefab → Resources/I13 → prefab MR-01 / học liệu
    LessonPanel → AuraCards (offline) → AuraBridge nếu ghép phiên
           HTTPS 8788 /ask → Tools/Gemini/relay.py → Gemma → Ollama → thẻ
    MrHome.OpenClassroom → II10Classroom → I10CastHost / I10CastBridge
           → JPEG / RTC theo cấu hình → Tools/Cast/relay → viewer

17 asmdef. CardboardXR.Demos kết nối bài học, CardboardXR.Hands chứa namespace AuraHands, CardboardXR.Interaction phụ trách gaze, CardboardXR.Stereo và Tracking xử lý pose. CardboardXR.UI phụ trách UI. Adapter CardboardXR.Gemini.Assets ở nhánh Gemini cần rà phụ thuộc riêng. Không coi đường 3DoF là tracking không gian 6DoF.
