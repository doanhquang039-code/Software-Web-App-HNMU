# Web-ChamThi — Hệ thống Thi & Chấm Code Tự Động Đa Môn Học

Nền tảng thi trực tuyến, ôn luyện lập trình (**C++, Python, SQL**) và chấm bài tự động tích hợp **Docker Sandbox**, **SQLite In-Memory**, **AI Rubric (Human-in-the-loop)** và **Bảng xếp hạng ICPC**.

> **GitHub Description gợi ý:** `Automated Programming & SQL Online Judge + Exam Platform (.NET 9, React, Docker Sandbox, SQL Server, SignalR, AI Rubric)`
> **Topics gợi ý:** `online-judge` `dotnet9` `react` `docker-sandbox` `sql-server` `signalr` `icpc-scoreboard` `edtech`

---

## 1. Kiến trúc hệ thống

```mermaid
flowchart LR
    Client[React + Monaco Editor + SignalR] -->|REST / WebSocket| Nginx[Nginx Reverse Proxy / Rate Limit]
    Nginx --> API[ASP.NET Core 9 Web API]
    API -->|Enqueue| Queue[Bounded Channel Queue]
    API <--> DB[(SQL Server - EF Core 9)]
    Queue --> Worker[SubmissionWorker Pool - 4 luồng]
    Worker -->|C++ / Python| Docker[Docker Sandbox: --network none, --cap-drop=ALL, --pids-limit 64]
    Worker -->|SQL| SQLite[SQLite In-Memory]
    Worker -->|Essay| AI[IAiGraderService - Gemini / Mock]
    Worker -->|Realtime| Hub[SignalR GradingHub] --> Client
```

---

## 2. Tính năng chính theo Vai trò (RBAC)

- **Sinh viên (`Student`):**
  - Trang chủ Portal, lịch luyện tập hàng ngày (**Daily Streak**), khu ôn luyện 4 mảng (**Lập trình cơ bản, OOP, DSA, SQL**) kèm Tag Cloud.
  - **Study Plan:** Phân tích chủ đề yếu và đề xuất bài tập theo lộ trình `Easy → Medium → Hard`.
  - **Chạy thử Custom Input** không tốn lượt nộp; **Tạo đề thi thử (Mock Exam)** theo môn.
  - Thi thật: Đồng hồ đếm ngược, phát hiện rời tab / Alt+Tab / thoát Fullscreen / chặn Paste (`ProctorLogs`), chia mã đề tự động (`ExamVariants`), hỗ trợ upload file code tới **1GB** (stream trực tiếp ra đĩa).
- **Trợ giảng (`TeachingAssistant`):** Xem/duyệt sinh viên, import sinh viên, xem bảng điểm, rejudge và giám sát gian lận **chỉ trong các lớp được mời**.
- **Giảng viên (`Teacher`):** Quản lý lớp học (`JoinCode`, import CSV), Ngân hàng câu hỏi (CRUD, trọng số `Weight`, Custom Checker Python, tự động lưu test case > 4KB ra Storage), sinh nhiều mã đề từ ma trận, công bố điểm, sửa điểm thủ công (lưu giữ `OriginalScore`), quét đạo văn code, và duyệt điểm AI kèm bảng so sánh AI vs Giáo viên.
- **Quản trị viên (`Admin`):** Quản lý môn học, nâng quyền tài khoản (`Student` tự đăng ký không thể tự chọn `Teacher`/`Admin`), truy cập toàn hệ thống kèm `AuditLog`.

---

## 3. Yêu cầu cài đặt & Cấu hình

- [.NET 9 SDK](https://dotnet.microsoft.com/download)
- [Node.js 20+](https://nodejs.org/)
- SQL Server (hoặc dùng Docker Compose bên dưới)
- [Docker Desktop / Docker Engine](https://www.docker.com/products/docker-desktop/)

### Cấu hình biến môi trường (tuyệt đối không commit key thật)
1. Copy file mẫu:
   ```bash
   cp .env.example .env
   cp backend/WebChamThi.API/appsettings.Example.json backend/WebChamThi.API/appsettings.json
   ```
2. Điền `JWT_KEY`, `SA_PASSWORD`, `AI_API_KEY` (nếu dùng Gemini) vào `.env` hoặc dùng `dotnet user-secrets` khi chạy local.

---

## 4. Chạy nhanh bằng Docker Compose (Khuyên dùng khi Demo)

```bash
# 1. Build 2 sandbox image chấm code
cd docker-images
docker build -f Dockerfile.cpp -t sandbox-cpp .
docker build -f Dockerfile.python -t sandbox-python .
cd ..

# 2. Khởi chạy toàn bộ SQL Server + Backend + Frontend
docker compose up --build
```
Truy cập hệ thống tại **`http://localhost:5050`**.

### Chạy thủ công (Development)
```bash
# Build Frontend vào backend/WebChamThi.API/wwwroot
cd frontend && npm install && npm run build && cd ..

# Cập nhật SQL Server & chạy Backend
cd backend/WebChamThi.API
dotnet ef database update
dotnet run
```

### Tài khoản mẫu (tự động tạo bởi `DbSeeder`)
| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| **Giảng viên** | `teacher` | `123456` |
| **Quản trị viên** | `admin` | `123456` |
| **Sinh viên** | `student` | `123456` |

---

## 5. Kiểm thử & Đánh giá hiệu năng

```bash
dotnet test backend/WebChamThi.Tests/WebChamThi.Tests.csproj
```

- **Bộ test tự động:** Gồm Unit Test (phân quyền Data Scope, chống gian lận, ICPC Scoreboard, Rate Limit, Plagiarism, SQL Grader) và Integration Test luồng nộp bài + Benchmark đo thông lượng chấm song song (`IntegrationAndBenchmarkTests.cs`).
- **CI/CD:** Đã cấu hình GitHub Actions tại `.github/workflows/ci.yml` tự động build & test Backend + Frontend mỗi lần push.
