"""Optional CPU model smoke test. Uses synthetic blank/noise tensors only.
Run with numpy and onnxruntime in an isolated environment outside Unity.
"""
import hashlib
from pathlib import Path
import time
import numpy as np
import onnxruntime as ort

root = Path(__file__).resolve().parents[2]
src = root/'Assets/_Project/Scripts/Hands/AuraHands'
runtime = (src/'UnityModels.cs').read_text()
assert 'TwoPalmDecoder.Decode(boxes,scores,anchors,.55f' in (src/'RgbPipeline.cs').read_text()
options = ort.SessionOptions()
options.intra_op_num_threads = options.inter_op_num_threads = 1
options.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
rng = np.random.default_rng(26)
print('CPUExecutionProvider sequential single thread, ORT', ort.__version__, 'numpy', np.__version__)
print('Real weights, synthetic negative inputs only. Not Unity, camera, or HONOR.')
for name, side, outputs in [
    ('hand_detector',192,[2016*18,2016]),
    ('hand_landmarks_detector',224,[63,1,1]),
]:
    file = root/'Assets/_Project/Hands/Resources/I10Hands'/(name+'.onnx')
    model = ort.InferenceSession(str(file),options,providers=['CPUExecutionProvider'])
    names = ['Identity','Identity_1','Identity_2'][:len(outputs)]
    assert all('"'+key+'"' in runtime for key in names)
    inp, = model.get_inputs()
    assert inp.shape == [1,side,side,3] and inp.type == 'tensor(float)'
    timings = []
    max_score = 0
    for i in range(36):
        data = (rng.random(inp.shape,dtype=np.float32) if i%4==3
                else np.full(inp.shape,(i%4)*.5,dtype=np.float32))
        start = time.perf_counter_ns()
        values = model.run(names,{inp.name:data})
        if i>=4:
            timings.append((time.perf_counter_ns()-start)*1e-6)
        assert [v.size for v in values] == outputs and all(np.isfinite(v).all() for v in values)
        if side == 192:
            score = 1/(1+np.exp(-float(values[1].max())))
            max_score = max(max_score,score)
            assert score < .55, 'False positive on synthetic negative input'
        else:
            assert all(0 <= float(v.item()) <= 1 for v in values[1:])
    p50,p95 = np.percentile(timings,[50,95])
    print(name,hashlib.sha256(file.read_bytes()).hexdigest())
    print(f'PASS finite outputs {outputs}, 4 warmups + 32 measured calls, host p50={p50:.2f} ms p95={p95:.2f} ms')
    if side == 192:
        print(f'PASS 0/36 negative frames above gate, maximum palm score={max_score:.5f}')
