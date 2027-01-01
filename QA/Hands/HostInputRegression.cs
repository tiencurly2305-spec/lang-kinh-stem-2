// Runs extracted I10HandHost methods against deterministic stand-ins, without the Unity player.
using System;
using System.Collections.Generic;
using AuraHands;

partial class HostInputRegression
{
    readonly Dictionary<int, Capture> capture = new();
    readonly Dictionary<Side, Capture> releaseCandidates = new();
    readonly Dictionary<string, Target> targets = new();
    bool core = true, FreshView = true, DirectInput, WorldInputAvailable = true;
    bool hasView, depthReady, headMoving;
    H09Capture.View view;
    Bottle pouring, leftTilt, rightTilt;
    bool labMode = true;
    string restoreWindow;
    int accepted;
    bool canRestore = true;
    Func<Side, bool, bool> palmMenu;
    Side menuHand;
    readonly MrWindowDrag restorableWindow = new();

    sealed partial class Capture
    {
        public Target Target = new();
        public Body ObjectToMove = new();
        public Body Body = new();
        public int? NextPosition, NextRotation;
    }

    sealed class Body
    {
        public bool isKinematic = true;
        public int Position, Rotation;
        public void MovePosition(int value) => Position = value;
        public void MoveRotation(int value) => Rotation = value;
        public static implicit operator bool(Body value) => value != null;
    }

    sealed class Target
    {
        public (string Id, int Type) Hit = ("object", 0);
        public bool Object = true;
        public Binding Model = new();
    }
    sealed class Stream { public bool HasCapture; }
    readonly Stream stream = new();
    sealed class Binding
    {
        public bool SpatiallyReady = true;
        public Func<Body, bool> OnHandRelease;
        public Body ReleaseBody;
        public void ApplyGravityRelease() => ReleaseBody.isKinematic = false;
        public static implicit operator bool(Binding binding) => binding != null;
    }

    public sealed class Bottle
    {
        public bool Open = true, Aligned = true;
        public int Flow = 1;
        public bool NearReceiver() => Aligned;
        public void SetFlow(float value) => Flow = (int)value;
    }

    static class H09Capture
    {
        public readonly record struct View(long TimestampMs, (int rotation, int position) Pose = default);
    }

    static class Quaternion { public static int Angle(int a, int b) => Math.Abs(a - b); }
    static class Vector3 { public static int Distance(int a, int b) => Math.Abs(a - b); }
    sealed class MrWindowDrag
    {
        public int Restores;
        public void RestoreAuthoredPose() => Restores++;
    }

    bool TryGetRestoreHandle(string id, out MrWindowDrag handle)
    {
        handle = canRestore && id == "window" ? restorableWindow : null;
        return handle != null;
    }

    bool Alive(string id) => id == "object";
    bool CanManipulate(bool model) => model;

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void Run(string[] args)
    {
        if (args.Length == 0 || args[0] == "release") new HostInputRegression().SharedRelease();
        if (args.Length == 0 || args[0] == "motion") new HostInputRegression().Physics();
        if (args.Length == 0 || args[0] == "pour") new HostInputRegression().Pour();
        if (args.Length == 0 || args[0] == "restore") new HostInputRegression().Restore();
        if (args.Length == 0 || args[0] == "menu") new HostInputRegression().PalmMenu();
    }

    void CheckLastStep(Capture held) { }
    void ReturnBody(Body body, bool cancelled) { }

    void SharedRelease()
    {
        var held = releaseCandidates[Side.Both] = new Capture();
        var binding = held.Target.Model;
        binding.ReleaseBody = held.Body;
        var release = new Intent { hand=Side.Left, targetId="object", kind=Gesture.Release, phase=Phase.End };
        stream.HasCapture = true;
        ReleaseToPhysics(release);
        Check(held.Body.isKinematic, "staggered release stole remaining hand");
        stream.HasCapture = false;
        ReleaseToPhysics(release);
        Check(!held.Body.isKinematic, "shared release left body in air");
        held.Body.isKinematic = true;
        ReleaseToPhysics(release);
        Check(held.Body.isKinematic, "duplicate release");
        int stores = 0;
        binding.OnHandRelease = obj => { stores++; return obj == held.ObjectToMove; };
        releaseCandidates[Side.Left] = held;
        binding.SpatiallyReady = false;
        ReleaseToPhysics(release);
        Check(stores == 0 && held.Body.isKinematic, "stale anchor returned item");
        binding.SpatiallyReady = true;
        releaseCandidates[Side.Left] = held;
        ReleaseToPhysics(release);
        Check(stores == 1 && held.Body.isKinematic, "stored item dropped too");
        releaseCandidates[Side.Left] = held;
        Frame(new H09Capture.View(300));
        ReleaseToPhysics(release);
        Check(stores == 1, "old candidate survived across frame");
        Console.WriteLine("PASS SIM shared gravity, staggered hold, duplicate, anchor loss, dock and stale release");
    }

    void Physics()
    {
        var left = capture[1] = new Capture { NextPosition = 1, NextRotation = 2 };
        var right = capture[2] = new Capture { NextPosition = 3 };
        FixedUpdate();
        Check(left.Body.Position == 1 && left.Body.Rotation == 2 && right.Body.Position == 3,
            "two valid independent motions must apply");

        left.NextPosition = 10;
        WorldInputAvailable = false;
        FixedUpdate();
        WorldInputAvailable = true;
        FixedUpdate();
        Check(left.Body.Position == 1, "pose from before tracking loss must be discarded");

        left.NextRotation = 10;
        DirectInput = true;
        ValidateWorldInput();
        DirectInput = false;
        FixedUpdate();
        Check(left.Body.Rotation == 2, "touch between physics ticks must discard pending pose");

        left.NextPosition = 10;
        Frame(new H09Capture.View(25));
        right.NextPosition = 4;
        FixedUpdate();
        Check(left.Body.Position == 1 && right.Body.Position == 4,
            "a frame with one visible hand must advance that hand without replaying the hidden hand");

        left.NextPosition = 5;
        FixedUpdate();
        Check(left.Body.Position == 5, "the recovered hand must still be able to move");
        Console.WriteLine("PASS H09 Rigidbody queue: dual motion, invalid tracking, touch, one hand missing, resume");
    }

    void Pour()
    {
        var bottle = pouring = new Bottle();
        Check(CanPour(bottle) && !CanPour(new Bottle()), "wrong bottle owner");
        ValidateWorldInput();
        Check(bottle.Flow == 1, "authorized aligned pour must keep flowing");
        FreshView = false;
        ValidateWorldInput();
        Check(bottle.Flow == 0 && pouring == null, "stale H09 frames must stop the pour");
        FreshView = true;
        ValidateWorldInput();
        Check(bottle.Flow == 0, "fresh input alone must not restart the pour");

        bottle = pouring = new Bottle();
        WorldInputAvailable = false;
        ValidateWorldInput();
        Check(bottle.Flow == 0, "3DoF or anchor loss must stop the pour");

        WorldInputAvailable = true;
        bottle = pouring = new Bottle { Aligned = false };
        ValidateWorldInput();
        Check(bottle.Flow == 0, "moving away from the receiver must stop the pour");
        foreach (bool reverse in new[]{false,true}) {
            var first=new Bottle();
            var second=new Bottle();
            var a=reverse?Side.Right:Side.Left;
            var b=reverse?Side.Left:Side.Right;
            SetTilt(a, first);
            SetTilt(b, second);
            Check(CanPour(first) && CanPour(second), "tilt overwritten");
            second.Aligned=false;
            Check(CanPour(first) && !CanPour(second), "one miss stopped both bottles");
            Frame(new H09Capture.View(reverse?200:100));
            second.Aligned=true;
            Check(!CanPour(first) && !CanPour(second), "new frame must renew tilt");
            SetTilt(b, second);
            Check(CanPour(second) && !CanPour(first), "partial reacquisition");
            DirectInput=true;
            ValidateWorldInput();
            DirectInput=false;
            Check(!CanPour(second), "touch resumed old tilt");
        }
        Console.WriteLine("PASS SIM independent left/right tilts both orders, one misaligned, missing renewal and touch");
        Console.WriteLine("PASS H09 pour watchdog: fresh, stale, no implicit restart, anchor loss, unaligned");
    }

    void PalmMenu()
    {
        var calls = new List<(Side, bool)>();
        BindPalmMenu((side, shown) => { calls.Add((side, shown)); return true; });
        bool Emit(Side hand, Phase phase, bool authorized = true) =>
            ApplyPalmMenu(new Intent { kind = Gesture.PalmMenu, hand = hand, phase = phase }, authorized);
        Check(!Emit(Side.Both, Phase.Begin) && !Emit(Side.Left, Phase.Begin, false), "untrusted menu open");
        Check(Emit(Side.Left, Phase.Begin) && !Emit(Side.Right, Phase.Begin), "menu should have one hand owner");
        Check(!Emit(Side.Right, Phase.Cancel) && Emit(Side.Left, Phase.Cancel, false), "occlusion must close only the owning menu");
        capture[1] = new Capture();
        Check(!Emit(Side.Right, Phase.Begin), "a held object must prevent the menu opening over it");
        capture.Clear();
        Check(Emit(Side.Right, Phase.Begin), "second hand can open after the first closes");
        BindPalmMenu(null);
        Check(calls.Count == 4 && calls[0] == (Side.Left, true) && calls[1] == (Side.Left, false) &&
            calls[2] == (Side.Right, true) && calls[3] == (Side.Right, false), "unexpected MR-01 menu pulse");
        Console.WriteLine("PASS H09 palm menu lifecycle: one owner, overlap blocked, stale/cancel and unbind close");
    }

    void Restore()
    {
        void Emit(Phase phase, string id = "window", bool authorized = true, Side hand = Side.Both) =>
            ApplyWindowRestore(new Intent { kind = Gesture.Restore, mode = Mode.Restore, phase = phase,
                hand = hand, targetId = id }, authorized);

        Emit(Phase.End);
        Emit(Phase.Begin, hand: Side.Left);
        Emit(Phase.End);
        Check(restorableWindow.Restores == 0, "an unarmed or single-hand reset must be ignored");
        Emit(Phase.Begin);
        Emit(Phase.Begin);
        Emit(Phase.End, "other");
        Check(restoreWindow == "window" && restorableWindow.Restores == 0, "restore must keep its original window");
        Emit(Phase.Cancel);
        Emit(Phase.End);
        Emit(Phase.Begin);
        Emit(Phase.End, authorized: false);
        Emit(Phase.Begin);
        canRestore = false;
        Emit(Phase.End);
        Check(restorableWindow.Restores == 0, "cancel, stale input and pin must prevent restore");
        canRestore = true;
        Emit(Phase.Begin);
        Emit(Phase.End);
        Emit(Phase.End);
        Check(restorableWindow.Restores == 1 && accepted == 1, "restore should apply once to the captured window");
        Console.WriteLine("PASS H09 Restore consumer: preview, scoped confirmation, cancel, stale input, pin, one-shot");
    }
}
