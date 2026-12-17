import { useEffect } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { saveToken } from '../utils/auth';

// Trang này nhận token từ backend sau OAuth callback
export default function OAuthCallbackPage() {
  const [params] = useSearchParams();
  const navigate = useNavigate();

  useEffect(() => {
    const token = params.get('token');
    if (token) {
      saveToken(token);
      navigate(params.get('returnUrl') || '/exams');
    } else {
      navigate('/login');
    }
  }, [params, navigate]);

  return <div style={{ padding: '2rem', textAlign: 'center' }}>Đang xử lý đăng nhập... <span className="spinner" /></div>;
}

