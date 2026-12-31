"""Collect numeric AURA/Android counters on an authorized physical test device."""
import argparse
import csv
import re
import subprocess
import time


def adb(*args):
    return subprocess.check_output(["adb", *args], text=True, errors="replace", timeout=15)


def number(pattern, text):
    match = re.search(pattern, text, re.IGNORECASE | re.MULTILINE)
    return match.group(1) if match else ""


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--package", required=True)
    p.add_argument("--phase", required=True, choices=("off", "handsfree"))
    p.add_argument("--out", required=True)
    p.add_argument("--minutes", type=int, default=30)
    a = p.parse_args()
    if not re.fullmatch(r"[a-zA-Z][a-zA-Z0-9_.]+", a.package) or a.minutes < 1:
        p.error("Use the Android package id and a duration of at least one minute.")
    if adb("get-state").strip() != "device":
        p.error("Connect and authorize one HONOR device.")
    start = time.monotonic()
    android_start = adb("shell", "date", "+%s").strip() + ".000"
    with open(a.out, "x", newline="", encoding="utf-8") as f:
        writer = csv.writer(f)
        writer.writerow(("phase", "elapsed_s", "device_online", "battery_pct", "battery_deci_c",
                         "thermal_status", "app_pss_kb", "app_cpu_pct"))
        for sample in range(a.minutes + 1):
            time.sleep(max(0, start + sample * 60 - time.monotonic()))
            online = True
            try:
                thermal = adb("shell", "dumpsys", "thermalservice")
                battery = adb("shell", "dumpsys", "battery")
                memory = adb("shell", "dumpsys", "meminfo", a.package)
                cpu_lines = adb("shell", "dumpsys", "cpuinfo").splitlines()
                cpu = next((line for line in cpu_lines if re.search(
                    rf"^\s*[\d.]+%\s+\d+/{re.escape(a.package)}:", line)), "")
            except (OSError, subprocess.SubprocessError):
                online = False
                thermal = battery = memory = cpu = ""
            writer.writerow((a.phase, round(time.monotonic() - start), int(online),
                             number(r"^\s*level:\s*(\d+)", battery),
                             number(r"^\s*temperature:\s*(-?\d+)", battery),
                             number(r"(?:(?:\bThermal Status\b)|(?:\bmStatus\b))\s*[:=]\s*(\d+)", thermal),
                             number(r"TOTAL PSS:\s*(\d+)", memory) or number(r"^\s*TOTAL\s+(\d+)\b", memory),
                             number(r"^\s*([\d.]+)%", cpu)))
            f.flush()

    # Read fixed tags in memory, then keep only numeric durations.
    metrics = adb("logcat", "-d", "-T", android_start, "-s", "STEM-AURA:I", "Unity:I", "*:S")
    samples = re.findall(r"\b(asr-result-ms|tts-start-ms|pack-prepare-ms|pack-decode-ms|endpoint-to-first-playback-observed-ms)=(\d+)\b", metrics)
    with open(a.out + ".voice.csv", "x", newline="", encoding="utf-8") as f:
        writer = csv.writer(f)
        writer.writerow(("phase", "metric", "milliseconds"))
        writer.writerows((a.phase, metric, duration) for metric, duration in samples)
    turns = sorted(int(ms) for metric, ms in samples if metric == "endpoint-to-first-playback-observed-ms")
    if turns:
        import math
        print("Playback observation only, n=%d p50=%d p95=%d ms" % (
            len(turns), turns[math.ceil(len(turns)*.50)-1], turns[math.ceil(len(turns)*.95)-1]))
    else:
        print("NOT RUN no paired playback observations")


if __name__ == "__main__":
    main()
