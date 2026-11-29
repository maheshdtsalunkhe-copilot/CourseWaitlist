using CourseEntity = CourseWaitlist.DAL.Entities.Course;
using LearnerEntity = CourseWaitlist.DAL.Entities.Learner;

namespace CourseWaitlist.DAL.Repositories;

public interface ICourseRepository
{
    CourseEntity? GetCourseById(string courseId);
    LearnerEntity? GetLearnerById(string learnerId);
    void AddOrUpdateCourse(CourseEntity course);
    void AddOrUpdateLearner(LearnerEntity learner);
}