import axios from 'axios';
import { getToken, isTokenExpired, removeToken } from './auth';

const api = axios.create({ baseURL: '' });

api.interceptors.request.use(config => {
  const token = getToken();
  if (token) {
    if (isTokenExpired(token)) {
      removeToken();
      if (!window.location.pathname.startsWith('/login')) {
        window.location.href = '/login?expired=1';
      }
      return Promise.reject(new axios.CanceledError('Phiên đăng nhập đã hết hạn.'));
    }
    config.headers.Authorization = `Bearer ${token}`;
  }
  return config;
});

api.interceptors.response.use(
  response => response,
  error => {
    const url: string = error?.config?.url || '';
    const isAuthAttempt = url.includes('/api/auth/login') || url.includes('/api/auth/register');
    if (error?.response?.status === 401 && !isAuthAttempt) {
      removeToken();
      if (!window.location.pathname.startsWith('/login')) {
        window.location.href = '/login?expired=1';
      }
    }
    return Promise.reject(error);
  }
);

export const extractApiError = (err: any, fallback: string): string => {
  const data = err?.response?.data;
  if (typeof data === 'string' && data.trim()) return data;
  if (data && typeof data === 'object') {
    if (typeof data.error === 'string' && data.error.trim()) return data.error;
    if (typeof data.title === 'string' && data.title.trim()) return data.title;
  }
  if (err?.response?.status === 401) return 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.';
  if (err?.response?.status === 403) return 'Bạn không có quyền thực hiện thao tác này.';
  return err?.response?.status ? `${fallback} (HTTP ${err.response.status})` : fallback;
};

export default api;
