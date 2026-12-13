import { createContext, useContext, useState } from 'react';

export type Lang = 'vi' | 'en';

const dict = {
  vi: {
    brand: 'Web Chấm Thi',
    roleStudent: 'TÀI KHOẢN SINH VIÊN',
    roleTeacher: 'TÀI KHOẢN GIẢNG VIÊN',
    roleAdmin: 'QUẢN TRỊ HỆ THỐNG',
    sectionTeaching: 'GIẢNG DẠY & RA ĐỀ',
    sectionSystem: 'HỆ THỐNG',
    navHome: 'Trang chủ',
    navPractice: 'Ôn luyện Code / SQL',
    navStudyPlan: 'Study Plan (Lộ trình)',
    navHistory: 'Lịch sử nộp bài',
    navClassrooms: 'Lớp học',
    navExams: 'Kỳ thi Lớp & Môn học',
    navBank: 'Ngân hàng câu hỏi',
    navCreateExam: 'Tạo đề & Sinh mã đề',
    navReviews: 'Duyệt điểm',
    navAdmin: 'Môn học & Tài khoản',
    navSettings: 'Cài đặt tài khoản',
    logout: 'Đăng xuất',
    studyPlanTitle: 'Study Plan — Lộ trình Ôn luyện',
    studyPlanOverall: 'Tiến độ hoàn thành Ngân hàng bài tập',
    studyPlanTopics: 'Tổng quan theo Chủ đề',
    studyPlanNext: 'Lộ trình đề xuất tiếp theo',
    practiceNow: 'Luyện ngay →',
    strong: 'Đạt',
    needsPractice: 'Cần ôn',
    settingsTitle: 'Cài đặt tài khoản cá nhân',
    settingsNote: 'Các thay đổi chỉ áp dụng cho tài khoản đang đăng nhập, không ảnh hưởng tới tài khoản hay vai trò khác.',
    fullName: 'Họ và tên',
    interfaceLang: 'Ngôn ngữ giao diện',
    editorTheme: 'Giao diện trình soạn code (Monaco)',
    saveProfile: 'Lưu cài đặt',
    changePassword: 'Đổi mật khẩu',
    currentPass: 'Mật khẩu hiện tại',
    newPass: 'Mật khẩu mới (tối thiểu 6 ký tự)',
    updatePass: 'Cập nhật mật khẩu',
  },
  en: {
    brand: 'Exam Judge Portal',
    roleStudent: 'STUDENT ACCOUNT',
    roleTeacher: 'TEACHER ACCOUNT',
    roleAdmin: 'SYSTEM ADMIN',
    sectionTeaching: 'TEACHING & EXAMS',
    sectionSystem: 'SYSTEM',
    navHome: 'Dashboard',
    navPractice: 'Practice Code / SQL',
    navStudyPlan: 'Study Plan',
    navHistory: 'Submissions',
    navClassrooms: 'Classrooms',
    navExams: 'Class & Subject Exams',
    navBank: 'Question Bank',
    navCreateExam: 'Create Exam & Variants',
    navReviews: 'Grade Reviews',
    navAdmin: 'Subjects & Users',
    navSettings: 'Account Settings',
    logout: 'Sign out',
    studyPlanTitle: 'Study Plan — Final Exam Prep',
    studyPlanOverall: 'Question Bank Completion',
    studyPlanTopics: 'Topics Overview',
    studyPlanNext: 'Recommended Next Problems',
    practiceNow: 'Practice →',
    strong: 'Mastered',
    needsPractice: 'Needs work',
    settingsTitle: 'Personal Account Settings',
    settingsNote: 'Changes apply only to your signed-in account and never affect other users or roles.',
    fullName: 'Full name',
    interfaceLang: 'Interface Language',
    editorTheme: 'Code Editor Theme (Monaco)',
    saveProfile: 'Save settings',
    changePassword: 'Change Password',
    currentPass: 'Current password',
    newPass: 'New password (min 6 chars)',
    updatePass: 'Update password',
  }
} as const;

type DictKey = keyof typeof dict.vi;

interface I18nCtx {
  lang: Lang;
  setLang: (l: Lang) => void;
  t: (k: DictKey) => string;
}

const I18nContext = createContext<I18nCtx>({
  lang: 'vi',
  setLang: () => {},
  t: (k) => dict.vi[k]
});

export function I18nProvider({ children }: { children: React.ReactNode }) {
  const [lang, setLangState] = useState<Lang>(() =>
    localStorage.getItem('lang') === 'en' ? 'en' : 'vi'
  );

  const setLang = (l: Lang) => {
    localStorage.setItem('lang', l);
    setLangState(l);
  };

  const t = (k: DictKey) => dict[lang][k];

  return (
    <I18nContext.Provider value={{ lang, setLang, t }}>
      {children}
    </I18nContext.Provider>
  );
}

export const useI18n = () => useContext(I18nContext);

