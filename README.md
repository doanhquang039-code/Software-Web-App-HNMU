# Web-ChamThi — Hệ thống Thi & Chấm Code Tự Động Đa Môn Học

Nền tảng **Ôn luyện Lập trình & SQL**, **Đấu trường ICPC**, **Quản lý Lớp học & Assignment**, **Ngân hàng Câu hỏi thông minh (gợi ý test case & chạy lời giải mẫu)**, **Sinh Mã đề** và **Thi Trực tuyến Chấm Tự Động** với Docker Sandbox cô lập dành cho Khoa CNTT / Trường học.

- **Demo trực tuyến:** `https://doanh17b5.duckdns.org/` *(triển khai bằng Docker Compose + Caddy HTTPS trên AWS EC2 Ubuntu 24.04)*
- **Giao diện song ngữ:** Hỗ trợ **Tiếng Việt / English** (`VI | EN`), tự thích ứng màu sắc & menu theo vai trò, gồm cả trang giới thiệu công khai (`LandingPage`) với khung mô phỏng chấm code tương tác.

---

## 1. Kiến trúc hệ thống & cách hoạt động

```mermaid
flowchart LR
    UI["React 19 + Vite + Monaco Editor"] <-->|"REST API + SignalR"| PROXY["Caddy Reverse Proxy (HTTPS)"]
    PROXY <--> API["ASP.NET Core 9 API (JWT / OAuth / Rate Limit / DataScope)"]
    API -->|"Enqueue"| Q["Channel Queue + SubmissionWorker (4 song song)"]
    Q -->|"C++ / Python / Java / Node.js"| SB["Sandbox Runner API + Docker (--network none, non-root)"]
    Q -->|"SQL"| SQLITE["SQLite In-Memory (cô lập từng test)"]
    Q -->|"Essay Rubric"| AI["IAiGraderService (Gemini / Mock Fallback)"]
    API <--> DB[("SQL Server (EF Core 9 Migrations)")]
    API <--> ST[("Storage: TestCase > 4KB & File nộp <= 1GB")]
```

### Nguyên lý vận hành cốt lõi
- **An toàn tuyệt đối khi chạy code thí sinh:** Service `sandbox-runner` tách riêng khỏi `api` (xác thực bằng header `X-Sandbox-Key`), chạy mỗi bài trong container `--network none`, `--cap-drop=ALL`, `--security-opt=no-new-privileges`, `--pids-limit 64`, user `runner` (non-root), giới hạn CPU/RAM/Timeout và output 1 MB, tự động xóa container (`--rm`).
- **Chịu tải cao cuối giờ thi:**
  - `UseAuthentication()` chạy trước `UseRateLimiter()` để giới hạn **riêng từng tài khoản (`UserId`)**, tránh trường hợp cả phòng thi chung Wi-Fi bị chặn chéo.
  - Rate limit: **6 lượt nộp/phút/user** (`SubmitPolicy`), **120 req/phút/IP** (Global), **15 req/phút/IP** (`AuthPolicy`), cộng thêm cooldown **5 giây** giữa 2 lần nộp cùng 1 bài.
  - Hàng đợi `System.Threading.Channels` + `SubmissionWorker` chấm song song **4 bài cùng lúc** và đẩy trạng thái realtime (`Pending → Grading → Kết quả`) qua **SignalR**.
- **Bảo mật dữ liệu & công bằng thi cử:**
  - Kiểm tra **quyền sở hữu & phạm vi lớp học** tập trung qua `DataScopeService` ở backend.
  - Không bao giờ trả `Hidden Test Case` hoặc `CorrectOption` về trình duyệt sinh viên.
  - Kiểm tra khung giờ mở/đóng đề thi, hạn nộp, số lần nộp tối đa và thời điểm vi phạm **hoàn toàn theo giờ Server (UTC)**.
  - Mọi thao tác nhạy cảm (đổi quyền, sửa điểm, chấm lại, công bố điểm, duyệt điểm AI, import sinh viên) đều ghi **`AuditLog`**.

---

## 2. Phân quyền & Ma trận nghiệp vụ (`RBAC + DataScope`)

Hệ thống có **4 vai trò** (`UserRole` lưu dạng chuỗi, không chấp nhận số): `Student`, `TeachingAssistant`, `Teacher`, `Admin`. Tài khoản tự đăng ký luôn mặc định là `Student`.

| Nghiệp vụ / Quyền hạn | Student | TeachingAssistant | Teacher | Admin |
|---|:---:|:---:|:---:|:---:|
| Xem trang giới thiệu, đăng ký/đăng nhập, OAuth Google/Microsoft | ✅ | ✅ | ✅ | ✅ |
| Chỉnh hồ sơ cá nhân, ngôn ngữ `VI/EN`, theme Monaco (chỉ mình) | ✅ | ✅ | ✅ | ✅ |
| Ôn luyện tự do, Study Plan, tạo đề thi thử (Mock Exam), Đấu trường ICPC | ✅ | ✅ | ✅ | ✅ |
| Xin vào lớp bằng `JoinCode` (chờ duyệt) | ✅ | — | — | — |
| Làm bài thi / Assignment của lớp **đã được duyệt (`Approved`)** | ✅ | — | — | — |
| Nộp bài (trực tuyến hoặc upload file ≤ 1 GB) & xem lịch sử **của chính mình** | ✅ | — | — | — |
| Xem bảng xếp hạng ICPC lớp riêng | Chỉ lớp đã duyệt | Lớp được mời | Lớp mình dạy | Tất cả |
| Tạo lớp học mới & mời Trợ giảng (`invite-assistant`) | ❌ | ❌ | ✅ | ✅ |
| Duyệt/từ chối/import sinh viên & xem danh sách lớp | ❌ | Lớp được mời | Lớp mình dạy | Tất cả |
| Tạo/sửa Assignment, xem Gradebook & xuất CSV (chống formula injection) | ❌ | Lớp được mời | Lớp mình dạy | Tất cả |
| Xem Ngân hàng câu hỏi & thống kê (`usageCount`, `acRatePercent`) | ❌ | ✅ | ✅ | ✅ |
| Thêm/sửa/xóa/import Ngân hàng câu hỏi | ❌ | ❌ | ✅ | ✅ |
| **Gợi ý test case biên, chạy lời giải mẫu sinh output & validate bộ test** | ❌ | ❌ | ✅ | ✅ |
| Tạo kỳ thi, thêm câu hỏi, sinh mã đề, gắn câu từ Ngân hàng | ❌ | ❌ | Lớp/đề của mình | Tất cả |
| Xem bài làm thí sinh, quét & so sánh đạo văn, chạy `Rejudge` | ❌ | Lớp/đề được mời | Lớp/đề của mình | Tất cả |
| Chỉnh điểm thủ công (`override-score`, giữ `OriginalScore`) | ❌ | ❌ | Lớp/đề của mình | Tất cả |
| Công bố / ẩn điểm kỳ thi (`publish-scores`) | ❌ | ❌ | Lớp/đề của mình | Tất cả |
| Duyệt điểm tự luận AI (`Human-in-the-loop`) | ❌ | ❌ | Lớp/đề của mình | Tất cả |
| Xem `AuditLog` | ❌ | Chỉ log của mình | Chỉ log của mình | Toàn hệ thống |
| Quản lý Môn học & đổi Role tài khoản người dùng | ❌ | ❌ | ❌ | ✅ |

---

## 3. Luồng nghiệp vụ chi tiết theo từng Role

### 3.1. Sinh viên (`Student`)
1. **Tham gia lớp:** Đăng ký/đăng nhập (hoặc OAuth Google/Microsoft) → nhập `JoinCode` gửi yêu cầu → trạng thái `Pending` → chờ GV/TA duyệt sang `Approved` mới thấy đề thi & Assignment của lớp.
2. **Ôn luyện & Study Plan:**
   - Luyện bài Code/SQL theo 4 nhóm môn (*Lập trình cơ bản, OOP, DSA, SQL*) và Tag Cloud.
   - Thử code bằng `Run Custom` (không tốn lượt nộp, không lưu DB).
   - **Study Plan (`/roadmap`):** tự phân tích chủ đề yếu từ lịch sử nộp và đề xuất bài nên ôn theo mục tiêu *Qua môn (`≥ 5.0đ`)* hoặc *Điểm cao (`≥ 8.5đ`)*.
   - **Đấu trường ICPC (`/icpc`):** luyện đề đội tuyển, tạo set thi thử và theo dõi **ICPC Scoreboard** (số bài `AC` + penalty 20 phút mỗi lần nộp sai).
3. **Làm bài thi / Assignment:**
   - Khi mở đề (`/api/exams/{id}/take`), hệ thống kiểm tra khung giờ thi và tư cách thành viên lớp, tự chia mã đề theo `studentId % variantCount`, ẩn `CorrectOption` và toàn bộ test ẩn.
   - Hỗ trợ nộp code trực tiếp hoặc upload file (≤ 1 GB; file > 512 KB được stream thẳng ra đĩa).
   - **Giám sát thi chính thức (`IsPractice = false`):** trình duyệt gửi sự kiện rời tab/mất tiêu điểm (`proctor-event`); đạt **≥ 5 vi phạm** hệ thống tự khóa nộp bài.
   - Điểm và chi tiết hidden test được giữ kín cho đến khi giảng viên công bố (`IsScorePublished = true`).

### 3.2. Trợ giảng (`TeachingAssistant`)
- Khi giảng viên mời 1 tài khoản vào lớp (`POST /api/classrooms/{id}/invite-assistant`), tài khoản được cấp quyền `TeachingAssistant` và chỉ nhìn thấy các lớp trong bảng `ClassroomAssistants`.
- Phụ trách duyệt/từ chối/import sinh viên, quản lý Assignment/bảng điểm lớp được mời, xem Ngân hàng câu hỏi, đọc source code thí sinh, xem cảnh báo nghi vấn AI, quét/so sánh đạo văn, chạy `Rejudge` và tra cứu `AuditLog` do chính mình thực hiện.
- **Không** được tự tạo lớp, tạo/sửa đề thi, sửa/xóa Ngân hàng đề, chỉnh điểm thủ công hay duyệt điểm AI.

### 3.3. Giảng viên (`Teacher`)
1. **Quản lý lớp học:** Tạo lớp (tự sinh `JoinCode`), import sinh viên theo danh sách username/email, duyệt yêu cầu vào lớp và mời trợ giảng.
2. **Xây dựng Ngân hàng câu hỏi thông minh (`/bank`):**
   - Tạo/sửa/nhân bản bài tập Code & SQL, cấu hình `AllowedLanguages`, `MaxSubmissions`, `DueAt`, chế độ chấm (`IgnoreTrailingWhitespace`, `FloatTolerance`, `CustomChecker` Python) và trọng số `Weight` từng test case.
   - Import hàng loạt từ file **CSV / JSON** (có sẵn file mẫu Excel) và xuất JSON.
   - **Gợi ý Test Case tự động (`POST /api/bank/suggest-testcases`):** nhận diện dạng bài (hỗ trợ cả tiếng Việt có dấu & không dấu: *SQL, Prime, Two Integers, Array, String, OOP, General*), tự gợi ý `Tags`, `Difficulty` và bộ test biên (`sample`, `edge`, `boundary`, `stress`, `sql_empty`, `sql_threshold`, `sql_null_dup`). Có tùy chọn bật **Gemini AI** để gợi ý thêm `Input`.
   - **Lời giải mẫu tự sinh đáp án (`POST /api/bank/generate-outputs` & `validate-tests`):** chạy code chuẩn 1 lần biên dịch qua Docker / SQLite để tự điền `ExpectedOutput`, gợi ý `TimeLimitMs = 3 × runtime_chuẩn`, và cảnh báo thiếu test công khai/ẩn, trùng `Input`, trống `Output` hoặc `Weight <= 0`.
   - Bảo vệ toàn vẹn dữ liệu: **chặn xóa (`409 Conflict`)** câu hỏi đã gắn vào đề thi, Assignment hoặc đã có bài nộp; theo dõi `usageCount` và tỉ lệ `AC%` để hiệu chỉnh độ khó.
3. **Tạo đề & Sinh mã đề thông minh (`/exams/create`):**
   - 3 chế độ thêm câu hỏi: **Chọn & Gợi ý từ Ngân hàng** (lọc từ khóa/tag/độ khó, ưu tiên câu có test ẩn và chưa từng ra ở lớp), **Sinh nhiều mã đề theo Ma trận** (`Easy/Medium/Hard`, lọc tag, loại trừ câu đã dùng ở lớp, **`previewOnly`** xem trước mã `101/102/...` trước khi chốt), hoặc **Thêm thủ công** (kèm tùy chọn `Lưu vào Ngân hàng`).
   - Toàn bộ thao tác tạo đề, thêm câu hỏi, sinh mã đề, gắn câu hỏi đều kiểm tra quyền sở hữu lớp/đề của giảng viên.
4. **Chấm, hậu kiểm & công bố điểm:**
   - **Rejudge:** tăng `TestVersion`, đẩy lại toàn bộ bài nộp của câu hỏi vào hàng đợi và ghi `AuditLog`.
   - **Override điểm thủ công:** bắt buộc `0 ≤ Score ≤ MaxScore`, giữ nguyên `OriginalScore` không ghi đè mất dấu, ghi `AuditLog`.
   - **AI Rubric (Human-in-the-loop):** xem điểm gợi ý, prompt, Rubric và model version từ AI → so sánh với điểm thực tế → giảng viên chốt điểm cuối (`ApproveAiEssayScore` + `AuditLog`).
   - **Đạo văn & cảnh báo AI:** quét tương đồng Token k-gram Jaccard (tự đọc file lưu trên đĩa và bỏ qua placeholder), mở modal so sánh song song 2 bài, xem cảnh báo `AiCodeSuspicion` (chỉ áp dụng khi thi chính thức) và nhật ký rời tab.
   - **Công bố điểm & xuất bảng điểm:** chủ động bật/tắt `publish-scores`; xuất CSV Gradebook (có BOM UTF-8 cho Excel và chống CSV formula injection).

### 3.4. Quản trị viên (`Admin`)
- Quản lý danh mục **Môn học** (`Subjects`).
- Quản lý **Người dùng**, tìm kiếm và đổi vai trò (`Student`, `TeachingAssistant`, `Teacher`, `Admin`) — chặn role dạng số hoặc không tồn tại, mọi lần đổi quyền đều ghi `AuditLog` (`ChangeUserRole`).
- Có quyền giám sát và truy cập **toàn bộ** lớp học, kỳ thi, Assignment và toàn bộ `AuditLog` hệ thống.

---

## 4. Luồng chấm bài tự động (`SubmissionWorker`)

```mermaid
flowchart TD
    S["POST /api/submissions hoặc /upload"] --> V["Kiểm tra JWT, Rate Limit, Lớp Approved, Khung giờ, Khóa >= 5 vi phạm, Ngôn ngữ, Cooldown 5s, MaxSubmissions"]
    V -->|"202 Accepted"| Q["Channel Queue (lưu QueuePosition)"]
    Q --> W["SubmissionWorker: Status = Grading (SignalR)"]
    W --> T{"Loại câu hỏi"}
    T -->|"MultipleChoice"| M["So khớp đáp án đúng -> AC / WA"]
    T -->|"Code (SQL)"| SQ["SQLite In-Memory từng TestCase -> tính điểm theo Weight"]
    T -->|"Code (C++/Py/Java/JS)"| DK["Docker Sandbox (--network none, CPU/RAM/Timeout, Custom Checker)"]
    T -->|"Essay"| AI["IAiGraderService (bọc thẻ XML chống prompt injection) -> AiGradedPendingReview"]
    M --> P["Áp dụng LatePenalty (nếu nộp muộn Assignment)"]
    SQ --> P
    DK --> P
    AI --> P
    P --> N["Lưu DB + SubmissionResults + đẩy SignalR realtime"]
```

- **Trạng thái chấm đầy đủ:** `Pending`, `Grading`, `Accepted` (`AC`), `WrongAnswer` (`WA`), `TimeLimitExceeded` (`TLE`), `MemoryLimitExceeded` (`MLE`), `RuntimeError` (`RE`), `CompileError` (`CE`), `AiGradedPendingReview`.
- **Điểm câu Code/SQL** được tính theo trọng số: `round(MaxScore * sum(Weight đạt) / sum(Tổng Weight), 2)`.
- **Trừ điểm nộp muộn Assignment:** nếu nộp trong khoảng `(DueAt, LateDueAt]`, hệ thống lưu `IsLate = true`, giữ `OriginalScore` và nhân `(1 - LatePenaltyPercent / 100)`.
- **Chống Prompt Injection ở AI Rubric:** nội dung đề bài, rubric và bài làm thí sinh được tách trong thẻ `<question>`, `<rubric>`, `<student_answer>` kèm chỉ dẫn chỉ coi bài làm là dữ liệu.

---

## 5. Công nghệ & cấu trúc thư mục

| Thành phần | Công nghệ |
|---|---|
| **Backend API** | ASP.NET Core 9, SignalR, JWT + Google/Microsoft OAuth (bật tự động khi có key), ASP.NET Rate Limiting |
| **Database** | SQL Server + EF Core 9 (Code-First Migrations + `DbSeeder` 26+ bài tập) |
| **Sandbox** | Docker Engine (`C++17`, `Python 3.12`, `Java 21`, `Node.js 20`) + Custom Python Checker |
| **SQL Grader** | SQLite In-Memory cô lập theo từng Test Case |
| **Queue & Worker** | `System.Threading.Channels` + `SubmissionWorker` (concurrency = 4) |
| **Frontend** | React 19 + TypeScript + Vite 8 + Monaco Editor + SignalR Client + `oxlint` |
| **Reverse Proxy & Deploy** | Docker Compose (`sqlserver`, `api`, `sandbox-runner`, `caddy`) + SSL tự động Let's Encrypt |
| **CI/CD & Test** | GitHub Actions (`.github/workflows/ci.yml`), xUnit (`WebChamThi.Tests`) |

```text
.
├── .github/workflows/ci.yml        # CI: dotnet test + npm run lint + npm run build
├── backend/
│   ├── WebChamThi.API/
│   │   ├── Controllers/            # Auth, OAuth, Account, Admin, Classrooms, Assignments,
│   │   │                           # QuestionBank, Questions, Exams, Submissions, Roadmap,
│   │   │                           # Dashboard, TeacherGrading, TeacherReview, SandboxRunner
│   │   ├── Data/                   # AppDbContext, DbSeeder
│   │   ├── Migrations/             # EF Core Migrations
│   │   ├── Models/                 # User, Classroom, Assignment, Exam, Question, TestCase, Submission, ProctorLog, AuditLog
│   │   ├── Services/               # DataScopeService, PlagiarismService, AiCodeDetectorService,
│   │   │                           # IcpcScoreboardService, TestCaseSuggestionService, DockerCodeRunner,
│   │   │                           # SqlGraderService, AiGraderService, TestCaseStorageService
│   │   └── Workers/                # SubmissionWorker
│   └── WebChamThi.Tests/           # 52 unit & integration tests (xUnit)
├── docker-images/                  # Dockerfile.cpp, Dockerfile.python, Dockerfile.java, Dockerfile.node
├── docs/
│   ├── DEPLOY_AWS.md               # Hướng dẫn deploy lên AWS EC2 + Caddy HTTPS
│   ├── BENCHMARK_AND_EVALUATION.md # Số liệu benchmark & đánh giá AI vs giảng viên
│   └── benchmarks/                 # Scripts đo hiệu năng API & đánh giá Rubric
├── frontend/                       # React 19 + TypeScript + Vite 8 (build vào API/wwwroot)
├── Caddyfile                       # Cấu hình reverse proxy + SSL tự động
├── docker-compose.yml              # 4 services: sqlserver, api, sandbox-runner, caddy
├── .env.example                    # Biến môi trường mẫu (không commit secret)
└── LICENSE                         # MIT
```

---

## 6. Hướng dẫn cài đặt & triển khai

### Cách 1: Chạy bằng Docker Compose (Local hoặc Production)

**Yêu cầu:** Docker Engine / Docker Desktop + Docker Compose v2.

```bash
cp .env.example .env
# Điền SA_PASSWORD, JWT_KEY (>= 32 ký tự), SANDBOX_RUNNER_API_KEY (>= 32 ký tự)
# Production: điền DOMAIN (vd: doanh17b5.duckdns.org), SEED_DEMO_DATA=true cho lần đầu

docker build -f docker-images/Dockerfile.cpp -t sandbox-cpp docker-images
docker build -f docker-images/Dockerfile.python -t sandbox-python docker-images
docker build -f docker-images/Dockerfile.java -t sandbox-java docker-images
docker build -f docker-images/Dockerfile.node -t sandbox-node docker-images

docker compose up -d --build
```

- **Local:** đặt `DOMAIN=localhost` hoặc truy cập qua Caddy/reverse proxy; Health check tại `/health`.
- **AWS EC2 Ubuntu 24.04 + HTTPS tự động:** xem chi tiết tại **[docs/DEPLOY_AWS.md](docs/DEPLOY_AWS.md)**. *(Lưu ý: đóng cổng `1433` và `5050` trên firewall, chỉ mở `80`, `443` và `22` theo `My IP`.)*

### Cách 2: Chạy phát triển Local (Dev)

**Yêu cầu:** .NET 9 SDK, Node.js 20+, SQL Server (`localhost`), Docker Desktop (khi chấm code C++/Python/Java/JS).

```bash
cd backend/WebChamThi.API
dotnet ef database update

cd ../../frontend
npm ci
npm run build

cd ../backend/WebChamThi.API
dotnet run
```

*Chạy Frontend hot-reload (tùy chọn): `npm run dev` trong `frontend/` (`http://localhost:5173`, proxy sẵn API về `:5050`).*

### Tài khoản mẫu (khi `Development` hoặc `SEED_DEMO_DATA=true`)

| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| **Giảng viên** | `teacher` | `123456` |
| **Quản trị viên** | `admin` | `123456` |
| **Sinh viên** | `student` | `123456` |

> **Lưu ý bảo mật:** Sau lần deploy Production đầu tiên, hãy đổi mật khẩu ngay cho cả 3 tài khoản mẫu và chuyển `SEED_DEMO_DATA=false`. Không bao giờ commit `.env`, API key hoặc secret OAuth lên Git.

---

## 7. Kiểm thử & Đánh giá

```bash
# Backend unit & integration tests (52/52 passed)
dotnet test backend/WebChamThi.Tests/WebChamThi.Tests.csproj -c Release

# Frontend lint & build (0 warnings, 0 errors)
cd frontend
npm run lint
npm run build
```

Xem chi tiết số liệu benchmark và script đánh giá AI Rubric tại **[docs/BENCHMARK_AND_EVALUATION.md](docs/BENCHMARK_AND_EVALUATION.md)**.

- **Giấy phép:** [MIT](LICENSE)
- **Topics gợi ý:** `online-judge`, `dotnet9`, `react`, `docker-sandbox`, `sql-server`, `signalr`, `icpc-scoreboard`, `ai-grading`, `edtech`
