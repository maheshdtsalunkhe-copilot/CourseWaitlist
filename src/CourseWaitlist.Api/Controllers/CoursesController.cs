using CourseEntity = CourseWaitlist.DAL.Entities.Course;
using CourseWaitlist.BL;
using CourseWaitlist.DAL.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace CourseWaitlist.Api.Controllers;

[ApiController]
[Route("api/courses")]
public sealed class CoursesController : ControllerBase
{
    private readonly ICourseRepository _courseRepository;
    private readonly IEnrollmentService _enrollmentService;

    public CoursesController(
        ICourseRepository courseRepository,
        IEnrollmentService enrollmentService)
    {
        _courseRepository = courseRepository;
        _enrollmentService = enrollmentService;
    }

    [HttpGet("{courseId}")]
    public ActionResult<CourseEntity> GetCourse(string courseId)
    {
        if (string.IsNullOrWhiteSpace(courseId))
        {
            return BadRequest();
        }

        var course = _courseRepository.GetCourseById(courseId);
        return course is null ? NotFound() : Ok(course);
    }

    [HttpPost("{courseId}/enroll")]
    public async Task<IActionResult> Enroll(string courseId, [FromBody] RegistrationRequest? request)
    {
        if (string.IsNullOrWhiteSpace(courseId) || request is null || string.IsNullOrWhiteSpace(request.LearnerId))
        {
            return BadRequest();
        }

        var result = await _enrollmentService.EnrollAsync(courseId, request.LearnerId);
        return ToActionResult(result);
    }

    [HttpPost("{courseId}/drop")]
    public async Task<IActionResult> Drop(string courseId, [FromBody] RegistrationRequest? request)
    {
        if (string.IsNullOrWhiteSpace(courseId) || request is null || string.IsNullOrWhiteSpace(request.LearnerId))
        {
            return BadRequest();
        }

        var result = await _enrollmentService.DropAsync(courseId, request.LearnerId);
        return ToActionResult(result);
    }

    private IActionResult ToActionResult(RegistrationResult result) => result.Status switch
    {
        RegistrationStatus.Enrolled or RegistrationStatus.Waitlisted or RegistrationStatus.Dropped => Ok(result),
        RegistrationStatus.CourseNotFound or RegistrationStatus.LearnerNotFound => NotFound(result),
        RegistrationStatus.AlreadyEnrolled or RegistrationStatus.AlreadyWaitlisted => Conflict(result),
        RegistrationStatus.PrerequisiteNotMet or RegistrationStatus.NotEnrolled => BadRequest(result),
        _ => BadRequest(result)
    };
}
