# Đánh giá Hiệu năng & Độ chính xác AI (Benchmark & Evaluation)

Tài liệu này lưu **kết quả đo thực tế** và các **script tái lập** phục vụ báo cáo đồ án tốt nghiệp.

---

## 1. Kết quả đo thực tế đã chạy (Unit/Benchmark Suite)

Lệnh chạy:
```bash
dotnet test backend/WebChamThi.Tests/WebChamThi.Tests.csproj -c Release --logger "console;verbosity=detailed"
```

| Hạng mục | Cấu hình | Kết quả đo thực tế |
|---|---|---|
| **SQL Grader (SQLite In-Memory)** | 20 bài nộp song song (`CREATE TABLE + INSERT + SELECT SUM`) | Tổng **6.7 ms**, trung bình **0.33 ms/bài**, thông lượng **180,096 bài/phút** |
| **Bộ test tự động** | Release, xUnit + EF Core InMemory | **42/42 Passed**, 0 Failed, 0 Skipped |

> Lưu ý: Số liệu SQLite đo trực tiếp trong `IntegrationAndBenchmarkTests.Benchmark_ConcurrentSqlGrading_MeasuresThroughput` (không bao gồm overhead HTTP/SQL Server).

---

## 2. Đo hiệu năng Docker Sandbox (`C++`, `Python`, `Java`, `Node.js`)

Khi Docker Desktop (hoặc Docker Engine trên Ubuntu) đang chạy và đã khởi chạy hệ thống (`docker compose up --build`), chạy:

```bash
# Chú ý: SubmitPolicy mặc định giới hạn 6 req/phút/user;
# Khi benchmark cao tải > 6 req/phút, tăng tạm SubmitPolicy hoặc chạy bằng nhiều tài khoản SV.
python docs/benchmarks/benchmark_api.py \
  --base-url http://localhost:5050 \
  --username student --password 123456 \
  --question-id 1 --language cpp --count 6 --concurrency 4
```

Ghi lại số liệu thực tế vào bảng sau cho báo cáo:

| Ngôn ngữ | Số bài | Concurrency | Latency p50 (ms) | Latency p95 (ms) | Throughput (bài/phút) |
|---|---|---|---|---|---|
| C++ (`sandbox-cpp`) | _điền sau khi chạy_ | 4 | _..._ | _..._ | _..._ |
| Python (`sandbox-python`) | _điền sau khi chạy_ | 4 | _..._ | _..._ | _..._ |
| Java (`sandbox-java`) | _điền sau khi chạy_ | 4 | _..._ | _..._ | _..._ |
| Node.js (`sandbox-node`) | _điền sau khi chạy_ | 4 | _..._ | _..._ | _..._ |

---

## 3. Đánh giá độ chính xác AI Rubric so với Giảng viên

1. Thu thập ~30 bài tự luận mẫu (có đủ bài tốt, trung bình, yếu) trong `docs/benchmarks/essay_samples.csv`.
2. Cho hệ thống chấm bằng AI thật (`AI_PROVIDER=Gemini`, `AI_API_KEY=...`), sau đó giảng viên duyệt/chấm lại ở trang **`/teacher/reviews`**.
3. Xuất điểm `ai_score` (`OriginalScore`) và `teacher_score` (`Score`) từ bảng so sánh rồi chạy:
   ```bash
   python docs/benchmarks/evaluate_ai_rubric.py docs/benchmarks/essay_samples.csv
   ```
4. Script tự tính **MAE**, **RMSE**, tỷ lệ **±0.5 điểm / ±1.0 điểm**, và hệ số tương quan **Pearson r** để đưa vào báo cáo.

