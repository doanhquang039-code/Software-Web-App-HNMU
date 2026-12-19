# Web-ChamThi — Hệ thống Thi & Chấm Code Tự Động Đa Môn Học

Nền tảng hỗ trợ **Ôn luyện Lập trình & SQL**, **Đấu trường ICPC**, **Quản lý Lớp học & Assignment**, **Ngân hàng Câu hỏi – Sinh Mã đề** và **Thi Trực tuyến Chấm Tự Động** với Docker Sandbox cô lập dành cho Khoa CNTT / Trường học.

---

## 1. Bài toán & Kiến trúc hệ thống

Hệ thống giải quyết bài toán tổ chức thực hành, thi lập trình và chấm bài tự động ở quy mô lớp học/khoa với các yêu cầu cốt lõi:
- **An toàn tuyệt đối khi chạy code thí sinh:** Cô lập bằng Docker (`--network none`, `--cap-drop=ALL`, `--pids-limit 64`, non-root user `runner`, giới hạn CPU/RAM/Timeout, chống fork bomb & tràn output).
- **Chịu tải cao cuối giờ thi:** Hàng đợi bất đồng bộ `System.Threading.Channels` + Worker xử lý song song và đẩy kết quả realtime qua **SignalR**.
- **Chống gian lận & minh bạch điểm:** Theo dõi vi phạm thi cử, phát hiện nghi vấn code AI từ hành vi gõ Editor + văn phong code, kiểm tra đạo văn Token k-gram Jaccard, `AuditLog` mọi thao tác sửa điểm/chấm lại và AI Rubric luôn có giảng viên duyệt cuối.

```mermaid
flowchart LR
    UI["React 19 + Vite + Monaco Editor<br/>(VI / EN · Role-adaptive UI)"] <-->|REST API + SignalR| API["ASP.NET Core 9 Web API<br/>(JWT / OAuth · Rate Limit · DataScope)"]
    API -->|Enqueue Submission| Q["Channel Queue +<br/>SubmissionWorker"]
    Q -->|C++ / Python / Java / Node.js| SB["Docker Sandbox Runner<br/>(--network none · non-root · CPU/RAM cap)"]
    Q -->|SQL Queries| SQLITE["SQLite In-Memory<br/>(Per-TestCase Isolation)"]
    Q -->|Essay Rubric| AI["IAiGraderService<br/>(Gemini / OpenAI / Mock Fallback)"]
    API <--> DB[("SQL Server<br/>EF Core 9 Migrations")]
    API <--> ST[("Local Storage<br/>TestCases > 4KB & Uploads <= 1GB")]
```

---

## 2. Công nghệ sử dụng

| Thành phần | Công nghệ |
|---|---|
| **Backend API** | ASP.NET Core 9 Web API, SignalR (Realtime), JWT + Google/Microsoft OAuth, ASP.NET Rate Limiting |
| **Database** | SQL Server + Entity Framework Core 9 (Code-First Migrations + DbSeeder) |
| **Code Sandbox** | Docker Engine (`C++17`, `Python 3.12`, `Java 21`, `Node.js 20`) + Custom Python Checker |
| **SQL Grader** | SQLite In-Memory cô lập theo từng Test Case |
| **Queue & Worker** | `System.Threading.Channels` + `BackgroundService` (`SubmissionWorker`, concurrency = 4) |
| **Frontend** | React 19 + TypeScript + Vite 8 (Route Code-Splitting) + Monaco Editor + SignalR Client |
| **CI/CD & Test** | GitHub Actions (`.github/workflows/ci.yml`), xUnit + EF Core InMemory (`WebChamThi.Tests`), `oxlint` |

---

## 3. Tính năng cốt lõi theo Vai trò (RBAC + DataScope)

### 👨‍🎓 Sinh viên (`Student`)
- **Trang chủ & Lịch ôn tập:** Thống kê cá nhân, **Daily Streak Calendar**, thanh tiến độ mục tiêu tuần và **Chủ đề nổi bật**.
- **Ôn luyện Code / SQL:** Lọc theo 4 nhóm môn (*Lập trình cơ bản, OOP, DSA, SQL*) + Tag Cloud; viết & chạy thử với Custom Input trên Monaco Editor (`C++`, `Python`, `Java`, `JavaScript`, `SQL`) và nhận kết quả từng test case qua SignalR.
- **Đấu trường ICPC (`/icpc`):** Luyện kho bài thuật toán đội tuyển, tạo nhanh set thi thử ICPC (5 bài · 120 phút) và xem **Bảng xếp hạng ICPC** (số bài AC + Penalty 20 phút/lần nộp sai).
- **Lộ trình học tập (`/roadmap`):** Phân tích điểm yếu từ bài thực hành, Assignment và bài thi thử để đề xuất lộ trình theo 2 mục tiêu: **Qua môn (`≥ 5.0đ`)** hoặc **Điểm cao (`≥ 8.5đ`)**.
- **Kỳ thi & Assignment:** Nhận mã đề tự động (`101`, `102`...), hỗ trợ nộp bài code trực tuyến hoặc tải file lên (tối đa 1GB cho thi thử/ôn tập), tự động ẩn Hidden Test Cases và điểm cho tới khi giảng viên công bố.

### 🧑‍🏫 Trợ giảng (`TeachingAssistant`)
- Truy cập có phạm vi (`DataScopeService`) vào các lớp được mời làm trợ giảng: duyệt sinh viên xin vào lớp, xem danh sách SV, tạo/chấm Assignment, xem ngân hàng câu hỏi, **Xem bài làm chi tiết**, chạy **Rejudge**, quét **Đạo văn (so sánh code song song)** và xem **Giám sát gian lận / AuditLog**.

### 👨‍🏫 Giảng viên (`Teacher`)
- Toàn bộ quyền của Trợ giảng cộng thêm:
  - **Quản lý Lớp học:** Tạo lớp (tự sinh `JoinCode`), import hàng loạt sinh viên (CSV/TXT) và **xuất danh sách sinh viên CSV**.
  - **Ngân hàng câu hỏi:** Tạo/sửa bài tập, cấu hình trọng số (`Weight`), chế độ so sánh (`IgnoreTrailingWhitespace`, `FloatTolerance`, `CustomChecker`), tự động lưu test case > 4KB ra Storage, và **Import hàng loạt câu hỏi từ file CSV / JSON** (có sẵn file mẫu Excel CSV).
  - **Tạo đề & Sinh Mã đề:** Sinh nhanh nhiều mã đề ngẫu nhiên theo ma trận độ khó `Easy / Medium / Hard`.
  - **Giám sát & Duyệt điểm:**
    - **Cảnh báo Code AI (chế độ Thi chính thức):** Phân tích hành vi gõ Editor (chèn code hàng loạt, không dùng Backspace, tốc độ bất thường) + văn phong comment kiểu AI để gắn cờ cho giảng viên xem lại (không đánh trượt tự động, không áp dụng khi ôn tập).
    - **Modal Xem bài làm & So sánh Đạo văn song song:** Đọc source code thí sinh, xem lý do cảnh báo AI, chi tiết từng test case, chỉnh điểm thủ công (lưu vết `OriginalScore` + `AuditLog`), công bố/ẩn điểm và xuất bảng điểm CSV.
    - **AI Rubric (Human-in-the-loop):** So sánh điểm AI gợi ý với điểm giảng viên chấm trước khi chốt điểm chính thức.

### 🛡️ Quản trị viên (`Admin`)
- Quản lý danh mục **Môn học**, tìm kiếm & phân quyền người dùng (`Student`, `TeachingAssistant`, `Teacher`, `Admin`), cùng toàn bộ quyền quản lý hệ thống.

---

## 4. Cấu trúc thư mục

```text
.
├── .github/workflows/ci.yml        # GitHub Actions CI: build & test Backend + Frontend
├── backend/
│   ├── WebChamThi.API/             # ASP.NET Core 9 Web API + Worker + wwwroot (SPA)
│   │   ├── Controllers/            # Auth, OAuth, Account, Admin, Classrooms, Assignments, QuestionBank, Exams, Submissions, Roadmap, Dashboard, TeacherGrading, TeacherReview, SandboxRunner
│   │   ├── Data/                   # AppDbContext, DbSeeder (26+ bài tập đa dạng)
│   │   ├── Migrations/             # EF Core Code-First Migrations
│   │   ├── Models/                 # Entities (User, Classroom, Assignment, Exam, Question, TestCase, Submission, ProctorLog, AuditLog...)
│   │   ├── Services/               # AiCodeDetectorService, PlagiarismService, DataScopeService, IcpcScoreboardService, Grading (Docker/SQLite), AI Rubric
│   │   └── Workers/                # SubmissionWorker
│   └── WebChamThi.Tests/           # xUnit Unit & Integration Tests
├── docker-images/                  # Dockerfile.cpp, Dockerfile.python, Dockerfile.java, Dockerfile.node (non-root runner)
├── frontend/                       # React 19 + TypeScript + Vite 8
├── docker-compose.yml              # Triển khai trọn bộ SQL Server + API + Sandbox Runner
├── .env.example                    # Biến môi trường mẫu (không commit secret)
└── LICENSE
```

---

## 5. Hướng dẫn Cài đặt & Chạy

### Cách 1: Chạy bằng Docker Compose (Khuyên dùng — 1 lệnh chạy toàn bộ hệ thống)

**Yêu cầu:** [Docker Desktop](https://www.docker.com/products/docker-desktop/) (hoặc Docker Engine + Compose v2).

1. **Tạo file cấu hình `.env` từ mẫu:**
   ```bash
   cp .env.example .env
   # Mở .env và đặt SA_PASSWORD, JWT_KEY, SANDBOX_RUNNER_API_KEY (tối thiểu 32 ký tự)
   ```

2. **Build các Sandbox Runner Images (chỉ làm 1 lần):**
   ```bash
   docker build -f docker-images/Dockerfile.cpp -t sandbox-cpp docker-images
   docker build -f docker-images/Dockerfile.python -t sandbox-python docker-images
   docker build -f docker-images/Dockerfile.java -t sandbox-java docker-images
   docker build -f docker-images/Dockerfile.node -t sandbox-node docker-images
   ```

3. **Khởi chạy toàn bộ hệ thống (SQL Server + API + Sandbox Runner):**
   ```bash
   docker compose up --build
   ```
   Truy cập trình duyệt tại: **`http://localhost:5050`** (Health check: `http://localhost:5050/health`).

---

### Cách 2: Chạy môi trường Phát triển Local (Dev)

**Yêu cầu:** [.NET 9 SDK](https://dotnet.microsoft.com/download), [Node.js 20+](https://nodejs.org/), SQL Server (`localhost`), và Docker Desktop (khi chấm code C++/Python/Java/JS).

1. **Build Sandbox Images** (như bước 2 ở Cách 1).
2. **Cập nhật Database & Build Frontend:**
   ```bash
   cd backend/WebChamThi.API
   dotnet ef database update

   cd ../../frontend
   npm ci
   npm run build
   ```
3. **Chạy Backend (tự phục vụ Frontend trên cổng `5050`):**
   ```bash
   cd ../backend/WebChamThi.API
   dotnet run
   ```
   *(Tùy chọn chạy Frontend dev mode hot-reload: chạy `npm run dev` trong `frontend/` tại `http://localhost:5173`, API proxy sẵn về `:5050`.)*

### Tài khoản mẫu (tự động seed ở môi trường Development)
| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| **Giảng viên** | `teacher` | `123456` |
| **Quản trị viên** | `admin` | `123456` |
| **Sinh viên** | `student` | `123456` |

---

## 6. Kiểm thử tự động (Automated Tests & Lint)

```bash
# Chạy toàn bộ Unit & Integration Tests (Backend)
dotnet test backend/WebChamThi.Tests/WebChamThi.Tests.csproj -c Release --logger "console;verbosity=normal"

# Kiểm tra Lint & Build (Frontend)
cd frontend
npm run lint
npm run build
```

---

## 7. Hiệu năng & Đánh giá AI Rubric

Xem chi tiết số liệu đo thực tế và hướng dẫn chạy script benchmark Docker Sandbox / đánh giá độ chính xác AI vs Giảng viên tại **[docs/BENCHMARK_AND_EVALUATION.md](docs/BENCHMARK_AND_EVALUATION.md)**.

- **Gợi ý ảnh chụp màn hình demo cho repo:** Đặt ảnh vào `docs/images/` (ví dụ `dashboard.png`, `practice-editor.png`, `icpc-scoreboard.png`, `teacher-review.png`) rồi chèn `![Dashboard](docs/images/dashboard.png)` vào mục này.

---

## 8. Gợi ý thông tin GitHub Repository

- **Description:** `Automated Programming & SQL Online Judge + Exam Platform (.NET 9, React 19, Docker Sandbox, SQL Server, SignalR, ICPC Scoreboard, AI Rubric)`
- **Topics:** `online-judge`, `dotnet9`, `react`, `docker-sandbox`, `sql-server`, `signalr`, `icpc-scoreboard`, `ai-grading`, `edtech`
- **License:** [MIT](LICENSE)
