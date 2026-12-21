namespace CardboardXR.Demos {
    internal sealed class TrackingTimeout {
        float missing;
        public void Reset() { missing=0; }
        public bool Step(bool six, bool tracking, float dt) {
            if (!six || tracking) { Reset(); return false; }
            if (dt>0) missing+=System.Math.Min(dt,0.25f);
            if (missing<8f) return false;
            Reset(); return true;
        }
    }
}
