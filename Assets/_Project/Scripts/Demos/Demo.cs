using System;
using UnityEngine;

namespace CardboardXR.Demos
{
    // Presentation state is independent of the published AURA topic IDs.
    public enum LessonView
    {
        None, Body, Heart, HeartSeparated, Lungs, Anatomy,
        LabOverview, LabTools, LabChemicals, LabExperiment, LabMicroscope,
        MathAxes, MathCubeSection, Geography, MathOffline, GeographyOffline, PhysicsOffline
    }

    // The root of a demo scene. DemoManager calls OnDemoEnter once the scene has loaded and Core has
    // switched to what the demo needs, and OnDemoExit before unloading it, while Core is still as
    // the demo left it. Subclass it for each demo; anything a demo changed in Core that DemoManager
    // doesn't put back (see DemoRequirements) is the demo's to put back in OnDemoExit.
    public class Demo : MonoBehaviour
    {
        public virtual void OnDemoEnter(CoreServices core) { }

        public virtual void OnDemoExit(CoreServices core) { }
        public virtual int AuraTopic => -1;
        public virtual LessonView CurrentLessonView => LessonView.None;
        public int AuraContextRevision { get; private set; }
        public event Action LessonContextChanged;

        protected void NotifyLessonContextChanged()
        {
            AuraContextRevision++;
            LessonContextChanged?.Invoke();
        }

        public virtual string AuraFocus => "";
        public virtual bool AuraControlsAvailable => AuraTopic >= 0;
        public virtual Transform AuraModel => null;
        public virtual bool AuraOpenTools() => false;
        public virtual bool AuraSelectTool(string name) => false;
        public virtual bool AuraExecute(string action, int index) => false;
    }
}
