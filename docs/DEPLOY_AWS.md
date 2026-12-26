# Hướng dẫn Deploy lên AWS EC2 (Ubuntu 24.04 + Docker + Caddy HTTPS)

Tên miền mẫu: `doanh17b5.duckdns.org` (hoặc thay bằng tên miền `.id.vn` sau này).

## Bước 1: Tạo EC2 Instance trên AWS Console
1. Region: chọn **Singapore (`ap-southeast-1`)** cho độ trễ thấp nhất từ Việt Nam.
2. **AMI**: `Ubuntu Server 24.04 LTS (HVM), SSD Volume Type` (**64-bit x86** — SQL Server bắt buộc x86_64).
3. **Instance type**: `t3.medium` (2 vCPU, **4 GB RAM**) — SQL Server Linux cần tối thiểu ~2 GB RAM.
4. **Storage**: `40 GiB gp3` (vì image `sandbox-cpp` ~1.96 GB + SQL Server + build cache).
5. **Key pair**: tạo mới (`.pem`) và tải về máy.
6. **Security Group (Inbound rules)**: CHỈ mở 3 cổng:
   - `SSH (22)` → `My IP`
   - `HTTP (80)` → `0.0.0.0/0`
   - `HTTPS (443)` → `0.0.0.0/0`
   *(Không mở cổng `1433` và `5050` ra internet!)*

## Bước 2: Trỏ tên miền DuckDNS về EC2
1. Copy **Public IPv4 address** của EC2 instance vừa tạo.
2. Quay lại DuckDNS (`https://www.duckdns.org/`), dán IP đó vào ô **`current ip`** của `doanh17b5.duckdns.org` → bấm **`update ip`**.

## Bước 3: Cài Docker & thêm 2 GB Swap trên EC2
SSH vào EC2:
```bash
ssh -i "ten-key.pem" ubuntu@<PUBLIC_IPV4>
```
Chạy:
```bash
# Tạo 2GB swap để tránh thiếu RAM lúc docker build
sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab

# Cài Docker & Docker Compose plugin
sudo apt-get update
sudo apt-get install -y docker.io docker-compose-v2 git
sudo usermod -aG docker ubuntu
newgrp docker
```

## Bước 4: Clone repo & build 4 Docker sandbox images
```bash
git clone https://github.com/doanhquang039-code/Software-Web-App-HNMU.git web-chamthi
cd web-chamthi

# Tạo thư mục tạm trùng đường dẫn host <-> sandbox-runner
sudo mkdir -p /tmp/webchamthi && sudo chmod 777 /tmp/webchamthi

# Build 4 image chấm code
cd docker-images
docker build -f Dockerfile.cpp -t sandbox-cpp .
docker build -f Dockerfile.python -t sandbox-python .
docker build -f Dockerfile.java -t sandbox-java .
docker build -f Dockerfile.node -t sandbox-node .
cd ..
```

## Bước 5: Tạo file `.env` & khởi chạy
```bash
cp .env.example .env
# Tự sinh JWT_KEY và SANDBOX_RUNNER_API_KEY mạnh (>= 32 ký tự)
echo "JWT_KEY=$(openssl rand -base64 36)"
echo "SANDBOX_RUNNER_API_KEY=$(openssl rand -base64 36)"
nano .env
```
Điền trong `.env`:
- `DOMAIN=doanh17b5.duckdns.org`
- `SEED_DEMO_DATA=true` *(chỉ bật lần đầu để có tài khoản & ngân hàng đề mẫu)*
- `SA_PASSWORD=<mật khẩu mạnh>`
- `JWT_KEY=<dán chuỗi vừa sinh>`
- `SANDBOX_RUNNER_API_KEY=<dán chuỗi vừa sinh>`
- *(Tùy chọn)* `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET`, `MICROSOFT_CLIENT_ID`, `MICROSOFT_CLIENT_SECRET`, `AI_PROVIDER=Gemini`, `AI_API_KEY=...`

Chạy toàn bộ hệ thống (Caddy tự xin SSL Let's Encrypt miễn phí):
```bash
docker compose up -d --build
docker compose ps
docker compose logs -f api caddy
```

Mở trình duyệt: **`https://doanh17b5.duckdns.org`** (kiểm tra `/health` → `Healthy`).

## Bước 6: Sau khi lên thành công
1. Đăng nhập tài khoản mẫu, **đổi mật khẩu ngay** cho `admin`, `teacher`, `student`.
2. Sửa `.env`: đổi `SEED_DEMO_DATA=false` rồi chạy `docker compose up -d api`.
3. Nếu dùng OAuth, thêm Redirect URI vào Google Cloud Console / Microsoft Entra ID:
   - `https://doanh17b5.duckdns.org/signin-google`
   - `https://doanh17b5.duckdns.org/signin-microsoft`
4. Lưu ý: nếu bạn từng dán secret Google/Microsoft trong chat hoặc nơi công khai, hãy **xoay (rotate) secret mới** trước khi điền vào `.env`.

