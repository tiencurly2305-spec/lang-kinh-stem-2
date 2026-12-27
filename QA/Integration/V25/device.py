"""V25 manual observation ledger. Never records media, audio, serial numbers or raw logs."""
import argparse
import csv
import json
from pathlib import Path
import re
import subprocess
import sys

from run_v25 import PACKAGE, digest, require

GESTURES = ("Enter Point Hover Tap DoubleTap Drag Release Grab Drop Twist Push Pull Page Scroll "
            "PalmMenu Transform Enlarge Shrink Steer Tilt PullBoth PushBoth Separate Assemble "
            "Experiment Resize FrameRegion Restore").split()
CHECKS = {
    "cold": "Khởi động lạnh 3 lần, không laptop/mạng. Camera và tay sẵn sàng sau cấp quyền.",
    "permissions": "Từ chối và cấp lại camera/mic riêng. Tạm dừng, trở lại, không thu nền.",
    "left": "Chỉ tay trái, chụm trên nút. Một sự kiện đúng đích.",
    "right": "Chỉ tay phải, chụm trên nút. Một sự kiện đúng đích.",
    "left-active": "Hai tay trong ảnh. Chỉ trái chụm, tay phải mở đi qua nút, không mất chọn.",
    "right-active": "Hai tay trong ảnh. Chỉ phải chụm, tay trái mở đi qua nút, không mất chọn.",
    "independent": "Giữ hai vật khác nhau, thả từng bên. Không đổi chủ, vật còn lại vẫn theo tay.",
    "recovery": "Che một tay rồi đưa lại khi còn chụm. Không click giả, không tự nắm lại.",
    "object": "Kéo, xoay, đổi tỉ lệ vật. Thả trên bàn, va chạm, không xuyên.",
    "panel": "Kéo, xoay, đổi cỡ và ghim bảng. Nút vẫn đúng tọa độ ở cả hai mắt.",
    "ray": "Trỏ giữa, trái, phải, dưới. Đối chiếu frame ID, thời điểm pose, ray và hit.",
    "fov": "Hai mắt đúng tỉ lệ, không dải xám trong vùng nhìn, không crop sai ở mép.",
    "anchor": "Ngồi cầm máy. Neo mốc, quay ±20–30°, dịch 20–30 cm rồi về. Ghi provider, pose, trôi có chuẩn.",
    "plane": "Xác nhận sàn trước đặt bàn/tủ. Ghi trạng thái plane, mất pose và định vị lại không nhảy.",
    "fallback": "ARCore không có hoặc timeout. Kiểm nhãn 3DoF/marker/manual, tay UI và khôi phục.",
    "camera-wide": "Đối chiếu backend/camera ID, cấu hình hỗ trợ, FOV đo được và ray mép/dưới; không zoom giả hoặc đánh đổi 6DoF không báo.",
    "ui-reachability": "Đối chiếu inventory action ID cũ → menu mới; thử từng đường dẫn 100% trừ U04, ghi số đạt/tổng và lỗi cụ thể.",
    "ui-shell": "Chỉ một dock; một submenu mở; back/close/scroll đúng; đối chiếu 63 ảnh, không overlap/cắt chữ, cả hai mắt.",
    "aura-startup": "Sau cấp quyền, thử restart, mic rõ và có tắt, lệnh mở Hóa và hỏi tim offline, nghe TTS thật; không ACK giả.",
    "mr01": "Một shell, menu con đúng nhóm, không che chữ, không khối hồng, không chức năng U04.",
    "chem": "Lấy chai từ tủ, mở, đặt nắp, rót vào cốc, dừng đúng lúc và đặt lại.",
    "bio": "Tim không che bảng. Dụng cụ cắt vùng, tách và ghép đúng socket, từ chối sai socket.",
    "math": "Toán mở nội dung, thao tác mô hình, trở về sảnh.",
    "physics": "Lý đổi tham số, quan sát kết quả, đặt lại.",
    "geo": "Địa mở nội dung, tương tác, trở về sảnh.",
    "apps": "Mở cửa sổ YouTube, PDF và trình duyệt, đổi focus, đóng, thử mất mạng.",
    "voice": "Chế độ máy bay. Nói tiếng Việt, trạng thái mic, tắt mic, nghe loa, lệnh local đúng ACK.",
    "aura": "Quả cầu có phản hồi. Đổi tay cùng bài không hủy câu trả lời, đổi bài chặn ACK cũ.",
    "fallback-qa": "Gemma không khả dụng, kiểm fallback local và thẻ. Không gửi giọng nói/hình ảnh.",
    "privacy": "QR chỉ xem, không tự share, không camera/mic/UI riêng, dừng và thu hồi quyền, P2 tắt.",
    "load": "30 phút hỗn hợp, ghi FPS, nhiệt, bộ nhớ, trễ CAST và độ ổn định tay."
}
for room in ("Lobby", "Math", "Physics", "Chemistry", "Biology", "Geography"):
    CHECKS["cast-" + room] = room + " · preview mono, xác nhận, QR laptop, ngắt Wi-Fi, nối lại, Stop."
FIELDS = ("source_sha", "apk_sha256", "case", "scenario", "status", "observation")


def cases(matrix):
    with matrix.open(encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    require([(r["code"], r["gesture"]) for r in rows] ==
            [(f"{i:02}", name) for i, name in enumerate(GESTURES, 1)], "MATRIX-28 drift")
    return {**{r["code"] + "-" + r["gesture"]: r["meaning"] + " / đối chứng: " + r["negative"] +
               " / mất dấu và phục hồi" for r in rows}, **CHECKS}


def build_id(folder, min_version_code=26):
    data = json.loads((folder / "evidence.json").read_bytes())
    require(data["status"] in {"TRIAL_CHECKED", "TRIAL_SIGNING_PENDING"} and
            data["stage"] == "complete" and data["package"] == PACKAGE and
            data["versionCode"] >= min_version_code and re.fullmatch("[0-9a-f]{40}", data["sha"]), "Need verified trial at required versionCode")
    apk = folder / "I10-HONOR.apk"
    require(digest(apk) == data["apk_sha256"] == data["evidence"][apk.name], "APK changed")
    return data["sha"], data["apk_sha256"]


def installed(adb, apk_hash):
    # Read only the package path, manufacturer and digest. Never select a device by guessing.
    def shell(*cmd):
        r = subprocess.run([adb, "shell", *cmd], capture_output=True, timeout=45, text=True)
        require(r.returncode == 0, "ADB unavailable or ambiguous")
        return r.stdout.strip()
    require(shell("getprop", "ro.product.manufacturer").lower() == "honor", "Expected HONOR")
    path = shell("pm", "path", PACKAGE)
    require(re.fullmatch(r"package:/[A-Za-z0-9/_.~+=-]+/base\.apk", path), "Expected one base APK")
    require(shell("sha256sum", path[8:]).split(" ", 1)[0] == apk_hash, "Installed APK mismatch")


def create(path, ids, scenarios):
    with path.open("x", encoding="utf-8-sig", newline="") as f:
        writer = csv.writer(f)
        writer.writerow(FIELDS)
        for key, scenario in scenarios.items():
            writer.writerow((*ids, key, scenario, "NOT RUN", ""))


def review(path, ids, scenarios):
    with path.open(encoding="utf-8-sig", newline="") as f:
        reader = csv.reader(f)
        require(next(reader, []) == list(FIELDS), "Bad header")
        results = {}
        for sha, apk, key, scenario, status, note in reader:
            require((sha, apk) == ids and key in scenarios and scenarios[key] == scenario and
                    key not in results, "Mixed build, unknown, duplicate or edited case")
            require(status in {"PASS", "FAIL", "NOT RUN"}, "Unexpected status")
            require(status == "NOT RUN" or note.strip(), "Missing observation")
            results[key] = status
    require(results.keys() == scenarios.keys(), "Missing cases")
    for key in scenarios:
        print(key, results[key])
    if "FAIL" in results.values():
        return 1
    return 2 if "NOT RUN" in results.values() else 0


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("action", choices=["init", "check"])
    p.add_argument("build", type=Path, help="run_v25.py output directory")
    p.add_argument("ledger", type=Path, help="Private CSV outside Git")
    p.add_argument("--matrix", type=Path, default=Path(__file__).resolve().parents[2]/"Hands/MATRIX-28.csv")
    p.add_argument("--adb", help="Optional read-only check against a connected HONOR")
    p.add_argument("--min-version-code", choices=(25, 26), default=26, type=int)
    a = p.parse_args()
    ids, scenarios = build_id(a.build, a.min_version_code), cases(a.matrix)
    if a.adb:
        installed(a.adb, ids[1])
        print("HONOR package hash matched. Confirm Magic6 Pro manually.")
    if a.action == "init":
        create(a.ledger, ids, scenarios)
    result = review(a.ledger, ids, scenarios)
    print({0: "REVIEW_REQUIRED", 1: "FAIL", 2: "DEVICE_PENDING"}[result])
    return result


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (KeyError, ValueError, OSError, csv.Error, subprocess.SubprocessError):
        sys.exit("BLOCKED: verify build, input schema, observations or ADB")
