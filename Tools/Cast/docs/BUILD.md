# Xây dựng, phụ thuộc và lặp lại kiểm thử

Windows x64 có sẵn bản chạy chưa ký. Chỉ chạy bản có nguồn và mã băm đã được kiểm tra theo quy định của đơn vị. Không hạ cấu hình bảo vệ hệ điều hành. Cần ngắt bản chạy trước khi thay EXE.

## Build từ gốc gói

Dùng Go 1.27.5 và các module cố định tại go.mod / go.sum. Cần tải module từ kho đã xác minh ở bước build nếu cache chưa có. Sau khi build, relay chạy độc lập. Không dùng CDN hoặc dịch vụ signaling ngoài. Ví dụ dưới đây dùng shell Linux x64.

```sh
go version
go mod verify
go vet ./...
go test -count=1 -race -v ./...
go build -trimpath -o /tmp/p09 ./relay
CGO_ENABLED=0 GOOS=windows GOARCH=amd64 go build -trimpath -ldflags="-s -w" -o windows/P09-Cast.exe ./relay
python tests/smoke_windows.py
python tests/licenses.py
```

Trên Windows x64, lệnh PowerShell tương đương là

```powershell
$env:CGO_ENABLED = '0'
go build -trimpath -ldflags="-s -w" -o windows/P09-Cast.exe ./relay
.\Mo-Trinh-Chieu.bat
```

Mỗi thay đổi trong viewer/ cần biên dịch lại vì tệp web được nhúng. Chạy trực tiếp `/tmp/p09` trong console riêng tư trên Linux in địa chỉ điều khiển ngắn hạn. Không ghi log phiên console. Cấu hình nâng cao `-port 8796 -viewers 3`, `-lan <IPv4> -https 8797 -cert lan.crt -key lan.key`, `-init-lan <IPv4>` trong thư mục riêng trống. Không mở trên 0.0.0.0. `-desktop windows/settings.json -open` dành cho Windows. Biến P09_CONTROL_FILE chỉ dành cho harness tạo file grant tạm trong thư mục riêng. Không đưa file này hoặc cert/key vào gói.

## Chạy lại

Mono 6.12.0.199, Python 3.12.14, Playwright 1.62.0, Chromium 156.0.8078.79 headless, Pillow 13.0.0 và zxing-cpp 2.3.0 dùng cho kiểm thử. Có thể chỉ định CHROME bằng đường dẫn đến trình duyệt. Chạy lần lượt từ gốc gói, không chạy song song khi đo. Mỗi lần thử tự mở relay trên loopback, dùng quyền điều khiển tạm, rồi đóng tiến trình. Dùng thư mục kết quả riêng để tránh ghi đè bằng chứng.

```sh
sh tests/csharp.sh
python -B tests/browser.py /tmp/p09 /tmp/one --seconds 120
python -B tests/browser.py /tmp/p09 /tmp/many --matrix --seconds 120
python -B tests/browser.py /tmp/p09 /tmp/compat --compat
python tests/analyze.py /tmp/one/{laptop,phone,timing}.csv /tmp/many/*.csv
```

- Cổng test lần lượt 8815–8817. --matrix dùng /pair từ tab nguồn riêng để mô phỏng hợp đồng W08, sau đó giải mã QR từ ảnh trong RAM. Trường kind=unity ở CSV biểu thị loại phiên API. Mọi hình trong evidence đều là SIMULATED.
- --compat ép chọn VP8, ẩn WebRTC ở lần chạy kế, giới hạn HTTP của trang vào loopback và làm chậm bên xem JPEG. Đây là thử nghiệm logic trình duyệt. Không cô lập mạng của cả máy vật lý.
- `tests/csharp.sh` chạy logic policy/gate thật với mẫu tổng hợp, rồi dùng stub cú pháp để bắt lỗi C# ở ba nhánh. Stub không tái hiện API native, threading, shader, ARM64, hiệu năng hoặc vòng đời Unity.
- Chạy `sha256sum -c SHA256SUMS` tại gốc bản giải nén nguyên vẹn trên Linux. Kiểm tra trước khi sửa hoặc build lại.

## Giấy phép

Go và 23 module tham gia bản Windows có thông báo kèm trong [THIRD-PARTY.txt](../THIRD-PARTY.txt). WebRTC dùng Pion v4, ICE/DTLS/SRTP và interceptor liên quan. QR dùng skip2/go-qrcode. Không phân phối Chromium, Mono, Playwright, Python, Pillow, zxing-cpp hoặc công cụ Go trong gói. Website dùng phông hệ thống và hình vector/canvas tự dựng.

Unity WebRTC 3.0.0 tùy chọn theo Unity Companion License và thông báo bên thứ ba của chính gói. Plus lấy qua Package Manager và kiểm tra điều kiện sử dụng codec trước khi phát hành. Không kèm binary Unity, plugin native, model AI hay ảnh mẫu R7. Đã đối chiếu Runtime/Scripts và Documentation~/requirements.md của gói 3.0.0, revision 13da9f51bd450a77bd5e99557ab3f3c0656ee9a1. Xem [manual](https://docs.unity3d.com/Packages/com.unity.webrtc@3.0/manual/index.html) và [issue 437](https://github.com/Unity-Technologies/com.unity.webrtc/issues/437).
