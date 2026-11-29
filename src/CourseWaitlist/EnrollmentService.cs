namespace CourseWaitlist;

public sealed record PrerequisiteCompletion(string CourseId, DateTime CompletedAt);

public sealed class Learner
{
    public Learner(string id, IEnumerable<PrerequisiteCompletion>? completedCourses = null)
    {
        Id = id;
        CompletedCourses = (completedCourses ?? []).ToList();
    }

    public string Id { get; }
    public List<PrerequisiteCompletion> CompletedCourses { get; }
}

public sealed class Course
{
    public Course(string id, int capacity, IEnumerable<string>? prerequisiteCourseIds = null)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        Id = id;
        Capacity = capacity;
        PrerequisiteCourseIds = (prerequisiteCourseIds ?? []).ToArray();
    }

    public string Id { get; }
    public int Capacity { get; }
    public IReadOnlyList<string> PrerequisiteCourseIds { get; }
}

public enum EnrollmentStatus { Enrolled, Waitlisted, AlreadyEnrolled, AlreadyWaitlisted, PrerequisiteNotMet, NotEnrolled }
public sealed record EnrollmentResult(EnrollmentStatus Status, IReadOnlyList<string> PromotedLearnerIds);

public sealed class EnrollmentService
{
    private readonly Dictionary<string, CourseState> _courses = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _courseMapLock = new();
    private readonly Func<DateTime> _utcNow;

    public EnrollmentService(Func<DateTime>? utcNow = null) => _utcNow = utcNow ?? (() => DateTime.UtcNow);

    public void AddCourse(Course course)
    {
        lock (_courseMapLock) _courses.TryAdd(course.Id, new CourseState());
    }

    public EnrollmentResult Enroll(Course course, Learner learner)
    {
        var state = GetState(course);
        state.Gate.Wait();
        try
        {
            if (state.Enrolled.Contains(learner.Id, StringComparer.OrdinalIgnoreCase)) return new(EnrollmentStatus.AlreadyEnrolled, []);
            if (state.Waitlist.Any(x => string.Equals(x.Id, learner.Id, StringComparison.OrdinalIgnoreCase))) return new(EnrollmentStatus.AlreadyWaitlisted, []);
            if (!IsEligible(course, learner)) return new(EnrollmentStatus.PrerequisiteNotMet, []);
            if (state.Enrolled.Count < course.Capacity) { state.Enrolled.Add(learner.Id); return new(EnrollmentStatus.Enrolled, []); }
            state.Waitlist.Add(learner);
            return new(EnrollmentStatus.Waitlisted, []);
        }
        finally { state.Gate.Release(); }
    }

    public EnrollmentResult Drop(Course course, string learnerId)
    {
        var state = GetState(course);
        state.Gate.Wait();
        try
        {
            if (state.Waitlist.RemoveAll(x => string.Equals(x.Id, learnerId, StringComparison.OrdinalIgnoreCase)) > 0) return new(EnrollmentStatus.NotEnrolled, []);
            if (!state.Enrolled.RemoveAll(x => string.Equals(x, learnerId, StringComparison.OrdinalIgnoreCase)).Equals(1)) return new(EnrollmentStatus.NotEnrolled, []);
            var promoted = new List<string>();
            foreach (var waiting in state.Waitlist.ToArray())
            {
                if (state.Enrolled.Count >= course.Capacity) break;
                if (!IsEligible(course, waiting)) continue;
                state.Enrolled.Add(waiting.Id);
                state.Waitlist.Remove(waiting);
                promoted.Add(waiting.Id);
                break;
            }
            return new(EnrollmentStatus.NotEnrolled, promoted);
        }
        finally { state.Gate.Release(); }
    }

    public IReadOnlyList<string> Enrolled(Course course) => GetState(course).Enrolled.ToArray();
    public IReadOnlyList<string> Waitlisted(Course course) => GetState(course).Waitlist.Select(x => x.Id).ToArray();

    private CourseState GetState(Course course)
    {
        lock (_courseMapLock)
        {
            if (!_courses.TryGetValue(course.Id, out var state)) { state = new CourseState(); _courses[course.Id] = state; }
            return state;
        }
    }

    private bool IsEligible(Course course, Learner learner) => course.PrerequisiteCourseIds.All(required => learner.CompletedCourses.Any(done => string.Equals(done.CourseId, required, StringComparison.OrdinalIgnoreCase) && _utcNow() - done.CompletedAt <= TimeSpan.FromDays(30) && _utcNow() >= done.CompletedAt));

    private sealed class CourseState
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public List<string> Enrolled { get; } = [];
        public List<Learner> Waitlist { get; } = [];
    }
}