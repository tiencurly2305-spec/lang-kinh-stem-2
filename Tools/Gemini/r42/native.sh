#!/usr/bin/env bash
# Build the recognition-only Sherpa JNI library on Linux x86_64. No Android app build.
set -euo pipefail
: "${ANDROID_NDK:?use NDK r27c}"
work=$(realpath "$1")
cd "$work"
test ! -e src && test ! -e arm && test ! -e ortarm || { echo "Use a fresh directory"; exit 1; }
curl -fLsS https://codeload.github.com/k2-fsa/sherpa-onnx/tar.gz/refs/tags/v1.12.31 -o src.tgz
curl -fLsS https://github.com/csukuangfj/onnxruntime-libs/releases/download/v1.23.2/onnxruntime-android-arm64-v8a-static_lib-1.23.2.zip -o armort.zip
sha256sum -c <<'CHECKS'
d3dde2a8a853539a76b48289c79131587697ccf9e48f1e283248a1a16f1ad819  src.tgz
589a57f5bfe18f36866cb5e13b4d720c2eab84dea838674ace4f83ebb42a5cc3  armort.zip
CHECKS
mkdir src
tar -xzf src.tgz -C src --strip-components=1
unzip -q armort.zip
mv onnxruntime-android-arm64-v8a-static_lib-1.23.2 ortarm
# The pinned static CPU-only ORT has no NNAPI factory or header. Disable
# only those two conditional blocks in the temporary upstream source.
session=src/sherpa-onnx/csrc/session.cc
test "$(grep -c '^#if __ANDROID_API__ >= 27$' "$session")" = 2
sed -i 's/^#if __ANDROID_API__ >= 27$/#if 0 \/\/ R42: static ORT CPU build excludes NNAPI/' "$session"
export SHERPA_ONNXRUNTIME_LIB_DIR="$work/ortarm/lib/" SHERPA_ONNXRUNTIME_INCLUDE_DIR="$work/ortarm/include/"
cmake -S src -B arm -GNinja -DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK/build/cmake/android.toolchain.cmake" \
 -DSHERPA_ONNX_ENABLE_TTS=OFF -DSHERPA_ONNX_ENABLE_SPEAKER_DIARIZATION=OFF \
 -DSHERPA_ONNX_ENABLE_BINARY=OFF -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF \
 -DSHERPA_ONNX_ENABLE_PORTAUDIO=OFF -DSHERPA_ONNX_ENABLE_WEBSOCKET=OFF \
 -DSHERPA_ONNX_ENABLE_JNI=ON -DSHERPA_ONNX_LINK_LIBSTDCPP_STATICALLY=OFF \
 -DSHERPA_ONNX_ENABLE_C_API=OFF -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-29 \
 -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON -DCMAKE_INTERPROCEDURAL_OPTIMIZATION=OFF
cmake --build arm --target sherpa-onnx-jni -j4
"$ANDROID_NDK/toolchains/llvm/prebuilt/linux-x86_64/bin/llvm-strip" --strip-unneeded \
 -o libsherpa-onnx-jni.so arm/lib/libsherpa-onnx-jni.so
readelf -d libsherpa-onnx-jni.so | grep NEEDED
sha256sum libsherpa-onnx-jni.so
