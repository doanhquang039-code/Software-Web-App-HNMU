import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import SidebarLayout from './components/SidebarLayout';
import HomePage from './pages/HomePage';
import LoginPage from './pages/LoginPage';
import RegisterPage from './pages/RegisterPage';
import OAuthCallbackPage from './pages/OAuthCallbackPage';
import ExamListPage from './pages/ExamListPage';
import TakeExamPage from './pages/TakeExamPage';
import TeacherReviewPage from './pages/TeacherReviewPage';
import AdminPage from './pages/AdminPage';
import CreateExamPage from './pages/CreateExamPage';
import ClassroomsPage from './pages/ClassroomsPage';
import QuestionBankPage from './pages/QuestionBankPage';
import PracticePage from './pages/PracticePage';
import SubmissionsHistoryPage from './pages/SubmissionsHistoryPage';
import RoadmapPage from './pages/RoadmapPage';
import SettingsPage from './pages/SettingsPage';
import TeacherGradingPage from './pages/TeacherGradingPage';
import ScoreboardPage from './pages/ScoreboardPage';
import { getToken, getUser } from './utils/auth';
import { I18nProvider } from './utils/i18n';

function PrivateRoute({ children, roles }: { children: React.ReactNode; roles?: string[] }) {
  const token = getToken();
  if (!token) return <Navigate to="/login" replace />;
  if (roles) {
    const user = getUser();
    if (!user || !roles.includes(user.role)) return <Navigate to="/exams" replace />;
  }
  return <>{children}</>;
}

export default function App() {
  return (
    <I18nProvider>
      <BrowserRouter>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="/register" element={<RegisterPage />} />
          <Route path="/auth/callback" element={<OAuthCallbackPage />} />
          <Route path="/" element={<SidebarLayout><HomePage /></SidebarLayout>} />
          <Route path="/exams" element={<PrivateRoute><SidebarLayout><ExamListPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/practice" element={<PrivateRoute><SidebarLayout><PracticePage /></SidebarLayout></PrivateRoute>} />
          <Route path="/roadmap" element={<PrivateRoute><SidebarLayout><RoadmapPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/history" element={<PrivateRoute><SidebarLayout><SubmissionsHistoryPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/classrooms" element={<PrivateRoute><SidebarLayout><ClassroomsPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/settings" element={<PrivateRoute><SidebarLayout><SettingsPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/bank" element={<PrivateRoute roles={['Teacher','Admin']}><SidebarLayout><QuestionBankPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/exams/:id/take" element={<PrivateRoute><SidebarLayout><TakeExamPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/exams/:id/scoreboard" element={<PrivateRoute><SidebarLayout><ScoreboardPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/exams/create" element={<PrivateRoute roles={['Teacher','Admin']}><SidebarLayout><CreateExamPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/teacher/reviews" element={<PrivateRoute roles={['Teacher','Admin']}><SidebarLayout><TeacherReviewPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/teacher/grading" element={<PrivateRoute roles={['Teacher','Admin']}><SidebarLayout><TeacherGradingPage /></SidebarLayout></PrivateRoute>} />
          <Route path="/admin" element={<PrivateRoute roles={['Admin']}><SidebarLayout><AdminPage /></SidebarLayout></PrivateRoute>} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </BrowserRouter>
    </I18nProvider>
  );
}
