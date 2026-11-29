using System.Collections.Concurrent;
using CourseEntity = CourseWaitlist.DAL.Entities.Course;
using LearnerEntity = CourseWaitlist.DAL.Entities.Learner;

namespace CourseWaitlist.DAL.Repositories;

public sealed class InMemoryCourseRepository : ICourseRepository
{
    private readonly ConcurrentDictionary<string, CourseEntity> _courses = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, LearnerEntity> _learners = new(StringComparer.OrdinalIgnoreCase);

    public CourseEntity? GetCourseById(string courseId) =>
        _courses.TryGetValue(courseId, out var course) ? course : null;

    public LearnerEntity? GetLearnerById(string learnerId) =>
        _learners.TryGetValue(learnerId, out var learner) ? learner : null;

    public void AddOrUpdateCourse(CourseEntity course) =>
        _courses.AddOrUpdate(course.CourseId, course, (_, _) => course);

    public void AddOrUpdateLearner(LearnerEntity learner) =>
        _learners.AddOrUpdate(learner.LearnerId, learner, (_, _) => learner);
}