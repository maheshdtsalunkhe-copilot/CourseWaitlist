namespace CourseWaitlist.BL;

public interface IEnrollmentService
{
    Task<RegistrationResult> EnrollAsync(string courseId, string learnerId);

    Task<RegistrationResult> DropAsync(string courseId, string learnerId);
}
