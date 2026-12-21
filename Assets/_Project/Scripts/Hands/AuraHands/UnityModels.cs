// H09 modifications to the CardboardXR.Hands 192/224 inference path.
// Use the existing project assets, named outputs and asynchronous readback only.
using System;
using System.Threading.Tasks;
using Unity.InferenceEngine;

namespace AuraHands {
    public sealed class UnityModels : IModels {
        readonly Worker detector,landmarker;
        readonly Tensor<float> palm,region;
        readonly int boxes,scores,points,presence,right;
        static int Output(Model m,string key) {
            for(int i=0;i<m.outputs.Count;i++) if(m.outputs[i].name==key) return i;
            throw new ArgumentException("Missing hand model output "+key);
        }
        public UnityModels(ModelAsset palmAsset,ModelAsset landmarkAsset, BackendType backend) {
            var a=ModelLoader.Load(palmAsset); var b=ModelLoader.Load(landmarkAsset);
            boxes=Output(a,"Identity"); scores=Output(a,"Identity_1");
            points=Output(b,"Identity"); presence=Output(b,"Identity_1"); right=Output(b,"Identity_2");
            try {
                detector=new Worker(a, backend);
                landmarker=new Worker(b, backend);
                palm=new Tensor<float>(new TensorShape(1,192,192,3));
                region=new Tensor<float>(new TensorShape(1,224,224,3));
            } catch { Dispose(); throw; }
        }
        static async Task Read(Worker worker,int index,float[] output) {
            var buffer=worker.PeekOutput(index) as Tensor<float>;
            if(buffer==null) throw new InvalidOperationException("Expected float tensor");
            using(var copy=await buffer.ReadbackAndCloneAsync()) {
                if(copy.shape.length!=output.Length) throw new InvalidOperationException("Unexpected tensor length");
                for(int i=0;i<output.Length;i++) output[i]=copy[i];
            }
        }
        public async Task Detect(float[] rgb,float[] b,float[] s) {
            palm.Upload(rgb); detector.Schedule(palm);
            await Task.WhenAll(Read(detector, scores, s), Read(detector, boxes, b));
        }
        public async Task Landmarks(float[] rgb,float[] xyz,float[] p,float[] r) {
            region.Upload(rgb); landmarker.Schedule(region);
            await Task.WhenAll(Read(landmarker, points, xyz), Read(landmarker, presence, p),
                Read(landmarker, right, r));
        }
        public void Dispose() {
            detector?.Dispose(); landmarker?.Dispose(); palm?.Dispose(); region?.Dispose();
        }
    }
}
