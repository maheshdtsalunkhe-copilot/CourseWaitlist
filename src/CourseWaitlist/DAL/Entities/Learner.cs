namespace CourseWaitlist.DAL.Entities;

public sealed class Learner
{
    public string LearnerId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public Dictionary<string, DateTimeOffset> CompletedCourses { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}