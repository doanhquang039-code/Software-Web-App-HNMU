import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { useI18n } from '../utils/i18n';

type LangTab = 'cpp' | 'python' | 'sql';
type JudgePhase = 'idle' | 'pending' | 'judging' | 'accepted';

interface SnippetSpec {
  label: string;
  filename: string;
  problemTitle: string;
  problemMeta: string;
  lines: { text: string; tone?: 'kw' | 'str' | 'num' | 'cmt' | 'fn' | 'plain' }[];
  sampleIn: string;
  sampleOut: string;
  runtime: string;
  memory: string;
  tests: string;
}

const SNIPPETS: Record<LangTab, SnippetSpec> = {
  cpp: {
    label: 'C++ 17',
    filename: 'main.cpp',
    problemTitle: 'Two Sum — DSA Lab',
    problemMeta: '1000ms · 256MB · Docker',
    lines: [
      { text: '#include <iostream>', tone: 'cmt' },
      { text: 'using namespace std;', tone: 'kw' },
      { text: '', tone: 'plain' },
      { text: 'int main() {', tone: 'fn' },
      { text: '    long long a, b;', tone: 'plain' },
      { text: '    if (cin >> a >> b) {', tone: 'kw' },
      { text: '        cout << (a + b) << "\\n";', tone: 'str' },
      { text: '    }', tone: 'kw' },
      { text: '    return 0;', tone: 'num' },
      { text: '}', tone: 'fn' },
    ],
    sampleIn: '125 875',
    sampleOut: '1000',
    runtime: '42 ms',
    memory: '12.4 MB',
    tests: '10 / 10 passed',
  },
  python: {
    label: 'Python 3',
    filename: 'solution.py',
    problemTitle: 'Prime Check — CS101',
    problemMeta: '2000ms · 256MB · Docker',
    lines: [
      { text: 'def is_prime(n: int) -> bool:', tone: 'kw' },
      { text: '    if n < 2: return False', tone: 'plain' },
      { text: '    d = 2', tone: 'num' },
      { text: '    while d * d <= n:', tone: 'kw' },
      { text: '        if n % d == 0: return False', tone: 'plain' },
      { text: '        d += 1', tone: 'num' },
      { text: '    return True', tone: 'kw' },
      { text: '', tone: 'plain' },
      { text: 'n = int(input())', tone: 'fn' },
      { text: 'print("YES" if is_prime(n) else "NO")', tone: 'str' },
    ],
    sampleIn: '999983',
    sampleOut: 'YES',
    runtime: '38 ms',
    memory: '18.2 MB',
    tests: '8 / 8 passed',
  },
  sql: {
    label: 'SQL',
    filename: 'query.sql',
    problemTitle: 'High Scorers — DB101',
    problemMeta: 'In-memory SQLite Sandbox',
    lines: [
      { text: '-- Students(Id, Name, Score)', tone: 'cmt' },
      { text: 'SELECT Name, Score', tone: 'kw' },
      { text: 'FROM Students', tone: 'kw' },
      { text: 'WHERE Score >= 8', tone: 'num' },
      { text: 'ORDER BY Score DESC, Id ASC;', tone: 'fn' },
    ],
    sampleIn: 'Students (3 rows)',
    sampleOut: 'Chi|10  ·  An|9',
    runtime: '4 ms',
    memory: 'In-memory',
    tests: '4 / 4 passed',
  },
};

const COPY = {
  vi: {
    brand: 'Web Chấm Thi',
    brandSub: 'Cổng Thi & Luyện Code Tự Động',
    navFeatures: 'Tính năng',
    navLanguages: 'Ngôn ngữ',
    navRoles: 'Vai trò',
    navFlow: 'Quy trình',
    login: 'Đăng nhập',
    register: 'Đăng ký SV',
    badge: 'Online Judge & Cổng Thi Học Thuật · HNMU',
    heroTitle1: 'Thi, luyện code & chấm bài tự động',
    heroTitle2: 'an toàn, nhanh và minh bạch.',
    heroDesc:
      'Nền tảng thống nhất cho sinh viên và giảng viên: chạy code cô lập bằng Docker Sandbox (C++, Python, Java, Node.js, SQL), ngân hàng đề kèm gợi ý test case biên, sinh nhiều mã đề và chấm tự luận AI có giảng viên duyệt cuối.',
    ctaPrimary: 'Vào cổng thi / Đăng nhập',
    ctaSecondary: 'Tạo tài khoản sinh viên',
    trustItems: [
      'Docker Sandbox tắt mạng',
      'Trạng thái chấm realtime (SignalR)',
      'Chống đạo văn & giám sát rời tab',
      'AI Rubric — giảng viên duyệt cuối',
    ],
    previewTag: 'Mô phỏng giao diện chấm',
    runDemoBtn: 'Chạy thử mô phỏng',
    runningPending: 'Đang xếp hàng...',
    runningJudging: 'Đang chấm test case...',
    acceptedLabel: 'Accepted',
    sampleInLabel: 'Input mẫu',
    sampleOutLabel: 'Output',
    langBandTitle: 'Hỗ trợ đa ngôn ngữ & phân loại kết quả chuẩn ICPC',
    featuresKicker: 'TÍNH NĂNG CỐT LÕI',
    featuresTitle: 'Mọi công cụ cần thiết cho một kỳ thi lập trình chuẩn mực',
    featuresSub:
      'Thiết kế từ góc nhìn thực tế của phòng thi: chịu tải nộp bài cuối giờ, bảo mật test ẩn và truy vết đầy đủ mọi thao tác sửa điểm.',
    features: [
      {
        icon: '🐳',
        title: 'Docker Sandbox cô lập',
        desc: 'Tắt hoàn toàn kết nối mạng, giới hạn CPU, RAM, PID và dung lượng output. Tự dọn container sau mỗi lần chấm.',
      },
      {
        icon: '✨',
        title: 'Gợi ý Test Case & Lời giải mẫu',
        desc: 'Tự nhận diện dạng bài (mảng, số nguyên tố, chuỗi, SQL, OOP) để đề xuất test biên. Chạy code mẫu để sinh Expected Output chuẩn.',
      },
      {
        icon: '🎲',
        title: 'Ngân hàng đề & Sinh mã đề',
        desc: 'Lọc theo môn, độ khó và tag. Hỗ trợ xem trước mã đề 101/102, loại trừ câu đã ra ở lớp và cảnh báo thiếu test ẩn.',
      },
      {
        icon: '🏫',
        title: 'Lớp học & Assignment',
        desc: 'Tạo lớp bằng mã tham gia, duyệt sinh viên, mời trợ giảng (TA), nộp muộn trừ điểm tự động và xuất bảng điểm CSV an toàn.',
      },
      {
        icon: '🤖',
        title: 'AI Rubric (Human-in-the-loop)',
        desc: 'Gợi ý điểm tự luận kèm giải thích theo thang Rubric, lưu phiên bản model/prompt và giữ giảng viên là người chốt điểm cuối.',
      },
      {
        icon: '🛡️',
        title: 'Công bằng & Chống gian lận',
        desc: 'Ẩn tuyệt đối hidden test case, ghi nhận thời gian theo giờ server, phát hiện rời tab, quét độ tương đồng code và AuditLog.',
      },
    ],
    rolesKicker: 'THIẾT KẾ THEO VAI TRÒ',
    rolesTitle: 'Trải nghiệm tối ưu cho cả người học và người dạy',
    studentTitle: 'Dành cho Sinh viên',
    studentTag: 'Học & Thi',
    studentItems: [
      'Ôn luyện tự do C++, Python, SQL với trình soạn code Monaco',
      'Study Plan tự phân tích chủ đề yếu và gợi ý bài tập nên làm trước',
      'Thi thử ngẫu nhiên từ Ngân hàng đề & đấu trường bảng xếp hạng ICPC',
      'Upload file bài thi/giữa kỳ trực tiếp khi làm bài chính thức',
      'Theo dõi lịch sử nộp bài, thời gian chạy và kết quả test mẫu realtime',
    ],
    teacherTitle: 'Dành cho Giảng viên & Trợ giảng',
    teacherTag: 'Quản lý & Chấm',
    teacherItems: [
      'Tạo lớp, import hàng loạt sinh viên, duyệt tham gia & phân quyền TA',
      'Xây dựng Ngân hàng đề, gợi ý test biên & kiểm chứng bằng lời giải mẫu',
      'Sinh nhiều mã đề theo ma trận, xem trước & chống trùng đề lớp cũ',
      'Rejudge toàn bộ khi sửa test, chỉnh điểm thủ công lưu dấu OriginalScore',
      'Kiểm tra đạo văn song song, theo dõi nhật ký vi phạm & duyệt điểm AI',
    ],
    flowKicker: 'CÁCH HOẠT ĐỘNG',
    flowTitle: 'Ba bước từ chuẩn bị đề đến công bố bảng điểm',
    steps: [
      {
        num: '01',
        title: 'Tạo lớp & Ngân hàng đề',
        desc: 'Import sinh viên, thêm bài tập Code/SQL kèm test công khai và test ẩn hoặc sinh nhanh bộ test biên.',
      },
      {
        num: '02',
        title: 'Mở kỳ thi / Assignment',
        desc: 'Cấu hình khung giờ server, giới hạn nộp, ngôn ngữ cho phép, mã đề ngẫu nhiên và chế độ chống gian lận.',
      },
      {
        num: '03',
        title: 'Chấm tự động & Hậu kiểm',
        desc: 'Hàng đợi worker chấm song song trong Docker Sandbox, quét đạo văn, duyệt điểm AI và xuất bảng điểm CSV.',
      },
    ],
    ctaBannerTitle: 'Sẵn sàng trải nghiệm Web Chấm Thi?',
    ctaBannerDesc:
      'Đăng nhập bằng tài khoản được cấp hoặc đăng ký tài khoản sinh viên để bắt đầu ôn luyện ngay trên trình duyệt.',
    ctaBannerPrimary: 'Đăng nhập ngay →',
    ctaBannerSecondary: 'Đăng ký sinh viên',
    footerNote: 'Hệ thống thi & chấm bài lập trình tự động · ASP.NET Core 9, React, SQL Server & Docker.',
    footerLinks: 'Truy cập nhanh',
  },
  en: {
    brand: 'Exam Judge Portal',
    brandSub: 'Online Exam & Auto-Grading Portal',
    navFeatures: 'Features',
    navLanguages: 'Languages',
    navRoles: 'Roles',
    navFlow: 'Workflow',
    login: 'Sign In',
    register: 'Student Sign Up',
    badge: 'Academic Online Judge & Exam Portal · HNMU',
    heroTitle1: 'Exam, practice & auto-grade code',
    heroTitle2: 'safely, fast and transparently.',
    heroDesc:
      'One unified platform for students and instructors: isolated Docker Sandbox execution (C++, Python, Java, Node.js, SQL), question bank with edge-case test suggestions, randomized exam variants, and human-reviewed AI essay grading.',
    ctaPrimary: 'Sign in to Portal',
    ctaSecondary: 'Create student account',
    trustItems: [
      'Network-isolated Docker Sandbox',
      'Realtime SignalR grading updates',
      'Plagiarism scan & tab-switch logs',
      'AI Rubric with teacher approval',
    ],
    previewTag: 'Interactive UI Preview',
    runDemoBtn: 'Simulate Run',
    runningPending: 'Queued...',
    runningJudging: 'Judging test cases...',
    acceptedLabel: 'Accepted',
    sampleInLabel: 'Sample Input',
    sampleOutLabel: 'Output',
    langBandTitle: 'Multi-language execution & standard ICPC verdicts',
    featuresKicker: 'CORE CAPABILITIES',
    featuresTitle: 'Everything needed for a modern programming exam',
    featuresSub:
      'Engineered for real classroom exams: end-of-exam rate limiting, strict hidden test isolation, and full auditability for every score change.',
    features: [
      {
        icon: '🐳',
        title: 'Isolated Docker Sandbox',
        desc: 'Runs code with no network access, CPU/RAM/PID limits, capped output size, and automatic container cleanup.',
      },
      {
        icon: '✨',
        title: 'Test Case Suggestions & Reference Run',
        desc: 'Auto-detects problem patterns (arrays, primes, strings, SQL, OOP) for edge cases and runs reference code to generate exact outputs.',
      },
      {
        icon: '🎲',
        title: 'Question Bank & Exam Variants',
        desc: 'Filter by subject, difficulty, and tags. Preview variants (101/102), exclude recently used problems, and flag missing hidden tests.',
      },
      {
        icon: '🏫',
        title: 'Classrooms & Assignments',
        desc: 'Join-code enrollment with approval, TA permissions, automatic late penalties, and safe formula-escaped CSV gradebook export.',
      },
      {
        icon: '🤖',
        title: 'AI Rubric (Human-in-the-loop)',
        desc: 'Suggests essay scores with rubric rationales, tracks model and prompt versions, and keeps teachers in final control.',
      },
      {
        icon: '🛡️',
        title: 'Fairness & Anti-Cheat',
        desc: 'Hidden tests stay strictly server-side, server-authoritative deadlines, tab-switch tracking, similarity comparison, and AuditLog.',
      },
    ],
    rolesKicker: 'BUILT FOR EVERY ROLE',
    rolesTitle: 'Streamlined workflows for learners and instructors',
    studentTitle: 'For Students',
    studentTag: 'Learn & Compete',
    studentItems: [
      'Practice C++, Python, and SQL inside the integrated Monaco Editor',
      'Personalized Study Plan identifying weak topics and next steps',
      'Self-generated mock exams & ICPC live scoreboard arena',
      'Upload large source files directly during official midterm/final exams',
      'Track submission history, runtime, and public test results live',
    ],
    teacherTitle: 'For Teachers & TAs',
    teacherTag: 'Manage & Grade',
    teacherItems: [
      'Create classes, bulk import students, approve requests & invite TAs',
      'Curate the question bank with auto-suggested edge tests & validation',
      'Generate multi-variant exams with preview & classroom history exclusion',
      'Rejudge all submissions on test updates & override scores with AuditLog',
      'Compare flagged plagiarism pairs, inspect proctor logs & approve AI grades',
    ],
    flowKicker: 'HOW IT WORKS',
    flowTitle: 'Three steps from exam setup to published grades',
    steps: [
      {
        num: '01',
        title: 'Build Class & Bank',
        desc: 'Import students and author Code/SQL problems with public/hidden test cases and automated edge-case suggestions.',
      },
      {
        num: '02',
        title: 'Launch Exam or Lab',
        desc: 'Configure server deadlines, attempt limits, allowed languages, randomized variants, and anti-cheat rules.',
      },
      {
        num: '03',
        title: 'Auto-Grade & Review',
        desc: 'Background workers execute code safely in Docker, flag similarities, collect AI hints, and export gradebooks.',
      },
    ],
    ctaBannerTitle: 'Ready to enter Exam Judge Portal?',
    ctaBannerDesc:
      'Sign in with your assigned account or register as a student to start practicing right in your browser.',
    ctaBannerPrimary: 'Sign In Now →',
    ctaBannerSecondary: 'Student Sign Up',
    footerNote: 'Automated coding & academic exam portal · ASP.NET Core 9, React, SQL Server & Docker.',
    footerLinks: 'Quick Links',
  },
} as const;

const LANGUAGES = [
  { name: 'C++ 17', chip: 'gcc 13' },
  { name: 'Python 3.12', chip: 'slim' },
  { name: 'Java', chip: 'javac' },
  { name: 'Node.js', chip: 'ES2022' },
  { name: 'SQL', chip: 'SQLite' },
  { name: 'Custom Checker', chip: 'Python' },
];

const VERDICTS = [
  { code: 'AC', name: 'Accepted', cls: 'lp-verdict-ac' },
  { code: 'WA', name: 'Wrong Answer', cls: 'lp-verdict-wa' },
  { code: 'TLE', name: 'Time Limit', cls: 'lp-verdict-tle' },
  { code: 'MLE', name: 'Memory Limit', cls: 'lp-verdict-mle' },
  { code: 'RE', name: 'Runtime Error', cls: 'lp-verdict-re' },
  { code: 'CE', name: 'Compile Error', cls: 'lp-verdict-ce' },
];

export default function LandingPage() {
  const { lang, setLang } = useI18n();
  const c = COPY[lang];
  const [activeTab, setActiveTab] = useState<LangTab>('cpp');
  const [phase, setPhase] = useState<JudgePhase>('accepted');
  const timersRef = useRef<number[]>([]);

  useEffect(() => {
    const timers = timersRef.current;
    return () => {
      timers.forEach(id => window.clearTimeout(id));
    };
  }, []);

  const clearTimers = () => {
    timersRef.current.forEach(id => window.clearTimeout(id));
    timersRef.current = [];
  };

  const handleSelectTab = (tab: LangTab) => {
    clearTimers();
    setActiveTab(tab);
    setPhase('accepted');
  };

  const handleSimulateRun = () => {
    clearTimers();
    setPhase('pending');
    const t1 = window.setTimeout(() => setPhase('judging'), 450);
    const t2 = window.setTimeout(() => setPhase('accepted'), 1150);
    timersRef.current = [t1, t2];
  };

  const snippet = SNIPPETS[activeTab];

  return (
    <div className="lp-root">
      {/* Sticky Top Navbar */}
      <header className="lp-nav">
        <div className="lp-container lp-nav-inner">
          <a href="#top" className="lp-brand">
            <span className="lp-brand-mark" aria-hidden="true">
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none">
                <path d="M12 3L2 8l10 5 10-5-10-5z" stroke="currentColor" strokeWidth="2" strokeLinejoin="round" />
                <path d="M6 10.5v5c0 1.4 2.7 3 6 3s6-1.6 6-3v-5" stroke="currentColor" strokeWidth="2" strokeLinecap="round" />
              </svg>
            </span>
            <span>
              <strong>{c.brand}</strong>
              <small>{c.brandSub}</small>
            </span>
          </a>

          <nav className="lp-nav-links" aria-label="Primary">
            <a href="#features">{c.navFeatures}</a>
            <a href="#languages">{c.navLanguages}</a>
            <a href="#roles">{c.navRoles}</a>
            <a href="#workflow">{c.navFlow}</a>
          </nav>

          <div className="lp-nav-actions">
            <div className="lp-lang-switch" role="group" aria-label="Language">
              <button
                type="button"
                className={lang === 'vi' ? 'active' : ''}
                onClick={() => setLang('vi')}
              >
                VI
              </button>
              <button
                type="button"
                className={lang === 'en' ? 'active' : ''}
                onClick={() => setLang('en')}
              >
                EN
              </button>
            </div>
            <Link to="/login" className="btn btn-secondary btn-sm">{c.login}</Link>
            <Link to="/register" className="btn btn-primary btn-sm lp-hide-xs">{c.register}</Link>
          </div>
        </div>
      </header>

      {/* Hero Section */}
      <section id="top" className="lp-hero">
        <div className="lp-hero-bg" aria-hidden="true" />
        <div className="lp-container lp-hero-grid">
          <div className="lp-hero-copy">
            <span className="lp-eyebrow">
              <span className="lp-eyebrow-dot" />
              {c.badge}
            </span>
            <h1 className="lp-hero-title">
              {c.heroTitle1}{' '}
              <span className="lp-gradient-text">{c.heroTitle2}</span>
            </h1>
            <p className="lp-hero-desc">{c.heroDesc}</p>

            <div className="lp-hero-ctas">
              <Link to="/login" className="btn btn-primary lp-btn-lg">
                {c.ctaPrimary} →
              </Link>
              <Link to="/register" className="btn btn-secondary lp-btn-lg">
                {c.ctaSecondary}
              </Link>
            </div>

            <div className="lp-trust-grid">
              {c.trustItems.map((item) => (
                <div key={item} className="lp-trust-item">
                  <span className="lp-check-icon" aria-hidden="true">✓</span>
                  <span>{item}</span>
                </div>
              ))}
            </div>
          </div>

          {/* Interactive Judge Sandbox Preview */}
          <div className="lp-preview-wrap">
            <div className="lp-preview-glow" aria-hidden="true" />
            <div className="lp-preview-card">
              <div className="lp-editor-top">
                <div className="lp-window-dots" aria-hidden="true">
                  <span /><span /><span />
                </div>
                <div className="lp-editor-tabs" role="tablist">
                  {(['cpp', 'python', 'sql'] as LangTab[]).map((key) => (
                    <button
                      key={key}
                      type="button"
                      role="tab"
                      aria-selected={activeTab === key}
                      className={`lp-editor-tab ${activeTab === key ? 'active' : ''}`}
                      onClick={() => handleSelectTab(key)}
                    >
                      {SNIPPETS[key].label}
                    </button>
                  ))}
                </div>
                <span className="lp-preview-pill">{c.previewTag}</span>
              </div>

              <div className="lp-editor-meta">
                <div>
                  <strong>{snippet.problemTitle}</strong>
                  <span>{snippet.problemMeta}</span>
                </div>
                <code>{snippet.filename}</code>
              </div>

              <div className="lp-code-area" role="region" aria-label={snippet.filename}>
                {snippet.lines.map((line, i) => (
                  <div key={i} className="lp-code-line">
                    <span className="lp-line-no">{i + 1}</span>
                    <span className={`lp-tok-${line.tone ?? 'plain'}`}>{line.text || ' '}</span>
                  </div>
                ))}
              </div>

              <div className="lp-io-strip">
                <div>
                  <span className="lp-io-label">{c.sampleInLabel}</span>
                  <code>{snippet.sampleIn}</code>
                </div>
                <div>
                  <span className="lp-io-label">{c.sampleOutLabel}</span>
                  <code>{snippet.sampleOut}</code>
                </div>
              </div>

              <div className="lp-verdict-bar">
                <div className="lp-verdict-status">
                  {phase === 'pending' && (
                    <span className="lp-status-chip lp-status-pending">
                      <span className="spinner lp-spinner-sm" /> {c.runningPending}
                    </span>
                  )}
                  {phase === 'judging' && (
                    <span className="lp-status-chip lp-status-judging">
                      <span className="spinner lp-spinner-sm" /> {c.runningJudging}
                    </span>
                  )}
                  {(phase === 'accepted' || phase === 'idle') && (
                    <span className="lp-status-chip lp-status-ac">
                      ✓ {c.acceptedLabel} · {snippet.tests}
                    </span>
                  )}
                  <span className="lp-verdict-metrics">
                    {snippet.runtime} · {snippet.memory}
                  </span>
                </div>
                <button
                  type="button"
                  className="lp-run-btn"
                  onClick={handleSimulateRun}
                  disabled={phase === 'pending' || phase === 'judging'}
                >
                  ▶ {c.runDemoBtn}
                </button>
              </div>
            </div>
          </div>
        </div>
      </section>

      {/* Supported Languages & Verdicts Strip */}
      <section id="languages" className="lp-band">
        <div className="lp-container">
          <p className="lp-band-title">{c.langBandTitle}</p>
          <div className="lp-band-row">
            <div className="lp-pill-group">
              {LANGUAGES.map((l) => (
                <div key={l.name} className="lp-lang-chip">
                  <strong>{l.name}</strong>
                  <span>{l.chip}</span>
                </div>
              ))}
            </div>
            <div className="lp-verdict-group">
              {VERDICTS.map((v) => (
                <span key={v.code} className={`lp-verdict-pill ${v.cls}`} title={v.name}>
                  {v.code}
                </span>
              ))}
            </div>
          </div>
        </div>
      </section>

      {/* Core Features Grid */}
      <section id="features" className="lp-section">
        <div className="lp-container">
          <div className="lp-section-head">
            <span className="lp-kicker">{c.featuresKicker}</span>
            <h2>{c.featuresTitle}</h2>
            <p>{c.featuresSub}</p>
          </div>

          <div className="lp-features-grid">
            {c.features.map((f) => (
              <article key={f.title} className="lp-feature-card">
                <div className="lp-feature-icon" aria-hidden="true">{f.icon}</div>
                <h3>{f.title}</h3>
                <p>{f.desc}</p>
              </article>
            ))}
          </div>
        </div>
      </section>

      {/* Dual Role Showcase */}
      <section id="roles" className="lp-section lp-section-alt">
        <div className="lp-container">
          <div className="lp-section-head">
            <span className="lp-kicker">{c.rolesKicker}</span>
            <h2>{c.rolesTitle}</h2>
          </div>

          <div className="lp-roles-grid">
            <div className="lp-role-card lp-role-student">
              <div className="lp-role-head">
                <span className="lp-role-tag lp-role-tag-blue">{c.studentTag}</span>
                <h3>{c.studentTitle}</h3>
              </div>
              <ul>
                {c.studentItems.map((item) => (
                  <li key={item}>
                    <span className="lp-bullet-blue" aria-hidden="true">✓</span>
                    <span>{item}</span>
                  </li>
                ))}
              </ul>
              <Link to="/register" className="btn btn-primary" style={{ alignSelf: 'flex-start' }}>
                {c.register} →
              </Link>
            </div>

            <div className="lp-role-card lp-role-teacher">
              <div className="lp-role-head">
                <span className="lp-role-tag lp-role-tag-teal">{c.teacherTag}</span>
                <h3>{c.teacherTitle}</h3>
              </div>
              <ul>
                {c.teacherItems.map((item) => (
                  <li key={item}>
                    <span className="lp-bullet-teal" aria-hidden="true">✓</span>
                    <span>{item}</span>
                  </li>
                ))}
              </ul>
              <Link to="/login" className="btn btn-secondary" style={{ alignSelf: 'flex-start' }}>
                {c.login} →
              </Link>
            </div>
          </div>
        </div>
      </section>

      {/* 3-Step Workflow */}
      <section id="workflow" className="lp-section">
        <div className="lp-container">
          <div className="lp-section-head">
            <span className="lp-kicker">{c.flowKicker}</span>
            <h2>{c.flowTitle}</h2>
          </div>

          <div className="lp-steps-grid">
            {c.steps.map((s) => (
              <div key={s.num} className="lp-step-card">
                <span className="lp-step-num">{s.num}</span>
                <h3>{s.title}</h3>
                <p>{s.desc}</p>
              </div>
            ))}
          </div>
        </div>
      </section>

      {/* Final CTA Banner */}
      <section className="lp-cta-section">
        <div className="lp-container">
          <div className="lp-cta-box">
            <div>
              <h2>{c.ctaBannerTitle}</h2>
              <p>{c.ctaBannerDesc}</p>
            </div>
            <div className="lp-cta-buttons">
              <Link to="/login" className="btn lp-btn-white lp-btn-lg">
                {c.ctaBannerPrimary}
              </Link>
              <Link to="/register" className="btn lp-btn-ghost lp-btn-lg">
                {c.ctaBannerSecondary}
              </Link>
            </div>
          </div>
        </div>
      </section>

      {/* Footer */}
      <footer className="lp-footer">
        <div className="lp-container lp-footer-inner">
          <div>
            <div className="lp-footer-brand">🎓 {c.brand}</div>
            <p>{c.footerNote}</p>
            <span className="lp-footer-domain">doanh17b5.duckdns.org</span>
          </div>
          <div className="lp-footer-links">
            <strong>{c.footerLinks}</strong>
            <Link to="/login">{c.login}</Link>
            <Link to="/register">{c.register}</Link>
            <a href="#features">{c.navFeatures}</a>
            <a href="#roles">{c.navRoles}</a>
          </div>
        </div>
      </footer>
    </div>
  );
}

