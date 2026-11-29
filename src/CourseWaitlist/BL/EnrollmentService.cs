using System.Collections.Concurrent;
using CourseEntity = CourseWaitlist.DAL.Entities.Course;
using LearnerEntity = CourseWaitlist.DAL.Entities.Learner;
using CourseWaitlist.DAL.Repositories;

namespace CourseWaitlist.BL;

public sealed class EnrollmentService : IEnrollmentService
{
    public static readonly TimeSpan PrerequisiteValidityPeriod = TimeSpan.FromDays(30);

    private readonly ICourseRepository _courseRepository;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _courseLocks = new(StringComparer.OrdinalIgnoreCase);

    public EnrollmentService(ICourseRepository courseRepository, TimeProvider? timeProvider = null)
    {
        _courseRepository = courseRepository ?? throw new ArgumentNullException(nameof(courseRepository));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<RegistrationResult> EnrollAsync(string courseId, string learnerId)
    {
        var course = _courseRepository.GetCourseById(courseId);
        if (course is null)
        {
            return new(RegistrationStatus.CourseNotFound);
        }

        var courseLock = _courseLocks.GetOrAdd(course.CourseId, static _ => new SemaphoreSlim(1, 1));
        await courseLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var learner = _courseRepository.GetLearnerById(learnerId);
            if (learner is null)
            {
                return new(RegistrationStatus.LearnerNotFound);
            }

            if (course.EnrolledLearnerIds.Contains(learnerId))
            {
                return new(RegistrationStatus.AlreadyEnrolled);
            }

            if (ContainsLearner(course.Waitlist, learnerId))
            {
                return new(RegistrationStatus.AlreadyWaitlisted);
            }

            if (!HasCurrentPrerequisites(course, learner))
            {
                return new(RegistrationStatus.PrerequisiteNotMet);
            }

            if (course.EnrolledLearnerIds.Count < course.Capacity)
            {
                course.EnrolledLearnerIds.Add(learnerId);
                return new(RegistrationStatus.Enrolled);
            }

            course.Waitlist.Add(learnerId);
            return new(RegistrationStatus.Waitlisted, course.Waitlist.Count);
        }
        finally
        {
            courseLock.Release();
        }
    }

    public async Task<RegistrationResult> DropAsync(string courseId, string learnerId)
    {
        var course = _courseRepository.GetCourseById(courseId);
        if (course is null)
        {
            return new(RegistrationStatus.CourseNotFound);
        }

        var courseLock = _courseLocks.GetOrAdd(course.CourseId, static _ => new SemaphoreSlim(1, 1));
        await courseLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!course.EnrolledLearnerIds.Remove(learnerId))
            {
                var waitlistIndex = FindLearnerIndex(course.Waitlist, learnerId);
                if (waitlistIndex < 0)
                {
                    return new(RegistrationStatus.NotEnrolled);
                }

                course.Waitlist.RemoveAt(waitlistIndex);
                return new(RegistrationStatus.NotEnrolled);
            }

            for (var index = 0; index < course.Waitlist.Count; index++)
            {
                var waitingLearnerId = course.Waitlist[index];
                var waitingLearner = _courseRepository.GetLearnerById(waitingLearnerId);
                if (waitingLearner is null || !HasCurrentPrerequisites(course, waitingLearner))
                {
                    continue;
                }

                course.Waitlist.RemoveAt(index);
                course.EnrolledLearnerIds.Add(waitingLearnerId);
                return new(RegistrationStatus.Dropped, PromotedLearnerId: waitingLearnerId);
            }

            return new(RegistrationStatus.Dropped);
        }
        finally
        {
            courseLock.Release();
        }
    }

    private bool HasCurrentPrerequisites(CourseEntity course, LearnerEntity learner)
    {
        var now = _timeProvider.GetUtcNow();
        return course.PrerequisiteCourseIds.All(prerequisiteCourseId =>
            learner.CompletedCourses.TryGetValue(prerequisiteCourseId, out var completedAt) &&
            now - completedAt >= TimeSpan.Zero &&
            now - completedAt <= PrerequisiteValidityPeriod);
    }

    private static bool ContainsLearner(List<string> learnerIds, string learnerId) =>
        FindLearnerIndex(learnerIds, learnerId) >= 0;

    private static int FindLearnerIndex(List<string> learnerIds, string learnerId) =>
        learnerIds.FindIndex(id => string.Equals(id, learnerId, StringComparison.OrdinalIgnoreCase));
}
