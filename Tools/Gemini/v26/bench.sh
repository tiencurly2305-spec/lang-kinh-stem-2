#!/usr/bin/env bash
# Pass an offline cache, extracted speech root and an empty log directory.
set -euo pipefail
cache=$(realpath "$1")
speech=$(realpath "$2")
out=$(realpath "$3")
cd "$(dirname "$0")"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
api="$cache/sherpa-onnx-v1.12.31.jar"
jni="$cache/sherpa-onnx-native-lib-linux-x64-v1.12.31.jar"
python3 -B -c 'from pack import *; import sys; [verified(Path(sys.argv[1]),k) for k in ["api","linux"]]' "$cache"
compiler=(javac)
if [[ -n "${ECJ_JAR:-}" ]]; then compiler=(java -jar "$ECJ_JAR" -1.8); fi
"${compiler[@]}" -proc:none -encoding UTF-8 -classpath "$api" -d "$tmp" SpeechEngine.java NativeCheck.java
run_synthetic() {
    java -cp "$tmp:$api:$jni" vn.langkinhstem.aura.NativeCheck "$speech" 2>"$tmp/native.err"
    if grep -q 'Raw text:' "$tmp/native.err"; then echo "unexpected verbose native diagnostics" >&2; exit 1; fi
}
cat commands.txt turns.txt wake.txt | run_synthetic > "$out/synthetic.log"
for i in 1 2 3; do
    sed 's/^/xin chào trợ lý /' commands.txt | run_synthetic > "$out/wake-$i.log"
done
sed 's/^/xin chào trợ lý /;s/mở youtube$/mở video/;s/mở pdf$/mở tài liệu/;s/$/ giúp tôi/' commands.txt | run_synthetic > "$out/polite.log"
python3 -B summarize.py "$out" | tee "$out/accuracy.log"
