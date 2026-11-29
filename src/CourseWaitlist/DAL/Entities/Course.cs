namespace CourseWaitlist.DAL.Entities;

public sealed class Course
{
    public string CourseId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int Capacity { get; set; }
    public HashSet<string> PrerequisiteCourseIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> EnrolledLearnerIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Waitlist { get; set; } = [];
}