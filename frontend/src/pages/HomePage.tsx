import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import api from '../utils/api';
import { getUser } from '../utils/auth';
import StudyCalendarWidget from '../components/StudyCalendarWidget';

interface SummaryData {
  user: { id: number; username: string; fullName: string; email: string; role: string };
  stats: {
    classroomCount: number;
    openExamCount: number;
    bankCount: number;
    submissionCount: number;
    acceptedCount: number;
  };
  activeDays: number[];
  trendingTopics: { topic: string; questionCount: number }[];
}

export default function HomePage() {
  const localUser = getUser();
  const [data, setData] = useState<SummaryData | null>(null);

  useEffect(() => {
    if (localUser) {
      api.get('/api/dashboard/summary').then(r => setData(r.data)).catch(() => {});
    }
  }, []);

  if (!localUser) {
    return (
      <div className="login-page">
        <div className="login-box" style={{ maxWidth: 520, textAlign: 'center' }}>
          <h1 className="login-title">🎓 Cổng Thi &amp; Chấm Code Tự Động</h1>
          <p className="login-subtitle">
            Hệ thống ôn luyện lập trình (C++, Python, SQL), quản lý lớp học và sinh mã đề thi cho giảng viên &amp; sinh viên.
          </p>
          <Link to="/login" className="btn btn-primary" style={{ width: '100%', padding: '0.8rem' }}>
            🔐 Đăng nhập vào hệ thống →
          </Link>
        </div>
      </div>
    );
  }

  const u = data?.user;
  const st = data?.stats;
  const isTeacher = localUser.role === 'Teacher' || localUser.role === 'Admin';
  const roleLabel = localUser.role === 'Admin' ? 'Quản trị viên' : localUser.role === 'Teacher' ? 'Giảng viên' : 'Sinh viên';
  const passRate = st && st.submissionCount > 0 ? Math.round((st.acceptedCount / st.submissionCount) * 100) : 0;

  return (
    <div>
      {/* Top Banner xanh dương */}
      <div className="portal-banner">
        <div style={{ display: 'flex', alignItems: 'center', gap: '1rem' }}>
          <div className="portal-avatar">
            {(u?.fullName || localUser.username || 'U')[0].toUpperCase()}
          </div>
          <div>
            <div style={{ fontSize: '1.25rem', fontWeight: 700 }}>
              {u?.fullName || localUser.username}
            </div>
            <div className="portal-pills">
              <span className="portal-pill">👤 {localUser.username}</span>
              <span className="portal-pill">🏷️ {roleLabel}</span>
              {u?.email && <span className="portal-pill">✉️ {u.email}</span>}
            </div>
          </div>
        </div>
        <Link to="/practice" className="btn" style={{ background: '#ffffff', color: '#2563eb' }}>
          💻 Vào ôn luyện ngay
        </Link>
      </div>

      {/* 2 Cột: Nội dung chính + Calendar & Chủ đề bên phải */}
      <div style={{ display: 'grid', gridTemplateColumns: '1fr 300px', gap: '1.25rem', alignItems: 'start' }}>
        <div>
          {/* 3 Stat Cards */}
          <div className="stat-grid">
            <div className="stat-card">
              <div className="stat-icon" style={{ background: '#eff6ff', color: '#2563eb' }}>🏫</div>
              <div>
                <div className="stat-val">{st?.classroomCount ?? 0}</div>
                <div className="stat-label">{isTeacher ? 'Lớp đang phụ trách' : 'Lớp đã tham gia'}</div>
              </div>
            </div>
            <div className="stat-card">
              <div className="stat-icon" style={{ background: '#fef3c7', color: '#d97706' }}>📝</div>
              <div>
                <div className="stat-val">{st?.openExamCount ?? 0}</div>
                <div className="stat-label">Kỳ thi đang mở</div>
              </div>
            </div>
            <div className="stat-card">
              <div className="stat-icon" style={{ background: '#dcfce7', color: '#16a34a' }}>💻</div>
              <div>
                <div className="stat-val">{st?.bankCount ?? 0} Bài</div>
                <div className="stat-label">Ngân hàng Code &amp; SQL</div>
              </div>
            </div>
          </div>

          {/* Tổng quan cá nhân */}
          <h2 className="section-heading">Tổng quan cá nhân</h2>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: '1rem', marginBottom: '1.5rem' }}>
            <div className="card">
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', marginBottom: '0.85rem', fontWeight: 700 }}>
                <span className="badge badge-blue">👤</span> Hồ sơ {roleLabel.toLowerCase()}
              </div>
              <div className="info-row"><span>Tài khoản</span><span>{u?.username || localUser.username}</span></div>
              <div className="info-row"><span>Họ và tên</span><span>{u?.fullName || '-'}</span></div>
              <div className="info-row"><span>Email</span><span>{u?.email || '-'}</span></div>
              <div className="info-row"><span>Vai trò</span><span>{roleLabel}</span></div>
            </div>

            <div className="card">
              <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', marginBottom: '0.85rem', fontWeight: 700 }}>
                <span className="badge badge-green">📊</span> Thống kê chấm bài
              </div>
              <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: '0.75rem', marginTop: '0.5rem' }}>
                <div style={{ background: '#f8fafc', padding: '1rem', borderRadius: 12, textAlign: 'center' }}>
                  <div style={{ fontSize: '1.6rem', fontWeight: 800, color: '#2563eb' }}>{st?.submissionCount ?? 0}</div>
                  <div style={{ fontSize: '0.78rem', color: '#64748b' }}>Tổng bài nộp</div>
                </div>
                <div style={{ background: '#f8fafc', padding: '1rem', borderRadius: 12, textAlign: 'center' }}>
                  <div style={{ fontSize: '1.6rem', fontWeight: 800, color: '#16a34a' }}>{passRate}%</div>
                  <div style={{ fontSize: '0.78rem', color: '#64748b' }}>Tỷ lệ Accepted</div>
                </div>
              </div>
            </div>
          </div>

          {/* Chức năng hay dùng */}
          <h2 className="section-heading">
            {isTeacher ? 'Chức năng giảng viên hay dùng' : 'Chức năng sinh viên hay dùng'}
          </h2>
          <div className="quick-grid">
            <Link to="/practice" className="quick-card">
              <span className="badge badge-blue">💻</span>
              <div className="quick-card-title">Ôn luyện Code / SQL</div>
              <div className="quick-card-desc">Giải bài tập C++, Python, SQL và chấm test case tự động.</div>
            </Link>

            <Link to="/roadmap" className="quick-card">
              <span className="badge badge-yellow">🎯</span>
              <div className="quick-card-title">Study Plan (Lộ trình)</div>
              <div className="quick-card-desc">Phân tích chủ đề yếu và gợi ý bài tập ôn thi cuối kỳ.</div>
            </Link>

            <Link to="/history" className="quick-card">
              <span className="badge badge-gray">📜</span>
              <div className="quick-card-title">Lịch sử nộp bài</div>
              <div className="quick-card-desc">Xem lại kết quả chấm, điểm số và source code đã nộp.</div>
            </Link>

            <Link to="/exams" className="quick-card">
              <span className="badge badge-green">📋</span>
              <div className="quick-card-title">Kỳ thi Lớp &amp; Môn học</div>
              <div className="quick-card-desc">Xem các kỳ thi đang mở của lớp và nhận mã đề tự động.</div>
            </Link>

            <Link to="/classrooms" className="quick-card">
              <span className="badge badge-yellow">🏫</span>
              <div className="quick-card-title">{isTeacher ? 'Quản lý lớp & Duyệt SV' : 'Lớp học của tôi'}</div>
              <div className="quick-card-desc">
                {isTeacher ? 'Tạo lớp, duyệt sinh viên xin vào lớp và xem danh sách.' : 'Nhập mã lớp để xin tham gia lớp học phần.'}
              </div>
            </Link>

            {isTeacher && (
              <>
                <Link to="/bank" className="quick-card">
                  <span className="badge badge-blue">🏦</span>
                  <div className="quick-card-title">Ngân hàng câu hỏi</div>
                  <div className="quick-card-desc">Thêm bài tập theo độ khó và quản lý test case ẩn.</div>
                </Link>
                <Link to="/exams/create" className="quick-card">
                  <span className="badge badge-red">🎲</span>
                  <div className="quick-card-title">Tạo đề &amp; Sinh mã đề</div>
                  <div className="quick-card-desc">Sinh nhiều mã đề ngẫu nhiên từ ngân hàng câu hỏi.</div>
                </Link>
                <Link to="/teacher/grading" className="quick-card">
                  <span className="badge badge-green">📊</span>
                  <div className="quick-card-title">Bảng điểm &amp; Đạo văn</div>
                  <div className="quick-card-desc">Xuất CSV, Rejudge, chỉnh điểm, quét đạo văn &amp; AuditLog.</div>
                </Link>
              </>
            )}
          </div>
        </div>

        <StudyCalendarWidget
          activeDays={data?.activeDays ?? []}
          trendingTopics={data?.trendingTopics ?? []}
        />
      </div>
    </div>
  );
}
