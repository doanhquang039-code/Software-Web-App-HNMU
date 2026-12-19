using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Models;

namespace WebChamThi.API.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        var hasher = new PasswordHasher<User>();

        // 1. Tài khoản mặc định (Admin, Teacher, Student)
        if (!await db.Users.AnyAsync(u => u.Username == "admin"))
        {
            var admin = new User
            {
                Username = "admin",
                FullName = "Quản trị viên",
                Email = "admin@webchamthi.edu.vn",
                Role = UserRole.Admin
            };
            admin.PasswordHash = hasher.HashPassword(admin, "123456");
            db.Users.Add(admin);
        }

        var teacher = await db.Users.FirstOrDefaultAsync(u => u.Username == "teacher");
        if (teacher is null)
        {
            teacher = new User
            {
                Username = "teacher",
                FullName = "ThS. Nguyễn Văn Giảng",
                Email = "teacher@webchamthi.edu.vn",
                Role = UserRole.Teacher
            };
            teacher.PasswordHash = hasher.HashPassword(teacher, "123456");
            db.Users.Add(teacher);
        }

        var student = await db.Users.FirstOrDefaultAsync(u => u.Username == "student");
        if (student is null)
        {
            student = new User
            {
                Username = "student",
                FullName = "Trần Minh Sinh Viên",
                Email = "student@webchamthi.edu.vn",
                Role = UserRole.Student
            };
            student.PasswordHash = hasher.HashPassword(student, "123456");
            db.Users.Add(student);
        }

        await db.SaveChangesAsync();

        // 2. Môn học mẫu (4 mảng: Cơ bản, OOP, DSA, SQL)
        var subBasic = await db.Subjects.FirstOrDefaultAsync(s => s.Code == "CS101");
        if (subBasic is null)
        {
            subBasic = new Subject { Code = "CS101", Name = "Lập trình cơ bản" };
            db.Subjects.Add(subBasic);
        }

        var subOop = await db.Subjects.FirstOrDefaultAsync(s => s.Code == "OOP201");
        if (subOop is null)
        {
            subOop = new Subject { Code = "OOP201", Name = "Lập trình hướng đối tượng (OOP)" };
            db.Subjects.Add(subOop);
        }

        var subAlgo = await db.Subjects.FirstOrDefaultAsync(s => s.Code == "IT101");
        if (subAlgo is null)
        {
            subAlgo = new Subject { Code = "IT101", Name = "Cấu trúc dữ liệu & Giải thuật" };
            db.Subjects.Add(subAlgo);
        }

        var subSql = await db.Subjects.FirstOrDefaultAsync(s => s.Code == "DB101");
        if (subSql is null)
        {
            subSql = new Subject { Code = "DB101", Name = "Cơ sở dữ liệu SQL" };
            db.Subjects.Add(subSql);
        }

        await db.SaveChangesAsync();

        // 3. Lớp học mẫu
        var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.Code == "IT101-K20");
        if (classroom is null)
        {
            classroom = new Classroom
            {
                Code = "IT101-K20",
                Name = "Lập trình & Giải thuật - Nhóm 1",
                JoinCode = "IT101K",
                TeacherId = teacher.Id
            };
            db.Classrooms.Add(classroom);
            await db.SaveChangesAsync();
        }

        // Đảm bảo tài khoản student mẫu đã được duyệt vào lớp mẫu
        if (!await db.ClassroomStudents.AnyAsync(cs => cs.ClassroomId == classroom.Id && cs.StudentId == student.Id))
        {
            db.ClassroomStudents.Add(new ClassroomStudent
            {
                ClassroomId = classroom.Id,
                StudentId = student.Id,
                Status = EnrollmentStatus.Approved
            });
            await db.SaveChangesAsync();
        }

        // 4. Ngân hàng câu hỏi mẫu (Code + SQL kèm Test Cases)
        if (!await db.Questions.AnyAsync(q => q.IsInBank))
        {
            var q1 = new Question
            {
                Title = "Tổng hai số nguyên",
                Content = "Nhập vào hai số nguyên a và b cách nhau bởi khoảng trắng. In ra tổng a + b.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "Basic,IO",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "3 5", ExpectedOutput = "8", IsHidden = false },
                    new() { Input = "-10 25", ExpectedOutput = "15", IsHidden = true }
                }
            };

            var q2 = new Question
            {
                Title = "Kiểm tra số nguyên tố",
                Content = "Nhập số nguyên dương n (1 <= n <= 10^6). In ra YES nếu n là số nguyên tố, ngược lại in NO.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "Math,Prime",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "7", ExpectedOutput = "YES", IsHidden = false },
                    new() { Input = "1", ExpectedOutput = "NO", IsHidden = true },
                    new() { Input = "9", ExpectedOutput = "NO", IsHidden = true }
                }
            };

            var q3 = new Question
            {
                Title = "Tìm giá trị lớn nhất trong mảng",
                Content = "Dòng 1 nhập số nguyên n. Dòng 2 nhập n số nguyên. In ra phần tử lớn nhất.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "Array",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "4\n3 9 2 7", ExpectedOutput = "9", IsHidden = false },
                    new() { Input = "3\n-5 -2 -9", ExpectedOutput = "-2", IsHidden = true }
                }
            };

            var q4 = new Question
            {
                Title = "SQL: Lọc sinh viên điểm cao",
                Content = "Cho bảng Students(Id, Name, Score). Viết câu lệnh SELECT lấy Name, Score của các sinh viên có Score >= 8, sắp xếp theo Id tăng dần.",
                SubjectId = subSql.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "SQL,SELECT",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new()
                    {
                        Input = "CREATE TABLE Students (Id INT, Name TEXT, Score INT); INSERT INTO Students VALUES (1, 'An', 9), (2, 'Binh', 6), (3, 'Chi', 10);",
                        ExpectedOutput = "An|9\nChi|10",
                        IsHidden = false
                    }
                }
            };

            db.Questions.AddRange(q1, q2, q3, q4);
            await db.SaveChangesAsync();

            // 5. Tạo sẵn 1 Đề thi mẫu đang mở kèm 2 Mã đề (101, 102)
            if (!await db.Exams.AnyAsync())
            {
                var exam = new Exam
                {
                    Title = "Thi thử Lập trình & SQL (Mẫu)",
                    Description = "Đề thi mẫu sinh tự động từ Ngân hàng câu hỏi.",
                    SubjectId = subAlgo.Id,
                    ClassroomId = classroom.Id,
                    CreatedById = teacher.Id,
                    StartTime = DateTime.UtcNow.AddHours(-1),
                    EndTime = DateTime.UtcNow.AddDays(30),
                    DurationMinutes = 60
                };
                db.Exams.Add(exam);
                await db.SaveChangesAsync();

                var v101 = new ExamVariant { ExamId = exam.Id, VariantCode = "101" };
                v101.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = q1.Id, OrderIndex = 1 });
                v101.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = q2.Id, OrderIndex = 2 });

                var v102 = new ExamVariant { ExamId = exam.Id, VariantCode = "102" };
                v102.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = q3.Id, OrderIndex = 1 });
                v102.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = q4.Id, OrderIndex = 2 });

                db.ExamVariants.AddRange(v101, v102);
                await db.SaveChangesAsync();
            }
        }

        // 6. Bổ sung bài tập mẫu cho đủ 4 mảng (Lập trình cơ bản, OOP, DSA, SQL) nếu chưa có
        var extraQuestions = new List<Question>
        {
            new()
            {
                Title = "Kiểm tra năm nhuận",
                Content = "Nhập năm nguyên dương y. In ra YES nếu y là năm nhuận (chia hết cho 400, hoặc chia hết cho 4 nhưng không chia hết cho 100), ngược lại in NO.",
                SubjectId = subBasic.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "Basic,If-Else",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "2024", ExpectedOutput = "YES", IsHidden = false },
                    new() { Input = "1900", ExpectedOutput = "NO", IsHidden = true },
                    new() { Input = "2000", ExpectedOutput = "YES", IsHidden = true }
                }
            },
            new()
            {
                Title = "OOP: Tính lương Nhân viên (Kế thừa & Đa hình)",
                Content = "Thiết kế lớp NhanVien (hàm ảo tinhLuong()) và 2 lớp con NVVanPhong (luongCoBan + soNgay * 200), NVSanXuat (soSanPham * 50).\nInput: Dòng 1 nhập loại (1: Văn phòng, 2: Sản xuất). Nếu loại 1 nhập luongCoBan và soNgay; nếu loại 2 nhập soSanPham.\nOutput: In ra tiền lương.",
                SubjectId = subOop.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "OOP,Inheritance,Polymorphism",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "1 5000 10", ExpectedOutput = "7000", IsHidden = false },
                    new() { Input = "2 120", ExpectedOutput = "6000", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Tìm kiếm nhị phân (Binary Search)",
                Content = "Dòng 1 nhập n và x. Dòng 2 nhập mảng tăng dần n phần tử. In ra chỉ số (0-based) của x trong mảng, hoặc -1 nếu không tìm thấy.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "DSA,Binary Search,Array",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "5 7\n1 3 5 7 9", ExpectedOutput = "3", IsHidden = false },
                    new() { Input = "4 6\n2 4 8 10", ExpectedOutput = "-1", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Kiểm tra dấu ngoặc hợp lệ (Stack)",
                Content = "Nhập chuỗi chỉ gồm các ký tự (), [], {}. In ra YES nếu chuỗi ngoặc đóng mở hợp lệ, ngược lại in NO.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "DSA,Stack & Queue,String",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "{[()]}", ExpectedOutput = "YES", IsHidden = false },
                    new() { Input = "([)]", ExpectedOutput = "NO", IsHidden = true }
                }
            },
            new()
            {
                Title = "SQL: Đếm sinh viên theo lớp (JOIN & GROUP BY)",
                Content = "Cho bảng Classes(Id, ClassName) và Students(Id, Name, ClassId). Viết câu lệnh SQL lấy ClassName và số lượng sinh viên trong từng lớp, sắp xếp theo ClassName tăng dần.",
                SubjectId = subSql.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "SQL,JOIN,GROUP BY",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new()
                    {
                        Input = "CREATE TABLE Classes (Id INT, ClassName TEXT); CREATE TABLE Students (Id INT, Name TEXT, ClassId INT); INSERT INTO Classes VALUES (1, 'CNTT1'), (2, 'CNTT2'); INSERT INTO Students VALUES (1,'An',1),(2,'Binh',1),(3,'Chi',2);",
                        ExpectedOutput = "CNTT1|2\nCNTT2|1",
                        IsHidden = false
                    }
                }
            },

            // --- Lập trình cơ bản (CS101) ---
            new()
            {
                Title = "Kiểm tra chuỗi đối xứng (Palindrome)",
                Content = "Nhập một chuỗi s không chứa khoảng trắng. In ra YES nếu s đọc xuôi và ngược giống nhau, ngược lại in NO.",
                SubjectId = subBasic.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "Basic,String",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "radar", ExpectedOutput = "YES", IsHidden = false },
                    new() { Input = "hello", ExpectedOutput = "NO", IsHidden = true },
                    new() { Input = "madam", ExpectedOutput = "YES", IsHidden = true }
                }
            },
            new()
            {
                Title = "Tổng các chữ số của N",
                Content = "Nhập số nguyên không âm N (0 <= N <= 10^18). Tính và in ra tổng các chữ số của N.",
                SubjectId = subBasic.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "Basic,Loop,Math",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "12345", ExpectedOutput = "15", IsHidden = false },
                    new() { Input = "908", ExpectedOutput = "17", IsHidden = true },
                    new() { Input = "0", ExpectedOutput = "0", IsHidden = true }
                }
            },
            new()
            {
                Title = "Tìm UCLN và BCNN (GCD & LCM)",
                Content = "Nhập 2 số nguyên dương a và b (1 <= a, b <= 10^9). In ra UCLN và BCNN cách nhau bởi 1 khoảng trắng.",
                SubjectId = subBasic.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "Basic,Math,GCD",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "12 18", ExpectedOutput = "6 36", IsHidden = false },
                    new() { Input = "7 5", ExpectedOutput = "1 35", IsHidden = true }
                }
            },
            new()
            {
                Title = "Ký tự xuất hiện nhiều nhất",
                Content = "Nhập chuỗi chỉ gồm chữ cái thường. In ra ký tự xuất hiện nhiều lần nhất và số lần xuất hiện (cách nhau bởi khoảng trắng). Nếu bằng nhau, chọn ký tự nhỏ hơn theo thứ tự từ điển.",
                SubjectId = subBasic.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "Basic,String,Hash Table",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "abcbba", ExpectedOutput = "b 3", IsHidden = false },
                    new() { Input = "bca", ExpectedOutput = "a 1", IsHidden = true }
                }
            },

            // --- Lập trình hướng đối tượng (OOP201) ---
            new()
            {
                Title = "OOP: Hệ thống Tài khoản Ngân hàng (Encapsulation)",
                Content = "Xây dựng lớp BankAccount quản lý số dư (balance). Nhập số dư ban đầu B và N giao dịch. Mỗi giao dịch có dạng 'DEPOSIT x' (nạp x) hoặc 'WITHDRAW x' (rút x nếu x <= số dư, ngược lại bỏ qua). In ra số dư cuối cùng.",
                SubjectId = subOop.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "OOP,Class,Encapsulation",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "1000 3\nDEPOSIT 500\nWITHDRAW 300\nWITHDRAW 2000", ExpectedOutput = "1200", IsHidden = false },
                    new() { Input = "500 2\nWITHDRAW 600\nDEPOSIT 250", ExpectedOutput = "750", IsHidden = true }
                }
            },
            new()
            {
                Title = "OOP: Quản lý Hình học (Abstract & Polymorphism)",
                Content = "Thiết kế lớp trừu tượng Shape với phương thức area() và 2 lớp con Rectangle(w, h), Square(a).\nInput: Dòng 1 nhập N hình. N dòng tiếp theo: loại 'R w h' hoặc 'S a'.\nOutput: In ra tổng diện tích của N hình.",
                SubjectId = subOop.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "OOP,Abstract,Polymorphism",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "2\nR 4 5\nS 3", ExpectedOutput = "29", IsHidden = false },
                    new() { Input = "3\nS 2\nS 4\nR 3 6", ExpectedOutput = "38", IsHidden = true }
                }
            },
            new()
            {
                Title = "OOP: Tìm Sinh viên có tổng điểm cao nhất",
                Content = "Xây dựng lớp Student(name, math, physics, chem) với phương thức totalScore(). Nhập N và thông tin N sinh viên. In ra tên sinh viên có tổng điểm cao nhất (nếu bằng nhau chọn người đầu tiên).",
                SubjectId = subOop.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "OOP,Class,Array",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "2\nAn 8 9 7\nBinh 9 9 8", ExpectedOutput = "Binh", IsHidden = false },
                    new() { Input = "3\nHoa 7 8 9\nMinh 9 8 7\nLan 6 7 8", ExpectedOutput = "Hoa", IsHidden = true }
                }
            },

            // --- DSA & Đấu trường ICPC (IT101) ---
            new()
            {
                Title = "DSA: Two Sum (Tìm cặp chỉ số có tổng bằng K)",
                Content = "Dòng 1 nhập N và K. Dòng 2 nhập N số nguyên. In ra 2 chỉ số (0-based, i < j) sao cho a[i] + a[j] = K (đảm bảo luôn có đúng 1 nghiệm).",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "DSA,Array,Hash Table,ICPC",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "4 9\n2 7 11 15", ExpectedOutput = "0 1", IsHidden = false },
                    new() { Input = "3 6\n3 2 4", ExpectedOutput = "1 2", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Tổng đoạn con liên tiếp lớn nhất (Kadane)",
                Content = "Dòng 1 nhập N (1 <= N <= 10^5). Dòng 2 nhập N số nguyên. Tìm và in ra tổng lớn nhất của một đoạn con liên tiếp khác rỗng.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "DSA,Array,DP,ICPC",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "8\n-2 1 -3 4 -1 2 1 -5", ExpectedOutput = "6", IsHidden = false },
                    new() { Input = "3\n-5 -2 -8", ExpectedOutput = "-2", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Sắp xếp lịch họp tối đa (Greedy)",
                Content = "Có N cuộc họp, cuộc họp i diễn ra từ thời điểm start[i] đến end[i]. Hai cuộc họp không chồng chéo nếu end[i] <= start[j]. In ra số lượng cuộc họp tối đa có thể tham gia.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "DSA,Greedy,Sorting,ICPC",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "4\n1 3\n2 4\n3 5\n0 6", ExpectedOutput = "2", IsHidden = false },
                    new() { Input = "5\n1 2\n3 4\n0 6\n5 7\n8 9", ExpectedOutput = "4", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Dãy con tăng dài nhất (LIS)",
                Content = "Dòng 1 nhập N (1 <= N <= 10^4). Dòng 2 nhập N số nguyên. In ra độ dài dãy con tăng nghiêm ngặt dài nhất.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "DSA,DP,Binary Search,ICPC",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "8\n10 9 2 5 3 7 101 18", ExpectedOutput = "4", IsHidden = false },
                    new() { Input = "5\n5 4 3 2 1", ExpectedOutput = "1", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Bài toán Cái túi 0/1 (Knapsack DP)",
                Content = "Có N đồ vật và cái túi sức chứa W. N dòng tiếp theo nhập trọng lượng w[i] và giá trị v[i]. In ra tổng giá trị lớn nhất có thể mang theo mà tổng trọng lượng <= W.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Hard,
                Tags = "DSA,DP,ICPC",
                IsInBank = true,
                MaxScore = 15m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "3 50\n10 60\n20 100\n30 120", ExpectedOutput = "220", IsHidden = false },
                    new() { Input = "4 7\n1 1\n3 4\n4 5\n5 7", ExpectedOutput = "9", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Đường đi ngắn nhất trên lưới (BFS)",
                Content = "Cho lưới R x C gồm 0 (đường đi) và 1 (tường). Xuất phát tại (0, 0) cần đi đến (R-1, C-1) theo 4 hướng. In ra số bước ít nhất, hoặc -1 nếu không thể đi đến.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Hard,
                Tags = "DSA,Graph,BFS,ICPC",
                IsInBank = true,
                MaxScore = 15m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "3 3\n0 0 0\n1 1 0\n0 0 0", ExpectedOutput = "4", IsHidden = false },
                    new() { Input = "2 2\n0 1\n1 0", ExpectedOutput = "-1", IsHidden = true }
                }
            },
            new()
            {
                Title = "DSA: Đếm số thành phần liên thông (DFS / DSU)",
                Content = "Cho đồ thị vô hướng gồm N đỉnh (1..N) và M cạnh. M dòng tiếp theo nhập u v. Đếm và in ra số thành phần liên thông của đồ thị.",
                SubjectId = subAlgo.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Hard,
                Tags = "DSA,Graph,DFS,ICPC",
                IsInBank = true,
                MaxScore = 15m,
                TestCases = new List<TestCase>
                {
                    new() { Input = "5 3\n1 2\n2 3\n4 5", ExpectedOutput = "2", IsHidden = false },
                    new() { Input = "4 0", ExpectedOutput = "4", IsHidden = true }
                }
            },

            // --- Cơ sở dữ liệu SQL (DB101) ---
            new()
            {
                Title = "SQL: Khách hàng chưa từng đặt hàng (LEFT JOIN)",
                Content = "Cho bảng Customers(Id, Name) và Orders(Id, CustomerId). Viết câu lệnh SQL lấy Name của các khách hàng chưa từng có đơn hàng nào, sắp xếp theo Customers.Id tăng dần.",
                SubjectId = subSql.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Easy,
                Tags = "SQL,LEFT JOIN,Subquery",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new()
                    {
                        Input = "CREATE TABLE Customers (Id INT, Name TEXT); CREATE TABLE Orders (Id INT, CustomerId INT); INSERT INTO Customers VALUES (1,'An'),(2,'Binh'),(3,'Chi'); INSERT INTO Orders VALUES (10,1),(11,1);",
                        ExpectedOutput = "Binh\nChi",
                        IsHidden = false
                    }
                }
            },
            new()
            {
                Title = "SQL: Top 3 sản phẩm doanh thu cao nhất",
                Content = "Cho bảng Products(Id, Name, Price) và OrderItems(Id, ProductId, Qty). Viết câu lệnh SQL lấy Name và tổng doanh thu (SUM(Price * Qty)) của Top 3 sản phẩm có doanh thu cao nhất, sắp xếp giảm dần theo doanh thu.",
                SubjectId = subSql.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Medium,
                Tags = "SQL,JOIN,GROUP BY,ORDER BY",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new()
                    {
                        Input = "CREATE TABLE Products (Id INT, Name TEXT, Price INT); CREATE TABLE OrderItems (Id INT, ProductId INT, Qty INT); INSERT INTO Products VALUES (1,'Laptop',1000),(2,'Mouse',50),(3,'Monitor',300),(4,'Key',100); INSERT INTO OrderItems VALUES (1,1,2),(2,2,10),(3,3,4),(4,4,1);",
                        ExpectedOutput = "Laptop|2000\nMonitor|1200\nMouse|500",
                        IsHidden = false
                    }
                }
            },
            new()
            {
                Title = "SQL: Phòng ban có tổng quỹ lương >= 3000 (HAVING)",
                Content = "Cho bảng Departments(Id, Name) và Employees(Id, Name, DeptId, Salary). Viết câu lệnh SQL lấy Name của phòng ban và tổng lương (SUM(Salary)) đối với các phòng ban có tổng lương >= 3000, sắp xếp theo tổng lương giảm dần.",
                SubjectId = subSql.Id,
                Type = QuestionType.Code,
                Difficulty = QuestionDifficulty.Hard,
                Tags = "SQL,JOIN,GROUP BY,HAVING",
                IsInBank = true,
                MaxScore = 10m,
                TestCases = new List<TestCase>
                {
                    new()
                    {
                        Input = "CREATE TABLE Departments (Id INT, Name TEXT); CREATE TABLE Employees (Id INT, Name TEXT, DeptId INT, Salary INT); INSERT INTO Departments VALUES (1,'IT'),(2,'HR'); INSERT INTO Employees VALUES (1,'A',1,2000),(2,'B',1,1800),(3,'C',2,1000);",
                        ExpectedOutput = "IT|3800",
                        IsHidden = false
                    }
                }
            }
        };

        foreach (var eq in extraQuestions)
        {
            if (!await db.Questions.AnyAsync(q => q.Title == eq.Title))
                db.Questions.Add(eq);
        }
        await db.SaveChangesAsync();
    }
}

