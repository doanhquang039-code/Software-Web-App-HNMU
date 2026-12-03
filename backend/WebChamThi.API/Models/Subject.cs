namespace WebChamThi.API.Models;

public class Subject
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty; // VD: IT101, MATH12, LIT12
    public string Name { get; set; } = string.Empty;

    public ICollection<Exam> Exams { get; set; } = new List<Exam>();
}

