import { lazy, Suspense } from 'react';
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom';
import SidebarLayout from './components/SidebarLayout';
import { getToken, getUser } from './utils/auth';
import { I18nProvider } from './utils/i18n';

// Route-level code splitting for faster initial page load
const HomePage = lazy(() => import('./pages/HomePage'));
const LoginPage = lazy(() => import('./pages/LoginPage'));
const RegisterPage = lazy(() => import('./pages/RegisterPage'));
const OAuthCallbackPage = lazy(() => import('./pages/OAuthCallbackPage'));
const ExamListPage = lazy(() => import('./pages/ExamListPage'));
const TakeExamPage = lazy(() => import('./pages/TakeExamPage'));
const TeacherReviewPage = lazy(() => import('./pages/TeacherReviewPage'));
const AdminPage = lazy(() => import('./pages/AdminPage'));
const CreateExamPage = lazy(() => import('./pages/CreateExamPage'));
const ClassroomsPage = lazy(() => import('./pages/ClassroomsPage'));
const QuestionBankPage = lazy(() => import('./pages/QuestionBankPage'));
const PracticePage = lazy(() => import('./pages/PracticePage'));
const SubmissionsHistoryPage = lazy(() => import('./pages/SubmissionsHistoryPage'));
const RoadmapPage = lazy(() => import('./pages/RoadmapPage'));
const SettingsPage = lazy(() => import('./pages/SettingsPage'));
const TeacherGradingPage = lazy(() => import('./pages/TeacherGradingPage'));
const ScoreboardPage = lazy(() => import('./pages/ScoreboardPage'));
const AssignmentsPage = lazy(() => import('./pages/AssignmentsPage'));
const IcpcArenaPage = lazy(() => import('./pages/IcpcArenaPage'));

function PageLoader() {
  return (
    <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', padding: '4rem' }}>
      <span className="spinner" />
    </div>
  );
}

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
        <Suspense fallback={<PageLoader />}>
          <Routes>
            <Route path="/login" element={<LoginPage />} />
            <Route path="/register" element={<RegisterPage />} />
            <Route path="/auth/callback" element={<OAuthCallbackPage />} />
            <Route path="/" element={<SidebarLayout><HomePage /></SidebarLayout>} />
            <Route path="/exams" element={<PrivateRoute><SidebarLayout><ExamListPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/practice" element={<PrivateRoute><SidebarLayout><PracticePage /></SidebarLayout></PrivateRoute>} />
            <Route path="/roadmap" element={<PrivateRoute><SidebarLayout><RoadmapPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/icpc" element={<PrivateRoute><SidebarLayout><IcpcArenaPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/history" element={<PrivateRoute><SidebarLayout><SubmissionsHistoryPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/classrooms" element={<PrivateRoute><SidebarLayout><ClassroomsPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/assignments" element={<PrivateRoute><SidebarLayout><AssignmentsPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/settings" element={<PrivateRoute><SidebarLayout><SettingsPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/bank" element={<PrivateRoute roles={['Teacher', 'TeachingAssistant', 'Admin']}><SidebarLayout><QuestionBankPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/exams/:id/take" element={<PrivateRoute><SidebarLayout><TakeExamPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/exams/:id/scoreboard" element={<PrivateRoute><SidebarLayout><ScoreboardPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/exams/create" element={<PrivateRoute roles={['Teacher', 'Admin']}><SidebarLayout><CreateExamPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/teacher/reviews" element={<PrivateRoute roles={['Teacher', 'Admin']}><SidebarLayout><TeacherReviewPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/teacher/grading" element={<PrivateRoute roles={['Teacher', 'TeachingAssistant', 'Admin']}><SidebarLayout><TeacherGradingPage /></SidebarLayout></PrivateRoute>} />
            <Route path="/admin" element={<PrivateRoute roles={['Admin']}><SidebarLayout><AdminPage /></SidebarLayout></PrivateRoute>} />
            <Route path="*" element={<Navigate to="/" replace />} />
          </Routes>
        </Suspense>
      </BrowserRouter>
    </I18nProvider>
  );
}
