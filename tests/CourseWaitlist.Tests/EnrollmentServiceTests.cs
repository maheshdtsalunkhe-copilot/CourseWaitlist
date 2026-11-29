using CourseEntity = CourseWaitlist.DAL.Entities.Course;
using LearnerEntity = CourseWaitlist.DAL.Entities.Learner;
using CourseWaitlist.Api;
using CourseWaitlist.Api.Controllers;
using CourseWaitlist.BL;
using CourseWaitlist.DAL.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Time.Testing;

namespace CourseWaitlist.Tests;

[TestClass]
public class EnrollmentServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task EnrollmentSucceedsWhenCapacityIsAvailableAndPrerequisiteIsCurrent()
    {
        var (repository, service, _) = CreateService(capacity: 1);
        AddLearner(repository, "L1", Start.AddDays(-10));

        var result = await service.EnrollAsync("CS201", "L1");

        Assert.AreEqual(RegistrationStatus.Enrolled, result.Status);
        CollectionAssert.AreEqual(new[] { "L1" }, repository.GetCourseById("CS201")!.EnrolledLearnerIds.ToArray());
    }

    [TestMethod]
    public async Task MissingOrExpiredPrerequisiteBlocksEnrollmentWithoutWaitlisting()
    {
        var (repository, service, _) = CreateService(capacity: 0);
        AddLearner(repository, "MISSING");
        AddLearner(repository, "EXPIRED", Start.AddDays(-31));

        var missing = await service.EnrollAsync("CS201", "MISSING");
        var expired = await service.EnrollAsync("CS201", "EXPIRED");

        Assert.AreEqual(RegistrationStatus.PrerequisiteNotMet, missing.Status);
        Assert.AreEqual(RegistrationStatus.PrerequisiteNotMet, expired.Status);
        Assert.IsEmpty(repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task DuplicateEnrollRequestsReturnExpectedStatusesWithoutDuplicatingRecords()
    {
        var (repository, service, _) = CreateService(capacity: 1);
        AddLearner(repository, "ENROLLED", Start);
        AddLearner(repository, "WAITING", Start);

        var firstEnrollment = await service.EnrollAsync("CS201", "ENROLLED");
        var duplicateEnrollment = await service.EnrollAsync("CS201", "ENROLLED");
        var firstWaitlist = await service.EnrollAsync("CS201", "WAITING");
        var duplicateWaitlist = await service.EnrollAsync("CS201", "WAITING");

        Assert.AreEqual(RegistrationStatus.Enrolled, firstEnrollment.Status);
        Assert.AreEqual(RegistrationStatus.AlreadyEnrolled, duplicateEnrollment.Status);
        Assert.AreEqual(RegistrationStatus.Waitlisted, firstWaitlist.Status);
        Assert.AreEqual(RegistrationStatus.AlreadyWaitlisted, duplicateWaitlist.Status);
        Assert.AreEqual(1, repository.GetCourseById("CS201")!.EnrolledLearnerIds.Count);
        CollectionAssert.AreEqual(new[] { "WAITING" }, repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task FullCourseAddsEligibleLearnersToWaitlistInFifoOrder()
    {
        var (repository, service, _) = CreateService(capacity: 1);
        AddLearner(repository, "L1", Start);
        AddLearner(repository, "L2", Start);
        AddLearner(repository, "L3", Start);

        await service.EnrollAsync("CS201", "L1");
        var second = await service.EnrollAsync("CS201", "L2");
        var third = await service.EnrollAsync("CS201", "L3");

        Assert.AreEqual(1, second.WaitlistPosition);
        Assert.AreEqual(2, third.WaitlistPosition);
        CollectionAssert.AreEqual(new[] { "L2", "L3" }, repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task DroppingEnrolledLearnerPromotesEarliestEligibleWaitlistedLearner()
    {
        var (repository, service, _) = CreateService(capacity: 1);
        AddLearner(repository, "L1", Start);
        AddLearner(repository, "L2", Start);
        AddLearner(repository, "L3", Start);

        await service.EnrollAsync("CS201", "L1");
        await service.EnrollAsync("CS201", "L2");
        await service.EnrollAsync("CS201", "L3");
        var result = await service.DropAsync("CS201", "L1");

        Assert.AreEqual(RegistrationStatus.Dropped, result.Status);
        Assert.AreEqual("L2", result.PromotedLearnerId);
        CollectionAssert.AreEqual(new[] { "L2" }, repository.GetCourseById("CS201")!.EnrolledLearnerIds.ToArray());
        CollectionAssert.AreEqual(new[] { "L3" }, repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task ExpiredWaitlistedLearnerIsRetainedWhileNextEligibleLearnerIsPromoted()
    {
        var (repository, service, clock) = CreateService(capacity: 1);
        AddLearner(repository, "ENROLLED", Start);
        AddLearner(repository, "L3", Start.AddDays(-25));
        AddLearner(repository, "L4", Start);

        await service.EnrollAsync("CS201", "ENROLLED");
        await service.EnrollAsync("CS201", "L3");
        await service.EnrollAsync("CS201", "L4");
        clock.Advance(TimeSpan.FromDays(6));

        var result = await service.DropAsync("CS201", "ENROLLED");

        Assert.AreEqual(RegistrationStatus.Dropped, result.Status);
        Assert.AreEqual("L4", result.PromotedLearnerId);
        CollectionAssert.AreEqual(new[] { "L4" }, repository.GetCourseById("CS201")!.EnrolledLearnerIds.ToArray());
        CollectionAssert.AreEqual(new[] { "L3" }, repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task InvalidOrRepeatedDropsReturnNotEnrolledWithoutCorruptingState()
    {
        var (repository, service, _) = CreateService(capacity: 1);
        AddLearner(repository, "L1", Start);
        var missing = await service.DropAsync("CS201", "MISSING");
        await service.EnrollAsync("CS201", "L1");
        var first = await service.DropAsync("CS201", "L1");
        var repeated = await service.DropAsync("CS201", "L1");

        Assert.AreEqual(RegistrationStatus.NotEnrolled, missing.Status);
        Assert.AreEqual(RegistrationStatus.Dropped, first.Status);
        Assert.AreEqual(RegistrationStatus.NotEnrolled, repeated.Status);
        Assert.IsEmpty(repository.GetCourseById("CS201")!.EnrolledLearnerIds);
        Assert.IsEmpty(repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task DroppingWaitlistedLearnerRemovesThemWithoutPromotion()
    {
        var (repository, service, _) = CreateService(capacity: 1);
        AddLearner(repository, "ENROLLED", Start);
        AddLearner(repository, "WAITING", Start);
        AddLearner(repository, "NEXT", Start);

        await service.EnrollAsync("CS201", "ENROLLED");
        await service.EnrollAsync("CS201", "WAITING");
        await service.EnrollAsync("CS201", "NEXT");
        var result = await service.DropAsync("CS201", "WAITING");

        Assert.AreEqual(RegistrationStatus.NotEnrolled, result.Status);
        CollectionAssert.AreEqual(new[] { "ENROLLED" }, repository.GetCourseById("CS201")!.EnrolledLearnerIds.ToArray());
        CollectionAssert.AreEqual(new[] { "NEXT" }, repository.GetCourseById("CS201")!.Waitlist);
    }

    [TestMethod]
    public async Task ParallelEnrollmentOnFiveSeatCourseProducesFiveEnrollmentsAndTwentyWaitlistedLearners()
    {
        var (repository, service, _) = CreateService(capacity: 5, prerequisiteRequired: false);
        for (var index = 1; index <= 25; index++)
        {
            AddLearner(repository, $"L{index}");
        }

        var results = await Task.WhenAll(Enumerable.Range(1, 25).Select(index =>
            Task.Run(() => service.EnrollAsync("CS201", $"L{index}"))));

        Assert.AreEqual(5, results.Count(result => result.Status == RegistrationStatus.Enrolled));
        Assert.AreEqual(20, results.Count(result => result.Status == RegistrationStatus.Waitlisted));
        Assert.AreEqual(5, repository.GetCourseById("CS201")!.EnrolledLearnerIds.Count);
        Assert.AreEqual(20, repository.GetCourseById("CS201")!.Waitlist.Count);
    }

    [TestMethod]
    public async Task ControllerReturnsOkForSuccessfulRegistration()
    {
        var controller = CreateController(new RegistrationResult(RegistrationStatus.Enrolled));

        var result = await controller.Enroll("CS201", new RegistrationRequest("L1"));

        Assert.IsInstanceOfType<OkObjectResult>(result);
    }

    [TestMethod]
    public async Task ControllerReturnsBadRequestForInvalidPrerequisite()
    {
        var controller = CreateController(new RegistrationResult(RegistrationStatus.PrerequisiteNotMet));

        var result = await controller.Enroll("CS201", new RegistrationRequest("L1"));

        Assert.IsInstanceOfType<BadRequestObjectResult>(result);
    }

    [TestMethod]
    public async Task ControllerReturnsConflictForDuplicateRegistration()
    {
        var controller = CreateController(new RegistrationResult(RegistrationStatus.AlreadyEnrolled));

        var result = await controller.Enroll("CS201", new RegistrationRequest("L1"));

        Assert.IsInstanceOfType<ConflictObjectResult>(result);
    }

    private static (InMemoryCourseRepository Repository, global::CourseWaitlist.BL.EnrollmentService Service, FakeTimeProvider Clock) CreateService(
        int capacity,
        bool prerequisiteRequired = true)
    {
        var repository = new InMemoryCourseRepository();
        var clock = new FakeTimeProvider(Start);
        repository.AddOrUpdateCourse(new CourseEntity
        {
            CourseId = "CS201",
            Title = "Advanced Computer Science",
            Capacity = capacity,
            PrerequisiteCourseIds = prerequisiteRequired
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CS101" }
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        });

        return (repository, new global::CourseWaitlist.BL.EnrollmentService(repository, clock), clock);
    }

    private static void AddLearner(InMemoryCourseRepository repository, string learnerId, DateTimeOffset? completedAt = null)
    {
        var learner = new LearnerEntity
        {
            LearnerId = learnerId,
            FullName = learnerId,
            CompletedCourses = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
        };
        if (completedAt.HasValue)
        {
            learner.CompletedCourses["CS101"] = completedAt.Value;
        }

        repository.AddOrUpdateLearner(learner);
    }

    private static CoursesController CreateController(RegistrationResult result)
    {
        return new CoursesController(new InMemoryCourseRepository(), new StubEnrollmentService(result));
    }

    private sealed class StubEnrollmentService(RegistrationResult result) : IEnrollmentService
    {
        public Task<RegistrationResult> EnrollAsync(string courseId, string learnerId) => Task.FromResult(result);

        public Task<RegistrationResult> DropAsync(string courseId, string learnerId) => Task.FromResult(result);
}
}
