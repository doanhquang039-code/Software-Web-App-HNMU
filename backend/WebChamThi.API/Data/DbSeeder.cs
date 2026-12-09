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

