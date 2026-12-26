using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Immutable MR-01 V2 visual design tokens sampled from DESIGN-SYSTEM/MR01/v2 (63 official PNGs)
    /// and HONOR Magic6 Pro Cardboard XR stereo safe-area calibration parameters.
    /// Visual Screen IDs (H01..U05) are strictly design/QA identifiers and NEVER replace API 0.2 runtime IDs (0..15).
    /// </summary>
    public static class Mr01StyleTokens
    {
        // Core MR-01 V2 Frosted Dark Glass Palette
        public static readonly Color GlassPanelFill = new Color(0.118f, 0.161f, 0.188f, 0.84f);   // #1E2930 @ 84%
        public static readonly Color GlassCardFill  = new Color(0.165f, 0.216f, 0.247f, 0.78f);   // #2A373F @ 78%
        public static readonly Color DockPillFill   = new Color(0.102f, 0.141f, 0.169f, 0.86f);   // #1A242B @ 86%
        public static readonly Color GlassBorder    = new Color(0.651f, 0.769f, 0.824f, 0.28f);   // Soft glass rim

        // Semantic Accents (verified against H03, A01, C01, U01-U05)
        public static readonly Color AccentCyan     = new Color(0.220f, 0.851f, 0.914f, 1.00f);   // #38D9E9 Active / AURA
        public static readonly Color AccentLive     = new Color(0.204f, 0.827f, 0.600f, 1.00f);   // #34D399 Cast Live
        public static readonly Color AccentWarning  = new Color(0.957f, 0.714f, 0.247f, 1.00f);   // #F4B63F Offline / Lost
        public static readonly Color AccentDanger   = new Color(0.898f, 0.282f, 0.231f, 1.00f);   // #E5483B REC / Stop
        public static readonly Color TextPrimary    = new Color(0.957f, 0.973f, 0.980f, 1.00f);   // #F4F8FA
        public static readonly Color TextSecondary  = new Color(0.651f, 0.718f, 0.761f, 1.00f);   // #A6B7C2

        // Reference Aspect Ratios (DESIGN-SYSTEM/MR01/v2)
        public const int LandscapeRefWidth  = 1344;
        public const int LandscapeRefHeight = 756;
        public const int PortraitRefWidth   = 756;  // P04_WebDienThoai9_16.png
        public const int PortraitRefHeight  = 1344;

        // Default runtime safe-area calibration (configurable at runtime for Shinecon G13; not locked to legacy S05/S06).
        public const float DefaultBottomDockInsetNormalized   = 0.085f;
        public const float DefaultTopStatusInsetNormalized    = 0.060f;
        public const float DefaultSideMarginNormalized        = 0.050f;
        public const float Magic6ProBottomDockInsetNormalized = DefaultBottomDockInsetNormalized;
        public const float Magic6ProTopStatusInsetNormalized  = DefaultTopStatusInsetNormalized;
        public const float Magic6ProSideMarginNormalized      = DefaultSideMarginNormalized;
        public const float WorldCanvasMetersPerPixel          = 0.00085f;
        public const float DefaultPanelDistanceMeters         = 1.15f;
    }

    public enum Mr01ScreenId
    {
        // 01_KhoiDong_DieuHuong
        H01, H02, H03, H04, H05, H06,
        // 02_TrinhChieu
        P01, P02, P03, P04, P05, P06,
        // 03_SinhHoc
        S01, S02, S03, S04, S05, S06, S07, S08, S09,
        // 04_HoaHoc
        C01, C02, C03, C04, C05,
        // 05_ToanHoc
        T01, T02, T03, T04, T05,
        // 06_VatLi
        V01, V02, V03, V04,
        // 07_MonKhac
        K01, K02, K03,
        // 08_LamQuenThaoTac
        L01, L02, L03, L04, L05, L06, L07, L08, L09, L10, L11, L12,
        // 09_AURA
        A01, A02, A03, A04, A05, A06, A07, A08,
        // 10_HeThong_UngDung (visual content verified; see HANDOFF/gemini/MR01_V2_63_Screens_Unity_Mapping.md)
        U01, U02, U03, U04, U05
    }

    public enum Mr01RoomType
    {
        Lobby,
        Aura,
        Chemistry,
        Biology,
        Physics,
        Mathematics,
        Geography,
        ClassroomCast,
        SystemSettings
    }

    public enum Mr01FloatingAppType
    {
        YouTube,
        PdfReader,
        WebBrowser
    }

    public enum Mr01AuraVisualState
    {
        Idle,           // A01
        Listening,      // A02
        Processing,     // A03
        Speaking,       // A04
        PointLeftVentricle, // A05
        ExplodeHeart,   // A06
        TwoHandHold,    // A07
        Offline         // A08
    }
}
