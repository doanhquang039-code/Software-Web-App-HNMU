import { Link, useNavigate } from 'react-router-dom';
import { getUser, removeToken } from '../utils/auth';

export default function Navbar() {
  const user = getUser();
  const navigate = useNavigate();

  const logout = () => {
    removeToken();
    navigate('/login');
  };

  return (
    <nav className="navbar">
      <Link to="/" className="navbar-brand">🎓 Web Chấm Thi</Link>
      <div className="navbar-links">
        {user ? (
          <>
            <Link to="/practice">Ôn luyện</Link>
            <Link to="/classrooms">Lớp học</Link>
            <Link to="/exams">Đề thi</Link>
            {(user.role === 'Teacher' || user.role === 'Admin') && (
              <>
                <Link to="/bank">Ngân hàng</Link>
                <Link to="/exams/create">Tạo đề</Link>
                <Link to="/teacher/reviews">Duyệt điểm</Link>
              </>
            )}
            {user.role === 'Admin' && <Link to="/admin">Quản trị</Link>}
            <span style={{ color: '#64748b', fontSize: '0.85rem' }}>
              👤 {user.username} · {user.role}
            </span>
            <button onClick={logout}>Đăng xuất</button>
          </>
        ) : (
          <Link to="/login">Đăng nhập</Link>
        )}
      </div>
    </nav>
  );
}

