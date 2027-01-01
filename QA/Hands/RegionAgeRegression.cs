using System;
using System.Threading.Tasks;
using AuraHands;
using CardboardXR.Hands;
using Unity.Collections;

static class RegionAgeRegression
{
    internal sealed class Model : IModels
    {
        readonly Action slowFirstPass;
        public int Detections;
        public int LandmarkPasses;
        public Action SlowSecondHand;

        public Model(Action slowFirstPass) => this.slowFirstPass = slowFirstPass;

        public Task Detect(float[] input, float[] boxes, float[] scores)
        {
            var anchors = PalmDecoder.CreateAnchors();
            for (int index = 0; index < 2; index++)
            {
                var offset = index * 18;
                var x = .27f + index * .46f;
                boxes[offset] = 192 * (x - anchors[index].x);
                boxes[offset + 1] = 192 * (.52f - anchors[index].y);
                boxes[offset + 2] = boxes[offset + 3] = 38f;
                boxes[offset + 4] = boxes[offset];
                boxes[offset + 5] = 192 * (.61f - anchors[index].y);
                boxes[offset + 8] = boxes[offset];
                boxes[offset + 9] = 192 * (.42f - anchors[index].y);
                scores[index] = 8;
            }
            if (++Detections == 1) slowFirstPass();
            return Task.CompletedTask;
        }

        public Task Landmarks(float[] rgb, float[] xyz, float[] presence, float[] side)
        {
            side[0] = LandmarkPasses++ % 2 == 0 ? .01f : .99f;
            if (LandmarkPasses % 2 == 0) SlowSecondHand?.Invoke();
            presence[0] = .98f;
            for (int i = 0; i < 21; i++)
            {
                xyz[i * 3] = 80 + i % 5 * 14;
                xyz[i * 3 + 1] = 90 + i / 5 * 15;
            }
            return Task.CompletedTask;
        }

        public void Dispose() { }
    }

    public static async Task Run()
    {
        long clock = 0, sequence = 0;
        var adapter = new H09Adapter();
        var scenario = new Scenario();
        adapter.Start(Scenario.Session, scenario);
        var model = new Model(() => clock += 190);
        var frame = new NativeArray<byte>(new byte[64 * 64 * 4]);
        using var pipeline = new RgbPipeline(model, adapter, () => clock);
        int poses = 0;
        pipeline.BeforeSubmit = _ => poses++;
        async Task At(long time)
        {
            clock = time;
            if (!pipeline.Offer(Scenario.Session, ++sequence, time, frame, 64, 64, scenario.map))
                throw new InvalidOperationException("Exposure did not enter queue");
            pipeline.Pump();
            await pipeline.Work;
            if (pipeline.Error != null) throw pipeline.Error;
            Console.WriteLine($"time={time} now={clock} started={pipeline.Busy} stale={pipeline.Stale} detections={model.Detections} landmarks={model.LandmarkPasses} deliveries={pipeline.Delivered} seen={pipeline.HandsSeen} old={adapter.Input.Counters[HandCount.OldSample]}");
        }

        await At(0);
        if (model.LandmarkPasses != 0 || pipeline.Delivered != 0 || pipeline.Stale != 1)
            throw new InvalidOperationException("Expired palm pass must keep crop without spending more inference or emitting intents");

        await At(200);
        if (model.Detections != 1 || model.LandmarkPasses != 2 || pipeline.Delivered != 1 ||
            pipeline.PeakRawHands != 2 || pipeline.HandsSeen != 2)
            throw new InvalidOperationException("Fresh exposure should reuse both regions and track two hands");

        model.SlowSecondHand = () => clock += 190;
        await At(250);
        if (pipeline.Delivered != 1 || pipeline.Stale != 2)
            throw new InvalidOperationException("Do not publish half a pair on landmark timeout");
        model.SlowSecondHand = null;
        await At(450); // Tick cancels at exactly this timestamp.
        // R4.2 permits an observation behind the cancellation barrier to
        // rebuild tracking, but it cannot publish a pose or either ray.
        if (poses != 1 || pipeline.Delivered != 2 || pipeline.Stale != 2 ||
            pipeline.TrySeenAim(Side.Left, out _, out _) || pipeline.TrySeenAim(Side.Right, out _, out _))
            throw new InvalidOperationException("A rejected frame refreshed the pose at cancellation");
        await At(500);
        if (model.Detections != 1 || pipeline.Delivered != 3 || poses != 2 || pipeline.HandsSeen != 2)
            throw new InvalidOperationException($"Second-hand timeout discarded a usable pair of regions: detections={model.Detections} delivered={pipeline.Delivered} seen={pipeline.HandsSeen} raw={pipeline.DetectedHands}");

        clock = 800;
        pipeline.Pump();
        await At(900);
        if (model.Detections != 2) throw new InvalidOperationException("ROI must expire after a long camera gap");
        Console.WriteLine("PASS SIMULATED two ROIs survive expired inference, stale poses are suppressed, long camera gap reacquires");
    }
}
